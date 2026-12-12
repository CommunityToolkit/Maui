using CommunityToolkit.Maui.Animations.Engine;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// ValueAnimation plays the frames of the .NET MAUI calls it replaces, with the toolkit's guards: a later animation takes over, the token stops the animation, non-finite steps are skipped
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

	public static TheoryData<string, string, bool> EndpointModesWithEveryTickerTimingAndWhetherTheFrameInsideStartSeesNoTimePass { get; } = BuildEndpointModesWithEveryTickerTimingAndWhetherTheFrameInsideStartSeesNoTimePass();

	public static TheoryData<string, string, string, bool> EasingsWithEveryEndpointModeAndTickerTiming { get; } = BuildEasingsWithEveryEndpointModeAndTickerTiming();

	public static TheoryData<string, int, double> AnimationsReplacedAfterSomeFrames { get; } = BuildAnimationsReplacedAfterSomeFrames();

	public static TheoryData<string, string, string> NonFiniteEasingsWithEveryEndpointModeAndTickerTiming { get; } = BuildNonFiniteEasingsWithEveryEndpointModeAndTickerTiming();

	public static TheoryData<string, string> EndpointModesWithEveryTickerTiming { get; } = BuildEndpointModesWithEveryTickerTiming();

	public static TheoryData<string> TickerTimings { get; } = BuildTickerTimings();

	[Theory]
	[MemberData(nameof(EasingsWithEveryEndpointModeAndTickerTiming))]
	public void AnimateToAsync_PlaysTheFramesOfTheMauiCallItCopies(string easingName, string endpointModeName, string tickerTimingName, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		// Arrange
		var endpointMode = Enum.Parse<ValueAnimationEndpointMode>(endpointModeName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);

		var mauisFrames = PlayTheMauiCallAndRecordItsFrames(easingName, endpointMode, timing, doesTheFrameInsideStartSeeNoTimePass);

		// .NET MAUI's Animate plays the eased last step, here 50, and only then the target. ValueAnimation writes the target at once, so the view never steps back
		if (endpointMode is ValueAnimationEndpointMode.Exact && GetEasing(easingName).Ease(1) != 1)
		{
			mauisFrames.RemoveAt(mauisFrames.Count - 2);
		}

		using var rig = CreateRig(timing, doesTheFrameInsideStartSeeNoTimePass);
		var frames = RecordHeights(rig.View);

		// Act
		var animationTask = StartHeightAnimation(rig, easing: GetEasing(easingName), endpointMode: endpointMode);
		rig.PumpUntil(() => animationTask.IsCompleted);
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(TaskStatus.RanToCompletion, animationTask.Status);
		Assert.Equal(mauisFrames.Count, frames.Count);
		for (var index = 0; index < frames.Count; index++)
		{
			Assert.True(Math.Abs(mauisFrames[index] - frames[index]) <= precision, FormattableString.Invariant($"Frame {index}: .NET MAUI wrote {mauisFrames[index]}, ValueAnimation wrote {frames[index]}."));
		}

		if (endpointMode is ValueAnimationEndpointMode.Exact)
		{
			Assert.Equal(targetHeight, frames[^1]);
		}
	}

	[Theory]
	[MemberData(nameof(EndpointModesWithEveryTickerTimingAndWhetherTheFrameInsideStartSeesNoTimePass))]
	public void AnimateToAsync_EndsAtTheTargetAsALocalValueAndStopsTicking(string endpointModeName, string tickerTimingName, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		// Arrange
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), doesTheFrameInsideStartSeeNoTimePass);
		var frames = RecordHeights(rig.View);

		// Act
		var animationTask = StartHeightAnimation(rig, endpointMode: Enum.Parse<ValueAnimationEndpointMode>(endpointModeName));
		rig.PumpUntil(() => animationTask.IsCompleted);
		var frameCountAtTheEnd = frames.Count;
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(TaskStatus.RanToCompletion, animationTask.Status);
		Assert.Equal(targetHeight, rig.View.HeightRequest);
		Assert.True(rig.View.IsSet(heightProperty));
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
		Assert.Equal(frameCountAtTheEnd, frames.Count);
		Assert.Empty(rig.EscapedExceptions);

		// Act
		// A Style ranks below a local value, so the end value holds only when the animation left a local one, as .NET MAUI's own To methods do
		rig.View.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = heightProperty, Value = styleHeight } } };

		// Assert
		Assert.Equal(targetHeight, rig.View.HeightRequest);
	}

	[Theory]
	[MemberData(nameof(AnimationsReplacedAfterSomeFrames))]
	public void AnimateToAsync_StartedDuringAnAnimationUnderTheSameHandle_StartsFromTheValueTheAnimationReached(string tickerTimingName, int frameCountBeforeTheSecondAnimation, double secondTarget)
	{
		// Arrange
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var frames = RecordHeights(rig.View);

		var firstAnimationTask = StartHeightAnimation(rig);
		rig.PumpUntil(() => rig.FrameCount >= frameCountBeforeTheSecondAnimation);
		var reachedValue = rig.View.HeightRequest;
		var frameCountBeforeTheTakeover = frames.Count;

		// Act
		var secondAnimationTask = StartHeightAnimation(rig, secondTarget);
		rig.PumpUntil(() => secondAnimationTask.IsCompleted);
		rig.PumpQuietFrames();

		// Assert
		var stepOfTheSecondAnimation = Math.Abs(secondTarget - reachedValue) / framesInsideTheLength;
		var framesOfTheSecondAnimation = frames.Skip(frameCountBeforeTheTakeover).ToList();
		Assert.Equal(TaskStatus.RanToCompletion, firstAnimationTask.Status);
		Assert.Equal(TaskStatus.RanToCompletion, secondAnimationTask.Status);
		Assert.Equal(secondTarget, rig.View.HeightRequest);
		Assert.NotEmpty(framesOfTheSecondAnimation);
		Assert.True(Math.Abs(framesOfTheSecondAnimation[0] - reachedValue) <= (2 * stepOfTheSecondAnimation) + precision, FormattableString.Invariant($"The second animation started from {reachedValue} and its first frame was {framesOfTheSecondAnimation[0]}."));
		Assert.All(framesOfTheSecondAnimation, frame => Assert.InRange(frame, Math.Min(reachedValue, secondTarget) - precision, Math.Max(reachedValue, secondTarget) + precision));
	}

	[Theory]
	[MemberData(nameof(EndpointModesWithEveryTickerTiming))]
	public void AnimateToAsync_LetsTheReplacedAnimationsContinuationFinishBeforeItReadsItsStart(string endpointModeName, string tickerTimingName)
	{
		// Arrange
		const double valueWrittenByTheContinuation = 50;
		const double secondTarget = 70;
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var frames = RecordHeights(rig.View);
		var endpointMode = Enum.Parse<ValueAnimationEndpointMode>(endpointModeName);

		var firstAnimationTask = StartHeightAnimation(rig, endpointMode: endpointMode);
		var continuationTask = firstAnimationTask.ContinueWith(_ => rig.View.HeightRequest = valueWrittenByTheContinuation, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		rig.PumpUntil(() => rig.FrameCount >= 3);
		var frameCountBeforeTheTakeover = frames.Count;

		// Act
		var secondAnimationTask = StartHeightAnimation(rig, secondTarget, endpointMode: endpointMode);
		rig.PumpUntil(() => secondAnimationTask.IsCompleted);

		// Assert
		var framesOfTheSecondAnimation = frames.Skip(frameCountBeforeTheTakeover).ToList();
		Assert.True(continuationTask.IsCompleted);
		Assert.Equal(valueWrittenByTheContinuation, framesOfTheSecondAnimation[0]);
		Assert.All(framesOfTheSecondAnimation, frame => Assert.InRange(frame, valueWrittenByTheContinuation - precision, secondTarget + precision));
		Assert.Equal(secondTarget, rig.View.HeightRequest);
	}

	[Theory]
	[MemberData(nameof(NonFiniteEasingsWithEveryEndpointModeAndTickerTiming))]
	public void AnimateToAsync_SkipsStepsThatAreNotFiniteNumbers(string nonFiniteValueName, string endpointModeName, string tickerTimingName)
	{
		// Arrange
		var endpointMode = Enum.Parse<ValueAnimationEndpointMode>(endpointModeName);
		var nonFiniteValue = GetNonFiniteValue(nonFiniteValueName);
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var frames = RecordHeights(rig.View);

		// Act
		var animationTask = StartHeightAnimation(rig, easing: new Easing(progress => progress >= 0.5 ? nonFiniteValue : progress), endpointMode: endpointMode);
		rig.PumpUntil(() => animationTask.IsCompleted);
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(TaskStatus.RanToCompletion, animationTask.Status);
		Assert.NotEmpty(frames);
		Assert.All(frames, frame => Assert.True(double.IsFinite(frame), FormattableString.Invariant($"A frame wrote {frame}.")));
		Assert.Empty(rig.EscapedExceptions);

		if (endpointMode is ValueAnimationEndpointMode.Exact)
		{
			Assert.Equal(targetHeight, rig.View.HeightRequest);
		}
	}

	[Theory]
	[MemberData(nameof(EndpointModesWithEveryTickerTimingAndWhetherTheFrameInsideStartSeesNoTimePass))]
	public void AnimateToAsync_WithALengthOfZero_EndsAtTheTargetWithoutANonFiniteFrame(string endpointModeName, string tickerTimingName, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		// Arrange
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), doesTheFrameInsideStartSeeNoTimePass);
		var frames = RecordHeights(rig.View);

		// Act
		var animationTask = StartHeightAnimation(rig, length: 0, endpointMode: Enum.Parse<ValueAnimationEndpointMode>(endpointModeName));
		rig.PumpUntil(() => animationTask.IsCompleted);
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(TaskStatus.RanToCompletion, animationTask.Status);
		Assert.All(frames, frame => Assert.True(double.IsFinite(frame), FormattableString.Invariant($"A frame wrote {frame}.")));
		Assert.Equal(targetHeight, rig.View.HeightRequest);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(EndpointModesWithEveryTickerTiming))]
	public void AnimateToAsync_WithALengthOfZeroOnTheRealAnimationManager_EndsAtTheTargetWithoutANonFiniteFrame(string endpointModeName, string tickerTimingName)
	{
		// Arrange
		using var rig = new NonFiniteFrameTests.RealAnimationManagerRig(Enum.Parse<TickerTiming>(tickerTimingName));
		rig.View.HeightRequest = startHeight;
		var frames = RecordHeights(rig.View);

		// Act
		var animationTask = ValueAnimation.AnimateToAsync(rig.View, heightProperty, animationHandle, targetHeight, 0, null, Enum.Parse<ValueAnimationEndpointMode>(endpointModeName), TestContext.Current.CancellationToken);
		rig.PumpUntil(() => animationTask.IsCompleted && !rig.Ticker.IsRunning);
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(TaskStatus.RanToCompletion, animationTask.Status);
		Assert.All(frames, frame => Assert.True(double.IsFinite(frame), FormattableString.Invariant($"A frame wrote {frame}.")));
		Assert.Equal(targetHeight, rig.View.HeightRequest);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(EndpointModesWithEveryTickerTiming))]
	public void AnimateToAsync_WithSystemAnimationsOff_IsCompleteAtTheTargetWhenItReturns(string endpointModeName, string tickerTimingName)
	{
		// Arrange
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var frames = RecordHeights(rig.View);
		rig.Ticker.SwitchOffSystemAnimations();

		// Act
		var animationTask = StartHeightAnimation(rig, endpointMode: Enum.Parse<ValueAnimationEndpointMode>(endpointModeName));

		// Assert
		Assert.True(animationTask.IsCompletedSuccessfully, FormattableString.Invariant($"The animation was {animationTask.Status} right after the call."));
		Assert.Equal(targetHeight, rig.View.HeightRequest);
		Assert.Single(frames);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
	}

	[Theory]
	[MemberData(nameof(EndpointModesWithEveryTickerTiming))]
	public void AnimateToAsync_WithSystemAnimationsSwitchedOffMidRun_EndsAtTheTarget(string endpointModeName, string tickerTimingName)
	{
		// Arrange
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		var animationTask = StartHeightAnimation(rig, endpointMode: Enum.Parse<ValueAnimationEndpointMode>(endpointModeName));
		rig.PumpUntil(() => rig.FrameCount >= 3);

		// Act
		rig.Ticker.SwitchOffSystemAnimations();
		rig.PumpUntil(() => animationTask.IsCompleted);
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(TaskStatus.RanToCompletion, animationTask.Status);
		Assert.Equal(targetHeight, rig.View.HeightRequest);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimateToAsync_StartedOffTheDispatcherThread_WritesOnlyOnIt() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		// Arrange
		var view = dispatcherThread.CreateAnimatedView();
		view.HeightRequest = startHeight;

		// Act
		var animationTask = Task.Run(() => ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, targetHeight, 100, null, ValueAnimationEndpointMode.Exact, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
		await animationTask.WaitAsync(waitTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(targetHeight, view.HeightRequest);
		dispatcherThread.AssertNoChangeOffTheDispatcherThread("while the animation played");
	}, TestContext.Current.CancellationToken);

	// The dispatcher hop keeps the order: the replaced animation is aborted, and its continuation runs, before this animation reads its start, all on one thread
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimateToAsync_StartedOffTheDispatcherThreadDuringAnAnimation_StartsFromTheValueTheReplacedAnimationsContinuationWrote() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		// Arrange
		const double valueWrittenByTheContinuation = 50;
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		view.HeightRequest = startHeight;
		var frames = RecordHeights(view);
		var firstChangeTask = dispatcherThread.WaitForChangeAsync(view);
		var firstAnimationTask = ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, targetHeight, 2000, null, ValueAnimationEndpointMode.Exact, token);
		var continuationTask = firstAnimationTask.ContinueWith(_ => view.HeightRequest = valueWrittenByTheContinuation, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		await firstChangeTask;
		dispatcherThread.ShouldWaitForDispatchedWork = false;

		// Act
		var secondAnimationTask = Task.Run(() => ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, targetHeight, 100, null, ValueAnimationEndpointMode.Exact, token), token);
		await secondAnimationTask.WaitAsync(waitTimeout, token);
		await continuationTask.WaitAsync(waitTimeout, token);

		// Assert
		var indexOfTheContinuationsWrite = frames.IndexOf(valueWrittenByTheContinuation);
		Assert.True(indexOfTheContinuationsWrite >= 0, "The replaced animation's continuation never wrote");
		Assert.All(frames.Skip(indexOfTheContinuationsWrite), frame => Assert.InRange(frame, valueWrittenByTheContinuation - precision, targetHeight + precision));
		Assert.Equal(targetHeight, view.HeightRequest);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimateToAsync_StartedOffTheDispatcherThreadWhileTheDispatcherRefusesTheWork_Faults() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		// Arrange
		var view = dispatcherThread.CreateAnimatedView();
		dispatcherThread.ShouldRefuseDispatch = true;

		// Act
		var animationTask = Task.Run(() => ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, targetHeight, 100, null, ValueAnimationEndpointMode.Exact, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAsync<InvalidOperationException>(() => animationTask.WaitAsync(waitTimeout, TestContext.Current.CancellationToken));
	}, TestContext.Current.CancellationToken);

	[Theory]
	[MemberData(nameof(EndpointModesWithEveryTickerTiming))]
	public void AnimateToAsync_TokenCancelledMidRun_StopsWhereItIsAndEndsCanceled(string endpointModeName, string tickerTimingName)
	{
		// Arrange
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		using var cancellation = new CancellationTokenSource();
		var frames = RecordHeights(rig.View);

		var animationTask = StartHeightAnimation(rig, endpointMode: Enum.Parse<ValueAnimationEndpointMode>(endpointModeName), token: cancellation.Token);
		rig.PumpUntil(() => rig.FrameCount >= 5);
		var valueWhenCancelled = rig.View.HeightRequest;

		// Act
		cancellation.Cancel();
		rig.PumpUntil(() => animationTask.IsCompleted);
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(TaskStatus.Canceled, animationTask.Status);
		Assert.Equal(valueWhenCancelled, rig.View.HeightRequest);
		Assert.InRange(valueWhenCancelled, startHeight + precision, targetHeight - precision);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(EndpointModesWithEveryTickerTiming))]
	public void AnimateToAsync_WithAnAlreadyCancelledToken_LeavesTheRunningAnimationAlone(string endpointModeName, string tickerTimingName)
	{
		// Arrange
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);
		using var cancellation = new CancellationTokenSource();
		var endpointMode = Enum.Parse<ValueAnimationEndpointMode>(endpointModeName);

		var runningAnimationTask = StartHeightAnimation(rig, endpointMode: endpointMode);
		rig.PumpUntil(() => rig.FrameCount >= 3);
		cancellation.Cancel();

		// Act
		var cancelledAnimationTask = StartHeightAnimation(rig, 0, endpointMode: endpointMode, token: cancellation.Token);
		rig.PumpUntil(() => runningAnimationTask.IsCompleted && cancelledAnimationTask.IsCompleted);
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(TaskStatus.Canceled, cancelledAnimationTask.Status);
		Assert.Equal(TaskStatus.RanToCompletion, runningAnimationTask.Status);
		Assert.Equal(targetHeight, rig.View.HeightRequest);
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimateToAsync_TokenCancelledAfterANewerAnimationTookTheHandle_LeavesTheNewerAnimationRunning() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		// Arrange
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		view.HeightRequest = startHeight;
		using var replacedAnimationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChangeTask = dispatcherThread.WaitForChangeAsync(view);
		var replacedAnimationTask = ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, targetHeight, 2000, null, ValueAnimationEndpointMode.Exact, replacedAnimationTokenSource.Token);
		await firstChangeTask;

		// Act
		// The dispatcher must not run the abort that the pool thread's cancellation queues until the newer animation has taken the handle
		dispatcherThread.ShouldWaitForDispatchedWork = false;
		Task.Run(replacedAnimationTokenSource.Cancel, token).Wait(token);
		var newerAnimationTask = ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, startHeight, 200, null, ValueAnimationEndpointMode.Exact, token);
		await Task.Yield();
		await Task.Yield();

		// Assert
		Assert.True(view.AnimationIsRunning(animationHandle), "the replaced animation's token aborted the newer animation");

		// Act
		await newerAnimationTask.WaitAsync(waitTimeout, token);

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => replacedAnimationTask.WaitAsync(waitTimeout, token));
		Assert.Equal(startHeight, view.HeightRequest);
	}, TestContext.Current.CancellationToken);

	[Theory]
	[MemberData(nameof(EndpointModesWithEveryTickerTiming))]
	public void AnimateToAsync_EasingThatThrows_FaultsTheTaskAndStopsTheAnimation(string endpointModeName, string tickerTimingName)
	{
		// Arrange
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

		// Act
		var animationTask = StartHeightAnimation(rig, easing: easing, endpointMode: Enum.Parse<ValueAnimationEndpointMode>(endpointModeName));
		rig.PumpUntil(() => hasTheEasingThrown);

		// Assert
		// The animation must stop in the frame that threw, not run on to its natural end
		Assert.Equal(TaskStatus.Faulted, animationTask.Status);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());

		// Act
		rig.PumpUntil(() => animationTask.IsCompleted);
		rig.PumpQuietFrames();

		// Assert
		Assert.Same(exceptionOfTheEasing, animationTask.Exception?.InnerException);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
		Assert.Empty(rig.EscapedExceptions);
	}

	// Exact writes its first frame without the Easing, so only Eased can throw in the frame that Commit itself plays
	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void AnimateToAsync_EasingThatThrowsInTheFirstFrame_FaultsTheTaskAndStopsTheAnimationAtOnce(string tickerTimingName)
	{
		// Arrange
		var exceptionOfTheEasing = new InvalidOperationException("The easing failed.");
		using var rig = CreateRig(Enum.Parse<TickerTiming>(tickerTimingName), false);

		// Act
		var animationTask = StartHeightAnimation(rig, easing: new Easing(_ => throw exceptionOfTheEasing), endpointMode: ValueAnimationEndpointMode.Eased);

		// Assert
		Assert.True(animationTask.IsFaulted, FormattableString.Invariant($"The animation was {animationTask.Status} right after the call."));
		Assert.Same(exceptionOfTheEasing, animationTask.Exception?.InnerException);
		Assert.Equal(0, rig.View.GetTickingAnimationCount());
		Assert.Empty(rig.EscapedExceptions);
	}

	[Fact]
	public void AnimateToAsync_RejectsInvalidArgumentsAtTheCall()
	{
		// Arrange
		var view = new Label();

		// Act & Assert
		AssertThrowsAtTheCall<ArgumentNullException>(() => ValueAnimation.AnimateToAsync(null!, heightProperty, animationHandle, targetHeight, length, null, ValueAnimationEndpointMode.Exact, TestContext.Current.CancellationToken));
		AssertThrowsAtTheCall<ArgumentNullException>(() => ValueAnimation.AnimateToAsync(view, null!, animationHandle, targetHeight, length, null, ValueAnimationEndpointMode.Exact, TestContext.Current.CancellationToken));
		AssertThrowsAtTheCall<ArgumentNullException>(() => ValueAnimation.AnimateToAsync(view, heightProperty, null!, targetHeight, length, null, ValueAnimationEndpointMode.Exact, TestContext.Current.CancellationToken));
		AssertThrowsAtTheCall<ArgumentException>(() => ValueAnimation.AnimateToAsync(view, heightProperty, string.Empty, targetHeight, length, null, ValueAnimationEndpointMode.Exact, TestContext.Current.CancellationToken));
		AssertThrowsAtTheCall<ArgumentException>(() => ValueAnimation.AnimateToAsync(view, Label.TextProperty, animationHandle, targetHeight, length, null, ValueAnimationEndpointMode.Exact, TestContext.Current.CancellationToken));

		foreach (var nonFiniteTarget in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
		{
			AssertThrowsAtTheCall<ArgumentOutOfRangeException>(() => ValueAnimation.AnimateToAsync(view, heightProperty, animationHandle, nonFiniteTarget, length, null, ValueAnimationEndpointMode.Exact, TestContext.Current.CancellationToken));
		}
	}

	[Theory]
	[MemberData(nameof(EndpointModesWithEveryTickerTimingAndWhetherTheFrameInsideStartSeesNoTimePass))]
	public void AnimateToAsync_WritesNothingInMauisFinishedReplay(string endpointModeName, string tickerTimingName, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		// Arrange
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

		// Act
		var animationTask = StartHeightAnimation(rig, endpointMode: Enum.Parse<ValueAnimationEndpointMode>(endpointModeName));
		rig.PumpUntil(() => animationTask.IsCompleted);
		rig.PumpQuietFrames();

		// Assert
		Assert.Equal(TaskStatus.RanToCompletion, animationTask.Status);
		Assert.Equal(1, frames.Count(frame => frame == targetHeight));
		Assert.Equal(valueOfTheAppsHandler, rig.View.HeightRequest);
	}

	// Validation that moved into the async method would show up in the returned Task instead
	static void AssertThrowsAtTheCall<TException>(Func<Task> startAnimation) where TException : Exception =>
		Assert.Throws<TException>(() =>
		{
			var animationTask = startAnimation();
			Assert.Fail(FormattableString.Invariant($"The call returned a {animationTask.Status} Task instead of throwing."));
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

	static Task StartHeightAnimation(ManualFrameRig rig, double target = targetHeight, uint length = length, Easing? easing = null, ValueAnimationEndpointMode endpointMode = ValueAnimationEndpointMode.Eased, CancellationToken? token = null) =>
		ValueAnimation.AnimateToAsync(rig.View, heightProperty, animationHandle, target, length, easing, endpointMode, token ?? TestContext.Current.CancellationToken);

	static List<double> PlayTheMauiCallAndRecordItsFrames(string easingName, ValueAnimationEndpointMode endpointMode, TickerTiming timing, bool doesTheFrameInsideStartSeeNoTimePass)
	{
		using var rig = CreateRig(timing, doesTheFrameInsideStartSeeNoTimePass);
		var frames = RecordHeights(rig.View);
		var view = rig.View;
		var easing = GetEasing(easingName);

		if (endpointMode is ValueAnimationEndpointMode.Eased)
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

	static TheoryData<string, string, bool> BuildEndpointModesWithEveryTickerTimingAndWhetherTheFrameInsideStartSeesNoTimePass()
	{
		var rows = new TheoryData<string, string, bool>();

		foreach (var endpointMode in Enum.GetValues<ValueAnimationEndpointMode>())
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(endpointMode.ToString(), timing.ToString(), false);
			}

			rows.Add(endpointMode.ToString(), nameof(TickerTiming.TickerRestartsInsideStart), true);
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

	static TheoryData<string, string> BuildEndpointModesWithEveryTickerTiming()
	{
		var rows = new TheoryData<string, string>();

		foreach (var endpointMode in Enum.GetValues<ValueAnimationEndpointMode>())
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(endpointMode.ToString(), timing.ToString());
			}
		}

		return rows;
	}

	static TheoryData<string, string, string, bool> BuildEasingsWithEveryEndpointModeAndTickerTiming()
	{
		var rows = new TheoryData<string, string, string, bool>();
		string[] easingNames = [nameof(Easing.Linear), nameof(Easing.CubicInOut), nameof(Easing.SpringOut), nameof(EasingThatEndsHalfway), nameof(EasingThatStartsHalfway)];

		foreach (var easingName in easingNames)
		{
			foreach (var endpointMode in Enum.GetValues<ValueAnimationEndpointMode>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(easingName, endpointMode.ToString(), timing.ToString(), false);
				}

				rows.Add(easingName, endpointMode.ToString(), nameof(TickerTiming.TickerRestartsInsideStart), true);
			}
		}

		return rows;
	}

	static TheoryData<string, int, double> BuildAnimationsReplacedAfterSomeFrames()
	{
		var rows = new TheoryData<string, int, double>();

		foreach (var timing in Enum.GetValues<TickerTiming>())
		{
			foreach (var frameCount in new[] { 1, 3, 6 })
			{
				rows.Add(timing.ToString(), frameCount, 0);
				rows.Add(timing.ToString(), frameCount, 60);
			}
		}

		return rows;
	}

	static TheoryData<string, string, string> BuildNonFiniteEasingsWithEveryEndpointModeAndTickerTiming()
	{
		var rows = new TheoryData<string, string, string>();

		foreach (var nonFiniteValueName in new[] { nameof(double.NaN), nameof(double.PositiveInfinity), nameof(double.NegativeInfinity) })
		{
			foreach (var endpointMode in Enum.GetValues<ValueAnimationEndpointMode>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(nonFiniteValueName, endpointMode.ToString(), timing.ToString());
				}
			}
		}

		return rows;
	}

	static class EasingThatEndsHalfway;

	static class EasingThatStartsHalfway;
}