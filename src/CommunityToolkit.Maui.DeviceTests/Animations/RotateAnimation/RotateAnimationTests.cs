using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.Animations;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.RotateAnimation)]
[Collection(TestCollections.DisableParallelization)]
public class RotateAnimationTests : FadeScaleOrRotateAnimationTestBase<RotateAnimation>
{
	const double originalRotation = 10;
	const double rotation = 180;

	// A 180-degree turn shows a whole degree, which an int view model leaves unchanged, every 50 ms: at 20 frames a second, as a slow emulator draws, in nearly every frame. This turn never does
	const double rotationWithoutAWholeDegree = 180.5;

	protected override IReadOnlyList<(BindableProperty Property, double Value)> OriginalValues { get; } = [(VisualElement.RotationProperty, originalRotation)];

	protected override BindableProperty PeakProperty => VisualElement.RotationProperty;

	protected override double PeakValue => originalRotation + rotation;

	protected override bool DoesALaterFrameShowTheOriginalValueAfterAnExternalWrite => false;

	protected override double ValueOfTheFinalFrame => PeakValue;

	protected override string MauiAnimationHandle => nameof(Microsoft.Maui.Controls.ViewExtensions.RotateToAsync);

	// A rotation is one animation that lasts the whole run, so a frame as late as the round-trip animations' would end the run before a second one could start in the middle of it
	protected override TimeSpan LateFrameDelay { get; } = TimeSpan.FromMilliseconds(runLength / 2);

