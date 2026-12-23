using System.ComponentModel;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A translation adds its offsets to an external value, never to a nested write of its own frame, which already holds the run's offset (AnimationWriteContract.md, Translation frames)
public class TranslationRoundedInsideItsFramesTests : BaseAnimationTest
{
	const double halfPixel = 0.5;
	const double gridStep = 4;
	const int repeatedRuns = 5;

	// Off the half-pixel and grid steps, so the rounded values differ from most frames
	const double offsetFromTheGrid = 0.3;

	public static TheoryData<string, string> TranslationsWithEveryTickerTiming { get; } = BuildTranslationsWithEveryTickerTiming();

	public static TheoryData<string> EveryTickerTiming { get; } = [.. Enum.GetValues<TickerTiming>().Select(timing => timing.ToString())];

	[Theory]
	[MemberData(nameof(TranslationsWithEveryTickerTiming))]
	public void Animate_PropertyChangedHandlerThatRoundsTheTranslationToHalfPixels_KeepsTheFramesWithinTheKeyframeRangeAndEndsAtItsLastRoundedValue(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var (lowestOffset, highestOffset) = MeasureTheKeyframeRange(animation, timing);
		using var rig = new ManualFrameRig(timing);
		rig.View.SetValue(property, rig.GetValue(property) + offsetFromTheGrid);
		var originalValue = rig.GetValue(property);
		var rounder = new HalfPixelRounder(rig.View, property);
		var notifiedValues = RecordTheNotifiedValues(rig, property);

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}: original {originalValue}, keyframe range [{lowestOffset}, {highestOffset}], rounded frames {rounder.RoundedFrameCount}, last rounded value {rounder.LastRoundedValue}, {rig.DescribeSync(property)}; frames {string.Join(", ", notifiedValues)}");
		Assert.True(rounder.RoundedFrameCount > 0, "the handler must round a frame: " + description);
		AssertWithinTheKeyframeRange(notifiedValues, originalValue, lowestOffset, highestOffset, halfPixel, description);
		Assert.True(rig.GetValue(property) == rounder.LastRoundedValue, "the run ends at the value the external write left (AnimationWriteContract.md P2-external-write): " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// Wobble writes the translation first and the rotation second in every frame, so a handler of the rotation's PropertyChanged rounds the translation inside the run's write too
	[Theory]
	[MemberData(nameof(EveryTickerTiming))]
	public void Animate_WobbleWithAHandlerOfTheRotationThatRoundsTheTranslation_KeepsTheFramesWithinTheKeyframeRangeAndEndsAtItsLastRoundedValue(string tickerTimingName)
	{
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = VisualElement.TranslationXProperty;
		var (lowestOffset, highestOffset) = MeasureTheKeyframeRange(MatrixAnimation.Wobble, timing);
		using var rig = new ManualFrameRig(timing);
		rig.View.SetValue(property, rig.GetValue(property) + offsetFromTheGrid);
		var originalValue = rig.GetValue(property);
		var rounder = new HalfPixelRounder(rig.View, property, VisualElement.RotationProperty);
		var notifiedValues = RecordTheNotifiedValues(rig, property);

		var runTask = MatrixAnimations.Create(MatrixAnimation.Wobble).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"Wobble: original {originalValue}, keyframe range [{lowestOffset}, {highestOffset}], rounded frames {rounder.RoundedFrameCount}, last rounded value {rounder.LastRoundedValue}, {rig.DescribeSync(property)}; frames {string.Join(", ", notifiedValues)}");
		Assert.True(rounder.RoundedFrameCount > 0, "the handler must round a frame: " + description);
		AssertWithinTheKeyframeRange(notifiedValues, originalValue, lowestOffset, highestOffset, halfPixel, description);
		Assert.True(rig.GetValue(property) == rounder.LastRoundedValue, "the run ends at the value the external write left (AnimationWriteContract.md P2-external-write): " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// Its ConvertBack rounds, so only P0 judges the end (AnimationWriteContract.md); the frames must still stay in range
	[Theory]
	[MemberData(nameof(TranslationsWithEveryTickerTiming))]
	public void Animate_TwoWayBindingToAViewModelThatRoundsToAGrid_KeepsTheFramesWithinTheKeyframeRange(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var (lowestOffset, highestOffset) = MeasureTheKeyframeRange(animation, timing);
		using var rig = new ManualFrameRig(timing);
		var viewModel = new GridViewModel { Value = rig.GetValue(property) };
		rig.View.SetBinding(property, new Binding(nameof(GridViewModel.Value), BindingMode.TwoWay, source: viewModel));
		var originalValue = rig.GetValue(property);
		var notifiedValues = RecordTheNotifiedValues(rig, property);

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}: original {originalValue}, keyframe range [{lowestOffset}, {highestOffset}], {rig.DescribeSync(property)}, source {viewModel.Value}; frames {string.Join(", ", notifiedValues)}");
		AssertWithinTheKeyframeRange(notifiedValues, originalValue, lowestOffset, highestOffset, gridStep, description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(rig.GetValue(property), viewModel.Value);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(TranslationsWithEveryTickerTiming))]
	public void Animate_RepeatedRunsWithAHandlerThatRoundsTheTranslation_KeepEachRunsFramesAroundItsOwnStart(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var (lowestOffset, highestOffset) = MeasureTheKeyframeRange(animation, timing);
		using var rig = new ManualFrameRig(timing);
		rig.View.SetValue(property, rig.GetValue(property) + offsetFromTheGrid);
		var rounder = new HalfPixelRounder(rig.View, property);

		for (var run = 1; run <= repeatedRuns; run++)
		{
			var startValue = rig.GetValue(property);
			var notifiedValues = RecordTheNotifiedValues(rig, property);
			var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
			rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
			rig.PumpQuietFrames();

			var description = FormattableString.Invariant($"{animation} run {run}: start {startValue}, keyframe range [{lowestOffset}, {highestOffset}], {rig.DescribeSync(property)}; frames {string.Join(", ", notifiedValues)}");
			AssertWithinTheKeyframeRange(notifiedValues, startValue, lowestOffset, highestOffset, halfPixel, description);
			Assert.True(rig.IsInSync(property), description);
			Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		}

		Assert.Empty(rig.EscapedExceptions);
	}

	static void AssertWithinTheKeyframeRange(IEnumerable<double> values, double valueUnderTheOffsets, double lowestOffset, double highestOffset, double step, string description)
	{
		foreach (var value in values)
		{
			Assert.True(value >= valueUnderTheOffsets + lowestOffset - step && value <= valueUnderTheOffsets + highestOffset + step, FormattableString.Invariant($"{value} left the keyframe range around {valueUnderTheOffsets}: ") + description);
		}
	}

	static (double Lowest, double Highest) MeasureTheKeyframeRange(MatrixAnimation animation, TickerTiming timing)
	{
		using var rig = new ManualFrameRig(timing);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var notifiedValues = RecordTheNotifiedValues(rig, property);
		var runTask = MatrixAnimations.Create(animation).Animate(rig.View);
		rig.PumpUntil(() => runTask.IsCompleted);

		return (notifiedValues.Min() - originalValue, notifiedValues.Max() - originalValue);
	}

	static List<double> RecordTheNotifiedValues(ManualFrameRig rig, BindableProperty property)
	{
		var notifiedValues = new List<double>();
		rig.View.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName)
			{
				notifiedValues.Add(rig.GetValue(property));
			}
		};

