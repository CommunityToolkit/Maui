using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A TwoWay binding whose source converts each value, or a handler that answers each frame, answers every changed value with another value. The run then ends with an end
// write of the value from before those answers, and whatever answers that end write is the end (AnimationWriteContract.md, Other writer)
public class WriterThatAnswersEveryValueTests : BaseAnimationTest
{
	const int frameOfTheOtherWrite = 3;
	const int frameOfTheCancellation = 7;
	const int frameOfTheRemoval = 4;
	const int frameOfTheRunStartedInsideAFrame = 7;
	const int frameOfTheNestedRunsStart = 3;
	const int framesBeforeTheNestedRunIsCancelled = 7;

	public enum AnsweringSource
	{
		ConverterThatRoundsToWholeNumbers,
		IntViewModel,
		ViewModelThatClampsAndIgnoresUnchangedValues,
		ConverterThatRoundsToHundredths,
		IntViewModelThatRaisesOnlyForChanges,
		PlainSource,
	}

	public enum StopAfterTheFirstAnswer
	{
		StoppedByCancelAnimations,
		ReplacedByASeekerThatAnimatesNoneOfItsProperties,
		TakenOverByARunOfItsOtherProperty,
		TakenOverByTheSameAnimation,
		TakenOverByAnotherAnimationOfThePrimaryProperty,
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
		SnapsFramesThatLeaveTheGrid,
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

	public static TheoryData<string, AnsweringSource, Setup, Ending, string> SourceRows { get; } = BuildSourceRows();

	public static TheoryData<string, HandlerEnding, string> HandlerRows { get; } = BuildHandlerRows();

	public static TheoryData<string, WriteBetweenFrames, HandlerEnding, string> HandlerThatAlsoWritesUnchangedValuesRows { get; } = BuildHandlerThatAlsoWritesUnchangedValuesRows();

	public static TheoryData<string, FrameHandler, PlainTwoWayStart, HandlerEnding, string> HandlerUnderAPlainTwoWayBindingRows { get; } = BuildHandlerUnderAPlainTwoWayBindingRows();

	public static TheoryData<string, FrameHandler, PlainTwoWayStart, NestedRun, NestedRunEnding, string> HandlerUnderAPlainTwoWayBindingWithANestedRunRows { get; } = BuildHandlerUnderAPlainTwoWayBindingWithANestedRunRows();

	public static TheoryData<string, AnsweringSource, LowerValue, OtherWriteInsideAFrame, int, Ending, string> OtherWriteInsideAFrameRows { get; } = BuildOtherWriteInsideAFrameRows();

	public static TheoryData<string, AnsweringSource, LowerValue, Ending, string> RemovedBindingRows { get; } = BuildRemovedBindingRows();

	public static TheoryData<string, AnsweringSource, string> RunStartedInsideAFrameRows { get; } = BuildRunStartedInsideAFrameRows();

	public static TheoryData<string, AnsweringSource, string> CancelledAfterTheFirstAnswerRows { get; } = BuildCancelledAfterTheFirstAnswerRows();

	public static TheoryData<string, AnsweringSource, StopAfterTheFirstAnswer, string> StoppedAfterTheFirstAnswerRows { get; } = BuildStoppedAfterTheFirstAnswerRows();

