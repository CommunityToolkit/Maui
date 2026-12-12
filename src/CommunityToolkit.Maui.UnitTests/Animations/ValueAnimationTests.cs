using CommunityToolkit.Maui.Animations.Engine;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// ValueAnimation plays the frames of the .NET MAUI calls it replaces, with the toolkit's guards: a later move takes over, the token stops the animation, non-finite steps are skipped
public class ValueAnimationTests : BaseTest
{
	const string animationHandle = "ValueAnimationTests";
	const double startHeight = 0;
	const double targetHeight = 100;
	const uint length = 320;
	const double styleHeight = 7;
	const double precision = 0.000001;
	const int framesInsideTheLength = (int)(length / 16);
	static readonly BindableProperty heightProperty = VisualElement.HeightRequestProperty;
	static readonly TimeSpan waitTimeout = TimeSpan.FromSeconds(5);

	public static TheoryData<string, string, bool> CurvesWithEveryTickerTiming { get; } = BuildCurvesWithEveryTickerTiming();

	public static TheoryData<string, string, string, bool> EasingsWithEveryCurveAndTickerTiming { get; } = BuildEasingsWithEveryCurveAndTickerTiming();

	public static TheoryData<string, int, double> MovesReplacedAfterSomeFrames { get; } = BuildMovesReplacedAfterSomeFrames();

	public static TheoryData<string, string, string> NonFiniteEasingsWithEveryCurveAndTickerTiming { get; } = BuildNonFiniteEasings();

	public static TheoryData<string, string> CurvesWithEveryTickerTimingNames { get; } = BuildCurvesWithEveryTickerTimingNames();

	public static TheoryData<string> TickerTimings { get; } = BuildTickerTimings();

	[Theory]
	[MemberData(nameof(EasingsWithEveryCurveAndTickerTiming))]
	public void AnimateToAsync_PlaysTheFramesOfTheMauiCallItCopies(string easingName, string curveName, string tickerTimingName, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		var curve = Enum.Parse<ValueAnimationCurve>(curveName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var mauisFrames = PlayTheMauiCall(easingName, curve, timing, doesTheFrameInsideStartSeeNoTimePass);

		// .NET MAUI's Animate plays the eased last step, here 50, and only then the target. ValueAnimation writes the target at once, so the view never steps back
		if (curve is ValueAnimationCurve.ExactEnds && GetEasing(easingName).Ease(1) != 1)
		{
			mauisFrames.RemoveAt(mauisFrames.Count - 2);
		}

		using var rig = CreateRig(timing, doesTheFrameInsideStartSeeNoTimePass);
		var frames = RecordHeights(rig.View);
		var move = StartMove(rig, easing: GetEasing(easingName), curve: curve);
		rig.PumpUntil(() => move.IsCompleted);
		rig.PumpQuietFrames();

		Assert.Equal(TaskStatus.RanToCompletion, move.Status);
		Assert.Equal(mauisFrames.Count, frames.Count);
		for (var index = 0; index < frames.Count; index++)
		{
			Assert.True(Math.Abs(mauisFrames[index] - frames[index]) <= precision, FormattableString.Invariant($"Frame {index}: .NET MAUI wrote {mauisFrames[index]}, ValueAnimation wrote {frames[index]}."));
		}

		if (curve is ValueAnimationCurve.ExactEnds)
		{
			Assert.Equal(targetHeight, frames[^1]);
		}
	}

	[Theory]
	[MemberData(nameof(CurvesWithEveryTickerTiming))]
	public void AnimateToAsync_EndsAtTheTargetAsALocalValueAndStopsTicking(string curveName, string tickerTimingName, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), doesTheFrameInsideStartSeeNoTimePass);
		var frames = RecordHeights(rig.View);

		var move = StartMove(rig, curve: Enum.Parse<ValueAnimationCurve>(curveName));
		rig.PumpUntil(() => move.IsCompleted);
		var framesAtTheEnd = frames.Count;
		rig.PumpQuietFrames();