		return notifiedValues;
	}

	static TheoryData<string, string> BuildTranslationsWithEveryTickerTiming()
	{
		var rows = new TheoryData<string, string>();

		foreach (var animation in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation))
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(animation.ToString(), timing.ToString());
			}
		}

		return rows;
	}

	// Rounds every value the view shows to the platform's pixel grid, as an app that avoids blurry text might, whenever the property or the one it watches changes
	sealed class HalfPixelRounder
	{
		readonly VisualElement view;
		readonly BindableProperty property;
		readonly BindableProperty watchedProperty;

		public HalfPixelRounder(VisualElement view, BindableProperty property, BindableProperty? watchedProperty = null)
		{
			this.view = view;
			this.property = property;
			this.watchedProperty = watchedProperty ?? property;
			view.PropertyChanged += RoundToHalfPixels;
		}

		public int RoundedFrameCount { get; private set; }

		public double LastRoundedValue { get; private set; } = double.NaN;

		void RoundToHalfPixels(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != watchedProperty.PropertyName)
			{
				return;
			}

			var value = (double)view.GetValue(property);
			var valueOnTheGrid = Math.Round(value / halfPixel) * halfPixel;

			if (valueOnTheGrid != value)
			{
				RoundedFrameCount++;
				LastRoundedValue = valueOnTheGrid;
				view.SetValue(property, valueOnTheGrid);
			}
		}
	}

	sealed class GridViewModel : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public double Value
		{
			get;
			set
			{
				var valueOnTheGrid = Math.Round(value / gridStep) * gridStep;

				if (field.Equals(valueOnTheGrid))
				{
					return;
				}

				field = valueOnTheGrid;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}
}