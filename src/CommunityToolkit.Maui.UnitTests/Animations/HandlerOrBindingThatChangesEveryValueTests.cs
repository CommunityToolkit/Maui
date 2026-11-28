using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A TwoWay binding whose source converts each value, or a handler that changes each frame, sets another value inside the write of every changed value. The run then ends with an end
// write of the value from before those nested writes, and whatever the nested write of that end write sets is the end (AnimationWriteContract.md, External write)
public class HandlerOrBindingThatChangesEveryValueTests : BaseAnimationTest
{
	const int frameOfTheOtherWrite = 3;
	const int frameOfTheCancellation = 7;
	const int frameOfTheRemoval = 4;
	const int frameOfTheRunStartedInsideAFrame = 7;
	const int frameOfTheNestedRunsStart = 3;
	const int framesBeforeTheNestedRunIsCancelled = 7;

	public enum SourceThatChangesEveryValue
	{
		ConverterThatRoundsToWholeNumbers,
		IntViewModel,
		ViewModelThatClampsAndIgnoresUnchangedValues,
		ConverterThatRoundsToHundredths,
		IntViewModelThatRaisesOnlyForChanges,
		PlainSource,
	}

	public enum StopAfterTheFirstChangedValue
	{
		StoppedByCancelAnimations,
		ReplacedByAKeyframeAnimationThatAnimatesNoneOfItsProperties,
		ReplacedByARunOfItsOtherProperty,
		ReplacedByTheSameAnimation,
		ReplacedByAnotherAnimationOfThePrimaryProperty,
		AnimationBehaviorTriggeredForTheSameAnimation,
	}

	public enum Setup
	{
		LocalValueSetBeforeTheBinding,
		LocalValueSetAfterTheBinding,
		AppWritesALocalValueBetweenFrames,
		VisualStateEnteredBetweenFrames,
	}