		Assert.Equal(TaskStatus.RanToCompletion, move.Status);
		Assert.Equal(targetHeight, rig.View.HeightRequest);
		Assert.True(rig.View.IsSet(heightProperty));
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
		Assert.Equal(framesAtTheEnd, frames.Count);
		Assert.Empty(rig.EscapedExceptions);

		// A Style ranks below a local value, so the end value holds only when the move left a local one, as .NET MAUI's own To methods do
		rig.View.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = heightProperty, Value = styleHeight } } };
		Assert.Equal(targetHeight, rig.View.HeightRequest);
	}

	[Theory]
	[MemberData(nameof(MovesReplacedAfterSomeFrames))]
	public void AnimateToAsync_StartedDuringAMoveUnderTheSameHandle_StartsFromTheValueTheMoveReached(string tickerTimingName, int framesBeforeTheSecondMove, double secondTarget)
	{
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var frames = RecordHeights(rig.View);
		var firstMove = StartMove(rig);
		rig.PumpUntil(() => rig.FrameCount >= framesBeforeTheSecondMove);

		var reachedValue = rig.View.HeightRequest;
		var framesBeforeTheTakeover = frames.Count;
		var secondMove = StartMove(rig, secondTarget);
		var stepOfTheSecondMove = Math.Abs(secondTarget - reachedValue) / framesInsideTheLength;
		rig.PumpUntil(() => secondMove.IsCompleted);
		rig.PumpQuietFrames();

		var framesOfTheSecondMove = frames.Skip(framesBeforeTheTakeover).ToList();
		Assert.Equal(TaskStatus.RanToCompletion, firstMove.Status);
		Assert.Equal(TaskStatus.RanToCompletion, secondMove.Status);
		Assert.Equal(secondTarget, rig.View.HeightRequest);
		Assert.NotEmpty(framesOfTheSecondMove);
		Assert.True(Math.Abs(framesOfTheSecondMove[0] - reachedValue) <= (2 * stepOfTheSecondMove) + precision, FormattableString.Invariant($"The second move started from {reachedValue} and its first frame was {framesOfTheSecondMove[0]}."));
		Assert.All(framesOfTheSecondMove, frame => Assert.InRange(frame, Math.Min(reachedValue, secondTarget) - precision, Math.Max(reachedValue, secondTarget) + precision));
	}

	[Theory]
	[MemberData(nameof(CurvesWithEveryTickerTimingNames))]
	public void AnimateToAsync_LetsTheReplacedMovesContinuationFinishBeforeItReadsItsStart(string curveName, string tickerTimingName)
	{
		const double valueWrittenByTheContinuation = 50;
		const double secondTarget = 70;
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var frames = RecordHeights(rig.View);
		var curve = Enum.Parse<ValueAnimationCurve>(curveName);
		var firstMove = StartMove(rig, curve: curve);
		var continuationRan = firstMove.ContinueWith(_ => rig.View.HeightRequest = valueWrittenByTheContinuation, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		rig.PumpUntil(() => rig.FrameCount >= 3);

		var framesBeforeTheTakeover = frames.Count;
		var secondMove = StartMove(rig, secondTarget, curve: curve);
		rig.PumpUntil(() => secondMove.IsCompleted);

		var framesOfTheSecondMove = frames.Skip(framesBeforeTheTakeover).ToList();
		Assert.True(continuationRan.IsCompleted);
		Assert.Equal(valueWrittenByTheContinuation, framesOfTheSecondMove[0]);
		Assert.All(framesOfTheSecondMove, frame => Assert.InRange(frame, valueWrittenByTheContinuation - precision, secondTarget + precision));
		Assert.Equal(secondTarget, rig.View.HeightRequest);
	}

	[Theory]
	[MemberData(nameof(NonFiniteEasingsWithEveryCurveAndTickerTiming))]
	public void AnimateToAsync_SkipsStepsThatAreNotFiniteNumbers(string nonFiniteValueName, string curveName, string tickerTimingName)
	{
		var curve = Enum.Parse<ValueAnimationCurve>(curveName);
		var nonFiniteValue = GetNonFiniteValue(nonFiniteValueName);
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var frames = RecordHeights(rig.View);

		var move = StartMove(rig, easing: new Easing(progress => progress >= 0.5 ? nonFiniteValue : progress), curve: curve);
		rig.PumpUntil(() => move.IsCompleted);
		rig.PumpQuietFrames();

		Assert.Equal(TaskStatus.RanToCompletion, move.Status);
		Assert.NotEmpty(frames);
		Assert.All(frames, frame => Assert.True(double.IsFinite(frame), FormattableString.Invariant($"A frame wrote {frame}.")));
		Assert.Empty(rig.EscapedExceptions);

		if (curve is ValueAnimationCurve.ExactEnds)
		{
			Assert.Equal(targetHeight, rig.View.HeightRequest);
		}
	}

	[Theory]
	[MemberData(nameof(CurvesWithEveryTickerTiming))]
	public void AnimateToAsync_WithALengthOfZero_EndsAtTheTargetWithoutANonFiniteFrame(string curveName, string tickerTimingName, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), doesTheFrameInsideStartSeeNoTimePass);
		var frames = RecordHeights(rig.View);

		var move = StartMove(rig, length: 0, curve: Enum.Parse<ValueAnimationCurve>(curveName));
		rig.PumpUntil(() => move.IsCompleted);
		rig.PumpQuietFrames();

		Assert.Equal(TaskStatus.RanToCompletion, move.Status);
		Assert.All(frames, frame => Assert.True(double.IsFinite(frame), FormattableString.Invariant($"A frame wrote {frame}.")));
		Assert.Equal(targetHeight, rig.View.HeightRequest);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(CurvesWithEveryTickerTimingNames))]
	public void AnimateToAsync_WithALengthOfZeroOnTheRealAnimationManager_EndsAtTheTargetWithoutANonFiniteFrame(string curveName, string tickerTimingName)
	{
		using var rig = new NonFiniteFrameTests.RealAnimationManagerRig(Enum.Parse<TickerTiming>(tickerTimingName));
		rig.View.HeightRequest = startHeight;
		var frames = RecordHeights(rig.View);

		var move = ValueAnimation.AnimateToAsync(rig.View, heightProperty, animationHandle, targetHeight, 0, null, Enum.Parse<ValueAnimationCurve>(curveName), TestContext.Current.CancellationToken);
		rig.PumpUntil(() => move.IsCompleted && !rig.Ticker.IsRunning);
		rig.PumpQuietFrames();

		Assert.Equal(TaskStatus.RanToCompletion, move.Status);
		Assert.All(frames, frame => Assert.True(double.IsFinite(frame), FormattableString.Invariant($"A frame wrote {frame}.")));
		Assert.Equal(targetHeight, rig.View.HeightRequest);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(CurvesWithEveryTickerTimingNames))]
	public void AnimateToAsync_WithSystemAnimationsOff_IsCompleteAtTheTargetWhenItReturns(string curveName, string tickerTimingName)
	{
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var frames = RecordHeights(rig.View);
		rig.Ticker.SwitchOffSystemAnimations();

		var move = StartMove(rig, curve: Enum.Parse<ValueAnimationCurve>(curveName));

		Assert.True(move.IsCompletedSuccessfully, FormattableString.Invariant($"The move was {move.Status} right after the call."));
		Assert.Equal(targetHeight, rig.View.HeightRequest);
		Assert.Single(frames);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
	}

	[Theory]
	[MemberData(nameof(CurvesWithEveryTickerTimingNames))]
	public void AnimateToAsync_WithSystemAnimationsSwitchedOffMidRun_EndsAtTheTarget(string curveName, string tickerTimingName)
	{
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var move = StartMove(rig, curve: Enum.Parse<ValueAnimationCurve>(curveName));
		rig.PumpUntil(() => rig.FrameCount >= 3);

		rig.Ticker.SwitchOffSystemAnimations();
		rig.PumpUntil(() => move.IsCompleted);
		rig.PumpQuietFrames();

		Assert.Equal(TaskStatus.RanToCompletion, move.Status);
		Assert.Equal(targetHeight, rig.View.HeightRequest);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimateToAsync_StartedOffTheDispatcherThread_WritesOnlyOnIt() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var view = dispatcherThread.CreateAnimatedView();
		view.HeightRequest = startHeight;

		var move = Task.Run(() => ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, targetHeight, 100, null, ValueAnimationCurve.ExactEnds, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
		await move.WaitAsync(waitTimeout, TestContext.Current.CancellationToken);

		Assert.Equal(targetHeight, view.HeightRequest);
		dispatcherThread.AssertNoChangeOffTheDispatcherThread("while the move played");
	}, TestContext.Current.CancellationToken);

	// The dispatcher hop keeps the order: the replaced move is aborted, and its continuation runs, before this move reads its start, all on one thread
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimateToAsync_StartedOffTheDispatcherThreadDuringAMove_StartsFromTheValueTheReplacedMovesContinuationWrote() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		const double valueWrittenByTheContinuation = 50;
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		view.HeightRequest = startHeight;
		var frames = RecordHeights(view);
		var firstChange = dispatcherThread.WaitForChangeAsync(view);
		var firstMove = ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, targetHeight, 2000, null, ValueAnimationCurve.ExactEnds, token);
		var continuationRan = firstMove.ContinueWith(_ => view.HeightRequest = valueWrittenByTheContinuation, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		await firstChange;

		dispatcherThread.ShouldWaitForDispatchedWork = false;
		var secondMove = Task.Run(() => ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, targetHeight, 100, null, ValueAnimationCurve.ExactEnds, token), token);
		await secondMove.WaitAsync(waitTimeout, token);
		await continuationRan.WaitAsync(waitTimeout, token);

		var indexOfTheContinuationsWrite = frames.IndexOf(valueWrittenByTheContinuation);
		Assert.True(indexOfTheContinuationsWrite >= 0, "The replaced move's continuation never wrote");
		Assert.All(frames.Skip(indexOfTheContinuationsWrite), frame => Assert.InRange(frame, valueWrittenByTheContinuation - precision, targetHeight + precision));
		Assert.Equal(targetHeight, view.HeightRequest);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimateToAsync_StartedOffTheDispatcherThreadWhileTheDispatcherRefusesTheWork_Faults() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var view = dispatcherThread.CreateAnimatedView();
		dispatcherThread.ShouldRefuseDispatch = true;

		var move = Task.Run(() => ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, targetHeight, 100, null, ValueAnimationCurve.ExactEnds, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

		await Assert.ThrowsAsync<InvalidOperationException>(() => move.WaitAsync(waitTimeout, TestContext.Current.CancellationToken));
	}, TestContext.Current.CancellationToken);

	[Theory]
	[MemberData(nameof(CurvesWithEveryTickerTimingNames))]
	public void AnimateToAsync_TokenCancelledMidRun_StopsWhereItIsAndEndsCanceled(string curveName, string tickerTimingName)
	{
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		using var cancellation = new CancellationTokenSource();
		var frames = RecordHeights(rig.View);
		var move = StartMove(rig, curve: Enum.Parse<ValueAnimationCurve>(curveName), token: cancellation.Token);
		rig.PumpUntil(() => rig.FrameCount >= 5);

		var valueWhenCancelled = rig.View.HeightRequest;
		cancellation.Cancel();
		rig.PumpUntil(() => move.IsCompleted);
		rig.PumpQuietFrames();

		Assert.Equal(TaskStatus.Canceled, move.Status);
		Assert.Equal(valueWhenCancelled, rig.View.HeightRequest);
		Assert.InRange(valueWhenCancelled, startHeight + precision, targetHeight - precision);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(CurvesWithEveryTickerTimingNames))]
	public void AnimateToAsync_WithAnAlreadyCancelledToken_LeavesTheRunningMoveAlone(string curveName, string tickerTimingName)
	{
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		using var cancellation = new CancellationTokenSource();
		var curve = Enum.Parse<ValueAnimationCurve>(curveName);
		var runningMove = StartMove(rig, curve: curve);
		rig.PumpUntil(() => rig.FrameCount >= 3);
		cancellation.Cancel();

		var cancelledMove = StartMove(rig, 0, curve: curve, token: cancellation.Token);
		rig.PumpUntil(() => runningMove.IsCompleted && cancelledMove.IsCompleted);
		rig.PumpQuietFrames();

		Assert.Equal(TaskStatus.Canceled, cancelledMove.Status);
		Assert.Equal(TaskStatus.RanToCompletion, runningMove.Status);
		Assert.Equal(targetHeight, rig.View.HeightRequest);
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimateToAsync_TokenCancelledAfterANewerMoveTookTheHandle_LeavesTheNewerMoveRunning() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		view.HeightRequest = startHeight;
		using var replacedMoveTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChange = dispatcherThread.WaitForChangeAsync(view);
		var replacedMove = ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, targetHeight, 2000, null, ValueAnimationCurve.ExactEnds, replacedMoveTokenSource.Token);
		await firstChange;

		// The dispatcher must not run the abort that the pool thread's cancellation queues until the newer move has taken the handle
		dispatcherThread.ShouldWaitForDispatchedWork = false;
		Task.Run(replacedMoveTokenSource.Cancel, token).Wait(token);
		var newerMove = ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, startHeight, 200, null, ValueAnimationCurve.ExactEnds, token);
		await Task.Yield();
		await Task.Yield();

		Assert.True(view.AnimationIsRunning(animationHandle), "the replaced move's token aborted the newer move");
		await newerMove.WaitAsync(waitTimeout, token);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => replacedMove.WaitAsync(waitTimeout, token));
		Assert.Equal(startHeight, view.HeightRequest);
	}, TestContext.Current.CancellationToken);

	[Theory]
	[MemberData(nameof(CurvesWithEveryTickerTimingNames))]
	public void AnimateToAsync_EasingThatThrows_FaultsTheTaskAndStopsTheAnimation(string curveName, string tickerTimingName)
	{
		var exceptionOfTheEasing = new InvalidOperationException("The easing failed.");
		var hasTheEasingThrown = false;
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var easing = new Easing(progress =>
		{
			if (progress > 0.3)
			{
				hasTheEasingThrown = true;
				throw exceptionOfTheEasing;
			}

			return progress;
		});

		var move = StartMove(rig, easing: easing, curve: Enum.Parse<ValueAnimationCurve>(curveName));
		rig.PumpUntil(() => hasTheEasingThrown);

		// The animation must stop in the frame that threw, not run on to its natural end
		Assert.Equal(TaskStatus.Faulted, move.Status);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());

		rig.PumpUntil(() => move.IsCompleted);
		rig.PumpQuietFrames();

		Assert.Same(exceptionOfTheEasing, move.Exception?.InnerException);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
		Assert.Empty(rig.EscapedExceptions);
	}

	// ExactEnds writes its first frame without the Easing, so only EaseEveryStep can throw in the frame that Commit itself plays
	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void AnimateToAsync_EasingThatThrowsInTheFirstFrame_FaultsTheTaskAndStopsTheAnimationAtOnce(string tickerTimingName)
	{
		var exceptionOfTheEasing = new InvalidOperationException("The easing failed.");
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);

		var move = StartMove(rig, easing: new Easing(_ => throw exceptionOfTheEasing), curve: ValueAnimationCurve.EaseEveryStep);

		Assert.True(move.IsFaulted, FormattableString.Invariant($"The move was {move.Status} right after the call."));
		Assert.Same(exceptionOfTheEasing, move.Exception?.InnerException);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
		Assert.Empty(rig.EscapedExceptions);
	}

	[Fact]
	public void AnimateToAsync_RejectsInvalidArgumentsAtTheCall()
	{
		var view = new Label();

		AssertThrowsAtTheCall<ArgumentNullException>(() => ValueAnimation.AnimateToAsync(null!, heightProperty, animationHandle, targetHeight, length, null, ValueAnimationCurve.ExactEnds, TestContext.Current.CancellationToken));
		AssertThrowsAtTheCall<ArgumentNullException>(() => ValueAnimation.AnimateToAsync(view, null!, animationHandle, targetHeight, length, null, ValueAnimationCurve.ExactEnds, TestContext.Current.CancellationToken));
		AssertThrowsAtTheCall<ArgumentNullException>(() => ValueAnimation.AnimateToAsync(view, heightProperty, null!, targetHeight, length, null, ValueAnimationCurve.ExactEnds, TestContext.Current.CancellationToken));
		AssertThrowsAtTheCall<ArgumentException>(() => ValueAnimation.AnimateToAsync(view, heightProperty, string.Empty, targetHeight, length, null, ValueAnimationCurve.ExactEnds, TestContext.Current.CancellationToken));
		AssertThrowsAtTheCall<ArgumentException>(() => ValueAnimation.AnimateToAsync(view, Label.TextProperty, animationHandle, targetHeight, length, null, ValueAnimationCurve.ExactEnds, TestContext.Current.CancellationToken));

		foreach (var nonFiniteTarget in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
		{
			AssertThrowsAtTheCall<ArgumentOutOfRangeException>(() => ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, nonFiniteTarget, length, null, ValueAnimationCurve.ExactEnds, TestContext.Current.CancellationToken));
		}
	}

	[Theory]
	[MemberData(nameof(CurvesWithEveryTickerTiming))]
	public void AnimateToAsync_WritesNothingInMauisFinishedReplay(string curveName, string tickerTimingName, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		const double valueOfTheAppsHandler = targetHeight + 7;
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), doesTheFrameInsideStartSeeNoTimePass);
		var frames = RecordHeights(rig.View);
		var hasTheHandlerWritten = false;
		rig.View.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(VisualElement.HeightRequest) && rig.View.HeightRequest == targetHeight && !hasTheHandlerWritten)
			{
				hasTheHandlerWritten = true;
				rig.View.HeightRequest = valueOfTheAppsHandler;
			}
		};

		var move = StartMove(rig, curve: Enum.Parse<ValueAnimationCurve>(curveName));
		rig.PumpUntil(() => move.IsCompleted);
		rig.PumpQuietFrames();

		Assert.Equal(TaskStatus.RanToCompletion, move.Status);
		Assert.Equal(1, frames.Count(frame => frame == targetHeight));
		Assert.Equal(valueOfTheAppsHandler, rig.View.HeightRequest);
	}

	// Validation that moved into the async method would show up in the returned Task instead
	static void AssertThrowsAtTheCall<TException>(Func<Task> call) where TException : Exception =>
		Assert.Throws<TException>(() =>
		{
			var move = call();
			Assert.Fail(FormattableString.Invariant($"The call returned a {move.Status} Task instead of throwing."));
		});

	static ManualFrameRig CreateRig(TickerTiming timing, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		var rig = new ManualFrameRig(timing, doesTheFrameInsideStartSeeNoTimePass: doesTheFrameInsideStartSeeNoTimePass);
		rig.View.HeightRequest = startHeight;

		return rig;
	}

	static List<double> RecordHeights(VisualElement view)
	{
		var heights = new List<double>();
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(VisualElement.HeightRequest))
			{
				heights.Add(view.HeightRequest);
			}
		};

		return heights;
	}

	static Task StartMove(ManualFrameRig rig, double target = targetHeight, uint length = length, Easing? easing = null, ValueAnimationCurve curve = ValueAnimationCurve.EaseEveryStep, CancellationToken? token = null) =>
		ValueAnimation.AnimateToAsync(rig.View, heightProperty, animationHandle, target, length, easing, curve, token ?? TestContext.Current.CancellationToken);

	static List<double> PlayTheMauiCall(string easingName, ValueAnimationCurve curve, TickerTiming timing, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		using var rig = CreateRig(timing, doesTheFrameInsideStartSeeNoTimePass);
		var frames = RecordHeights(rig.View);
		var view = rig.View;
		var easing = GetEasing(easingName);

		if (curve is ValueAnimationCurve.EaseEveryStep)
		{
			new Microsoft.Maui.Controls.Animation(value => view.HeightRequest = value, startHeight, targetHeight, easing).Commit(view, animationHandle, 16, length);
		}
		else
		{
			view.Animate(animationHandle, value => view.HeightRequest = value, startHeight, targetHeight, 16, length, easing);
		}

		rig.PumpUntil(() => view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		return frames;
	}

	static Easing GetEasing(string easingName) => easingName switch
	{
		nameof(Easing.Linear) => Easing.Linear,
		nameof(Easing.CubicInOut) => Easing.CubicInOut,
		nameof(Easing.SpringOut) => Easing.SpringOut,
		nameof(EasingThatEndsHalfway) => new Easing(progress => progress >= 1 ? 0.5 : progress),
		nameof(EasingThatStartsHalfway) => new Easing(progress => progress <= 0 ? 0.5 : progress),
		_ => throw new ArgumentOutOfRangeException(nameof(easingName), easingName, "Unknown easing.")
	};

	static double GetNonFiniteValue(string nonFiniteValueName) => nonFiniteValueName switch
	{
		nameof(double.NaN) => double.NaN,
		nameof(double.PositiveInfinity) => double.PositiveInfinity,
		nameof(double.NegativeInfinity) => double.NegativeInfinity,
		_ => throw new ArgumentOutOfRangeException(nameof(nonFiniteValueName), nonFiniteValueName, "Unknown value.")
	};

	static Task RunOnDispatcherThreadAsync(Func<DispatcherThread, Task> runTest, CancellationToken token) =>
		Task.Run(() => UndisposedAsyncContext.Run(() => runTest(new DispatcherThread())), token);

	static TheoryData<string, string, bool> BuildCurvesWithEveryTickerTiming()
	{
		var rows = new TheoryData<string, string, bool>();

		foreach (var curve in Enum.GetValues<ValueAnimationCurve>())
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(curve.ToString(), timing.ToString(), false);
			}

			rows.Add(curve.ToString(), nameof(TickerTiming.TickerRestartsInsideStart), true);
		}

		return rows;
	}

	static TheoryData<string> BuildTickerTimings()
	{
		var rows = new TheoryData<string>();

		foreach (var timing in Enum.GetValues<TickerTiming>())
		{
			rows.Add(timing.ToString());
		}

		return rows;
	}

	static TheoryData<string, string> BuildCurvesWithEveryTickerTimingNames()
	{
		var rows = new TheoryData<string, string>();

		foreach (var curve in Enum.GetValues<ValueAnimationCurve>())
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(curve.ToString(), timing.ToString());
			}
		}

		return rows;
	}

	static TheoryData<string, string, string, bool> BuildEasingsWithEveryCurveAndTickerTiming()
	{
		var rows = new TheoryData<string, string, string, bool>();
		string[] easingNames = [nameof(Easing.Linear), nameof(Easing.CubicInOut), nameof(Easing.SpringOut), nameof(EasingThatEndsHalfway), nameof(EasingThatStartsHalfway)];

		foreach (var easingName in easingNames)
		{
			foreach (var curve in Enum.GetValues<ValueAnimationCurve>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(easingName, curve.ToString(), timing.ToString(), false);
				}

				rows.Add(easingName, curve.ToString(), nameof(TickerTiming.TickerRestartsInsideStart), true);
			}
		}

		return rows;
	}

	static TheoryData<string, int, double> BuildMovesReplacedAfterSomeFrames()
	{
		var rows = new TheoryData<string, int, double>();

		foreach (var timing in Enum.GetValues<TickerTiming>())
		{
			foreach (var frames in new[] { 1, 3, 6 })
			{
				rows.Add(timing.ToString(), frames, 0);
				rows.Add(timing.ToString(), frames, 60);
			}
		}

		return rows;
	}

	static TheoryData<string, string, string> BuildNonFiniteEasings()
	{
		var rows = new TheoryData<string, string, string>();

		foreach (var nonFiniteValueName in new[] { nameof(double.NaN), nameof(double.PositiveInfinity), nameof(double.NegativeInfinity) })
		{
			foreach (var curve in Enum.GetValues<ValueAnimationCurve>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(nonFiniteValueName, curve.ToString(), timing.ToString());
				}
			}
		}

		return rows;
	}

	static class EasingThatEndsHalfway;

	static class EasingThatStartsHalfway;
}