using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A TwoWay source that raises PropertyChanged again without a change makes .NET MAUI write the frame it holds again between frames, which looks exactly like the app's equal write (AnimationWriteContract.md L9)
public class TwoWaySourceThatNotifiesAgainTests : BaseAnimationTest
{
	const int frameOfTheAct = 3;

	public enum SourceAct
	{
		RaisesPropertyChangedForTheSamePropertyAgain,
		RaisesPropertyChangedForEveryProperty,
		PostsEveryPropertyChanged,
		None,
		AppWritesTheValueTheViewShows,
		PostsEveryPropertyChangedToTheUIThread,
	}

	public enum ConvertingSource
	{
		IntViewModelThatPosts,
		FloatViewModelThatPosts,
		HalfStepSourceThatPosts,
		IntViewModelWithATruncatingConverterThatPosts,
		FlooringSourceThatPosts,
		CeilingSourceThatPosts,
		RoundingConverterOverASourceThatPosts,
	}

	public enum LocalNestedWrite
	{
		RoundsEveryChangeToHalfUnits,
		RoundsEveryChangeToThirdsOfAUnit,
		WritesOnceWithAThirdOfAUnitMore,
	}

	public enum Ending
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public enum WriteBetweenFrames
	{
		SourceRoundsToTwoUnits,
		SourceRoundsToFiveUnits,
		AppSetsTheSourceAQuarterUnitFromTheValueShown,
		AppSetsTheSourceHalfAUnitFromTheValueShown,
		AppSetsTheSourceThreeUnitsFromTheValueShown,
		AppSetsTheSourceThreeQuartersOfAUnitFromTheValueShown,
	}

	public static TheoryData<string, SourceAct, string> AnimationsWithEveryActAndTickerTiming { get; } = BuildRows();

	public static TheoryData<string, ConvertingSource, Ending, string> AnimationsWithEveryConvertingSourceEndingAndTickerTiming { get; } = BuildConvertingSourceRows();

	public static TheoryData<string, ConvertingSource, int, string> TranslationsWithIntViewModelsTriggerCountsAndTickerTiming { get; } = BuildAnimationBehaviorRows();

	public static TheoryData<string, LocalNestedWrite, ConvertingSource, Ending, string> TranslationsWithEveryLocalNestedWriteWholeUnitSourceEndingAndTickerTiming { get; } = BuildRowsOfLocalNestedWrites();

	public static TheoryData<string, WriteBetweenFrames, string> TranslationsWithEveryWriteBetweenFramesAndTickerTiming { get; } = BuildWriteBetweenFramesRows();

	public static TheoryData<string, string> TranslationsWithTickerTiming { get; } = BuildTranslationRows();

	[Theory]
	[MemberData(nameof(AnimationsWithEveryActAndTickerTiming))]
	public void Animate_TwoWaySourceThatRaisesPropertyChangedWithoutAChange_EndsAtTheFrameItWroteAgain(string animationName, SourceAct act, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var largestDistanceOfARunAlone = Play(animation, SourceAct.None, timing).LargestDistanceFromTheOriginalValue;
		var played = Play(animation, act, timing);
		var expectedEndValue = act switch
		{
			SourceAct.None => played.OriginalValue,
			SourceAct.PostsEveryPropertyChanged or SourceAct.PostsEveryPropertyChangedToTheUIThread => played.LastValueWrittenAgainBeforeTheEnd,
			_ => played.ValueWhenItActed
		};
		var description = FormattableString.Invariant($"{animation}, the source {act} between frames {frameOfTheAct} and {frameOfTheAct + 1}: acted at {played.ValueWhenItActed}, end {played.EndValue} (expected {expectedEndValue}), source {played.SourceValue}, {played.Sync}, largest distance from {played.OriginalValue} {played.LargestDistanceFromTheOriginalValue} (a run alone {largestDistanceOfARunAlone}), {played.Status}");

		Assert.True(played.EndValue == expectedEndValue, "limit L9: " + description);
		Assert.True(played.IsInSync, description);
		Assert.True(played.SourceValue == played.EndValue, "P0-b: " + description);
		Assert.Equal(TaskStatus.RanToCompletion, played.Status);

		// An equal write between frames already holds the run's offset, so the translation must not add its offsets to it (AnimationWriteContract.md, Translation frames)
		if (MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation)
		{
			Assert.True(played.LargestDistanceFromTheOriginalValue <= largestDistanceOfARunAlone + 1e-9, "the translation added its offsets to the frame written again: " + description);
		}
	}

