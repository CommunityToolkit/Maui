using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A TwoWay binding set during the chain, or given its BindingContext then, writes its source's value like a source change, also when that source converts every value
// (AnimationWriteContract.md, External write). Inside a frame's PropertyChanged only a source that raises PropertyChanged in its setter for every set tells that value from its
// nested write of the frame, by writing it back; a source that raises it only for a change is limit L13
public class ConvertingBindingSetDuringARunTests : BaseAnimationTest
{
	const int frameOfTheCancellation = 9;

	public enum ConvertingSource
	{
		IntViewModel,
		ConverterThatRounds,
		IntViewModelThatRaisesOnlyForChanges,
	}

	public enum HowBound
	{
		SetBinding,
		BindingContextGiven,
	}

	public enum Moment
	{
		InsideFrame3sPropertyChanged,
		InsideFrame6sPropertyChanged,
		BetweenFrames3And4,
	}

	public enum Ending
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public static TheoryData<string, ConvertingSource, HowBound, Moment, Ending, string> Rows { get; } = BuildRows();

	[Theory]
	[MemberData(nameof(Rows))]
	public void Animate_TwoWayBindingWhoseSourceConvertsEveryValueSetDuringTheRun_EndsAtTheSourcesValue(string animationName, ConvertingSource convertingSource, HowBound howBound, Moment moment,
		Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var isAUnit = IsAUnit(property);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = RoundToTheSourcesStep(isAUnit, MatrixValues.GetLocalStartValue(property));
		var sourcesValue = RoundToTheSourcesStep(isAUnit, MatrixValues.GetLaterValue(property));
		var source = new ConvertingViewModel(isAUnit, shouldRaiseOnlyForChanges: convertingSource is ConvertingSource.IntViewModelThatRaisesOnlyForChanges) { Value = sourcesValue };
		view.SetValue(property, originalValue);

		// Without its BindingContext the binding shows its fallback, the value the view had
		if (howBound is HowBound.BindingContextGiven)
		{
			var bindingWithoutAContext = CreateBinding(convertingSource, isAUnit, bindingSource: null);
			bindingWithoutAContext.FallbackValue = originalValue;
			view.SetBinding(property, bindingWithoutAContext);
		}

		rig.RunPostedWork();

		var actFrame = moment is Moment.InsideFrame6sPropertyChanged ? 6 : 3;
		var isInsideAFrame = moment is not Moment.BetweenFrames3And4;
		var frameOfTheLastPropertyChanged = -1;
		var hasBound = false;
		var valueShownWhenBound = double.NaN;
		var recentValues = new Queue<string>();
		using var cancellation = new CancellationTokenSource();

		void Bind()
		{
			hasBound = true;
			valueShownWhenBound = rig.GetValue(property);
			source.RecordTheFirstValueAsANestedWrite(valueShownWhenBound);

			if (howBound is HowBound.SetBinding)
			{
				view.SetBinding(property, CreateBinding(convertingSource, isAUnit, source));
			}
			else
			{
				view.BindingContext = source;
			}
		}

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			recentValues.Enqueue(FormattableString.Invariant($"f{rig.FrameCount}:{rig.GetValue(property)}{(hasBound ? string.Empty : " (before the binding)")}"));

			if (recentValues.Count > 20)
			{
				recentValues.Dequeue();
			}

			var isTheFramesOwnPropertyChanged = rig.IsFiringAFrame && rig.FrameCount != frameOfTheLastPropertyChanged;
			frameOfTheLastPropertyChanged = rig.IsFiringAFrame ? rig.FrameCount : frameOfTheLastPropertyChanged;

			if (isInsideAFrame && !hasBound && isTheFramesOwnPropertyChanged && rig.FrameCount >= actFrame && rig.GetValue(property) != originalValue)
			{
				Bind();
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (runTask.IsCompleted)
			{
				return;
			}

			if (!isInsideAFrame && !hasBound && rig.FrameCount >= actFrame)
			{
				Bind();
			}

			if (ending is Ending.TokenCancelledBetweenFrames && hasBound && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		// Limit L13: such a source's first value inside a frame's write looks exactly like its nested write of that frame, so the run ends as under that binding from the start: with an end write
		// of the original value once it changed two values in a row, which the source takes, or at its last changed value when they never came in a row (L10)
		var isTheLimitL13Shape = convertingSource is ConvertingSource.IntViewModelThatRaisesOnlyForChanges && isInsideAFrame;
		var expectedEnd = !isTheLimitL13Shape ? sourcesValue
			: source.HasChangedTwoValuesInARow ? originalValue
			: source.LastNestedValueOfAnotherValue ?? originalValue;
		var expectedStatus = ending is Ending.NaturalEnd ? TaskStatus.RanToCompletion : TaskStatus.Canceled;
		var description = FormattableString.Invariant($"{animation}, {convertingSource}, {howBound}, {moment}, {ending}: original {originalValue}, source set to {sourcesValue}, source {source.Value}, expected {expectedEnd}, {source}, {rig.DescribeSync(property)}, {runTask.Status}, PropertyChanged {string.Join(" ", recentValues)}");

		Assert.True(hasBound, "the binding was never set: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.Equal(expectedStatus, runTask.Status);
		Assert.True(rig.GetValue(property).Equals(expectedEnd), (isTheLimitL13Shape ? "L13: the end write of the original value: " : "the source's value stays on the view (P2-external-write): ") + description);
		Assert.True(source.Value.Equals(expectedEnd), "P0-b at the end: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		// A later Style ranks below the value under the binding's own: the frame SetBinding kept under it (limit L8), or the local value under a binding set before the run,
		// which .NET MAUI stores silently, as it does without the run
		var endValue = rig.GetValue(property);
		var valueUnderTheBinding = howBound is HowBound.SetBinding ? valueShownWhenBound : originalValue;
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.GetValue(property).Equals(valueUnderTheBinding) && rig.GetPlatformValue(property).Equals(endValue) && rig.GetLastNotifiedValue(property).Equals(endValue),
			FormattableString.Invariant($"after a later Style, the value under the binding ({valueUnderTheBinding}) shows without a PropertyChanged: ") + rig.DescribeSync(property) + "; " + description);

		var laterSourceValue = RoundToTheSourcesStep(isAUnit, MatrixValues.GetLaterLocalValue(property));
		source.Value = laterSourceValue;
		rig.RunPostedWork();
		Assert.True(rig.GetValue(property).Equals(laterSourceValue) && rig.IsInSync(property), "the binding follows a later source change: " + rig.DescribeSync(property) + "; " + description);
	}

	static bool IsAUnit(BindableProperty property) => MatrixValues.GetGridStep(property) < 0.5;

	// Whole numbers for rotations and translations; hundredths for an opacity or a scale, which an int would turn into 0 or 1
	static double RoundToTheSourcesStep(bool isAUnit, double value) => isAUnit ? Math.Round(value, 2) : Math.Round(value);

	static Binding CreateBinding(ConvertingSource convertingSource, bool isAUnit, object? bindingSource)
	{
		var binding = convertingSource is ConvertingSource.ConverterThatRounds
			? new Binding(nameof(ConvertingViewModel.Value), BindingMode.TwoWay, new RoundingConverter(isAUnit))
			: new Binding(nameof(ConvertingViewModel.ConvertedValue), BindingMode.TwoWay);

		if (bindingSource is not null)
		{
			binding.Source = bindingSource;
		}

		return binding;
	}

	static TheoryData<string, ConvertingSource, HowBound, Moment, Ending, string> BuildRows()
	{
		var rows = new TheoryData<string, ConvertingSource, HowBound, Moment, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			var isAUnit = IsAUnit(MatrixAnimations.GetPrimaryProperty(animation));

			foreach (var convertingSource in Enum.GetValues<ConvertingSource>())
			{
				// An int view model turns an opacity or a scale into 0 or 1, and Tada's scale frames often land on a hundredth, so a converter's changed values for them never come
				// two in a row (limit L10, pinned by HandlerOrBindingThatChangesEveryValueTests)
				if (isAUnit && (convertingSource is not ConvertingSource.ConverterThatRounds || animation is MatrixAnimation.Tada))
				{
					continue;
				}

				foreach (var howBound in Enum.GetValues<HowBound>())
				{
					foreach (var moment in Enum.GetValues<Moment>())
					{
						foreach (var ending in Enum.GetValues<Ending>())
						{
							foreach (var timing in Enum.GetValues<TickerTiming>())
							{
								rows.Add(animation.ToString(), convertingSource, howBound, moment, ending, timing.ToString());
							}
						}
					}
				}
			}
		}

		return rows;
	}

	sealed class RoundingConverter(bool isAUnit) : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is double number ? RoundToTheSourcesStep(isAUnit, number) : value;
	}

	// The int view models store whole numbers; the converter's source stores what the converter gives back. The log holds the value an int view model gave back for each value it was given
	sealed class ConvertingViewModel(bool isAUnit, bool shouldRaiseOnlyForChanges) : INotifyPropertyChanged
	{
		readonly List<bool> wasEachNestedWriteAnotherValue = [];

		public event PropertyChangedEventHandler? PropertyChanged;

		public bool HasChangedTwoValuesInARow => wasEachNestedWriteAnotherValue.Zip(wasEachNestedWriteAnotherValue.Skip(1)).Any(pair => pair.First && pair.Second);

		public double? LastNestedValueOfAnotherValue { get; private set; }

		public double Value
		{
			get;
			set
			{
				var hasChanged = field != value;
				field = value;

				if (hasChanged || !shouldRaiseOnlyForChanges)
				{
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ConvertedValue)));
				}
			}
		}

		public double ConvertedValue
		{
			get => Value;
			set
			{
				var storedValue = RoundToTheSourcesStep(isAUnit, value);
				var isANestedWriteOfAnotherValue = (storedValue != Value || !shouldRaiseOnlyForChanges) && storedValue != value;
				RecordANestedWrite(isANestedWriteOfAnotherValue, storedValue);
				Value = storedValue;
			}
		}

		public void RecordTheFirstValueAsANestedWrite(double valueShown) => RecordANestedWrite(Value != valueShown, Value);

		public override string ToString() => FormattableString.Invariant($"nested writes of another value {string.Join(string.Empty, wasEachNestedWriteAnotherValue.Select(isAnotherValue => isAnotherValue ? 'A' : '-'))}, last {LastNestedValueOfAnotherValue}");

		void RecordANestedWrite(bool isANestedWriteOfAnotherValue, double nestedWrite)
		{
			wasEachNestedWriteAnotherValue.Add(isANestedWriteOfAnotherValue);

			if (isANestedWriteOfAnotherValue)
			{
				LastNestedValueOfAnotherValue = nestedWrite;
			}
		}
	}
}