	[Theory]
	[MemberData(nameof(SourceRows))]
	public void Animate_TwoWayBindingWhoseSourceAnswersEveryValue_EndsAtItsAnswerToTheValueFromBeforeItsAnswers(string animationName, AnsweringSource answeringSource, Setup setup, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var shadow = new Label();
		var originalValue = GetAFixedValueOf(answeringSource, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(answeringSource, property, originalValue);
		var shadowsLastNotifiedValue = double.NaN;
		shadow.PropertyChanged += (_, e) => shadowsLastNotifiedValue = e.PropertyName == property.PropertyName ? (double)shadow.GetValue(property) : shadowsLastNotifiedValue;

		var answersToTheRunsFrames = new AnswerLog(() => rig.IsFiringAFrame);
		var readSource = SetUp(view, property, answeringSource, setup, originalValue, answersToTheRunsFrames);
		var readShadowsSource = SetUp(shadow, property, answeringSource, setup, originalValue, new AnswerLog(() => false));
		shadowsLastNotifiedValue = (double)shadow.GetValue(property);
		var valueBeforeTheAnswers = rig.GetValue(property);
		var hasTheOtherWriterWritten = setup is Setup.LocalValueSetBeforeTheBinding or Setup.LocalValueSetAfterTheBinding;

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (runTask.IsCompleted)
			{
				return;
			}

			// A source that rounds to whole numbers holds a scale or an opacity at its original value between frames, so the other writer does not wait for a change
			if (!hasTheOtherWriterWritten && rig.FrameCount >= frameOfTheOtherWrite)
			{
				hasTheOtherWriterWritten = true;
				WriteAsTheOtherWriter(view, property, setup);
				WriteAsTheOtherWriter(shadow, property, setup);
				rig.RunPostedWork();
				valueBeforeTheAnswers = rig.GetValue(property);
			}

			if (ending is Ending.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var doesTheSourceAnswerEveryValue = answersToTheRunsFrames.HasAnsweredTwoChangedValuesInARowWithAnotherValue;
		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {answeringSource}, {setup}, {ending}: original {originalValue}, value before the answers {valueBeforeTheAnswers}, answers every value {doesTheSourceAnswerEveryValue}, {rig.DescribeSync(property)}, source {readSource()} (shadow {shadow.GetValue(property)}, its source {readShadowsSource()}), {runTask.Status}");
		Assert.True(hasTheOtherWriterWritten, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);

		if (doesTheSourceAnswerEveryValue)
		{
			Assert.True(endValue.Equals(convertBack(valueBeforeTheAnswers)), "the run ends at the answer to the value from before the answers: " + description);
		}

		var laterStyleValue = MatrixValues.GetLaterStyleValue(property);
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		shadow.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		rig.RunPostedWork();

		// .NET MAUI shows the same value without a PropertyChanged without any run when the binding's answer ranks above the app's or the VisualState's value (M3)
		var hasTheShadowTheSameDesync = (double)shadow.GetValue(property) != shadowsLastNotifiedValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetLastNotifiedValue(property) == shadowsLastNotifiedValue;

		// Limit L10: an answer that the next changed value does not repeat counts as a one-time answer, which the run ends at, and the binding keeps it above the value under it
		var hasTheLimitL10Shape = !doesTheSourceAnswerEveryValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheShadowTheSameDesync || hasTheLimitL10Shape, "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// A handler that answers every value, also with the value the frame already holds, answers the run's end write too
	[Theory]
	[MemberData(nameof(HandlerRows))]
	public void Animate_HandlerThatAnswersEveryValue_EndsAtItsAnswerToTheOriginalValue(string animationName, HandlerEnding ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var gridStep = MatrixValues.GetGridStep(property);
		var answers = 0;
		using var cancellation = new CancellationTokenSource();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			answers++;
			view.SetValue(property, SnapToTheGrid(rig.GetValue(property), gridStep));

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

		var description = FormattableString.Invariant($"{animation}, {ending}: original {originalValue}, grid {gridStep}, answers {answers}, {rig.DescribeSync(property)}, {runTask.Status}");
		Assert.True(answers > 2, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.GetValue(property).Equals(SnapToTheGrid(originalValue, gridStep)), "the run ends at the handler's answer to the original value: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// Limit L11: such a handler's equal answer to an end write on its grid looks like a TwoWay binding's write-back of the run's value, so until it left a frame unchanged
	// between two answers the run ends at its last answer that changed the value, as under a handler that writes only changed values. The handler's own log tells which shape applies
	[Theory]
	[MemberData(nameof(HandlerThatAlsoWritesUnchangedValuesRows))]
	public void Animate_HandlerThatAlsoWritesTheValuesItLeavesUnchanged_EndsAtItsLastChangedAnswerUntilItLeftAFrameUnchanged(string animationName, WriteBetweenFrames writeBetweenFrames, HandlerEnding ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var gridStep = MatrixValues.GetGridStep(property);
		var originalValue = SnapToTheGrid(MatrixValues.GetLocalStartValue(property), gridStep);
		var appsValue = SnapToTheGrid(MatrixValues.GetOtherWritersValue(property, originalValue), gridStep);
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
			var snappedValue = SnapToTheGrid(value, gridStep);

			if (!isTheAppWriting)
			{
				log.Record(value, snappedValue);
			}

			view.SetValue(property, snappedValue);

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
				log.RecordAnotherWritersWrite(appsValue);
			}

			if (ending is HandlerEnding.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var valueFromBeforeTheAnswers = hasTheAppWritten ? appsValue : originalValue;
		var expectedEnd = !log.HasAnsweredTwoChangedValuesInARow ? log.ValueLeftByTheLastOtherWrite ?? originalValue
			: log.HasLeftAFrameUnchangedBetweenTwoAnswers ? valueFromBeforeTheAnswers
			: log.LastChangedAnswerSinceTheLastWriteOutsideTheRunsWrites ?? valueFromBeforeTheAnswers;
		var description = FormattableString.Invariant($"{animation}, {writeBetweenFrames}, {ending}: original {originalValue}, grid {gridStep}, app wrote {hasTheAppWritten} ({appsValue}), {log}, expected {expectedEnd}, {rig.DescribeSync(property)}, {runTask.Status}");
		Assert.True(log.Answers > 2, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(rig.GetValue(property).Equals(expectedEnd), "the end the handler's log names: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// A plain TwoWay binding writes the handler's local answers back exactly, never its own, so the run ends where it ends without the binding: a write-back
	// of the run's own value is not another writer's (AnimationWriteContract.md, Other writer)
	[Theory]
	[MemberData(nameof(HandlerUnderAPlainTwoWayBindingRows))]
	public void Animate_HandlerThatClampsOrSnapsFramesUnderAPlainTwoWayBinding_EndsWhereItEndsWithoutTheBinding(string animationName, FrameHandler frameHandler, PlainTwoWayStart start, HandlerEnding ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);

		var withoutTheBinding = PlayUnderAFrameHandler(animation, property, frameHandler, start, hasTheBinding: false, ending, timing);
		var withTheBinding = PlayUnderAFrameHandler(animation, property, frameHandler, start, hasTheBinding: true, ending, timing);

		var description = $"{animation}, {frameHandler}, {start}, {ending}: with the binding {withTheBinding.Description}; without it {withoutTheBinding.Description}";
		Assert.True(withTheBinding.Answers > 1, description);
		Assert.True(withoutTheBinding.IsInSyncAtTheEnd && withoutTheBinding.IsInSyncAfterALaterStyle, "without the binding, P0-a: " + description);
		Assert.True(withTheBinding.IsInSyncAtTheEnd, "P0-a at the end: " + description);
		Assert.True(withTheBinding.SourceAtTheEnd.Equals(withTheBinding.EndValue), "P0-b at the end: " + description);
		Assert.True(withTheBinding.EndValue.Equals(withoutTheBinding.EndValue), "the run ends where it ends without the binding: " + description);
		Assert.True(withTheBinding.IsInSyncAfterALaterStyle, "P0-a after a later Style: " + description);
	}

	// The binding writes back the write in which the app starts a run, and on Android's ticker that run's first frame lands in the same drain right after the write-back's
	// new box; the run's own frame is never a handler's answer, so the handler's answers keep their rank and the run ends where it ends without the binding (AnimationWriteContract.md, Other writer)
	[Theory]
	[MemberData(nameof(HandlerUnderAPlainTwoWayBindingWithANestedRunRows))]
	public void Animate_HandlerThatClampsOrSnapsFramesUnderAPlainTwoWayBindingWithARunStartedInsideAWrite_EndsWhereItEndsWithoutTheBinding(string animationName, FrameHandler frameHandler, PlainTwoWayStart start, NestedRun nestedRun, NestedRunEnding ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);

		var withoutTheBinding = PlayUnderAFrameHandlerWithANestedRun(animation, property, frameHandler, start, nestedRun, ending, hasTheBinding: false, timing);
		var withTheBinding = PlayUnderAFrameHandlerWithANestedRun(animation, property, frameHandler, start, nestedRun, ending, hasTheBinding: true, timing);

		var description = $"{animation}, {frameHandler}, {start}, {nestedRun}, {ending}: with the binding {withTheBinding.Run.Description}; without it {withoutTheBinding.Run.Description}";
		Assert.True(withTheBinding.HasTheNestedRunStarted && withoutTheBinding.HasTheNestedRunStarted, "the nested run started: " + description);
		Assert.True(withTheBinding.Run.Answers > 1, description);
		Assert.True(withoutTheBinding.Run.IsInSyncAtTheEnd && withoutTheBinding.Run.IsInSyncAfterALaterStyle, "without the binding, P0-a: " + description);
		Assert.True(withTheBinding.Run.IsInSyncAtTheEnd, "P0-a at the end: " + description);
		Assert.True(withTheBinding.Run.SourceAtTheEnd.Equals(withTheBinding.Run.EndValue), "P0-b at the end: " + description);
		Assert.True(withTheBinding.Run.IsInSyncAfterALaterStyle, "P0-a after a later Style: " + description);
		Assert.True(withTheBinding.Run.EndValue.Equals(withoutTheBinding.Run.EndValue), "the chain ends where it ends without the binding: " + description);
	}

	// The binding answers each of the runs' writes once, first in the drain, and never writes its own answer back, so another writer's write inside a frame,
	// after it or as the frame's only answer, stays in charge: the run ends at that writer's value (AnimationWriteContract.md, Other writer)
	[Theory]
	[MemberData(nameof(OtherWriteInsideAFrameRows))]
	public void Animate_TwoWayBindingWhoseSourceAnswersEveryValueWithAnotherWriteInsideAFrame_EndsAtTheOtherWritersValueInSync(string animationName, AnsweringSource answeringSource, LowerValue lowerValue, OtherWriteInsideAFrame otherWrite, int frameOfTheWrite, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var shadow = new Label();
		var originalValue = GetAFixedValueOf(answeringSource, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(answeringSource, property, originalValue);
		var shadowsLastNotifiedValue = double.NaN;
		shadow.PropertyChanged += (_, e) => shadowsLastNotifiedValue = e.PropertyName == property.PropertyName ? (double)shadow.GetValue(property) : shadowsLastNotifiedValue;

		var isTheOtherWriterWriting = false;
		var answersToTheRunsFrames = new AnswerLog(() => rig.IsFiringAFrame && !isTheOtherWriterWriting);
		var setup = lowerValue is LowerValue.LocalValueSetBeforeTheBinding ? Setup.LocalValueSetBeforeTheBinding : Setup.LocalValueSetAfterTheBinding;
		var readSource = SetUp(view, property, answeringSource, setup, originalValue, answersToTheRunsFrames);
		var readShadowsSource = SetUp(shadow, property, answeringSource, setup, originalValue, new AnswerLog(() => false));

		if (otherWrite is OtherWriteInsideAFrame.VisualStateEntered)
		{
			AddTheStateTheWriterEnters(view, property, answeringSource);
			AddTheStateTheWriterEnters(shadow, property, answeringSource);
		}

		shadowsLastNotifiedValue = (double)shadow.GetValue(property);
		var hasTheOtherWriterWritten = false;
		var hadTheSourceAnsweredTwoChangedValuesInARowBeforeTheWrite = false;
		var valueTheOtherWriterLeft = double.NaN;

		// Subscribed before Animate, as an app's handler usually is, so it runs before the Toolkit's
		view.PropertyChanged += (_, e) =>
		{
			if (hasTheOtherWriterWritten || e.PropertyName != property.PropertyName || !rig.IsFiringAFrame || rig.FrameCount < frameOfTheWrite)
			{
				return;
			}

			hasTheOtherWriterWritten = true;
			hadTheSourceAnsweredTwoChangedValuesInARowBeforeTheWrite = answersToTheRunsFrames.HasAnsweredTwoChangedValuesInARowWithAnotherValue;
			isTheOtherWriterWriting = true;
			WriteInsideAFrame(view, property, otherWrite);
			isTheOtherWriterWriting = false;
			WriteInsideAFrame(shadow, property, otherWrite);
			valueTheOtherWriterLeft = otherWrite switch
			{
				OtherWriteInsideAFrame.AppWritesALocalValue => MatrixValues.GetOtherWritersValue(property, MatrixValues.GetLocalStartValue(property)),
				OtherWriteInsideAFrame.VisualStateEntered => GetAFixedValueOf(answeringSource, property, MatrixValues.GetEnteredStateValue(property)),
				_ => (double)shadow.GetValue(property)
			};
		};

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			// Tada holds its scale for a few frames, so its frame 6 can raise no PropertyChanged
			if (ending is Ending.TokenCancelledBetweenFrames && hasTheOtherWriterWritten && !runTask.IsCompleted && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var doesTheSourceAnswerEveryValue = answersToTheRunsFrames.HasAnsweredTwoChangedValuesInARowWithAnotherValue;
		var endValue = rig.GetValue(property);
		var shadowsValue = (double)shadow.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {answeringSource}, {lowerValue}, {otherWrite} inside frame {frameOfTheWrite}'s PropertyChanged ({valueTheOtherWriterLeft}), {ending}: original {originalValue}, answers every value {doesTheSourceAnswerEveryValue} (before the write {hadTheSourceAnsweredTwoChangedValuesInARowBeforeTheWrite}), {rig.DescribeSync(property)}, source {readSource()} (shadow {shadowsValue}, its source {readShadowsSource()}), {runTask.Status}");
		Assert.True(hasTheOtherWriterWritten, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);

		// A source that raises PropertyChanged only for a change already holds the other writer's value, as it converted it, so it leaves the end write of that value unanswered
		var isTheOtherWritersValueAnEndThatTheSourceLeftUnanswered = answeringSource is AnsweringSource.IntViewModelThatRaisesOnlyForChanges && endValue.Equals(valueTheOtherWriterLeft);

		if (doesTheSourceAnswerEveryValue)
		{
			Assert.True(endValue.Equals(shadowsValue) || isTheOtherWritersValueAnEndThatTheSourceLeftUnanswered, "the run ends at the other writer's value, as the binding answered it: " + description);
		}

		var laterStyleValue = MatrixValues.GetLaterStyleValue(property);
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		shadow.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = laterStyleValue } } };
		rig.RunPostedWork();

		// .NET MAUI shows the same value without a PropertyChanged without any run when the binding's answer ranks above the value under it (M3)
		var hasTheShadowTheSameDesync = (double)shadow.GetValue(property) != shadowsLastNotifiedValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetLastNotifiedValue(property) == shadowsLastNotifiedValue;
		var hasTheLimitL10Shape = !doesTheSourceAnswerEveryValue && rig.GetValue(property) == (double)shadow.GetValue(property) && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheShadowTheSameDesync || hasTheLimitL10Shape, "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// A binding's answers rank at the handler's specificity, so none of them stays under the end write: once the binding is removed, which writes nothing,
	// the unanswered end write is the end (AnimationWriteContract.md, Other writer)
	[Theory]
	[MemberData(nameof(RemovedBindingRows))]
	public void Animate_TwoWayBindingRemovedAfterItAnsweredEveryValue_EndsAtTheOriginalValueInSync(string animationName, AnsweringSource answeringSource, LowerValue lowerValue, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = GetAFixedValueOf(answeringSource, property, MatrixValues.GetLocalStartValue(property));
		var answersToTheRunsFrames = new AnswerLog(() => rig.IsFiringAFrame);
		var setup = lowerValue is LowerValue.LocalValueSetBeforeTheBinding ? Setup.LocalValueSetBeforeTheBinding : Setup.LocalValueSetAfterTheBinding;
		SetUp(view, property, answeringSource, setup, originalValue, answersToTheRunsFrames);
		var hasTheBindingBeenRemoved = false;
		var didTheSourceAnswerTwoChangedValuesInARowBeforeTheRemoval = false;

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (!hasTheBindingBeenRemoved && !runTask.IsCompleted && rig.FrameCount >= frameOfTheRemoval)
			{
				hasTheBindingBeenRemoved = true;
				didTheSourceAnswerTwoChangedValuesInARowBeforeTheRemoval = answersToTheRunsFrames.HasAnsweredTwoChangedValuesInARowWithAnotherValue;
				view.RemoveBinding(property);
			}

			if (ending is Ending.TokenCancelledBetweenFrames && !runTask.IsCompleted && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {answeringSource}, {lowerValue}, {ending}: original {originalValue}, answered every value before the removal {didTheSourceAnswerTwoChangedValuesInARowBeforeTheRemoval}, {rig.DescribeSync(property)}, {runTask.Status}");
		Assert.True(hasTheBindingBeenRemoved, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);

		if (didTheSourceAnswerTwoChangedValuesInARowBeforeTheRemoval)
		{
			Assert.True(endValue.Equals(originalValue), "the run ends at the original value: " + description);
		}

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();

		// Limit L10: a source that answered only once before its binding was removed is a one-time answerer, whose answer the run ends at
		var hasTheLimitL10Shape = !didTheSourceAnswerTwoChangedValuesInARowBeforeTheRemoval && rig.GetValue(property) == originalValue && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheLimitL10Shape, "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// A run started inside a frame's PropertyChanged writes inside that frame's write, where it can write the value shown twice; the binding answers each of the runs'
	// writes once, after them, so none of its answers counts as another writer's, and the chain ends at its answer to the original value (AnimationWriteContract.md, Other writer)
	[Theory]
	[MemberData(nameof(RunStartedInsideAFrameRows))]
	public void Animate_RunStartedInsideAFramesPropertyChangedUnderASourceThatAnswersEveryValue_EndsAtItsAnswerToTheOriginalValue(string animationName, AnsweringSource answeringSource, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = GetAFixedValueOf(answeringSource, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(answeringSource, property, originalValue);
		var answersToTheRunsFrames = new AnswerLog(() => rig.IsFiringAFrame);
		var readSource = SetUp(view, property, answeringSource, Setup.LocalValueSetBeforeTheBinding, originalValue, answersToTheRunsFrames);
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
		var description = FormattableString.Invariant($"{animation}, {answeringSource}: original {originalValue}, answers every value {answersToTheRunsFrames.HasAnsweredTwoChangedValuesInARowWithAnotherValue}, {rig.DescribeSync(property)}, source {readSource()}, runs {string.Join(", ", runTasks.Select(task => task.Status))}");
		Assert.True(hasStartedTheRunInsideAFrame, description);
		Assert.True(answersToTheRunsFrames.HasAnsweredTwoChangedValuesInARowWithAnotherValue, "the source answered two changed values in a row: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);
		Assert.True(endValue.Equals(convertBack(originalValue)), "the chain ends at the source's answer to the original value: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	// Limit L10, part 2: a run cancelled before the binding answered two changed values in a row with another value ends at its one answer, which the binding keeps
	// above the local value under it, so a later lower write shows that value without a PropertyChanged while the platform view keeps the answer
	[Theory]
	[MemberData(nameof(CancelledAfterTheFirstAnswerRows))]
	public void Animate_TwoWayBindingWhoseSourceRoundsEveryValueCancelledAfterItsFirstAnswer_EndsAtThatAnswerAboveTheLocalValue(string animationName, AnsweringSource answeringSource, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = GetAFixedValueOf(answeringSource, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(answeringSource, property, originalValue);
		var answersToTheRunsFrames = new AnswerLog(() => rig.IsFiringAFrame);
		var readSource = SetUp(view, property, answeringSource, Setup.LocalValueSetAfterTheBinding, originalValue, answersToTheRunsFrames);
		rig.RunPostedWork();

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (!runTask.IsCompleted && !cancellation.IsCancellationRequested && answersToTheRunsFrames.AnswersWithAnotherValueInARow is 1)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {answeringSource}: original {originalValue}, the one answer {answersToTheRunsFrames.LastAnswerWithAnotherValue}, {rig.DescribeSync(property)}, source {readSource()}, {runTask.Status}");
		Assert.Equal(TaskStatus.Canceled, runTask.Status);
		Assert.False(answersToTheRunsFrames.HasAnsweredTwoChangedValuesInARowWithAnotherValue, "the source answered only once before the cancel: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(answersToTheRunsFrames.LastAnswerWithAnotherValue is double oneAnswer && endValue.Equals(oneAnswer), "the run ends at the one answer: " + description);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();

		var descriptionAfterTheStyle = rig.DescribeSync(property) + "; " + description;
		Assert.True(rig.GetValue(property).Equals(originalValue), "after a later Style the view shows the local value under the binding's answer: " + descriptionAfterTheStyle);
		Assert.True(rig.GetPlatformValue(property).Equals(endValue) && rig.GetLastNotifiedValue(property).Equals(endValue), "after a later Style the platform view keeps the answer: " + descriptionAfterTheStyle);
	}

	// Limit L10, part 2, for the other ways to stop a run right after the binding's first answer: an attention seeker, or a To run that CancelAnimations stopped,
	// ends at that one answer; a To run that a run of its property takes over goes on and ends at the binding's answer to the original value
	[Theory]
	[MemberData(nameof(StoppedAfterTheFirstAnswerRows))]
	public void Animate_TwoWayBindingWhoseSourceRoundsEveryValueStoppedAfterItsFirstAnswer_EndsAtTheAnswerThatTheKindOfRunSays(string animationName, AnsweringSource answeringSource, StopAfterTheFirstAnswer stop, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = GetAFixedValueOf(answeringSource, property, MatrixValues.GetLocalStartValue(property));
		var convertBack = GetConvertBack(answeringSource, property, originalValue);
		var answersToTheRunsFrames = new AnswerLog(() => rig.IsFiringAFrame);
		var readSource = SetUp(view, property, answeringSource, Setup.LocalValueSetAfterTheBinding, originalValue, answersToTheRunsFrames);
		rig.RunPostedWork();

		var behavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(animation) };
		if (stop is StopAfterTheFirstAnswer.AnimationBehaviorTriggeredForTheSameAnimation)
		{
			view.Behaviors.Add(behavior);
		}

		var runTasks = new List<Task> { MatrixAnimations.Create(animation).Animate(view, CancellationToken.None) };
		var hasStopped = false;
		double? theOneAnswer = null;
		rig.PumpUntil(() => runTasks.TrueForAll(task => task.IsCompleted) && view.GetTickingAnimationCount() is 0, () =>
		{
			if (hasStopped || runTasks[0].IsCompleted || answersToTheRunsFrames.AnswersWithAnotherValueInARow is not 1)
			{
				return;
			}

			hasStopped = true;
			theOneAnswer = answersToTheRunsFrames.LastAnswerWithAnotherValue;
			StopTheRun(view, behavior, animation, stop, runTasks);
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var doesTheRunGoOn = MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.ToAnimation && stop is StopAfterTheFirstAnswer.TakenOverByTheSameAnimation or StopAfterTheFirstAnswer.TakenOverByAnotherAnimationOfThePrimaryProperty or StopAfterTheFirstAnswer.AnimationBehaviorTriggeredForTheSameAnimation;
		var description = FormattableString.Invariant($"{animation}, {answeringSource}, {stop}: original {originalValue}, the one answer {theOneAnswer}, {rig.DescribeSync(property)}, source {readSource()}, runs {string.Join(", ", runTasks.Select(task => task.Status))}");
		Assert.True(hasStopped, "the run was stopped right after the first answer: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a at the end: " + description);
		Assert.True(readSource().Equals(convertBack(endValue)), "P0-b at the end: " + description);

		if (doesTheRunGoOn)
		{
			Assert.True(endValue.Equals(convertBack(originalValue)), "the run goes on and ends at the source's answer to the original value: " + description);
		}
		else
		{
			Assert.True(theOneAnswer is double oneAnswer && endValue.Equals(oneAnswer), "the run ends at the one answer: " + description);
		}
	}

	static void StopTheRun(VisualElement view, AnimationBehavior behavior, MatrixAnimation animation, StopAfterTheFirstAnswer stop, List<Task> runTasks)
	{
		switch (stop)
		{
			case StopAfterTheFirstAnswer.StoppedByCancelAnimations:
				view.CancelAnimations();
				break;

			case StopAfterTheFirstAnswer.ReplacedByASeekerThatAnimatesNoneOfItsProperties:
				runTasks.Add(MatrixAnimations.Create(animation is MatrixAnimation.Bounce ? MatrixAnimation.Heartbeat : MatrixAnimation.Bounce).Animate(view, CancellationToken.None));
				break;

			case StopAfterTheFirstAnswer.TakenOverByARunOfItsOtherProperty:
				runTasks.Add(MatrixAnimations.Create(MatrixAnimations.GetAnimationsSharingAnotherAnimatedProperty(animation).First(candidate => !MatrixAnimations.GetAnimatedProperties(candidate).Contains(MatrixAnimations.GetPrimaryProperty(animation)))).Animate(view, CancellationToken.None));
				break;

			case StopAfterTheFirstAnswer.TakenOverByTheSameAnimation:
				runTasks.Add(MatrixAnimations.Create(animation).Animate(view, CancellationToken.None));
				break;

			case StopAfterTheFirstAnswer.TakenOverByAnotherAnimationOfThePrimaryProperty:
				runTasks.Add(MatrixAnimations.Create(MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation)[0]).Animate(view, CancellationToken.None));
				break;

			case StopAfterTheFirstAnswer.AnimationBehaviorTriggeredForTheSameAnimation:
				behavior.AnimateCommand.Execute(CancellationToken.None);
				break;

			default:
				throw new NotSupportedException(stop.ToString());
		}
	}

	static double SnapToTheGrid(double value, double gridStep) => Math.Round(value / gridStep) * gridStep;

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
		var answers = 0;
		var isTheRunPlaying = true;
		using var cancellation = new CancellationTokenSource();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName || !isTheRunPlaying)
			{
				return;
			}

			var value = rig.GetValue(property);
			double? answer = frameHandler switch
			{
				FrameHandler.SnapsFramesThatLeaveTheGrid when SnapToTheGrid(value, gridStep) != value => SnapToTheGrid(value, gridStep),
				FrameHandler.ClampsFrames when Math.Abs(value - originalValue) > distance => originalValue + (Math.Sign(value - originalValue) * distance),
				FrameHandler.RejectsFramesWithThePreviousValue when Math.Abs(value - originalValue) > distance => lastAcceptedValue,
				_ => null
			};

			if (answer is double handlersAnswer)
			{
				answers++;
				view.SetValue(property, handlersAnswer);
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

		return new FrameHandlerRun(endValue, sourceAtTheEnd, answers, isInSyncAtTheEnd, rig.IsInSync(property),
			FormattableString.Invariant($"original {originalValue}, answers {answers}, at the end {syncAtTheEnd}, source {sourceAtTheEnd}, after a later Style {rig.DescribeSync(property)}, {runTask.Status}"));
	}

	static (FrameHandlerRun Run, bool HasTheNestedRunStarted) PlayUnderAFrameHandlerWithANestedRun(MatrixAnimation animation, BindableProperty property, FrameHandler frameHandler, PlainTwoWayStart start, NestedRun nestedRun,
		NestedRunEnding ending, bool hasTheBinding, TickerTiming timing)
	{
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues: false);
		var view = rig.View;
		var gridStep = MatrixValues.GetGridStep(property);
		var originalValue = frameHandler is FrameHandler.SnapsFramesThatLeaveTheGrid ? SnapToTheGrid(MatrixValues.GetLocalStartValue(property), gridStep) : MatrixValues.GetLocalStartValue(property);
		var source = new MatrixBindingSource { Value = originalValue, ShouldIgnoreEqualValues = start is PlainTwoWayStart.SourceIgnoresEqualValuesOverALocalValue };
		view.SetValue(property, originalValue);

		if (hasTheBinding)
		{
			view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, source: source));
		}

		rig.RunPostedWork();

		// The tolerance keeps the handler from clamping its own answer again by floating-point error, which would make it write a value it leaves unchanged (limit L11)
		var distance = MatrixValues.GetDistanceAtWhichTheHandlerRejectsOrClamps(property) + 1e-9;
		var answers = 0;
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
			double? answer = frameHandler switch
			{
				FrameHandler.SnapsFramesThatLeaveTheGrid when SnapToTheGrid(value, gridStep) != value => SnapToTheGrid(value, gridStep),
				FrameHandler.ClampsFrames when Math.Abs(value - originalValue) > distance => originalValue + (Math.Sign(value - originalValue) * MatrixValues.GetDistanceAtWhichTheHandlerRejectsOrClamps(property)),
				_ => null
			};

			if (answer is double handlersAnswer)
			{
				answers++;
				view.SetValue(property, handlersAnswer);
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

		return (new FrameHandlerRun(endValue, sourceAtTheEnd, answers, isInSyncAtTheEnd, rig.IsInSync(property),
			FormattableString.Invariant($"original {originalValue}, answers {answers}, at the end {syncAtTheEnd}, source {sourceAtTheEnd}, after a later Style {rig.DescribeSync(property)}, runs {statuses}")), runTasks.Count is 2);
	}

	static void AddTheStateTheWriterEnters(Label target, BindableProperty property, AnsweringSource answeringSource)
	{
		var selected = new VisualState { Name = MatrixValues.StateTheWriterEnters };
		selected.Setters.Add(new Setter { Property = property, Value = GetAFixedValueOf(answeringSource, property, MatrixValues.GetEnteredStateValue(property)) });
		VisualStateManager.SetVisualStateGroups(target, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, selected } }]);
		VisualStateManager.GoToState(target, MatrixValues.NormalState);
	}

	static void WriteInsideAFrame(Label target, BindableProperty property, OtherWriteInsideAFrame otherWrite)
	{
		switch (otherWrite)
		{
			case OtherWriteInsideAFrame.VisualStateEntered:
				VisualStateManager.GoToState(target, MatrixValues.StateTheWriterEnters);
				break;

			case OtherWriteInsideAFrame.AppClearsTheValue:
				target.ClearValue(property);
				break;

			default:
				target.SetValue(property, MatrixValues.GetOtherWritersValue(property, MatrixValues.GetLocalStartValue(property)));
				break;
		}
	}

	// The rows start from a value that the source keeps as it is, so without the run the source and the view agree
	static double GetAFixedValueOf(AnsweringSource answeringSource, BindableProperty property, double value) => answeringSource is AnsweringSource.ConverterThatRoundsToWholeNumbers or AnsweringSource.IntViewModel or AnsweringSource.IntViewModelThatRaisesOnlyForChanges
		? Math.Round(value)
		: value;

	static Func<double, double> GetConvertBack(AnsweringSource answeringSource, BindableProperty property, double originalValue) => answeringSource switch
	{
		AnsweringSource.ConverterThatRoundsToWholeNumbers => Math.Round,
		AnsweringSource.IntViewModel or AnsweringSource.IntViewModelThatRaisesOnlyForChanges => value => (int)Math.Round(value, MidpointRounding.ToEven),
		AnsweringSource.ViewModelThatClampsAndIgnoresUnchangedValues => value => ClampingViewModel.Clamp(property, originalValue, value),
		AnsweringSource.ConverterThatRoundsToHundredths => value => HundredthsConverter.Round(property, value),
		_ => value => value
	};

	static Func<double> SetUp(Label target, BindableProperty property, AnsweringSource answeringSource, Setup setup, double originalValue, AnswerLog answerLog)
	{
		if (setup is Setup.LocalValueSetBeforeTheBinding)
		{
			target.SetValue(property, originalValue);
		}

		if (setup is Setup.VisualStateEnteredBetweenFrames)
		{
			var selected = new VisualState { Name = MatrixValues.StateTheWriterEnters };
			selected.Setters.Add(new Setter { Property = property, Value = GetAFixedValueOf(answeringSource, property, MatrixValues.GetEnteredStateValue(property)) });
			VisualStateManager.SetVisualStateGroups(target, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, selected } }]);
			VisualStateManager.GoToState(target, MatrixValues.NormalState);
		}

		Func<double> readSource;

		switch (answeringSource)
		{
			case AnsweringSource.ConverterThatRoundsToWholeNumbers:
				var roundingSource = new MatrixBindingSource { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new LoggingConverter(Math.Round, answerLog), source: roundingSource));
				readSource = () => roundingSource.Value;
				break;

			// .NET MAUI converts the double to an int the same way, rounding a midpoint to even
			case AnsweringSource.IntViewModel:
				var intViewModel = new IntViewModel { Value = (int)originalValue };
				target.SetBinding(property, new Binding(nameof(IntViewModel.Value), BindingMode.TwoWay, new LoggingConverter(value => Math.Round(value, MidpointRounding.ToEven), answerLog, value => (int)value), source: intViewModel));
				readSource = () => intViewModel.Value;
				break;

			case AnsweringSource.IntViewModelThatRaisesOnlyForChanges:
				var changeOnlyViewModel = new IntViewModelThatRaisesOnlyForChanges(answerLog) { Value = (int)originalValue };
				target.SetBinding(property, new Binding(nameof(IntViewModelThatRaisesOnlyForChanges.Value), BindingMode.TwoWay, new ConverterThatHandsThePushedValueOver(changeOnlyViewModel), source: changeOnlyViewModel));
				readSource = () => changeOnlyViewModel.Value;
				break;

			case AnsweringSource.ViewModelThatClampsAndIgnoresUnchangedValues:
				var clampingViewModel = new ClampingViewModel(property, originalValue, answerLog) { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(ClampingViewModel.Value), BindingMode.TwoWay, source: clampingViewModel));
				readSource = () => clampingViewModel.Value;
				break;

			case AnsweringSource.ConverterThatRoundsToHundredths:
				var hundredthsSource = new MatrixBindingSource { Value = originalValue };
				target.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new LoggingConverter(value => HundredthsConverter.Round(property, value), answerLog), source: hundredthsSource));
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

	static void WriteAsTheOtherWriter(Label target, BindableProperty property, Setup setup)
	{
		if (setup is Setup.VisualStateEnteredBetweenFrames)
		{
			VisualStateManager.GoToState(target, MatrixValues.StateTheWriterEnters);
		}
		else
		{
			target.SetValue(property, MatrixValues.GetOtherWritersValue(property, MatrixValues.GetLocalStartValue(property)));
		}
	}

	static TheoryData<string, AnsweringSource, Setup, Ending, string> BuildSourceRows()
	{
		var rows = new TheoryData<string, AnsweringSource, Setup, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var answeringSource in Enum.GetValues<AnsweringSource>())
			{
				foreach (var setup in Enum.GetValues<Setup>())
				{
					foreach (var ending in Enum.GetValues<Ending>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), answeringSource, setup, ending, timing.ToString());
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
			foreach (var frameHandler in new[] { FrameHandler.ClampsFrames, FrameHandler.SnapsFramesThatLeaveTheGrid })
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

	static TheoryData<string, AnsweringSource, LowerValue, OtherWriteInsideAFrame, int, Ending, string> BuildOtherWriteInsideAFrameRows()
	{
		var rows = new TheoryData<string, AnsweringSource, LowerValue, OtherWriteInsideAFrame, int, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var answeringSource in new[] { AnsweringSource.ConverterThatRoundsToWholeNumbers, AnsweringSource.IntViewModel, AnsweringSource.IntViewModelThatRaisesOnlyForChanges, AnsweringSource.PlainSource })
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
									rows.Add(animation.ToString(), answeringSource, lowerValue, otherWrite, frame, ending, timing.ToString());
								}
							}
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, AnsweringSource, LowerValue, Ending, string> BuildRemovedBindingRows()
	{
		var rows = new TheoryData<string, AnsweringSource, LowerValue, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var answeringSource in new[] { AnsweringSource.ConverterThatRoundsToWholeNumbers, AnsweringSource.IntViewModel, AnsweringSource.IntViewModelThatRaisesOnlyForChanges })
			{
				foreach (var lowerValue in Enum.GetValues<LowerValue>())
				{
					foreach (var ending in Enum.GetValues<Ending>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), answeringSource, lowerValue, ending, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, AnsweringSource, string> BuildRunStartedInsideAFrameRows()
	{
		var rows = new TheoryData<string, AnsweringSource, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var answeringSource in new[] { AnsweringSource.ConverterThatRoundsToWholeNumbers, AnsweringSource.IntViewModel })
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), answeringSource, timing.ToString());
				}
			}
		}