	// A source that converts each value and posts its PropertyChanged makes .NET MAUI write the frame it rounded again between frames, which a translation
	// must not add its offsets to: it already holds the run's offset (AnimationWriteContract.md L9, Translation frames)
	[Theory]
	[MemberData(nameof(AnimationsWithEveryConvertingSourceEndingAndTickerTiming))]
	public void Animate_TwoWaySourceThatConvertsEveryValueAndPostsItsPropertyChanged_EndsAtTheFrameItWroteAgainWithTranslationsWithinTheirOffsets(string animationName, ConvertingSource convertingSource, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var largestDistanceOfARunAlone = PlayAlone(animation, timing);
		var played = PlayUnderAConvertingSource(animation, convertingSource, ending, timing);
		var step = GetTheStepOfTheNestedWrites(convertingSource);
		var description = FormattableString.Invariant($"{animation}, a source that {convertingSource}, {ending}: original {played.OriginalValue}, end {played.EndValue} (expected {played.LastValueWrittenAgainBeforeTheEnd}), source {played.SourceValue}, {played.Sync}, largest distance {played.LargestDistanceFromTheOriginalValue} (a run alone {largestDistanceOfARunAlone}, step {step}), {played.Status}");

		Assert.True(played.EndValue == played.LastValueWrittenAgainBeforeTheEnd, "limit L9: " + description);
		Assert.True(played.IsInSync, description);
		Assert.True(played.SourceValue == played.EndValue, "P0-b: " + description);
		Assert.Equal(ending is Ending.NaturalEnd ? TaskStatus.RanToCompletion : TaskStatus.Canceled, played.Status);

		if (MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation)
		{
			Assert.True(played.LargestDistanceFromTheOriginalValue <= largestDistanceOfARunAlone + step + 1e-9, "the translation added its offsets to its own frames written again: " + description);
		}
	}

