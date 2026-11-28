using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A run started inside the end write of a run under a handler or binding that changes every value writes its first frame inside that write, so the nested write of the end write
// is unknown there: the run that started continues the chain, and its own end write ends it (AnimationWriteContract.md, External write)
public class RunStartedInsideTheEndWriteUnderAHandlerOrBindingThatChangesEveryValueTests : BaseAnimationTest
{
	const int frameOfTheEnding = 7;

	public enum HandlerOrBindingThatChangesEveryValue
	{
		IntViewModel,
		RoundingConverter,
		HandlerThatRoundsEveryValueToAGrid,
		HandlerThatRoundsOnlyOffGridValues,
		PlainTwoWayBinding,
		NoExternalWrite,
	}

	public enum Ending
	{
		TokenCancelledBetweenFrames,
		CancelAnimationsBetweenFrames,
		AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames,
		NaturalEnd,
	}

	public enum SecondRun
	{
		SameAnimationStartedInTheRestoresPropertyChanged,
		AnimationBehaviorTriggeredInTheRestoresPropertyChanged,
		NoSecondRun,
	}

	// Each ends the run started in the restore before the Toolkit could learn again from that run's frames which handler or binding changes every value
	public enum SecondRunStop
	{
		CancelAnimationsAfterItsFirstFrame,
		TokenCancelledAfterItsFirstFrame,
		TokenCancelledInTheRestoresPropertyChanged,
		SystemAnimationsSwitchedOffAsItStarts,
		LengthOfZero,
	}

	// Android's ticker fires inside Start with no time passed (AnimationWriteContract.md L4)
	public enum FrameTiming
	{
		TickerRestartsInsideStart,
		TickerFiresOnTheNextFrame,
		AndroidTickerThatFiresInsideStartWithNoTimePassed,
	}

	public static TheoryData<string, HandlerOrBindingThatChangesEveryValue, Ending, SecondRun, string> SameAnimationRows { get; } = BuildSameAnimationRows();

	public static TheoryData<string, string, HandlerOrBindingThatChangesEveryValue, Ending, string> AnotherAnimationRows { get; } = BuildAnotherAnimationRows();

	public static TheoryData<string, Ending, string> ViewModelRows { get; } = BuildViewModelRows();

	public static TheoryData<string, HandlerOrBindingThatChangesEveryValue, Ending, SecondRunStop, FrameTiming> StoppedSecondRunRows { get; } = BuildStoppedSecondRunRows();

	[Theory]
	[MemberData(nameof(SameAnimationRows))]
	public void Animate_SameAnimationStartedInsideTheEndWrite_EndsAtTheValueSetForTheOriginalValue(string animationName, HandlerOrBindingThatChangesEveryValue handlerOrBinding, Ending ending, SecondRun secondRun, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		PlayAndAssertTheEnd(animation, secondRun is SecondRun.NoSecondRun ? null : animation, secondRun is SecondRun.AnimationBehaviorTriggeredInTheRestoresPropertyChanged, handlerOrBinding, ending, Enum.Parse<FrameTiming>(tickerTimingName), null);
	}