	[Fact]
	public async Task DefaultRotationTurnsATiltedViewAFullTurnAndEndsAtItsTilt()
	{
		SetupBuilder();

		var view = CreateAnimatedView(OriginalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var rotations = new List<double>();
			view.PropertyChanged += RecordRotation;
			try
			{
				await new RotateAnimation { Length = runLength }.Animate(view).WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= RecordRotation;
			}

			// The turn ends a whole turn from the tilt, which looks the same, so the jump back to the tilt is invisible
			Assert.True(rotations.Count >= 2, $"The view's rotation changed {rotations.Count} time(s).");
			Assert.True(Math.Abs(rotations[^2] - (originalRotation + 360)) <= 1e-6, $"The turn ended at {rotations[^2]}, expected {originalRotation + 360}.");
			Assert.Equal(originalRotation, rotations[^1]);
			AssertAtOriginalValues(handler, view, OriginalValues, nativeStateAtRest, "after a full turn");

			void RecordRotation(object? sender, PropertyChangedEventArgs e)
			{
				if (e.PropertyName == nameof(VisualElement.Rotation))
				{
					rotations.Add(view.Rotation);
				}
			}
		});
	}

	// A run started inside the end write writes its first frame there too, so its own end write decides the end, which an int view model gives back as the
	// original rotation. That end holds once the view model changed two turned values in a row, which its own log tells, so the restore and the cancel wait for it (AnimationWriteContract.md, External write, L10)
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RotateUnderAnIntViewModelStartedAgainInTheRestoresPropertyChangedEndsAtTheOriginalRotation(bool shouldCancelMidRun)
	{
		SetupBuilder();

		var view = CreateAnimatedView([]);
		var viewModel = new IntViewModel { Angle = (int)originalRotation };
		var converter = new IntConverterThatLogsItsValues();
		view.SetBinding(VisualElement.RotationProperty, new Binding(nameof(IntViewModel.Angle), BindingMode.TwoWay, converter, source: viewModel));
		Task? runStartedInTheRestoreTask = null;
		var hasTheRunLeftTheOriginalRotation = false;
		var hasTheTestCancelledTheRun = false;

		view.PropertyChanged += StartARunInTheRestore;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			try
			{
				if (shouldCancelMidRun)
				{
					using var cancellation = new CancellationTokenSource();
					var cancelledRunTask = await StartAndActMidRunAsync(view, VisualElement.RotationProperty,
						rotations => rotations[^1] > originalRotation + (rotation / 4) && rotations[^1] < originalRotation + rotation - 1 && converter.HasChangedTwoValuesInARow,
						() => StartFromTheOriginalRotation(cancellation.Token), () =>
						{
							hasTheTestCancelledTheRun = true;
							cancellation.Cancel();
						});
					await Record.ExceptionAsync(() => cancelledRunTask.WaitAsync(waitTimeout));
				}
				else
				{
					await RepeatAttemptsThatMissedTheRunAsync(async () =>
					{
						await StartFromTheOriginalRotation(CancellationToken.None).WaitAsync(waitTimeout);

						// After two changed values in a row a run that did not end at the original rotation is a failure, not a miss
						return runStartedInTheRestoreTask is not null || converter.HasChangedTwoValuesInARow;
					}, () => $"the view model never changed two turned values in a row before the run's end (its values: {converter.DescribeTheNestedWrites()})");
				}

				Assert.True(runStartedInTheRestoreTask is not null, $"The run did not return the view to {originalRotation}: its rotation is {view.Rotation} (the view model's values: {converter.DescribeTheNestedWrites()}).");
				await runStartedInTheRestoreTask.WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= StartARunInTheRestore;
			}

			var moment = string.Create(CultureInfo.InvariantCulture, $"after a run whose restore started the animation again under an int view model, cancelled mid-run {shouldCancelMidRun} (the view model's values: {converter.DescribeTheNestedWrites()})");
			Assert.True(view.Rotation.Equals(originalRotation), $"The view's rotation is {view.Rotation} {moment}, expected {originalRotation}.");
			Assert.True(viewModel.Angle == (int)originalRotation, $"The view model holds {viewModel.Angle} {moment}, expected {originalRotation}.");
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} ({moment})");
		});

		// A missed attempt whose view model changed only one turned value ends at that value (limit L10), so each attempt starts again from the original rotation
		Task StartFromTheOriginalRotation(CancellationToken token)
		{
			converter.ForgetTheNestedWrites();
			hasTheRunLeftTheOriginalRotation = false;
			viewModel.Angle = (int)originalRotation;

			return CreateAnimationWithoutAWholeDegree().Animate(view, token);
		}

		void StartARunInTheRestore(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != nameof(VisualElement.Rotation))
			{
				return;
			}

			hasTheRunLeftTheOriginalRotation |= view.Rotation > originalRotation + (rotation / 4);

			// The restore of a missed attempt must not start the run
			var isTheRestoreArmed = shouldCancelMidRun ? hasTheTestCancelledTheRun : converter.HasChangedTwoValuesInARow;

			if (isTheRestoreArmed && hasTheRunLeftTheOriginalRotation && view.Rotation.Equals(originalRotation) && runStartedInTheRestoreTask is null)
			{
				runStartedInTheRestoreTask = CreateAnimationWithoutAWholeDegree().Animate(view);
			}
		}
	}

	// CancelAnimations ends a Fade, Scale or Rotate run a turn before its end write, but the run started in that end write still continues the chain: stopped right after the view model's
	// first changed value in one of its frames, it ends at the view model's value for the original rotation, as after a run whose token stopped it (AnimationWriteContract.md, External write)
	[Fact]
	public async Task RotateUnderAnIntViewModelStoppedByCancelAnimationsThenStartedAgainInTheRestoreAndStoppedAtItsFirstRoundedValueEndsAtTheOriginalRotation()
	{
		SetupBuilder();

		var view = CreateAnimatedView([]);
		var viewModel = new IntViewModel { Angle = (int)originalRotation };
		var converter = new IntConverterThatLogsItsValues();
		view.SetBinding(VisualElement.RotationProperty, new Binding(nameof(IntViewModel.Angle), BindingMode.TwoWay, converter, source: viewModel));
		Task? runStartedInTheRestoreTask = null;
		var nestedWritesBeforeTheRunStartedInTheRestore = 0;
		var hasTheRunLeftTheOriginalRotation = false;
		var hasTheTestStoppedTheFirstRun = false;
		var hasTheTestStoppedTheRunStartedInTheRestore = false;

		view.PropertyChanged += StartARunInTheRestoreAndStopItAtItsFirstRoundedValue;

		await RunLoadedAsync(view, async (handler, _) =>
		{
			try
			{
				var stoppedRunTask = await StartAndActMidRunAsync(view, VisualElement.RotationProperty,
					rotations => rotations[^1] > originalRotation + (rotation / 4) && rotations[^1] < originalRotation + rotation - 1 && converter.HasChangedTwoValuesInARow,
					StartFromTheOriginalRotation, () =>
					{
						hasTheTestStoppedTheFirstRun = true;
						view.CancelAnimations();
					});
				await stoppedRunTask.WaitAsync(waitTimeout);

				Assert.True(runStartedInTheRestoreTask is not null, $"The stopped run did not return the view to {originalRotation}: its rotation is {view.Rotation} (the view model's values: {converter.DescribeTheNestedWrites()}).");
				await runStartedInTheRestoreTask.WaitAsync(waitTimeout);
			}
			finally
			{
				view.PropertyChanged -= StartARunInTheRestoreAndStopItAtItsFirstRoundedValue;
			}

			var moment = string.Create(CultureInfo.InvariantCulture, $"after a run stopped by CancelAnimations whose restore started the animation again, stopped at its first changed value under an int view model (the view model's values: {converter.DescribeTheNestedWrites()})");
			Assert.True(hasTheTestStoppedTheRunStartedInTheRestore, $"The view model never changed the rotation of a frame of the run started in the restore {moment}.");
			Assert.True(view.Rotation.Equals(originalRotation), $"The view's rotation is {view.Rotation} {moment}, expected {originalRotation}.");
			Assert.True(viewModel.Angle == (int)originalRotation, $"The view model holds {viewModel.Angle} {moment}, expected {originalRotation}.");
			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} ({moment})");
		});

		// A missed attempt ends at the view model's value for the original rotation, so each attempt starts from it with a fresh log
		Task StartFromTheOriginalRotation()
		{
			converter.ForgetTheNestedWrites();
			hasTheRunLeftTheOriginalRotation = false;
			viewModel.Angle = (int)originalRotation;

			return CreateAnimationWithoutAWholeDegree().Animate(view);
		}

		void StartARunInTheRestoreAndStopItAtItsFirstRoundedValue(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != nameof(VisualElement.Rotation))
			{
				return;
			}

			hasTheRunLeftTheOriginalRotation |= view.Rotation > originalRotation + (rotation / 4);

			if (runStartedInTheRestoreTask is null && hasTheTestStoppedTheFirstRun && hasTheRunLeftTheOriginalRotation && view.Rotation.Equals(originalRotation))
			{
				nestedWritesBeforeTheRunStartedInTheRestore = converter.NestedWritesOfAnotherValue;
				runStartedInTheRestoreTask = CreateAnimationWithoutAWholeDegree().Animate(view);
			}
			else if (runStartedInTheRestoreTask is not null && !hasTheTestStoppedTheRunStartedInTheRestore && converter.NestedWritesOfAnotherValue > nestedWritesBeforeTheRunStartedInTheRestore)
			{
				// The view model changes the value inside the frame's write, before this PropertyChanged, so the run stops after exactly one changed value at any frame rate
				hasTheTestStoppedTheRunStartedInTheRestore = true;
				view.CancelAnimations();
			}
		}
	}

	protected override RotateAnimation CreateAnimation() => new() { Rotation = rotation, Length = runLength };

	protected override Task<bool> StartAppsMauiAnimation(VisualElement view, double target) => view.RotateToAsync(target, runLength, Easing.Linear);

	static RotateAnimation CreateAnimationWithoutAWholeDegree() => new() { Rotation = rotationWithoutAWholeDegree, Length = runLength };

	sealed class IntViewModel : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public int Angle
		{
			get;
			set
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Angle)));
			}
		}
	}

	// .NET MAUI converts the double to an int the same way, rounding a midpoint to even
	sealed class IntConverterThatLogsItsValues : IValueConverter
	{
		readonly ConcurrentQueue<(double Pushed, int NestedValue)> nestedWrites = new();

		public bool HasChangedTwoValuesInARow => nestedWrites.Zip(nestedWrites.Skip(1)).Any(pair => IsAnotherValue(pair.First) && IsAnotherValue(pair.Second));

		public int NestedWritesOfAnotherValue => nestedWrites.Count(IsAnotherValue);

		public string DescribeTheNestedWrites() => string.Join(", ", nestedWrites.Select(nestedWrite => string.Create(CultureInfo.InvariantCulture, $"{nestedWrite.Pushed}->{nestedWrite.NestedValue}")));

		public void ForgetTheNestedWrites() => nestedWrites.Clear();

		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int number ? (double)number : value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			if (value is not double number)
			{
				return value;
			}

			var nestedWrite = (int)Math.Round(number, MidpointRounding.ToEven);
			nestedWrites.Enqueue((number, nestedWrite));

			return nestedWrite;
		}

		// One rounding step off, as 109 for 109.00000000000001, is the run's own value written back (AnimationWriteContract.md L2)
		static bool IsAnotherValue((double Pushed, int NestedValue) nestedWrite) => Math.Abs(nestedWrite.NestedValue - nestedWrite.Pushed) > 1e-12 * Math.Max(1, Math.Abs(nestedWrite.Pushed));
	}
}