	public enum Ending
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public enum HandlerEnding
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
		TokenCancelledInsideAFramesPropertyChanged,
	}

	public enum FrameHandler
	{
		ClampsFrames,
		RejectsFramesWithThePreviousValue,
		RoundsFramesThatLeaveTheGrid,
	}

	public enum PlainTwoWayStart
	{
		SourceRaisesOnEverySetOverALocalValue,
		SourceIgnoresEqualValuesOverALocalValue,
		LocalValueSetAfterTheBinding,
		ViewWithoutALocalValue,
	}

	public enum OtherWriteInsideAFrame
	{
		AppWritesALocalValue,
		VisualStateEntered,
		AppClearsTheValue,
	}

	public enum LowerValue
	{
		LocalValueSetBeforeTheBinding,
		LocalValueSetAfterTheBinding,
	}

	public enum WriteBetweenFrames
	{
		None,
		AppWritesALocalValue,
	}

	public enum NestedRun
	{
		StartedInsideTheRestoreOfACancelledRun,
		StartedInsideAFramesPropertyChanged,
	}

	public enum NestedRunEnding
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public static TheoryData<string, SourceThatChangesEveryValue, Setup, Ending, string> SourceRows { get; } = BuildSourceRows();

	public static TheoryData<string, HandlerEnding, string> HandlerRows { get; } = BuildHandlerRows();

	public static TheoryData<string, WriteBetweenFrames, HandlerEnding, string> HandlerThatAlsoWritesUnchangedValuesRows { get; } = BuildHandlerThatAlsoWritesUnchangedValuesRows();

	public static TheoryData<string, FrameHandler, PlainTwoWayStart, HandlerEnding, string> HandlerUnderAPlainTwoWayBindingRows { get; } = BuildHandlerUnderAPlainTwoWayBindingRows();

	public static TheoryData<string, FrameHandler, PlainTwoWayStart, NestedRun, NestedRunEnding, string> HandlerUnderAPlainTwoWayBindingWithANestedRunRows { get; } = BuildHandlerUnderAPlainTwoWayBindingWithANestedRunRows();

	public static TheoryData<string, SourceThatChangesEveryValue, LowerValue, OtherWriteInsideAFrame, int, Ending, string> OtherWriteInsideAFrameRows { get; } = BuildOtherWriteInsideAFrameRows();

	public static TheoryData<string, SourceThatChangesEveryValue, LowerValue, Ending, string> RemovedBindingRows { get; } = BuildRemovedBindingRows();

	public static TheoryData<string, SourceThatChangesEveryValue, string> RunStartedInsideAFrameRows { get; } = BuildRunStartedInsideAFrameRows();

	public static TheoryData<string, SourceThatChangesEveryValue, string> CancelledAfterTheFirstChangedValueRows { get; } = BuildCancelledAfterTheFirstChangedValueRows();

	public static TheoryData<string, SourceThatChangesEveryValue, StopAfterTheFirstChangedValue, string> StoppedAfterTheFirstChangedValueRows { get; } = BuildStoppedAfterTheFirstChangedValueRows();

	[Theory]
	[MemberData(nameof(SourceRows))]
	public void Animate_TwoWayBindingWhoseSourceChangesEveryValue_EndsAtTheSourcesValueForTheValueBeforeItsChanges(string animationName, SourceThatChangesEveryValue sourceThatChangesEveryValue, Setup setup, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var shadow = new Label();
		var originalValue = GetAFixedValueOf(sourceThatChangesEveryValue, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(sourceThatChangesEveryValue, property, originalValue);
		var shadowsLastNotifiedValue = double.NaN;
		shadow.PropertyChanged += (_, e) => shadowsLastNotifiedValue = e.PropertyName == property.PropertyName ? (double)shadow.GetValue(property) : shadowsLastNotifiedValue;

		var nestedWritesInTheRunsFrames = new NestedWriteLog(() => rig.IsFiringAFrame);
		var readSource = SetUp(view, property, sourceThatChangesEveryValue, setup, originalValue, nestedWritesInTheRunsFrames);
		var readShadowsSource = SetUp(shadow, property, sourceThatChangesEveryValue, setup, originalValue, new NestedWriteLog(() => false));
		shadowsLastNotifiedValue = (double)shadow.GetValue(property);
		var valueBeforeTheNestedWrites = rig.GetValue(property);
		var hasTheExternalWriteLanded = setup is Setup.LocalValueSetBeforeTheBinding or Setup.LocalValueSetAfterTheBinding;

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (runTask.IsCompleted)
			{
				return;
			}

			// A source that rounds to whole numbers holds a scale or an opacity at its original value between frames, so the external write does not wait for a change
			if (!hasTheExternalWriteLanded && rig.FrameCount >= frameOfTheOtherWrite)
			{
				hasTheExternalWriteLanded = true;
				WriteAsTheExternalWrite(view, property, setup);
				WriteAsTheExternalWrite(shadow, property, setup);
				rig.RunPostedWork();
				valueBeforeTheNestedWrites = rig.GetValue(property);
			}

			if (ending is Ending.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var doesTheSourceChangeEveryValue = nestedWritesInTheRunsFrames.HasChangedTwoValuesInARow;
		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {sourceThatChangesEveryValue}, {setup}, {ending}: original {originalValue}, value before the nested writes {valueBeforeTheNestedWrites}, changes every value {doesTheSourceChangeEveryValue}, {rig.DescribeSync(property)}, source {readSource()} (shadow {shadow.GetValue(property)}, its source {readShadowsSource()}), {runTask.Status}");
		Assert.True(hasTheExternalWriteLanded, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);

		if (doesTheSourceChangeEveryValue)
		{
			Assert.True(endValue.Equals(convertBack(valueBeforeTheNestedWrites)), "the run ends at the source's value for the value from before the nested writes: " + description);
		}

		var laterStyleValue = MatrixValues.GetLaterStyleValue(property);
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		shadow.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		rig.RunPostedWork();

		// .NET MAUI shows the same value without a PropertyChanged without any run when the binding's nested write ranks above the app's or the VisualState's value (M3)
		var hasTheShadowTheSameDesync = (double)shadow.GetValue(property) != shadowsLastNotifiedValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetLastNotifiedValue(property) == shadowsLastNotifiedValue;

		// Limit L10: a nested write that the next changed value does not repeat counts as a one-time nested write, which the run ends at, and the binding keeps it above the value under it
		var hasTheLimitL10Shape = !doesTheSourceChangeEveryValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheShadowTheSameDesync || hasTheLimitL10Shape, "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// A handler that changes every value, also writing the value the frame already holds, writes inside the run's end write too
	[Theory]
	[MemberData(nameof(HandlerRows))]
	public void Animate_HandlerThatChangesEveryValue_EndsAtTheValueItSetsForTheOriginalValue(string animationName, HandlerEnding ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var gridStep = MatrixValues.GetGridStep(property);
		var nestedWrites = 0;
		using var cancellation = new CancellationTokenSource();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			nestedWrites++;
			view.SetValue(property, RoundToTheGrid(rig.GetValue(property), gridStep));

			if (ending is HandlerEnding.TokenCancelledInsideAFramesPropertyChanged && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (ending is HandlerEnding.TokenCancelledBetweenFrames && !runTask.IsCompleted && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, {ending}: original {originalValue}, grid {gridStep}, nested writes {nestedWrites}, {rig.DescribeSync(property)}, {runTask.Status}");
		Assert.True(nestedWrites > 2, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.GetValue(property).Equals(RoundToTheGrid(originalValue, gridStep)), "the run ends at the value the handler sets for the original value: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// Limit L11: such a handler's equal nested write inside an end write on its grid looks like a TwoWay binding's write-back of the run's value, so until it left a frame unchanged
	// between two nested writes the run ends at the last value it changed, as under a handler that writes only changed values. The handler's own log tells which shape applies
	[Theory]
	[MemberData(nameof(HandlerThatAlsoWritesUnchangedValuesRows))]
	public void Animate_HandlerThatAlsoWritesTheValuesItLeavesUnchanged_EndsAtTheLastValueItChangedUntilItLeftAFrameUnchanged(string animationName, WriteBetweenFrames writeBetweenFrames, HandlerEnding ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var gridStep = MatrixValues.GetGridStep(property);
		var originalValue = RoundToTheGrid(MatrixValues.GetLocalStartValue(property), gridStep);
		var appsValue = RoundToTheGrid(MatrixValues.GetExternalWritesValue(property, originalValue), gridStep);
		view.SetValue(property, originalValue);
		rig.RunPostedWork();

		var log = new HandlerLog();
		var isTheAppWriting = false;
		var hasTheAppWritten = false;
		using var cancellation = new CancellationTokenSource();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			var value = rig.GetValue(property);
			var valueOnTheGrid = RoundToTheGrid(value, gridStep);

			if (!isTheAppWriting)
			{
				log.Record(value, valueOnTheGrid);
			}

			view.SetValue(property, valueOnTheGrid);

			if (ending is HandlerEnding.TokenCancelledInsideAFramesPropertyChanged && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (runTask.IsCompleted)
			{
				return;
			}

			if (writeBetweenFrames is WriteBetweenFrames.AppWritesALocalValue && !hasTheAppWritten && rig.FrameCount >= frameOfTheOtherWrite)
			{
				hasTheAppWritten = true;
				isTheAppWriting = true;
				view.SetValue(property, appsValue);
				isTheAppWriting = false;
				log.RecordAnExternalWrite(appsValue);
			}

			if (ending is HandlerEnding.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var valueFromBeforeTheNestedWrites = hasTheAppWritten ? appsValue : originalValue;
		var expectedEnd = !log.HasChangedTwoFramesInARow ? log.ValueLeftByTheLastOtherWrite ?? originalValue
			: log.HasLeftAFrameUnchangedBetweenTwoNestedWrites ? valueFromBeforeTheNestedWrites
			: log.LastChangedValueSinceTheLastWriteOutsideTheRunsWrites ?? valueFromBeforeTheNestedWrites;
		var description = FormattableString.Invariant($"{animation}, {writeBetweenFrames}, {ending}: original {originalValue}, grid {gridStep}, app wrote {hasTheAppWritten} ({appsValue}), {log}, expected {expectedEnd}, {rig.DescribeSync(property)}, {runTask.Status}");
		Assert.True(log.NestedWrites > 2, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(rig.GetValue(property).Equals(expectedEnd), "the end the handler's log names: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// A plain TwoWay binding writes the handler's local nested writes back exactly, never its own, so the run ends where it ends without the binding: a write-back
	// of the run's own value is not external (AnimationWriteContract.md, External write)
	[Theory]
	[MemberData(nameof(HandlerUnderAPlainTwoWayBindingRows))]
	public void Animate_HandlerThatClampsOrRoundsFramesUnderAPlainTwoWayBinding_EndsWhereItEndsWithoutTheBinding(string animationName, FrameHandler frameHandler, PlainTwoWayStart start, HandlerEnding ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);

		var withoutTheBinding = PlayUnderAFrameHandler(animation, property, frameHandler, start, hasTheBinding: false, ending, timing);
		var withTheBinding = PlayUnderAFrameHandler(animation, property, frameHandler, start, hasTheBinding: true, ending, timing);

		var description = $"{animation}, {frameHandler}, {start}, {ending}: with the binding {withTheBinding.Description}; without it {withoutTheBinding.Description}";
		Assert.True(withTheBinding.NestedWrites > 1, description);
		Assert.True(withoutTheBinding.IsInSyncAtTheEnd && withoutTheBinding.IsInSyncAfterALaterStyle, "without the binding, P0-a: " + description);
		Assert.True(withTheBinding.IsInSyncAtTheEnd, "P0-a at the end: " + description);
		Assert.True(withTheBinding.SourceAtTheEnd.Equals(withTheBinding.EndValue), "P0-b at the end: " + description);
		Assert.True(withTheBinding.EndValue.Equals(withoutTheBinding.EndValue), "the run ends where it ends without the binding: " + description);
		Assert.True(withTheBinding.IsInSyncAfterALaterStyle, "P0-a after a later Style: " + description);
	}

	// The binding writes back the write in which the app starts a run, and on Android's ticker that run's first frame lands in the same drain right after the write-back's
	// new box; the run's own frame is never a handler's nested write, so the handler's nested writes keep their rank and the run ends where it ends without the binding (AnimationWriteContract.md, External write)
	[Theory]
	[MemberData(nameof(HandlerUnderAPlainTwoWayBindingWithANestedRunRows))]
	public void Animate_HandlerThatClampsOrRoundsFramesUnderAPlainTwoWayBindingWithARunStartedInsideAWrite_EndsWhereItEndsWithoutTheBinding(string animationName, FrameHandler frameHandler, PlainTwoWayStart start, NestedRun nestedRun, NestedRunEnding ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);

		var withoutTheBinding = PlayUnderAFrameHandlerWithANestedRun(animation, property, frameHandler, start, nestedRun, ending, hasTheBinding: false, timing);
		var withTheBinding = PlayUnderAFrameHandlerWithANestedRun(animation, property, frameHandler, start, nestedRun, ending, hasTheBinding: true, timing);

		var description = $"{animation}, {frameHandler}, {start}, {nestedRun}, {ending}: with the binding {withTheBinding.Run.Description}; without it {withoutTheBinding.Run.Description}";
		Assert.True(withTheBinding.HasTheNestedRunStarted && withoutTheBinding.HasTheNestedRunStarted, "the nested run started: " + description);
		Assert.True(withTheBinding.Run.NestedWrites > 1, description);
		Assert.True(withoutTheBinding.Run.IsInSyncAtTheEnd && withoutTheBinding.Run.IsInSyncAfterALaterStyle, "without the binding, P0-a: " + description);
		Assert.True(withTheBinding.Run.IsInSyncAtTheEnd, "P0-a at the end: " + description);
		Assert.True(withTheBinding.Run.SourceAtTheEnd.Equals(withTheBinding.Run.EndValue), "P0-b at the end: " + description);
		Assert.True(withTheBinding.Run.IsInSyncAfterALaterStyle, "P0-a after a later Style: " + description);
		Assert.True(withTheBinding.Run.EndValue.Equals(withoutTheBinding.Run.EndValue), "the chain ends where it ends without the binding: " + description);
	}

	// The binding makes one nested write in each of the runs' writes, first in the drain, and never writes its own nested write back, so an external write inside a frame,
	// after it or as the frame's only nested write, keeps its value: the run ends at that write's value (AnimationWriteContract.md, External write)
	[Theory]
	[MemberData(nameof(OtherWriteInsideAFrameRows))]
	public void Animate_TwoWayBindingWhoseSourceChangesEveryValueWithAnExternalWriteInsideAFrame_EndsAtThatWritesValueInSync(string animationName, SourceThatChangesEveryValue sourceThatChangesEveryValue, LowerValue lowerValue, OtherWriteInsideAFrame otherWrite, int frameOfTheWrite, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var shadow = new Label();
		var originalValue = GetAFixedValueOf(sourceThatChangesEveryValue, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(sourceThatChangesEveryValue, property, originalValue);
		var shadowsLastNotifiedValue = double.NaN;
		shadow.PropertyChanged += (_, e) => shadowsLastNotifiedValue = e.PropertyName == property.PropertyName ? (double)shadow.GetValue(property) : shadowsLastNotifiedValue;

		var isTheExternalWriteInProgress = false;
		var nestedWritesInTheRunsFrames = new NestedWriteLog(() => rig.IsFiringAFrame && !isTheExternalWriteInProgress);
		var setup = lowerValue is LowerValue.LocalValueSetBeforeTheBinding ? Setup.LocalValueSetBeforeTheBinding : Setup.LocalValueSetAfterTheBinding;
		var readSource = SetUp(view, property, sourceThatChangesEveryValue, setup, originalValue, nestedWritesInTheRunsFrames);
		var readShadowsSource = SetUp(shadow, property, sourceThatChangesEveryValue, setup, originalValue, new NestedWriteLog(() => false));

		if (otherWrite is OtherWriteInsideAFrame.VisualStateEntered)
		{
			AddTheStateTheExternalWriteEnters(view, property, sourceThatChangesEveryValue);
			AddTheStateTheExternalWriteEnters(shadow, property, sourceThatChangesEveryValue);
		}

		shadowsLastNotifiedValue = (double)shadow.GetValue(property);
		var hasTheExternalWriteLanded = false;
		var hadTheSourceChangedTwoChangedValuesInARowBeforeTheWrite = false;
		var valueTheExternalWriteLeft = double.NaN;

		// Subscribed before Animate, as an app's handler usually is, so it runs before the Toolkit's
		view.PropertyChanged += (_, e) =>
		{
			if (hasTheExternalWriteLanded || e.PropertyName != property.PropertyName || !rig.IsFiringAFrame || rig.FrameCount < frameOfTheWrite)
			{
				return;
			}

			hasTheExternalWriteLanded = true;
			hadTheSourceChangedTwoChangedValuesInARowBeforeTheWrite = nestedWritesInTheRunsFrames.HasChangedTwoValuesInARow;
			isTheExternalWriteInProgress = true;
			WriteInsideAFrame(view, property, otherWrite);
			isTheExternalWriteInProgress = false;
			WriteInsideAFrame(shadow, property, otherWrite);
			valueTheExternalWriteLeft = otherWrite switch
			{
				OtherWriteInsideAFrame.AppWritesALocalValue => MatrixValues.GetExternalWritesValue(property, MatrixValues.GetLocalStartValue(property)),
				OtherWriteInsideAFrame.VisualStateEntered => GetAFixedValueOf(sourceThatChangesEveryValue, property, MatrixValues.GetEnteredStateValue(property)),
				_ => (double)shadow.GetValue(property)
			};
		};

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			// Tada holds its scale for a few frames, so its frame 6 can raise no PropertyChanged
			if (ending is Ending.TokenCancelledBetweenFrames && hasTheExternalWriteLanded && !runTask.IsCompleted && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var doesTheSourceChangeEveryValue = nestedWritesInTheRunsFrames.HasChangedTwoValuesInARow;
		var endValue = rig.GetValue(property);
		var shadowsValue = (double)shadow.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {sourceThatChangesEveryValue}, {lowerValue}, {otherWrite} inside frame {frameOfTheWrite}'s PropertyChanged ({valueTheExternalWriteLeft}), {ending}: original {originalValue}, changes every value {doesTheSourceChangeEveryValue} (before the write {hadTheSourceChangedTwoChangedValuesInARowBeforeTheWrite}), {rig.DescribeSync(property)}, source {readSource()} (shadow {shadowsValue}, its source {readShadowsSource()}), {runTask.Status}");
		Assert.True(hasTheExternalWriteLanded, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);

		// A source that raises PropertyChanged only for a change already holds the external write's value, as it converted it, so it leaves the end write of that value with no nested write
		var isTheExternalWritesValueAnEndThatTheSourceLeftUnchanged = sourceThatChangesEveryValue is SourceThatChangesEveryValue.IntViewModelThatRaisesOnlyForChanges && endValue.Equals(valueTheExternalWriteLeft);

		if (doesTheSourceChangeEveryValue)
		{
			Assert.True(endValue.Equals(shadowsValue) || isTheExternalWritesValueAnEndThatTheSourceLeftUnchanged, "the run ends at the external write's value, as the binding converted it: " + description);
		}

		var laterStyleValue = MatrixValues.GetLaterStyleValue(property);
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		shadow.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		rig.RunPostedWork();

		// .NET MAUI shows the same value without a PropertyChanged without any run when the binding's nested write ranks above the value under it (M3)
		var hasTheShadowTheSameDesync = (double)shadow.GetValue(property) != shadowsLastNotifiedValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetLastNotifiedValue(property) == shadowsLastNotifiedValue;
		var hasTheLimitL10Shape = !doesTheSourceChangeEveryValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheShadowTheSameDesync || hasTheLimitL10Shape, "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// A binding's nested writes rank at the handler's specificity, so none of them stays under the end write: once the binding is removed, which writes nothing,
	// the end write, with no nested write inside it, is the end (AnimationWriteContract.md, External write)
	[Theory]
	[MemberData(nameof(RemovedBindingRows))]
	public void Animate_TwoWayBindingRemovedAfterItChangedEveryValue_EndsAtTheOriginalValueInSync(string animationName, SourceThatChangesEveryValue sourceThatChangesEveryValue, LowerValue lowerValue, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = GetAFixedValueOf(sourceThatChangesEveryValue, property, MatrixValues.GetLocalStartValue(property));
		var nestedWritesInTheRunsFrames = new NestedWriteLog(() => rig.IsFiringAFrame);
		var setup = lowerValue is LowerValue.LocalValueSetBeforeTheBinding ? Setup.LocalValueSetBeforeTheBinding : Setup.LocalValueSetAfterTheBinding;
		SetUp(view, property, sourceThatChangesEveryValue, setup, originalValue, nestedWritesInTheRunsFrames);
		var hasTheBindingBeenRemoved = false;
		var didTheSourceChangeTwoChangedValuesInARowBeforeTheRemoval = false;

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (!hasTheBindingBeenRemoved && !runTask.IsCompleted && rig.FrameCount >= frameOfTheRemoval)
			{
				hasTheBindingBeenRemoved = true;
				didTheSourceChangeTwoChangedValuesInARowBeforeTheRemoval = nestedWritesInTheRunsFrames.HasChangedTwoValuesInARow;
				view.RemoveBinding(property);
			}

			if (ending is Ending.TokenCancelledBetweenFrames && !runTask.IsCompleted && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {sourceThatChangesEveryValue}, {lowerValue}, {ending}: original {originalValue}, changed every value before the removal {didTheSourceChangeTwoChangedValuesInARowBeforeTheRemoval}, {rig.DescribeSync(property)}, {runTask.Status}");
		Assert.True(hasTheBindingBeenRemoved, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		if (didTheSourceChangeTwoChangedValuesInARowBeforeTheRemoval)
		{
			Assert.True(endValue.Equals(originalValue), "the run ends at the original value: " + description);
		}

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();

		// Limit L10: a source that changed only one value before its binding was removed made a one-time nested write, which the run ends at
		var hasTheLimitL10Shape = !didTheSourceChangeTwoChangedValuesInARowBeforeTheRemoval && rig.GetValue(property) == originalValue && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheLimitL10Shape, "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// A run started inside a frame's PropertyChanged writes inside that frame's write, where it can write the value shown twice; the binding makes one nested write in each of the runs'
	// writes once, after them, so none of its nested writes counts as external, and the chain ends at the value it sets for the original value (AnimationWriteContract.md, External write)
	[Theory]
	[MemberData(nameof(RunStartedInsideAFrameRows))]
	public void Animate_RunStartedInsideAFramesPropertyChangedUnderASourceThatChangesEveryValue_EndsAtTheValueItSetsForTheOriginalValue(string animationName, SourceThatChangesEveryValue sourceThatChangesEveryValue, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = GetAFixedValueOf(sourceThatChangesEveryValue, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(sourceThatChangesEveryValue, property, originalValue);
		var nestedWritesInTheRunsFrames = new NestedWriteLog(() => rig.IsFiringAFrame);
		var readSource = SetUp(view, property, sourceThatChangesEveryValue, Setup.LocalValueSetBeforeTheBinding, originalValue, nestedWritesInTheRunsFrames);
		rig.RunPostedWork();
		var runTasks = new List<Task>();
		var hasStartedTheRunInsideAFrame = false;

		// Subscribed before Animate, as an app's handler usually is, so it runs before the Toolkit's
		view.PropertyChanged += (_, e) =>
		{
			if (!hasStartedTheRunInsideAFrame && e.PropertyName == property.PropertyName && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheRunStartedInsideAFrame)
			{
				hasStartedTheRunInsideAFrame = true;
				runTasks.Add(MatrixAnimations.Create(animation).Animate(view, CancellationToken.None));
			}
		};

		runTasks.Add(MatrixAnimations.Create(animation).Animate(view, CancellationToken.None));
		rig.PumpUntil(() => runTasks.TrueForAll(task => task.IsCompleted) && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {sourceThatChangesEveryValue}: original {originalValue}, changes every value {nestedWritesInTheRunsFrames.HasChangedTwoValuesInARow}, {rig.DescribeSync(property)}, source {readSource()}, runs {string.Join(", ", runTasks.Select(task => task.Status))}");
		Assert.True(hasStartedTheRunInsideAFrame, description);
		Assert.True(nestedWritesInTheRunsFrames.HasChangedTwoValuesInARow, "the source changed two values in a row: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);
		Assert.True(endValue.Equals(convertBack(originalValue)), "the chain ends at the source's value for the original value: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// Limit L10, part 2: a run cancelled before the binding changed two values in a row ends at the one value it changed, which the binding keeps
	// above the local value under it, so a later lower write shows that value without a PropertyChanged while the platform view keeps the changed value
	[Theory]
	[MemberData(nameof(CancelledAfterTheFirstChangedValueRows))]
	public void Animate_TwoWayBindingWhoseSourceRoundsEveryValueCancelledAfterItsFirstRoundedValue_EndsAtThatValueAboveTheLocalValue(string animationName, SourceThatChangesEveryValue sourceThatChangesEveryValue, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = GetAFixedValueOf(sourceThatChangesEveryValue, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(sourceThatChangesEveryValue, property, originalValue);
		var nestedWritesInTheRunsFrames = new NestedWriteLog(() => rig.IsFiringAFrame);
		var readSource = SetUp(view, property, sourceThatChangesEveryValue, Setup.LocalValueSetAfterTheBinding, originalValue, nestedWritesInTheRunsFrames);
		rig.RunPostedWork();

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (!runTask.IsCompleted && !cancellation.IsCancellationRequested && nestedWritesInTheRunsFrames.NestedWritesOfAnotherValueInARow is 1)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {sourceThatChangesEveryValue}: original {originalValue}, the one changed value {nestedWritesInTheRunsFrames.LastNestedValueOfAnotherValue}, {rig.DescribeSync(property)}, source {readSource()}, {runTask.Status}");
		Assert.Equal(TaskStatus.Canceled, runTask.Status);
		Assert.False(nestedWritesInTheRunsFrames.HasChangedTwoValuesInARow, "the source changed only one value before the cancel: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(nestedWritesInTheRunsFrames.LastNestedValueOfAnotherValue is double oneValue && endValue.Equals(oneValue), "the run ends at the one changed value: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();

		var descriptionAfterTheStyle = rig.DescribeSync(property) + "; " + description;
		Assert.True(rig.GetValue(property).Equals(originalValue), "after a later Style the view shows the local value under the binding's changed value: " + descriptionAfterTheStyle);
		Assert.True(rig.GetPlatformValue(property).Equals(endValue) && rig.GetLastNotifiedValue(property).Equals(endValue), "after a later Style the platform view keeps the changed value: " + descriptionAfterTheStyle);
	}

	// Limit L10, part 2, for the other ways to stop a run right after the binding's first changed value: a keyframe animation, or a Fade, Scale or Rotate run that CancelAnimations stopped,
	// ends at that one value; a Fade, Scale or Rotate run that another run of its property replaces goes on and ends at the binding's value for the original value
	[Theory]
	[MemberData(nameof(StoppedAfterTheFirstChangedValueRows))]
	public void Animate_TwoWayBindingWhoseSourceRoundsEveryValueStoppedAfterItsFirstRoundedValue_EndsAtTheValueThatTheKindOfRunSays(string animationName, SourceThatChangesEveryValue sourceThatChangesEveryValue, StopAfterTheFirstChangedValue stop, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = GetAFixedValueOf(sourceThatChangesEveryValue, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(sourceThatChangesEveryValue, property, originalValue);
		var nestedWritesInTheRunsFrames = new NestedWriteLog(() => rig.IsFiringAFrame);
		var readSource = SetUp(view, property, sourceThatChangesEveryValue, Setup.LocalValueSetAfterTheBinding, originalValue, nestedWritesInTheRunsFrames);
		rig.RunPostedWork();

		var behavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(animation) };
		if (stop is StopAfterTheFirstChangedValue.AnimationBehaviorTriggeredForTheSameAnimation)
		{
			view.Behaviors.Add(behavior);
		}

		var runTasks = new List<Task> { MatrixAnimations.Create(animation).Animate(view, CancellationToken.None) };
		var hasStopped = false;
		double? theOneValue = null;
		rig.PumpUntil(() => runTasks.TrueForAll(task => task.IsCompleted) && view.GetTickingAnimationCount() is 0, () =>
		{
			if (hasStopped || runTasks[0].IsCompleted || nestedWritesInTheRunsFrames.NestedWritesOfAnotherValueInARow is not 1)
			{
				return;
			}

			hasStopped = true;
			theOneValue = nestedWritesInTheRunsFrames.LastNestedValueOfAnotherValue;
			StopTheRun(view, behavior, animation, stop, runTasks);
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var doesTheRunGoOn = MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.FadeScaleOrRotate && stop is StopAfterTheFirstChangedValue.ReplacedByTheSameAnimation or StopAfterTheFirstChangedValue.ReplacedByAnotherAnimationOfThePrimaryProperty or StopAfterTheFirstChangedValue.AnimationBehaviorTriggeredForTheSameAnimation;
		var description = FormattableString.Invariant($"{animation}, {sourceThatChangesEveryValue}, {stop}: original {originalValue}, the one changed value {theOneValue}, {rig.DescribeSync(property)}, source {readSource()}, runs {string.Join(", ", runTasks.Select(task => task.Status))}");
		Assert.True(hasStopped, "the run was stopped right after the first changed value: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);

		if (doesTheRunGoOn)
		{
			Assert.True(endValue.Equals(convertBack(originalValue)), "the run goes on and ends at the source's value for the original value: " + description);
		}
		else
		{
			Assert.True(theOneValue is double oneValue && endValue.Equals(oneValue), "the run ends at the one changed value: " + description);
		}
	}

	static void StopTheRun(VisualElement view, AnimationBehavior behavior, MatrixAnimation animation, StopAfterTheFirstChangedValue stop, List<Task> runTasks)
	{
		switch (stop)
		{
			case StopAfterTheFirstChangedValue.StoppedByCancelAnimations:
				view.CancelAnimations();
				break;

			case StopAfterTheFirstChangedValue.ReplacedByAKeyframeAnimationThatAnimatesNoneOfItsProperties:
				runTasks.Add(MatrixAnimations.Create(animation is MatrixAnimation.Bounce ? MatrixAnimation.Heartbeat : MatrixAnimation.Bounce).Animate(view, CancellationToken.None));
				break;

			case StopAfterTheFirstChangedValue.ReplacedByARunOfItsOtherProperty:
				runTasks.Add(MatrixAnimations.Create(MatrixAnimations.GetAnimationsSharingAnotherAnimatedProperty(animation).First(candidate => !MatrixAnimations.GetAnimatedProperties(candidate).Contains(MatrixAnimations.GetPrimaryProperty(animation)))).Animate(view, CancellationToken.None));
				break;

			case StopAfterTheFirstChangedValue.ReplacedByTheSameAnimation:
				runTasks.Add(MatrixAnimations.Create(animation).Animate(view, CancellationToken.None));
				break;

			case StopAfterTheFirstChangedValue.ReplacedByAnotherAnimationOfThePrimaryProperty:
				runTasks.Add(MatrixAnimations.Create(MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation)[0]).Animate(view, CancellationToken.None));
				break;

			case StopAfterTheFirstChangedValue.AnimationBehaviorTriggeredForTheSameAnimation:
				behavior.AnimateCommand.Execute(CancellationToken.None);
				break;

			default:
				throw new NotSupportedException(stop.ToString());
		}
	}

	static double RoundToTheGrid(double value, double gridStep) => Math.Round(value / gridStep) * gridStep;

	static FrameHandlerRun PlayUnderAFrameHandler(MatrixAnimation animation, BindableProperty property, FrameHandler frameHandler, PlainTwoWayStart start, bool hasTheBinding, HandlerEnding ending, TickerTiming timing)
	{
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = start is PlainTwoWayStart.ViewWithoutALocalValue ? (double)property.DefaultValue : MatrixValues.GetLocalStartValue(property);
		var source = new MatrixBindingSource { Value = originalValue, ShouldIgnoreEqualValues = start is PlainTwoWayStart.SourceIgnoresEqualValuesOverALocalValue };

		if (start is PlainTwoWayStart.SourceRaisesOnEverySetOverALocalValue or PlainTwoWayStart.SourceIgnoresEqualValuesOverALocalValue)
		{
			view.SetValue(property, originalValue);
		}

		if (hasTheBinding)
		{
			view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, source: source));
		}

		if (start is PlainTwoWayStart.LocalValueSetAfterTheBinding)
		{
			view.SetValue(property, originalValue);
		}

		var distance = MatrixValues.GetDistanceAtWhichTheHandlerRejectsOrClamps(property);
		var gridStep = MatrixValues.GetGridStep(property);
		var lastAcceptedValue = originalValue;
		var nestedWrites = 0;
		var isTheRunPlaying = true;
		using var cancellation = new CancellationTokenSource();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName || !isTheRunPlaying)
			{
				return;
			}

			var value = rig.GetValue(property);
			double? nestedWrite = frameHandler switch
			{
				FrameHandler.RoundsFramesThatLeaveTheGrid when RoundToTheGrid(value, gridStep) != value => RoundToTheGrid(value, gridStep),
				FrameHandler.ClampsFrames when Math.Abs(value - originalValue) > distance => originalValue + (Math.Sign(value - originalValue) * distance),
				FrameHandler.RejectsFramesWithThePreviousValue when Math.Abs(value - originalValue) > distance => lastAcceptedValue,
				_ => null
			};

			if (nestedWrite is double handlersValue)
			{
				nestedWrites++;
				view.SetValue(property, handlersValue);
			}
			else
			{
				lastAcceptedValue = value;
			}

			if (ending is HandlerEnding.TokenCancelledInsideAFramesPropertyChanged && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (ending is HandlerEnding.TokenCancelledBetweenFrames && !runTask.IsCompleted && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();
		isTheRunPlaying = false;

		var endValue = rig.GetValue(property);
		var isInSyncAtTheEnd = rig.IsInSync(property);
		var sourceAtTheEnd = source.Value;
		var syncAtTheEnd = rig.DescribeSync(property);
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();

		return new FrameHandlerRun(endValue, sourceAtTheEnd, nestedWrites, isInSyncAtTheEnd, rig.IsInSync(property),
			FormattableString.Invariant($"original {originalValue}, nested writes {nestedWrites}, at the end {syncAtTheEnd}, source {sourceAtTheEnd}, after a later Style {rig.DescribeSync(property)}, {runTask.Status}"));
	}

	static (FrameHandlerRun Run, bool HasTheNestedRunStarted) PlayUnderAFrameHandlerWithANestedRun(MatrixAnimation animation, BindableProperty property, FrameHandler frameHandler, PlainTwoWayStart start, NestedRun nestedRun,
		NestedRunEnding ending, bool hasTheBinding, TickerTiming timing)
	{
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var gridStep = MatrixValues.GetGridStep(property);
		var originalValue = frameHandler is FrameHandler.RoundsFramesThatLeaveTheGrid ? RoundToTheGrid(MatrixValues.GetLocalStartValue(property), gridStep) : MatrixValues.GetLocalStartValue(property);
		var source = new MatrixBindingSource { Value = originalValue, ShouldIgnoreEqualValues = start is PlainTwoWayStart.SourceIgnoresEqualValuesOverALocalValue };
		view.SetValue(property, originalValue);

		if (hasTheBinding)
		{
			view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, source: source));
		}

		rig.RunPostedWork();

		// The tolerance keeps the handler from clamping its own value again by floating-point error, which would make it write a value it leaves unchanged (limit L11)
		var distance = MatrixValues.GetDistanceAtWhichTheHandlerRejectsOrClamps(property) + 1e-9;
		var nestedWrites = 0;
		var isPlaying = true;
		var runTasks = new List<Task>();
		using var firstCancellation = new CancellationTokenSource();
		using var nestedCancellation = new CancellationTokenSource();
		var frameCountAtTheNestedStart = 0;

		// Subscribed before Animate and before the frame handler, as an app's handlers usually are
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName || !isPlaying || runTasks.Count is not 1)
			{
				return;
			}

			var isTheMomentToStart = nestedRun is NestedRun.StartedInsideTheRestoreOfACancelledRun
				? firstCancellation.IsCancellationRequested && !rig.IsFiringAFrame
				: rig.IsFiringAFrame && rig.FrameCount >= frameOfTheNestedRunsStart;

			if (isTheMomentToStart)
			{
				frameCountAtTheNestedStart = rig.FrameCount;
				runTasks.Add(MatrixAnimations.Create(animation).Animate(view, nestedCancellation.Token));
			}
		};

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName || !isPlaying)
			{
				return;
			}

			var value = rig.GetValue(property);
			double? nestedWrite = frameHandler switch
			{
				FrameHandler.RoundsFramesThatLeaveTheGrid when RoundToTheGrid(value, gridStep) != value => RoundToTheGrid(value, gridStep),
				FrameHandler.ClampsFrames when Math.Abs(value - originalValue) > distance => originalValue + (Math.Sign(value - originalValue) * MatrixValues.GetDistanceAtWhichTheHandlerRejectsOrClamps(property)),
				_ => null
			};

			if (nestedWrite is double handlersValue)
			{
				nestedWrites++;
				view.SetValue(property, handlersValue);
			}
		};

		runTasks.Add(MatrixAnimations.Create(animation).Animate(view, firstCancellation.Token));
		rig.PumpUntil(() => runTasks.TrueForAll(task => task.IsCompleted) && view.GetTickingAnimationCount() is 0, () =>
		{
			if (nestedRun is NestedRun.StartedInsideTheRestoreOfACancelledRun && !firstCancellation.IsCancellationRequested && !runTasks[0].IsCompleted && rig.FrameCount >= frameOfTheCancellation)
			{
				firstCancellation.Cancel();
			}

			if (ending is NestedRunEnding.TokenCancelledBetweenFrames && runTasks.Count is 2 && !runTasks[1].IsCompleted && !nestedCancellation.IsCancellationRequested
				&& rig.FrameCount >= frameCountAtTheNestedStart + framesBeforeTheNestedRunIsCancelled)
			{
				nestedCancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();
		isPlaying = false;

		var endValue = rig.GetValue(property);
		var isInSyncAtTheEnd = rig.IsInSync(property);
		var syncAtTheEnd = rig.DescribeSync(property);
		var sourceAtTheEnd = hasTheBinding ? source.Value : endValue;
		var statuses = string.Join(" and ", runTasks.Select(task => task.Status));
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();

		return (new FrameHandlerRun(endValue, sourceAtTheEnd, nestedWrites, isInSyncAtTheEnd, rig.IsInSync(property),
			FormattableString.Invariant($"original {originalValue}, nested writes {nestedWrites}, at the end {syncAtTheEnd}, source {sourceAtTheEnd}, after a later Style {rig.DescribeSync(property)}, runs {statuses}")), runTasks.Count is 2);
	}

	static void AddTheStateTheExternalWriteEnters(Label target, BindableProperty property, SourceThatChangesEveryValue sourceThatChangesEveryValue)
	{
		var selected = new VisualState { Name = MatrixValues.StateEnteredByTheExternalWrite };
		selected.Setters.Add(new Setter { Property = property, Value = GetAFixedValueOf(sourceThatChangesEveryValue, property, MatrixValues.GetEnteredStateValue(property)) });
		VisualStateManager.SetVisualStateGroups(target, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, selected } }]);
		VisualStateManager.GoToState(target, MatrixValues.NormalState);
	}

	static void WriteInsideAFrame(Label target, BindableProperty property, OtherWriteInsideAFrame otherWrite)
	{
		switch (otherWrite)
		{
			case OtherWriteInsideAFrame.VisualStateEntered:
				VisualStateManager.GoToState(target, MatrixValues.StateEnteredByTheExternalWrite);
				break;

			case OtherWriteInsideAFrame.AppClearsTheValue:
				target.ClearValue(property);
				break;

			default:
				target.SetValue(property, MatrixValues.GetExternalWritesValue(property, MatrixValues.GetLocalStartValue(property)));
				break;
		}
	}

	// The rows start from a value that the source keeps as it is, so without the run the source and the view agree
	static double GetAFixedValueOf(SourceThatChangesEveryValue sourceThatChangesEveryValue, BindableProperty property, double value) => sourceThatChangesEveryValue is SourceThatChangesEveryValue.ConverterThatRoundsToWholeNumbers or SourceThatChangesEveryValue.IntViewModel or SourceThatChangesEveryValue.IntViewModelThatRaisesOnlyForChanges
		? Math.Round(value)
		: value;

	static Func<double, double> GetConvertBack(SourceThatChangesEveryValue sourceThatChangesEveryValue, BindableProperty property, double originalValue) => sourceThatChangesEveryValue switch
	{
		SourceThatChangesEveryValue.ConverterThatRoundsToWholeNumbers => Math.Round,
		SourceThatChangesEveryValue.IntViewModel or SourceThatChangesEveryValue.IntViewModelThatRaisesOnlyForChanges => value => (int)Math.Round(value, MidpointRounding.ToEven),
		SourceThatChangesEveryValue.ViewModelThatClampsAndIgnoresUnchangedValues => value => ClampingViewModel.Clamp(property, originalValue, value),
		SourceThatChangesEveryValue.ConverterThatRoundsToHundredths => value => HundredthsConverter.Round(property, value),
		_ => value => value
	};

	static Func<double> SetUp(Label target, BindableProperty property, SourceThatChangesEveryValue sourceThatChangesEveryValue, Setup setup, double originalValue, NestedWriteLog nestedWriteLog)
	{
		if (setup is Setup.LocalValueSetBeforeTheBinding)
		{
			target.SetValue(property, originalValue);
		}

		if (setup is Setup.VisualStateEnteredBetweenFrames)
		{
			var selected = new VisualState { Name = MatrixValues.StateEnteredByTheExternalWrite };
			selected.Setters.Add(new Setter { Property = property, Value = GetAFixedValueOf(sourceThatChangesEveryValue, property, MatrixValues.GetEnteredStateValue(property)) });
			VisualStateManager.SetVisualStateGroups(target, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, selected } }]);
			VisualStateManager.GoToState(target, MatrixValues.NormalState);
		}

		Func<double> readSource;

		switch (sourceThatChangesEveryValue)
		{
			case SourceThatChangesEveryValue.ConverterThatRoundsToWholeNumbers:
				var roundingSource = new MatrixBindingSource { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new LoggingConverter(Math.Round, nestedWriteLog), source: roundingSource));
				readSource = () => roundingSource.Value;
				break;

			// .NET MAUI converts the double to an int the same way, rounding a midpoint to even
			case SourceThatChangesEveryValue.IntViewModel:
				var intViewModel = new IntViewModel { Value = (int)originalValue };
				target.SetBinding(property, new Binding(nameof(IntViewModel.Value), BindingMode.TwoWay, new LoggingConverter(value => Math.Round(value, MidpointRounding.ToEven), nestedWriteLog, value => (int)value), source: intViewModel));
				readSource = () => intViewModel.Value;
				break;

			case SourceThatChangesEveryValue.IntViewModelThatRaisesOnlyForChanges:
				var changeOnlyViewModel = new IntViewModelThatRaisesOnlyForChanges(nestedWriteLog) { Value = (int)originalValue };
				target.SetBinding(property, new Binding(nameof(IntViewModelThatRaisesOnlyForChanges.Value), BindingMode.TwoWay, new ConverterThatHandsThePushedValueOver(changeOnlyViewModel), source: changeOnlyViewModel));
				readSource = () => changeOnlyViewModel.Value;
				break;

			case SourceThatChangesEveryValue.ViewModelThatClampsAndIgnoresUnchangedValues:
				var clampingViewModel = new ClampingViewModel(property, originalValue, nestedWriteLog) { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(ClampingViewModel.Value), BindingMode.TwoWay, source: clampingViewModel));
				readSource = () => clampingViewModel.Value;
				break;

			case SourceThatChangesEveryValue.ConverterThatRoundsToHundredths:
				var hundredthsSource = new MatrixBindingSource { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new LoggingConverter(value => HundredthsConverter.Round(property, value), nestedWriteLog), source: hundredthsSource));
				readSource = () => hundredthsSource.Value;
				break;

			default:
				var plainSource = new MatrixBindingSource { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, source: plainSource));
				readSource = () => plainSource.Value;
				break;
		}

		if (setup is Setup.LocalValueSetAfterTheBinding)
		{
			target.SetValue(property, originalValue);
		}

		return readSource;
	}

	static void WriteAsTheExternalWrite(Label target, BindableProperty property, Setup setup)
	{
		if (setup is Setup.VisualStateEnteredBetweenFrames)
		{
			VisualStateManager.GoToState(target, MatrixValues.StateEnteredByTheExternalWrite);
		}
		else
		{
			target.SetValue(property, MatrixValues.GetExternalWritesValue(property, MatrixValues.GetLocalStartValue(property)));
		}
	}

	static TheoryData<string, SourceThatChangesEveryValue, Setup, Ending, string> BuildSourceRows()
	{
		var rows = new TheoryData<string, SourceThatChangesEveryValue, Setup, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var sourceThatChangesEveryValue in Enum.GetValues<SourceThatChangesEveryValue>())
			{
				foreach (var setup in Enum.GetValues<Setup>())
				{
					foreach (var ending in Enum.GetValues<Ending>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), sourceThatChangesEveryValue, setup, ending, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, HandlerEnding, string> BuildHandlerRows()
	{
		var rows = new TheoryData<string, HandlerEnding, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var ending in Enum.GetValues<HandlerEnding>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), ending, timing.ToString());
				}
			}
		}

		return rows;
	}

	static TheoryData<string, WriteBetweenFrames, HandlerEnding, string> BuildHandlerThatAlsoWritesUnchangedValuesRows()
	{
		var rows = new TheoryData<string, WriteBetweenFrames, HandlerEnding, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var writeBetweenFrames in Enum.GetValues<WriteBetweenFrames>())
			{
				foreach (var ending in Enum.GetValues<HandlerEnding>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), writeBetweenFrames, ending, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, FrameHandler, PlainTwoWayStart, HandlerEnding, string> BuildHandlerUnderAPlainTwoWayBindingRows()
	{
		var rows = new TheoryData<string, FrameHandler, PlainTwoWayStart, HandlerEnding, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var frameHandler in Enum.GetValues<FrameHandler>())
			{
				foreach (var start in Enum.GetValues<PlainTwoWayStart>())
				{
					foreach (var ending in Enum.GetValues<HandlerEnding>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), frameHandler, start, ending, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, FrameHandler, PlainTwoWayStart, NestedRun, NestedRunEnding, string> BuildHandlerUnderAPlainTwoWayBindingWithANestedRunRows()
	{
		var rows = new TheoryData<string, FrameHandler, PlainTwoWayStart, NestedRun, NestedRunEnding, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var frameHandler in new[] { FrameHandler.ClampsFrames, FrameHandler.RoundsFramesThatLeaveTheGrid })
			{
				foreach (var start in new[] { PlainTwoWayStart.SourceRaisesOnEverySetOverALocalValue, PlainTwoWayStart.SourceIgnoresEqualValuesOverALocalValue })
				{
					foreach (var nestedRun in Enum.GetValues<NestedRun>())
					{
						foreach (var ending in Enum.GetValues<NestedRunEnding>())
						{
							foreach (var timing in Enum.GetValues<TickerTiming>())
							{
								rows.Add(animation.ToString(), frameHandler, start, nestedRun, ending, timing.ToString());
							}
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, SourceThatChangesEveryValue, LowerValue, OtherWriteInsideAFrame, int, Ending, string> BuildOtherWriteInsideAFrameRows()
	{
		var rows = new TheoryData<string, SourceThatChangesEveryValue, LowerValue, OtherWriteInsideAFrame, int, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var sourceThatChangesEveryValue in new[] { SourceThatChangesEveryValue.ConverterThatRoundsToWholeNumbers, SourceThatChangesEveryValue.IntViewModel, SourceThatChangesEveryValue.IntViewModelThatRaisesOnlyForChanges, SourceThatChangesEveryValue.PlainSource })
			{
				foreach (var lowerValue in Enum.GetValues<LowerValue>())
				{
					foreach (var otherWrite in Enum.GetValues<OtherWriteInsideAFrame>())
					{
						foreach (var frame in new[] { 3, 6 })
						{
							foreach (var ending in Enum.GetValues<Ending>())
							{
								foreach (var timing in Enum.GetValues<TickerTiming>())
								{
									rows.Add(animation.ToString(), sourceThatChangesEveryValue, lowerValue, otherWrite, frame, ending, timing.ToString());
								}
							}
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, SourceThatChangesEveryValue, LowerValue, Ending, string> BuildRemovedBindingRows()
	{
		var rows = new TheoryData<string, SourceThatChangesEveryValue, LowerValue, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var sourceThatChangesEveryValue in new[] { SourceThatChangesEveryValue.ConverterThatRoundsToWholeNumbers, SourceThatChangesEveryValue.IntViewModel, SourceThatChangesEveryValue.IntViewModelThatRaisesOnlyForChanges })
			{
				foreach (var lowerValue in Enum.GetValues<LowerValue>())
				{
					foreach (var ending in Enum.GetValues<Ending>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), sourceThatChangesEveryValue, lowerValue, ending, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, SourceThatChangesEveryValue, string> BuildRunStartedInsideAFrameRows()
	{
		var rows = new TheoryData<string, SourceThatChangesEveryValue, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var sourceThatChangesEveryValue in new[] { SourceThatChangesEveryValue.ConverterThatRoundsToWholeNumbers, SourceThatChangesEveryValue.IntViewModel })
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), sourceThatChangesEveryValue, timing.ToString());
				}
			}
		}

		return rows;
	}

	static TheoryData<string, SourceThatChangesEveryValue, string> BuildCancelledAfterTheFirstChangedValueRows()
	{
		var rows = new TheoryData<string, SourceThatChangesEveryValue, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var sourceThatChangesEveryValue in new[] { SourceThatChangesEveryValue.ConverterThatRoundsToWholeNumbers, SourceThatChangesEveryValue.ConverterThatRoundsToHundredths, SourceThatChangesEveryValue.IntViewModel })
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), sourceThatChangesEveryValue, timing.ToString());
				}
			}
		}

		return rows;
	}

	static TheoryData<string, SourceThatChangesEveryValue, StopAfterTheFirstChangedValue, string> BuildStoppedAfterTheFirstChangedValueRows()
	{
		var rows = new TheoryData<string, SourceThatChangesEveryValue, StopAfterTheFirstChangedValue, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			var isAFadeScaleOrRotateAnimation = MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.FadeScaleOrRotate;
			var primaryProperty = MatrixAnimations.GetPrimaryProperty(animation);
			var hasARunOfItsOtherProperty = MatrixAnimations.GetAnimationsSharingAnotherAnimatedProperty(animation).Any(candidate => !MatrixAnimations.GetAnimatedProperties(candidate).Contains(primaryProperty));

			foreach (var stop in Enum.GetValues<StopAfterTheFirstChangedValue>())
			{
				var isTheStopPossible = stop switch
				{
					StopAfterTheFirstChangedValue.StoppedByCancelAnimations => isAFadeScaleOrRotateAnimation,
					StopAfterTheFirstChangedValue.ReplacedByAKeyframeAnimationThatAnimatesNoneOfItsProperties => !isAFadeScaleOrRotateAnimation,
					StopAfterTheFirstChangedValue.ReplacedByARunOfItsOtherProperty => hasARunOfItsOtherProperty,
					StopAfterTheFirstChangedValue.ReplacedByAnotherAnimationOfThePrimaryProperty => MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation).Count > 0,
					_ => true
				};

				if (!isTheStopPossible)
				{
					continue;
				}

				foreach (var sourceThatChangesEveryValue in new[] { SourceThatChangesEveryValue.ConverterThatRoundsToWholeNumbers, SourceThatChangesEveryValue.ConverterThatRoundsToHundredths, SourceThatChangesEveryValue.IntViewModel })
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), sourceThatChangesEveryValue, stop, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	readonly record struct FrameHandlerRun(double EndValue, double SourceAtTheEnd, int NestedWrites, bool IsInSyncAtTheEnd, bool IsInSyncAfterALaterStyle, string Description);

	// Stores hundredths of a unit, or whole degrees and units for rotations and translations, as a slider bound to a view model often does
	static class HundredthsConverter
	{
		public static double Round(BindableProperty property, double value) => MatrixValues.GetGridStep(property) < 0.5 ? Math.Round(value, 2) : Math.Round(value);
	}

	sealed class IntViewModel : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public int Value
		{
			get;
			set
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}

	// The value the source gave back for each value the run's frames pushed into it, with none when it raised no PropertyChanged
	sealed class NestedWriteLog(Func<bool> isAFrameFiring)
	{
		readonly List<(double Pushed, double? NestedValue)> nestedWrites = [];

		public bool HasChangedTwoValuesInARow => nestedWrites.Zip(nestedWrites.Skip(1)).Any(pair => IsAnotherValue(pair.First) && IsAnotherValue(pair.Second));

		public int NestedWritesOfAnotherValueInARow { get; private set; }

		public double? LastNestedValueOfAnotherValue { get; private set; }

		public void Record(double pushed, double? nestedValue)
		{
			if (!isAFrameFiring())
			{
				return;
			}

			nestedWrites.Add((pushed, nestedValue));

			if (IsAnotherValue((pushed, nestedValue)))
			{
				NestedWritesOfAnotherValueInARow++;
				LastNestedValueOfAnotherValue = nestedValue;
			}
			else
			{
				NestedWritesOfAnotherValueInARow = 0;
			}
		}

		static bool IsAnotherValue((double Pushed, double? NestedValue) nestedWrite) => nestedWrite.NestedValue is double nestedValue && !MatrixValues.AreEqualUpToRoundOff(nestedValue, nestedWrite.Pushed);
	}

	// What a handler that writes every value saw: the Toolkit tells it from a TwoWay binding's write-back only by a frame it left unchanged between two of its nested writes,
	// whose equal write the change of the next nested write finds under the run's write, and an app's write outside the runs' writes starts that over (AnimationWriteContract.md L11)
	sealed class HandlerLog
	{
		int nestedWritesInARow;
		double? lastWrite;
		bool hasLeftAFrameUnchangedSinceTheLastNestedWrite;
		bool hasANestedWriteSinceTheLastWriteOutsideTheRunsWrites;

		public int NestedWrites { get; private set; }

		public bool HasChangedTwoFramesInARow { get; private set; }

		public bool HasLeftAFrameUnchangedBetweenTwoNestedWrites { get; private set; }

		public double? LastChangedValueSinceTheLastWriteOutsideTheRunsWrites { get; private set; }

		public double? ValueLeftByTheLastOtherWrite { get; private set; }

		public void Record(double value, double nestedWrite)
		{
			if (nestedWrite != value)
			{
				NestedWrites++;
				HasChangedTwoFramesInARow |= ++nestedWritesInARow >= 2;
				HasLeftAFrameUnchangedBetweenTwoNestedWrites |= hasLeftAFrameUnchangedSinceTheLastNestedWrite && hasANestedWriteSinceTheLastWriteOutsideTheRunsWrites;
				hasLeftAFrameUnchangedSinceTheLastNestedWrite = false;
				hasANestedWriteSinceTheLastWriteOutsideTheRunsWrites = true;
				LastChangedValueSinceTheLastWriteOutsideTheRunsWrites = nestedWrite;
				ValueLeftByTheLastOtherWrite = nestedWrite;
			}
			else if (value != lastWrite)
			{
				nestedWritesInARow = 0;
				hasLeftAFrameUnchangedSinceTheLastNestedWrite = true;
			}

			lastWrite = nestedWrite;
		}

		public void RecordAnExternalWrite(double value)
		{
			lastWrite = value;
			hasLeftAFrameUnchangedSinceTheLastNestedWrite = false;
			hasANestedWriteSinceTheLastWriteOutsideTheRunsWrites = false;
			LastChangedValueSinceTheLastWriteOutsideTheRunsWrites = null;
			ValueLeftByTheLastOtherWrite = value;
		}

		public override string ToString() => FormattableString.Invariant(
			$"handler: nested writes {NestedWrites}, two in a row {HasChangedTwoFramesInARow}, left a frame unchanged between two nested writes {HasLeftAFrameUnchangedBetweenTwoNestedWrites}, last changed value {LastChangedValueSinceTheLastWriteOutsideTheRunsWrites}, last other write {ValueLeftByTheLastOtherWrite}");
	}

	// The source raises PropertyChanged for every value it is given, so it gives each one back as the value it converts it to
	sealed class LoggingConverter(Func<double, double> convertBack, NestedWriteLog nestedWriteLog, Func<double, object>? toTheSourcesType = null) : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int number ? (double)number : value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			if (value is not double number)
			{
				return value;
			}

			var nestedWrite = convertBack(number);
			nestedWriteLog.Record(number, nestedWrite);

			return toTheSourcesType is null ? nestedWrite : toTheSourcesType(nestedWrite);
		}
	}

	// An ObservableObject's SetProperty raises PropertyChanged only for a change, so the source gives back only a value that moves its whole number
	sealed class IntViewModelThatRaisesOnlyForChanges(NestedWriteLog nestedWriteLog) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public double ValueThatTheViewPushed { get; set; } = double.NaN;

		public int Value
		{
			get;
			set
			{
				if (value == field)
				{
					nestedWriteLog.Record(ValueThatTheViewPushed, null);
					return;
				}

				field = value;
				nestedWriteLog.Record(ValueThatTheViewPushed, value);
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}

	// .NET MAUI converts the double to an int the same way, rounding a midpoint to even
	sealed class ConverterThatHandsThePushedValueOver(IntViewModelThatRaisesOnlyForChanges viewModel) : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int number ? (double)number : value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			if (value is not double number)
			{
				return value;
			}

			viewModel.ValueThatTheViewPushed = number;
			return (int)Math.Round(number, MidpointRounding.ToEven);
		}
	}

	// A view model that keeps its value within limits, as a zoom level or an offset often is, and ignores a value that leaves it unchanged
	sealed class ClampingViewModel(BindableProperty property, double originalValue, NestedWriteLog nestedWriteLog) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public double Value
		{
			get;
			set
			{
				var clampedValue = Clamp(property, originalValue, value);

				if (clampedValue.Equals(field))
				{
					nestedWriteLog.Record(value, null);
					return;
				}

				field = clampedValue;
				nestedWriteLog.Record(value, clampedValue);
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}

		// Wide enough for the external write's value and narrower than the run's frames on the other side
		public static double Clamp(BindableProperty property, double originalValue, double value)
		{
			var span = Math.Abs(MatrixValues.GetExternalWritesValue(property, MatrixValues.GetLocalStartValue(property)) - originalValue) + 1;

			return Math.Clamp(value, originalValue - span, originalValue + (span / 4));
		}
	}
}