	// The run that stopped first has not ended its Task while its end write lands, whichever way it stopped, so a run started there continues the chain and ends
	// as it would after more frames; ending at that run's own frame, or at R as a handler value over the handler's nested write, would be the end of a new chain that saw no nested write
	[Theory]
	[MemberData(nameof(StoppedSecondRunRows))]
	public void Animate_SameAnimationStartedInsideTheEndWriteAndStoppedBeforeItsSecondFrame_EndsAtTheValueSetForTheOriginalValue(string animationName, HandlerOrBindingThatChangesEveryValue handlerOrBinding, Ending ending, SecondRunStop secondRunStop, FrameTiming frameTiming)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		PlayAndAssertTheEnd(animation, animation, false, handlerOrBinding, ending, frameTiming, secondRunStop);
	}

	// A keyframe animation's restore that starts a Fade, Scale or Rotate run of its property, and a Fade, Scale or Rotate run's restore that starts a keyframe animation of its property
	[Theory]
	[MemberData(nameof(AnotherAnimationRows))]
	public void Animate_AnotherAnimationOfThePropertyStartedInsideTheEndWrite_EndsAtTheValueSetForTheOriginalValue(string animationName, string secondRunsAnimationName, HandlerOrBindingThatChangesEveryValue handlerOrBinding, Ending ending, string tickerTimingName)
	{
		PlayAndAssertTheEnd(Enum.Parse<MatrixAnimation>(animationName), Enum.Parse<MatrixAnimation>(secondRunsAnimationName), false, handlerOrBinding, ending, Enum.Parse<FrameTiming>(tickerTimingName), null);
	}

	// An app whose int view model's setter triggers an AnimationBehavior whenever the value comes back to rest
	[Theory]
	[MemberData(nameof(ViewModelRows))]
	public void Animate_IntViewModelWhoseSetterTriggersTheBehaviorWhenTheValueReturns_EndsAtTheOriginalValue(string animationName, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		var behavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(animation) };
		view.Behaviors.Add(behavior);
		var isArmed = false;
		var hasTriggered = false;
		var viewModel = new IntViewModel { Value = (int)originalValue };
		viewModel.ValueSet += value =>
		{
			if (isArmed && !hasTriggered && value == (int)originalValue)
			{
				hasTriggered = true;
				behavior.AnimateCommand.Execute(CancellationToken.None);
			}
		};
		view.SetBinding(property, new Binding(nameof(IntViewModel.Value), BindingMode.TwoWay, new ConverterThatCountsItsValues(value => (int)Math.Round(value, MidpointRounding.ToEven), value => value != Math.Round(value, MidpointRounding.ToEven)), source: viewModel));
		rig.RunPostedWork();

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			// Rotate's frames before its last leave the original value far behind, so the next time the view model gets it is the end write
			if (ending is Ending.NaturalEnd && rig.FrameCount >= 10)
			{
				isArmed = true;
			}

			if (ending is Ending.TokenCancelledBetweenFrames && !isArmed && rig.FrameCount >= frameOfTheEnding && !runTask.IsCompleted)
			{
				isArmed = true;
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, {ending}: original {originalValue}, triggered {hasTriggered}, {rig.DescribeSync(property)}, view model {viewModel.Value}, run {runTask.Status}");
		Assert.True(hasTriggered, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a: " + description);
		Assert.True(viewModel.Value == (int)Math.Round(rig.GetValue(property), MidpointRounding.ToEven), "P0-b: " + description);
		Assert.True(rig.GetValue(property) == originalValue, "the run ends at the value set for the original value: " + description);
	}

	static void PlayAndAssertTheEnd(MatrixAnimation animation, MatrixAnimation? secondRunsAnimation, bool shouldReactThroughABehavior, HandlerOrBindingThatChangesEveryValue handlerOrBinding, Ending ending, FrameTiming frameTiming, SecondRunStop? secondRunStop)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(frameTiming is FrameTiming.TickerFiresOnTheNextFrame ? TickerTiming.TickerFiresOnTheNextFrame : TickerTiming.TickerRestartsInsideStart, shouldStartFromLocalValues: false,
			doesTheFrameInsideStartSeeNoTimePass: frameTiming is FrameTiming.AndroidTickerThatFiresInsideStartWithNoTimePassed);
		var view = rig.View;
		var (originalValue, readSource, readTheHandlersLastValue, hasTheHandlerLeftAFrameUnchangedBetweenItsNestedWrites) = SetUpTheHandlerOrBinding(rig, property, handlerOrBinding);

		using var cancellation = new CancellationTokenSource();
		using var secondRunCancellation = new CancellationTokenSource();
		var stopper = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((_, _) => Task.CompletedTask) };
		view.Behaviors.Add(stopper);
		var frameCountWhenTheSecondRunStarted = -1;
		var hasTheSecondRunBeenStopped = false;
		var hasTheEndingActed = false;
		var valueWhenTheEndingActed = double.NaN;
		var hasShownTheTurnedValue = false;
		var hasTheSecondRunStarted = false;
		bool? hadTheHandlerLeftAFrameUnchangedBetweenItsNestedWritesAtTheRestore = null;
		double? handlersLastValueAtTheRestore = null;
		Task? secondRunTask = null;
		var secondRunsBehavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(secondRunsAnimation ?? animation) };
		view.Behaviors.Add(secondRunsBehavior);

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			var value = rig.GetValue(property);
			hasShownTheTurnedValue |= animation is MatrixAnimation.Rotate && value == originalValue + MatrixAnimations.RotationOfARotateRun;
			var isTheRestore = (ending is Ending.NaturalEnd ? hasShownTheTurnedValue : hasTheEndingActed) && value == originalValue;
			if (isTheRestore && hadTheHandlerLeftAFrameUnchangedBetweenItsNestedWritesAtTheRestore is null)
			{
				hadTheHandlerLeftAFrameUnchangedBetweenItsNestedWritesAtTheRestore = hasTheHandlerLeftAFrameUnchangedBetweenItsNestedWrites();
				handlersLastValueAtTheRestore = readTheHandlersLastValue();
			}

			if (isTheRestore && !hasTheSecondRunStarted && secondRunsAnimation is MatrixAnimation animationToStart)
			{
				hasTheSecondRunStarted = true;
				frameCountWhenTheSecondRunStarted = rig.FrameCount;

				if (shouldReactThroughABehavior)
				{
					secondRunsBehavior.AnimateCommand.Execute(CancellationToken.None);
				}
				else
				{
					secondRunTask = StartTheSecondRun(rig, animationToStart, secondRunStop, secondRunCancellation);
				}
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && (secondRunTask?.IsCompleted ?? true) && view.GetTickingAnimationCount() is 0, () =>
		{
			if (secondRunStop is (SecondRunStop.CancelAnimationsAfterItsFirstFrame or SecondRunStop.TokenCancelledAfterItsFirstFrame) && secondRunTask?.IsCompleted is false && !hasTheSecondRunBeenStopped
				&& rig.FrameCount > frameCountWhenTheSecondRunStarted)
			{
				hasTheSecondRunBeenStopped = true;

				if (secondRunStop is SecondRunStop.CancelAnimationsAfterItsFirstFrame)
				{
					view.CancelAnimations();
				}
				else
				{
					secondRunCancellation.Cancel();
				}
			}

			if (hasTheEndingActed || rig.FrameCount < frameOfTheEnding || runTask.IsCompleted)
			{
				return;
			}

			if (ending is Ending.TokenCancelledBetweenFrames)
			{
				hasTheEndingActed = true;
				valueWhenTheEndingActed = rig.GetValue(property);
				cancellation.Cancel();
			}
			else if (ending is Ending.CancelAnimationsBetweenFrames)
			{
				hasTheEndingActed = true;
				valueWhenTheEndingActed = rig.GetValue(property);
				view.CancelAnimations();
			}
			else if (ending is Ending.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames)
			{
				hasTheEndingActed = true;
				valueWhenTheEndingActed = rig.GetValue(property);
				stopper.AnimateCommand.Execute(CancellationToken.None);
			}
		});
		rig.PumpQuietFrames();

		// A handler that sets nothing inside the end write ends the run at its own last value (AnimationWriteContract.md, External write)
		var expectedEnd = handlerOrBinding switch
		{
			HandlerOrBindingThatChangesEveryValue.HandlerThatRoundsOnlyOffGridValues => readTheHandlersLastValue() ?? originalValue,
			HandlerOrBindingThatChangesEveryValue.HandlerThatRoundsEveryValueToAGrid => RoundToTheGrid(originalValue, MatrixValues.GetGridStep(property)),
			_ => originalValue
		};

		// Limit L11: until the handler left a frame unchanged, its equal nested write inside an end write looks like a TwoWay binding's write-back, so that end write returns to its last value;
		// the Fade, Scale or Rotate run started inside the end write writes there too, so its own end write decides
		var doesTheRestoreDecideTheEnd = !hasTheSecondRunStarted || secondRunsAnimation is not MatrixAnimation startedSecondRunsAnimation || MatrixAnimations.GetKind(startedSecondRunsAnimation) is not AnimatedPropertyKind.FadeScaleOrRotate;
		var isTheLimitL11Shape = handlerOrBinding is HandlerOrBindingThatChangesEveryValue.HandlerThatRoundsEveryValueToAGrid && (secondRunStop is null
			? doesTheRestoreDecideTheEnd && hadTheHandlerLeftAFrameUnchangedBetweenItsNestedWritesAtTheRestore is false && rig.GetValue(property) == handlersLastValueAtTheRestore
			: !hasTheHandlerLeftAFrameUnchangedBetweenItsNestedWrites() && rig.GetValue(property) == readTheHandlersLastValue());
		var description = FormattableString.Invariant($"{animation} then {secondRunsAnimation} ({secondRunStop}), {handlerOrBinding}, {ending}, {frameTiming}: original {originalValue}, value when the ending acted {valueWhenTheEndingActed}, second run started {hasTheSecondRunStarted}, {rig.DescribeSync(property)}, source {readSource()}, handler's last value {readTheHandlersLastValue()} (at the restore {handlersLastValueAtTheRestore}), a frame left unchanged between its nested writes {hasTheHandlerLeftAFrameUnchangedBetweenItsNestedWrites()} (at the restore {hadTheHandlerLeftAFrameUnchangedBetweenItsNestedWritesAtTheRestore}), run {runTask.Status}, second run {secondRunTask?.Status}");
		// A source that rounds a scale to whole numbers holds it at its original value, so its restore changes nothing and raises no PropertyChanged
		var doesTheRestoreChangeTheValue = ending is Ending.NaturalEnd || valueWhenTheEndingActed != originalValue;
		Assert.True(secondRunsAnimation is null || hasTheSecondRunStarted || !doesTheRestoreChangeTheValue, "the restore's PropertyChanged came: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a: " + description);
		Assert.True(rig.GetValue(property) == expectedEnd || isTheLimitL11Shape, "the chain ends at the value set for the original value: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	static (double OriginalValue, Func<double> ReadSource, Func<double?> ReadTheHandlersLastValue, Func<bool> HasTheHandlerLeftAFrameUnchangedBetweenItsNestedWrites) SetUpTheHandlerOrBinding(ManualFrameRig rig, BindableProperty property, HandlerOrBindingThatChangesEveryValue handlerOrBinding)
	{
		var view = rig.View;
		var gridStep = MatrixValues.GetGridStep(property);
		var originalValue = handlerOrBinding is HandlerOrBindingThatChangesEveryValue.HandlerThatRoundsEveryValueToAGrid or HandlerOrBindingThatChangesEveryValue.HandlerThatRoundsOnlyOffGridValues
			? RoundToTheGrid(MatrixValues.GetLocalStartValue(property), gridStep)
			: Math.Round(MatrixValues.GetLocalStartValue(property));
		Func<double> readSource = () => double.NaN;
		double? handlersLastValue = null;
		double? handlersLastWrite = null;
		var hasTheHandlerLeftAFrameUnchangedBetweenItsNestedWrites = false;

		switch (handlerOrBinding)
		{
			case HandlerOrBindingThatChangesEveryValue.IntViewModel:
				var intViewModel = new IntViewModel { Value = (int)originalValue };
				view.SetBinding(property, new Binding(nameof(IntViewModel.Value), BindingMode.TwoWay, new ConverterThatCountsItsValues(value => (int)Math.Round(value, MidpointRounding.ToEven), _ => false), source: intViewModel));
				readSource = () => intViewModel.Value;
				break;

			case HandlerOrBindingThatChangesEveryValue.RoundingConverter:
				var roundingSource = new MatrixBindingSource { Value = originalValue };
				view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new ConverterThatCountsItsValues(value => Math.Round(value), _ => false), source: roundingSource));
				readSource = () => roundingSource.Value;
				break;

			case HandlerOrBindingThatChangesEveryValue.PlainTwoWayBinding:
				var plainSource = new MatrixBindingSource { Value = originalValue };
				view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, source: plainSource));
				readSource = () => plainSource.Value;
				break;

			default:
				view.SetValue(property, originalValue);
				break;
		}

		rig.RunPostedWork();

		if (handlerOrBinding is HandlerOrBindingThatChangesEveryValue.HandlerThatRoundsEveryValueToAGrid or HandlerOrBindingThatChangesEveryValue.HandlerThatRoundsOnlyOffGridValues)
		{
			view.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != property.PropertyName)
				{
					return;
				}

				var value = rig.GetValue(property);
				var valueOnTheGrid = RoundToTheGrid(value, gridStep);

				// Only a value it left unchanged that differs from its previous nested write is under the run's write when it writes next (AnimationWriteContract.md L11):
				// the restore of R, followed by an end write of that previous value, leaves that value there, as a handler that writes only changed values does
				if (valueOnTheGrid != value)
				{
					hasTheHandlerLeftAFrameUnchangedBetweenItsNestedWrites |= handlersLastValue is double previousNestedValue && handlersLastWrite != previousNestedValue;
					handlersLastValue = valueOnTheGrid;
				}

				if (handlerOrBinding is HandlerOrBindingThatChangesEveryValue.HandlerThatRoundsEveryValueToAGrid || valueOnTheGrid != value)
				{
					handlersLastWrite = valueOnTheGrid;
					view.SetValue(property, valueOnTheGrid);
				}
			};
		}

		return (originalValue, readSource, () => handlersLastValue, () => hasTheHandlerLeftAFrameUnchangedBetweenItsNestedWrites);
	}

	static Task StartTheSecondRun(ManualFrameRig rig, MatrixAnimation secondRunsAnimation, SecondRunStop? secondRunStop, CancellationTokenSource secondRunCancellation)
	{
		var animation = MatrixAnimations.Create(secondRunsAnimation);

		if (secondRunStop is SecondRunStop.LengthOfZero)
		{
			animation.Length = 0;
		}

		if (secondRunStop is SecondRunStop.SystemAnimationsSwitchedOffAsItStarts)
		{
			rig.Ticker.SwitchOffSystemAnimations();
		}

		var secondRunTask = animation.Animate(rig.View, secondRunCancellation.Token);

		if (secondRunStop is SecondRunStop.TokenCancelledInTheRestoresPropertyChanged)
		{
			secondRunCancellation.Cancel();
		}

		return secondRunTask;
	}

	static double RoundToTheGrid(double value, double gridStep) => Math.Round(value / gridStep) * gridStep;

	static TheoryData<string, HandlerOrBindingThatChangesEveryValue, Ending, SecondRunStop, FrameTiming> BuildStoppedSecondRunRows()
	{
		var rows = new TheoryData<string, HandlerOrBindingThatChangesEveryValue, Ending, SecondRunStop, FrameTiming>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var handlerOrBinding in Enum.GetValues<HandlerOrBindingThatChangesEveryValue>())
			{
				foreach (var ending in Enum.GetValues<Ending>().Where(ending => CanEnd(animation, ending)))
				{
					foreach (var secondRunStop in Enum.GetValues<SecondRunStop>())
					{
						foreach (var frameTiming in Enum.GetValues<FrameTiming>().Where(frameTiming => !DoesMauiKeepTheQueuedKeyframesCycling(animation, handlerOrBinding, secondRunStop, frameTiming)))
						{
							rows.Add(animation.ToString(), handlerOrBinding, ending, secondRunStop, frameTiming);
						}
					}
				}
			}
		}

		return rows;
	}

	// A keyframe animation that plays every keyframe at once inside the end write, with the system's animations off or at Length 0 inside Start, queues them all in one drain, where a handler
	// that writes every value it is shown keeps two different queued values cycling for good: .NET MAUI's own FadeToAsync started inside a write livelocks there the same way
	static bool DoesMauiKeepTheQueuedKeyframesCycling(MatrixAnimation animation, HandlerOrBindingThatChangesEveryValue handlerOrBinding, SecondRunStop secondRunStop, FrameTiming frameTiming) =>
		handlerOrBinding is HandlerOrBindingThatChangesEveryValue.HandlerThatRoundsEveryValueToAGrid && MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.FadeScaleOrRotate
		&& (secondRunStop is SecondRunStop.SystemAnimationsSwitchedOffAsItStarts || (secondRunStop is SecondRunStop.LengthOfZero && frameTiming is FrameTiming.TickerRestartsInsideStart));

	static TheoryData<string, HandlerOrBindingThatChangesEveryValue, Ending, SecondRun, string> BuildSameAnimationRows()
	{
		var rows = new TheoryData<string, HandlerOrBindingThatChangesEveryValue, Ending, SecondRun, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var handlerOrBinding in Enum.GetValues<HandlerOrBindingThatChangesEveryValue>())
			{
				foreach (var ending in Enum.GetValues<Ending>().Where(ending => CanEnd(animation, ending)))
				{
					foreach (var secondRun in Enum.GetValues<SecondRun>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), handlerOrBinding, ending, secondRun, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, string, HandlerOrBindingThatChangesEveryValue, Ending, string> BuildAnotherAnimationRows()
	{
		var rows = new TheoryData<string, string, HandlerOrBindingThatChangesEveryValue, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var secondRun in MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation).Where(secondRun => MatrixAnimations.GetPrimaryProperty(secondRun) == MatrixAnimations.GetPrimaryProperty(animation)))
			{
				foreach (var handlerOrBinding in Enum.GetValues<HandlerOrBindingThatChangesEveryValue>())
				{
					foreach (var ending in Enum.GetValues<Ending>().Where(ending => CanEnd(animation, ending)))
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), secondRun.ToString(), handlerOrBinding, ending, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, Ending, string> BuildViewModelRows()
	{
		var rows = new TheoryData<string, Ending, string>();

		foreach (var animation in new[] { MatrixAnimation.Rotate, MatrixAnimation.Swing, MatrixAnimation.FlipHorizontal, MatrixAnimation.FlipVertical, MatrixAnimation.Bounce, MatrixAnimation.Shake })
		{
			foreach (var ending in new[] { Ending.TokenCancelledBetweenFrames, Ending.NaturalEnd }.Where(ending => ending is not Ending.NaturalEnd || animation is MatrixAnimation.Rotate))
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), ending, timing.ToString());
				}
			}
		}

		return rows;
	}

	// Only Rotate's restore at a natural end is a write of its own that a PropertyChanged can tell apart from its frames, and only a Fade, Scale or Rotate run that CancelAnimations stops,
	// also through an AnimationBehavior, ends its run before it writes its end a turn later
	static bool CanEnd(MatrixAnimation animation, Ending ending) => ending switch
	{
		Ending.NaturalEnd => animation is MatrixAnimation.Rotate,
		Ending.CancelAnimationsBetweenFrames or Ending.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.FadeScaleOrRotate,
		_ => true
	};

	sealed class IntViewModel : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public event Action<int>? ValueSet;

		public int Value
		{
			get;
			set
			{
				field = value;
				ValueSet?.Invoke(value);
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}

	sealed class ConverterThatCountsItsValues(Func<double, object> convertBack, Func<double, bool> isANestedWriteOfAnotherValue) : IValueConverter
	{
		public int NestedWritesOfAnotherValue { get; private set; }

		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int number ? (double)number : value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			if (value is not double number)
			{
				return value;
			}

			NestedWritesOfAnotherValue += isANestedWriteOfAnotherValue(number) ? 1 : 0;
			return convertBack(number);
		}
	}
}