	// Each trigger stops the run and starts a new chain from the value the stopped run ended at, whose frames stay within their offsets around it
	[Theory]
	[MemberData(nameof(TranslationsWithIntViewModelsTriggerCountsAndTickerTiming))]
	public void AnimationBehavior_TriggeredUnderAnIntViewModelThatPostsItsPropertyChanged_KeepsEachRunWithinItsOffsets(string animationName, ConvertingSource intViewModel, int triggerCount, string tickerTimingName)
	{
		const int framesBetweenTriggers = 6;

		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var largestDistanceOfARunAlone = PlayAlone(animation, timing);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		var readSource = BindAConvertingSource(view, property, intViewModel, originalValue, _ => { });
		rig.RunPostedWork();

		var startValuesOfTheRuns = new List<double>();
		var runTasks = new List<Task>();
		var largestDistanceOfEachRun = new List<double>();
		var behavior = new AnimationBehavior
		{
			AnimationType = new MatrixBehaviorAnimation((target, token) =>
			{
				startValuesOfTheRuns.Add(rig.GetValue(property));
				largestDistanceOfEachRun.Add(0);
				var runTask = MatrixAnimations.Create(animation).Animate(target, token);
				runTasks.Add(runTask);
				return runTask;
			})
		};
		view.Behaviors.Add(behavior);
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && startValuesOfTheRuns.Count > 0)
			{
				largestDistanceOfEachRun[^1] = Math.Max(largestDistanceOfEachRun[^1], Math.Abs(rig.GetValue(property) - startValuesOfTheRuns[^1]));
			}
		};

		behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTasks.Count >= triggerCount && runTasks.TrueForAll(runTask => runTask.IsCompleted) && view.GetTickingAnimationCount() is 0, () =>
		{
			if (runTasks.Count < triggerCount && rig.FrameCount >= runTasks.Count * framesBetweenTriggers)
			{
				behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken);
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation} triggered {triggerCount} times by an AnimationBehavior under {intViewModel}: runs started at {JoinInvariant(startValuesOfTheRuns)}, largest distance of each run {JoinInvariant(largestDistanceOfEachRun)} (a run alone {largestDistanceOfARunAlone}), end {rig.GetValue(property)}, source {readSource()}, {rig.DescribeSync(property)}");

		Assert.Equal(triggerCount, runTasks.Count);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), description);
		Assert.True(readSource() == rig.GetValue(property), "P0-b: " + description);
		Assert.True(largestDistanceOfEachRun.TrueForAll(distance => distance <= largestDistanceOfARunAlone + GetTheStepOfTheNestedWrites(intViewModel) + 1e-9), "a run added its offsets to its own frames written again: " + description);
	}

	// A handler's local nested write inside a frame already holds the run's offset, and so does the source's posted write-back of that value between frames
	// (AnimationWriteContract.md, Translation frames)
	[Theory]
	[MemberData(nameof(TranslationsWithEveryLocalNestedWriteWholeUnitSourceEndingAndTickerTiming))]
	public void Animate_HandlerThatChangesFramesWithALocalValueUnderAWholeUnitSourceThatPosts_KeepsTheTranslationWithinItsOffsets(string animationName, LocalNestedWrite localNestedWrite, ConvertingSource wholeUnitSource, Ending ending, string tickerTimingName)
	{
		const int frameOfTheOneTimeNestedWrite = 3;
		const int frameOfTheCancellation = 7;
		const double thirdOfAUnit = 1.0 / 3;

		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var largestDistanceOfARunAlone = PlayAlone(animation, timing);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		var readSource = BindAConvertingSource(view, property, wholeUnitSource, originalValue, _ => { });
		rig.RunPostedWork();

		var nestedWrites = new List<(double Frame, double NestedValue)>();
		var notifiedValues = new List<double>();
		var largestDistance = 0.0;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			var value = rig.GetValue(property);
			notifiedValues.Add(value);
			largestDistance = Math.Max(largestDistance, Math.Abs(value - originalValue));
			var nestedWrite = localNestedWrite switch
			{
				LocalNestedWrite.RoundsEveryChangeToHalfUnits => Math.Round(value * 2) / 2,
				LocalNestedWrite.RoundsEveryChangeToThirdsOfAUnit => Math.Round(value * 3) / 3,
				_ when nestedWrites.Count is 0 && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheOneTimeNestedWrite => value + thirdOfAUnit,
				_ => value
			};

			if (nestedWrite != value)
			{
				nestedWrites.Add((value, nestedWrite));
				view.SetValue(property, nestedWrite);
			}
		};

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (ending is Ending.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancellation && !runTask.IsCompleted && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var stepOfTheNestedWrites = localNestedWrite is LocalNestedWrite.RoundsEveryChangeToHalfUnits ? 0.5 : thirdOfAUnit;
		var allowedDistance = largestDistanceOfARunAlone + stepOfTheNestedWrites + GetTheStepOfTheNestedWrites(wholeUnitSource);
		var description = FormattableString.Invariant($"{animation}, a handler that {localNestedWrite} under a source that {wholeUnitSource}, {ending}: original {originalValue}, nested writes {string.Join(", ", nestedWrites.Select(nestedWrite => FormattableString.Invariant($"{nestedWrite.Frame}->{nestedWrite.NestedValue}")))}, end {rig.GetValue(property)}, source {readSource()}, largest distance {largestDistance} (allowed {allowedDistance}: a run alone {largestDistanceOfARunAlone}), {rig.DescribeSync(property)}, {runTask.Status}, values {JoinInvariant(notifiedValues)}");

		Assert.NotEmpty(nestedWrites);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a: " + description);
		Assert.True(readSource() == rig.GetValue(property), "P0-b: " + description);
		Assert.Equal(ending is Ending.NaturalEnd ? TaskStatus.RanToCompletion : TaskStatus.Canceled, runTask.Status);
		Assert.True(largestDistance <= allowedDistance + 1e-9, "the translation added its offsets to the source's write-back of the handler's nested write: " + description);
	}

	// A TwoWay binding's write between frames less than a whole unit from the frame is the frame written again, as a source that stores whole units or finer and posts its
	// PropertyChanged writes it; any other write between frames moves the value under the offsets, a coarser source's value too (AnimationWriteContract.md, Translation frames)
	[Theory]
	[MemberData(nameof(TranslationsWithEveryWriteBetweenFramesAndTickerTiming))]
	public void Animate_PostingTwoWaySourceThatWritesBetweenFrames_AddsItsOffsetsOnlyToWritesAWholeUnitOrMoreFromTheValueShown(string animationName, WriteBetweenFrames writeBetweenFrames, string tickerTimingName)
	{
		const int frameOfTheAppsWrite = 3;
		const double wholeUnit = 1;

		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var step = writeBetweenFrames switch
		{
			WriteBetweenFrames.SourceRoundsToTwoUnits => 2,
			WriteBetweenFrames.SourceRoundsToFiveUnits => 5,
			_ => 1
		};
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property) / step) * step;
		var framesAlone = PlayAloneAndRecordTheFrames(animation, timing, originalValue);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var source = new SourceThatNotifiesAgain(CreateAPostToTheUIThread(), step > 1 ? step : 0) { Value = originalValue };
		view.SetBinding(property, new Binding(nameof(SourceThatNotifiesAgain.Value), BindingMode.TwoWay, source: source));
		rig.RunPostedWork();

		var expectedValueUnderTheOffsets = originalValue;
		var valueShownAfterTheLastFrame = originalValue;
		var hasTheAppWritten = step > 1;
		var frames = new Dictionary<int, double>();
		var expectedValuesUnderTheOffsets = new Dictionary<int, double>();
		source.PostedPropertyChangedRaised += value =>
		{
			if (Math.Abs(value - valueShownAfterTheLastFrame) >= wholeUnit)
			{
				expectedValueUnderTheOffsets = value;
			}
		};

		// A frame that crosses a keyframe's end writes that keyframe's last value first, so only the last write of each frame is compared
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && rig.IsFiringAFrame)
			{
				frames[rig.FrameCount] = rig.GetValue(property);
				expectedValuesUnderTheOffsets[rig.FrameCount] = expectedValueUnderTheOffsets;
				valueShownAfterTheLastFrame = rig.GetValue(property);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		var frameOfTheEnd = int.MaxValue;
		runTask.ContinueWith(_ => frameOfTheEnd = rig.FrameCount, TaskContinuationOptions.ExecuteSynchronously);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (!hasTheAppWritten && rig.FrameCount >= frameOfTheAppsWrite && !runTask.IsCompleted)
			{
				hasTheAppWritten = true;
				source.Value = rig.GetValue(property) + writeBetweenFrames switch
				{
					WriteBetweenFrames.AppSetsTheSourceAQuarterUnitFromTheValueShown => 0.25,
					WriteBetweenFrames.AppSetsTheSourceHalfAUnitFromTheValueShown => 0.5,
					WriteBetweenFrames.AppSetsTheSourceThreeQuartersOfAUnitFromTheValueShown => 0.75,
					_ => 3
				};
			}
		});
		rig.PumpQuietFrames();

		// The frame in which the run ends holds its end write too, the frame written again (limit L9)
		var mismatches = frames.Where(frame => frame.Key < frameOfTheEnd && frame.Value != framesAlone[frame.Key] + (expectedValuesUnderTheOffsets[frame.Key] - originalValue))
			.Select(frame => FormattableString.Invariant($"frame {frame.Key}: {frame.Value}, expected {framesAlone[frame.Key] + (expectedValuesUnderTheOffsets[frame.Key] - originalValue)} (value under the offsets {expectedValuesUnderTheOffsets[frame.Key]})"));
		var description = FormattableString.Invariant($"{animation}, {writeBetweenFrames}: original {originalValue}, frames {string.Join(", ", frames.OrderBy(frame => frame.Key).Select(frame => frame.Value))}, {rig.DescribeSync(property)}, source {source.Value}, {runTask.Status}");
		Assert.True(hasTheAppWritten, description);
		Assert.True(frames.Count > frameOfTheAppsWrite, description);
		Assert.False(mismatches.Any(), string.Join("; ", mismatches) + ": " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.True(source.Value == rig.GetValue(property), "P0-b: " + description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
	}

	// The app's TranslateToAsync writes local values, which the keyframe animation adds its offsets to, while the int view model's posted write-backs of the keyframe animation's frames are its frames written again
	// (AnimationWriteContract.md, Translation frames)
	[Theory]
	[MemberData(nameof(TranslationsWithTickerTiming))]
	public void Animate_KeyframeAnimationOverTheAppsTranslateToAsyncUnderAnIntViewModelThatPosts_AddsItsOffsetsOnlyToTheTranslateToAsync(string animationName, string tickerTimingName)
	{
		const double translateToDistance = 40;
		const uint translateToLength = 100;

		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var largestDistanceOfARunAlone = PlayAlone(animation, timing);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		var viewModel = new IntViewModelThatPosts(CreateAPostToTheUIThread()) { Value = (int)originalValue };
		view.SetBinding(property, new Binding(nameof(IntViewModelThatPosts.Value), BindingMode.TwoWay, source: viewModel));
		rig.RunPostedWork();
		var target = originalValue + translateToDistance;
		var notifiedValues = new List<double>();
		var valuesNotifiedAfterTheTranslateToAsyncEnded = new List<double>();
		Task? translateToTask = null;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName)
			{
				notifiedValues.Add(rig.GetValue(property));

				if (translateToTask?.IsCompleted is true)
				{
					valuesNotifiedAfterTheTranslateToAsyncEnded.Add(rig.GetValue(property));
				}
			}
		};

		translateToTask = property == VisualElement.TranslationXProperty
			? view.TranslateToAsync(target, view.TranslationY, translateToLength, Easing.Linear, TestContext.Current.CancellationToken)
			: view.TranslateToAsync(view.TranslationX, target, translateToLength, Easing.Linear, TestContext.Current.CancellationToken);
		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && translateToTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var step = GetTheStepOfTheNestedWrites(ConvertingSource.IntViewModelThatPosts);
		var lowestAllowed = originalValue - largestDistanceOfARunAlone - step;
		var highestAllowed = target + largestDistanceOfARunAlone + step;
		var description = FormattableString.Invariant($"{animation} over the app's TranslateToAsync from {originalValue} to {target} under an int view model that posts: values {string.Join(", ", notifiedValues)} (after the TranslateToAsync ended: {string.Join(", ", valuesNotifiedAfterTheTranslateToAsyncEnded)}), {rig.DescribeSync(property)}, source {viewModel.Value}, run {runTask.Status}, TranslateToAsync {translateToTask.Status}");

		Assert.Empty(rig.EscapedExceptions);
		Assert.True(notifiedValues.TrueForAll(value => value >= lowestAllowed && value <= highestAllowed), "the run added its offsets to its own frames written again: " + description);
		Assert.True(valuesNotifiedAfterTheTranslateToAsyncEnded.TrueForAll(value => Math.Abs(value - target) <= largestDistanceOfARunAlone + step), "after the TranslateToAsync ended the run added its offsets to its own frames written again: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.True(viewModel.Value == rig.GetValue(property), "P0-b: " + description);
	}

	static double GetTheStepOfTheNestedWrites(ConvertingSource convertingSource) => convertingSource switch
	{
		ConvertingSource.FloatViewModelThatPosts => 1e-4,
		ConvertingSource.HalfStepSourceThatPosts => 0.5,
		_ => 1
	};

	static string JoinInvariant(IEnumerable<double> values) => string.Join(", ", values.Select(value => value.ToString(CultureInfo.InvariantCulture)));

	static double PlayAlone(MatrixAnimation animation, TickerTiming timing)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		view.SetValue(property, originalValue);
		var largestDistance = 0.0;
		view.PropertyChanged += (_, e) => largestDistance = e.PropertyName == property.PropertyName ? Math.Max(largestDistance, Math.Abs(rig.GetValue(property) - originalValue)) : largestDistance;

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0);

		return largestDistance;
	}

	static Dictionary<int, double> PlayAloneAndRecordTheFrames(MatrixAnimation animation, TickerTiming timing, double originalValue)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		view.SetValue(property, originalValue);
		var frames = new Dictionary<int, double>();
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && rig.IsFiringAFrame)
			{
				frames[rig.FrameCount] = rig.GetValue(property);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0);

		return frames;
	}

	static PlayedRun PlayUnderAConvertingSource(MatrixAnimation animation, ConvertingSource convertingSource, Ending ending, TickerTiming timing)
	{
		const int frameOfTheCancellation = 7;

		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		var runTask = Task.CompletedTask;
		var lastValueWrittenAgainBeforeTheEnd = double.NaN;
		var readSource = BindAConvertingSource(view, property, convertingSource, originalValue, value => lastValueWrittenAgainBeforeTheEnd = runTask.IsCompleted ? lastValueWrittenAgainBeforeTheEnd : value);
		rig.RunPostedWork();
		var largestDistance = 0.0;
		view.PropertyChanged += (_, e) => largestDistance = e.PropertyName == property.PropertyName ? Math.Max(largestDistance, Math.Abs(rig.GetValue(property) - originalValue)) : largestDistance;

		using var cancellation = new CancellationTokenSource();
		runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (ending is Ending.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancellation && !runTask.IsCompleted && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		return new PlayedRun(originalValue, double.NaN, lastValueWrittenAgainBeforeTheEnd, rig.GetValue(property), readSource(), rig.IsInSync(property), rig.DescribeSync(property), largestDistance, runTask.Status);
	}

	// The source reports the value it holds whenever its posted PropertyChanged makes .NET MAUI write that value again, as converted back for the view
	static Func<double> BindAConvertingSource(VisualElement view, BindableProperty property, ConvertingSource convertingSource, double originalValue, Action<double> recordTheValueWrittenAgain)
	{
		var post = CreateAPostToTheUIThread();

		switch (convertingSource)
		{
			case ConvertingSource.IntViewModelThatPosts or ConvertingSource.IntViewModelWithATruncatingConverterThatPosts:
				var intViewModel = new IntViewModelThatPosts(post) { Value = (int)originalValue };
				intViewModel.PostedPropertyChangedRaised += recordTheValueWrittenAgain;
				var truncatingConverter = convertingSource is ConvertingSource.IntViewModelWithATruncatingConverterThatPosts ? new TruncatingConverter() : null;
				view.SetBinding(property, new Binding(nameof(IntViewModelThatPosts.Value), BindingMode.TwoWay, truncatingConverter, source: intViewModel));
				return () => intViewModel.Value;

			case ConvertingSource.FloatViewModelThatPosts:
				var floatViewModel = new FloatViewModelThatPosts(post) { Value = (float)originalValue };
				floatViewModel.PostedPropertyChangedRaised += recordTheValueWrittenAgain;
				view.SetBinding(property, new Binding(nameof(FloatViewModelThatPosts.Value), BindingMode.TwoWay, source: floatViewModel));
				return () => floatViewModel.Value;

			case ConvertingSource.RoundingConverterOverASourceThatPosts:
				var sourceUnderTheConverter = new SourceThatNotifiesAgain(post) { Value = originalValue };
				sourceUnderTheConverter.PostedPropertyChangedRaised += recordTheValueWrittenAgain;
				view.SetBinding(property, new Binding(nameof(SourceThatNotifiesAgain.Value), BindingMode.TwoWay, new RoundingBackConverter(), source: sourceUnderTheConverter));
				return () => sourceUnderTheConverter.Value;

			default:
				var storingSource = convertingSource switch
				{
					ConvertingSource.FlooringSourceThatPosts => new SourceThatNotifiesAgain(post, storesTheValueAs: Math.Floor),
					ConvertingSource.CeilingSourceThatPosts => new SourceThatNotifiesAgain(post, storesTheValueAs: Math.Ceiling),
					_ => new SourceThatNotifiesAgain(post, step: 0.5)
				};
				storingSource.Value = originalValue;
				storingSource.PostedPropertyChangedRaised += recordTheValueWrittenAgain;
				view.SetBinding(property, new Binding(nameof(SourceThatNotifiesAgain.Value), BindingMode.TwoWay, source: storingSource));
				return () => storingSource.Value;
		}
	}

	static Action<Action> CreateAPostToTheUIThread()
	{
		var uiThread = SynchronizationContext.Current ?? throw new InvalidOperationException("The rig runs the test on a UI thread's SynchronizationContext");

		return raise => uiThread.Post(_ => raise(), null);
	}

	static TheoryData<string, ConvertingSource, Ending, string> BuildConvertingSourceRows()
	{
		var rows = new TheoryData<string, ConvertingSource, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var convertingSource in Enum.GetValues<ConvertingSource>())
			{
				foreach (var ending in Enum.GetValues<Ending>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), convertingSource, ending, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, ConvertingSource, int, string> BuildAnimationBehaviorRows()
	{
		var rows = new TheoryData<string, ConvertingSource, int, string>();

		foreach (var animation in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation))
		{
			foreach (var intViewModel in new[] { ConvertingSource.IntViewModelThatPosts, ConvertingSource.IntViewModelWithATruncatingConverterThatPosts })
			{
				foreach (var triggerCount in new[] { 1, 3 })
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), intViewModel, triggerCount, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, LocalNestedWrite, ConvertingSource, Ending, string> BuildRowsOfLocalNestedWrites()
	{
		ConvertingSource[] wholeUnitSources = [ConvertingSource.IntViewModelThatPosts, ConvertingSource.IntViewModelWithATruncatingConverterThatPosts, ConvertingSource.RoundingConverterOverASourceThatPosts, ConvertingSource.FlooringSourceThatPosts, ConvertingSource.CeilingSourceThatPosts];
		var rows = new TheoryData<string, LocalNestedWrite, ConvertingSource, Ending, string>();

		foreach (var animation in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation))
		{
			foreach (var localNestedWrite in Enum.GetValues<LocalNestedWrite>())
			{
				foreach (var wholeUnitSource in wholeUnitSources)
				{
					foreach (var ending in Enum.GetValues<Ending>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), localNestedWrite, wholeUnitSource, ending, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, string> BuildTranslationRows()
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

	static TheoryData<string, WriteBetweenFrames, string> BuildWriteBetweenFramesRows()
	{
		var rows = new TheoryData<string, WriteBetweenFrames, string>();

		foreach (var animation in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation))
		{
			foreach (var writeBetweenFrames in Enum.GetValues<WriteBetweenFrames>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), writeBetweenFrames, timing.ToString());
				}
			}
		}

		return rows;
	}

	static PlayedRun Play(MatrixAnimation animation, SourceAct act, TickerTiming timing)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var source = act switch
		{
			SourceAct.PostsEveryPropertyChanged => new SourceThatNotifiesAgain(PostToTheCurrentContext) { Value = originalValue },
			SourceAct.PostsEveryPropertyChangedToTheUIThread => CreateASourceThatPostsToTheUIThread(originalValue),
			_ => new SourceThatNotifiesAgain() { Value = originalValue }
		};
		view.SetBinding(property, new Binding(nameof(SourceThatNotifiesAgain.Value), BindingMode.TwoWay, source: source));
		var valueWhenItActed = double.NaN;
		var largestDistance = 0.0;
		var runTask = Task.CompletedTask;
		var lastValueWrittenAgainBeforeTheEnd = double.NaN;

		view.PropertyChanged += (_, e) => largestDistance = e.PropertyName == property.PropertyName ? Math.Max(largestDistance, Math.Abs(rig.GetValue(property) - originalValue)) : largestDistance;
		source.PostedPropertyChangedRaised += value => lastValueWrittenAgainBeforeTheEnd = runTask.IsCompleted ? lastValueWrittenAgainBeforeTheEnd : value;

		runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (!double.IsNaN(valueWhenItActed) || rig.FrameCount < frameOfTheAct || rig.GetValue(property) == originalValue)
			{
				return;
			}

			valueWhenItActed = rig.GetValue(property);

			switch (act)
			{
				case SourceAct.RaisesPropertyChangedForTheSamePropertyAgain:
					source.RaisePropertyChanged(nameof(SourceThatNotifiesAgain.Value));
					break;
				case SourceAct.RaisesPropertyChangedForEveryProperty:
					source.RaisePropertyChanged(string.Empty);
					break;
				case SourceAct.AppWritesTheValueTheViewShows:
					view.SetValue(property, valueWhenItActed);
					break;
			}
		});
		rig.PumpQuietFrames();

		return new PlayedRun(originalValue, valueWhenItActed, lastValueWrittenAgainBeforeTheEnd, rig.GetValue(property), source.Value, rig.IsInSync(property), rig.DescribeSync(property), largestDistance, runTask.Status);
	}

	static void PostToTheCurrentContext(Action raise)
	{
		if (SynchronizationContext.Current is SynchronizationContext context)
		{
			context.Post(_ => raise(), null);
		}
		else
		{
			raise();
		}
	}

	// As a view model does that hands every PropertyChanged to Dispatcher.Dispatch or MainThread.BeginInvokeOnMainThread, which queue it on the UI thread even from the UI thread
	static SourceThatNotifiesAgain CreateASourceThatPostsToTheUIThread(double originalValue)
	{
		var uiThread = SynchronizationContext.Current ?? throw new InvalidOperationException("The rig runs the test on a UI thread's SynchronizationContext");

		return new SourceThatNotifiesAgain(raise => uiThread.Post(_ => raise(), null)) { Value = originalValue };
	}

	static TheoryData<string, SourceAct, string> BuildRows()
	{
		var rows = new TheoryData<string, SourceAct, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var act in Enum.GetValues<SourceAct>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), act, timing.ToString());
				}
			}
		}

		return rows;
	}

	sealed record PlayedRun(double OriginalValue, double ValueWhenItActed, double LastValueWrittenAgainBeforeTheEnd, double EndValue, double SourceValue, bool IsInSync, string Sync, double LargestDistanceFromTheOriginalValue, TaskStatus Status);

	// Raises PropertyChanged again on request, or posts every PropertyChanged, which .NET MAUI then applies between frames: a source that raises it off the UI thread,
	// which .NET MAUI posts to the UI thread, and a source that posts it to the UI thread itself both reach .NET MAUI after the setter returned
	sealed class SourceThatNotifiesAgain(Action<Action>? postPropertyChanged = null, double step = 0, Func<double, double>? storesTheValueAs = null) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public event Action<double>? PostedPropertyChangedRaised;

		public double Value
		{
			get;
			set
			{
				field = storesTheValueAs?.Invoke(value) ?? (step > 0 ? Math.Round(value / step) * step : value);

				if (postPropertyChanged is null)
				{
					RaisePropertyChanged(nameof(Value));
				}
				else
				{
					postPropertyChanged(() =>
					{
						PostedPropertyChangedRaised?.Invoke(Value);
						RaisePropertyChanged(nameof(Value));
					});
				}
			}
		}

		public void RaisePropertyChanged(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}

	// Casts each translation to an int, as a ConvertBack that returns (int)value does, which drops the fraction toward zero
	sealed class TruncatingConverter : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int wholeUnits ? (double)wholeUnits : value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is double units ? (int)units : value;
	}

	// Stores whole numbers, as a view model with an int property does, and posts its PropertyChanged, as one that raises it through Dispatcher.Dispatch does
	sealed class IntViewModelThatPosts(Action<Action> postPropertyChanged) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public event Action<double>? PostedPropertyChangedRaised;

		public int Value
		{
			get;
			set
			{
				field = value;
				postPropertyChanged(() =>
				{
					PostedPropertyChangedRaised?.Invoke(Value);
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
				});
			}
		}
	}

	// A float keeps about seven digits, so the value it gives back differs from the frame by more than round-off
	sealed class FloatViewModelThatPosts(Action<Action> postPropertyChanged) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public event Action<double>? PostedPropertyChangedRaised;

		public float Value
		{
			get;
			set
			{
				field = value;
				postPropertyChanged(() =>
				{
					PostedPropertyChangedRaised?.Invoke(Value);
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
				});
			}
		}
	}
}