		return rows;
	}

	static TheoryData<string, AnsweringSource, string> BuildCancelledAfterTheFirstAnswerRows()
	{
		var rows = new TheoryData<string, AnsweringSource, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var answeringSource in new[] { AnsweringSource.ConverterThatRoundsToWholeNumbers, AnsweringSource.ConverterThatRoundsToHundredths, AnsweringSource.IntViewModel })
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), answeringSource, timing.ToString());
				}
			}
		}

		return rows;
	}

	static TheoryData<string, AnsweringSource, StopAfterTheFirstAnswer, string> BuildStoppedAfterTheFirstAnswerRows()
	{
		var rows = new TheoryData<string, AnsweringSource, StopAfterTheFirstAnswer, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			var isToAnimation = MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.ToAnimation;
			var primaryProperty = MatrixAnimations.GetPrimaryProperty(animation);
			var hasARunOfItsOtherProperty = MatrixAnimations.GetAnimationsSharingAnotherAnimatedProperty(animation).Any(candidate => !MatrixAnimations.GetAnimatedProperties(candidate).Contains(primaryProperty));

			foreach (var stop in Enum.GetValues<StopAfterTheFirstAnswer>())
			{
				var isTheStopPossible = stop switch
				{
					StopAfterTheFirstAnswer.StoppedByCancelAnimations => isToAnimation,
					StopAfterTheFirstAnswer.ReplacedByASeekerThatAnimatesNoneOfItsProperties => !isToAnimation,
					StopAfterTheFirstAnswer.TakenOverByARunOfItsOtherProperty => hasARunOfItsOtherProperty,
					StopAfterTheFirstAnswer.TakenOverByAnotherAnimationOfThePrimaryProperty => MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation).Count > 0,
					_ => true
				};

				if (!isTheStopPossible)
				{
					continue;
				}

				foreach (var answeringSource in new[] { AnsweringSource.ConverterThatRoundsToWholeNumbers, AnsweringSource.ConverterThatRoundsToHundredths, AnsweringSource.IntViewModel })
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), answeringSource, stop, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	readonly record struct FrameHandlerRun(double EndValue, double SourceAtTheEnd, int Answers, bool IsInSyncAtTheEnd, bool IsInSyncAfterALaterStyle, string Description);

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

	// What the source answered to each value the run's frames pushed into it, with no answer when it raised no PropertyChanged
	sealed class AnswerLog(Func<bool> isAFrameFiring)
	{
		readonly List<(double Pushed, double? Answered)> answers = [];

		public bool HasAnsweredTwoChangedValuesInARowWithAnotherValue => answers.Zip(answers.Skip(1)).Any(pair => IsAnotherValue(pair.First) && IsAnotherValue(pair.Second));

		public int AnswersWithAnotherValueInARow { get; private set; }

		public double? LastAnswerWithAnotherValue { get; private set; }

		public void Record(double pushed, double? answered)
		{
			if (!isAFrameFiring())
			{
				return;
			}

			answers.Add((pushed, answered));

			if (IsAnotherValue((pushed, answered)))
			{
				AnswersWithAnotherValueInARow++;
				LastAnswerWithAnotherValue = answered;
			}
			else
			{
				AnswersWithAnotherValueInARow = 0;
			}
		}

		static bool IsAnotherValue((double Pushed, double? Answered) answer) => answer.Answered is double answered && !MatrixValues.AreEqualUpToRoundOff(answered, answer.Pushed);
	}

	// What a handler that writes every value saw: the Toolkit tells it from a TwoWay binding's write-back only by a frame it left unchanged between two of its answers,
	// whose equal write the next answer's change finds under the run's write, and an app's write outside the runs' writes starts that over (AnimationWriteContract.md L11)
	sealed class HandlerLog
	{
		int answersInARow;
		double? lastWrite;
		bool hasLeftAFrameUnchangedSinceTheLastAnswer;
		bool hasAnAnswerSinceTheLastWriteOutsideTheRunsWrites;

		public int Answers { get; private set; }

		public bool HasAnsweredTwoChangedValuesInARow { get; private set; }

		public bool HasLeftAFrameUnchangedBetweenTwoAnswers { get; private set; }

		public double? LastChangedAnswerSinceTheLastWriteOutsideTheRunsWrites { get; private set; }

		public double? ValueLeftByTheLastOtherWrite { get; private set; }

		public void Record(double value, double answer)
		{
			if (answer != value)
			{
				Answers++;
				HasAnsweredTwoChangedValuesInARow |= ++answersInARow >= 2;
				HasLeftAFrameUnchangedBetweenTwoAnswers |= hasLeftAFrameUnchangedSinceTheLastAnswer && hasAnAnswerSinceTheLastWriteOutsideTheRunsWrites;
				hasLeftAFrameUnchangedSinceTheLastAnswer = false;
				hasAnAnswerSinceTheLastWriteOutsideTheRunsWrites = true;
				LastChangedAnswerSinceTheLastWriteOutsideTheRunsWrites = answer;
				ValueLeftByTheLastOtherWrite = answer;
			}
			else if (value != lastWrite)
			{
				answersInARow = 0;
				hasLeftAFrameUnchangedSinceTheLastAnswer = true;
			}

			lastWrite = answer;
		}

		public void RecordAnotherWritersWrite(double value)
		{
			lastWrite = value;
			hasLeftAFrameUnchangedSinceTheLastAnswer = false;
			hasAnAnswerSinceTheLastWriteOutsideTheRunsWrites = false;
			LastChangedAnswerSinceTheLastWriteOutsideTheRunsWrites = null;
			ValueLeftByTheLastOtherWrite = value;
		}

		public override string ToString() => FormattableString.Invariant(
			$"handler: answers {Answers}, two in a row {HasAnsweredTwoChangedValuesInARow}, left a frame unchanged between two answers {HasLeftAFrameUnchangedBetweenTwoAnswers}, last changed answer {LastChangedAnswerSinceTheLastWriteOutsideTheRunsWrites}, last other write {ValueLeftByTheLastOtherWrite}");
	}

	// The source raises PropertyChanged for every value it is given, so it answers each one with the value it converts it to
	sealed class LoggingConverter(Func<double, double> convertBack, AnswerLog answerLog, Func<double, object>? toTheSourcesType = null) : IValueConverter
	{
		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int number ? (double)number : value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			if (value is not double number)
			{
				return value;
			}

			var answer = convertBack(number);
			answerLog.Record(number, answer);

			return toTheSourcesType is null ? answer : toTheSourcesType(answer);
		}
	}

	// An ObservableObject's SetProperty raises PropertyChanged only for a change, so the source answers only a value that moves its whole number
	sealed class IntViewModelThatRaisesOnlyForChanges(AnswerLog answerLog) : INotifyPropertyChanged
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
					answerLog.Record(ValueThatTheViewPushed, null);
					return;
				}

				field = value;
				answerLog.Record(ValueThatTheViewPushed, value);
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
	sealed class ClampingViewModel(BindableProperty property, double originalValue, AnswerLog answerLog) : INotifyPropertyChanged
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
					answerLog.Record(value, null);
					return;
				}

				field = clampedValue;
				answerLog.Record(value, clampedValue);
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}

		// Wide enough for the other writer's value and narrower than the run's frames on the other side
		public static double Clamp(BindableProperty property, double originalValue, double value)
		{
			var span = Math.Abs(MatrixValues.GetOtherWritersValue(property, MatrixValues.GetLocalStartValue(property)) - originalValue) + 1;

			return Math.Clamp(value, originalValue - span, originalValue + (span / 4));
		}
	}
}