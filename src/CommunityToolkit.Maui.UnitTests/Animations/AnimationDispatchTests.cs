using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// An animation started on the thread pool captures no SynchronizationContext, so unless it moves to the view's dispatcher
// first, its continuations write the view's properties (and so the platform view) from the thread pool
public class AnimationDispatchTests : BaseTest
{
	const uint animationLength = 200;
	// Only a stopped animation returns the view within the wait timeout
	const uint lengthLongerThanTheWaitTimeout = 60_000;
	const double precision = 0.001;
	static readonly BindableProperty[] animatedProperties = [VisualElement.OpacityProperty, VisualElement.ScaleProperty, VisualElement.RotationProperty, VisualElement.RotationXProperty, VisualElement.RotationYProperty, VisualElement.ScaleXProperty, VisualElement.ScaleYProperty, VisualElement.TranslationXProperty, VisualElement.TranslationYProperty, VisualElement.AnchorYProperty];
	static readonly TimeSpan waitTimeout = TimeSpan.FromSeconds(5);

	public static TheoryData<string> AnimationNames { get; } = [nameof(FadeAnimation), nameof(ScaleAnimation), nameof(RotateAnimation), nameof(FlipHorizontalAnimation), nameof(FlipVerticalAnimation), nameof(ShakeAnimation), nameof(TadaAnimation), nameof(HeartbeatAnimation), nameof(RubberBandAnimation), nameof(BounceAnimation), nameof(SwingAnimation), nameof(WobbleAnimation)];

	public static TheoryData<string> FadeScaleOrRotateAnimationNames { get; } = [nameof(FadeAnimation), nameof(ScaleAnimation), nameof(RotateAnimation), nameof(FlipHorizontalAnimation), nameof(FlipVerticalAnimation)];

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationNames))]
	public Task Animate_StartedOffTheDispatcherThreadAndCompleted_ChangesTheViewOnlyOnTheDispatcherThread(string animationName) => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var animation = CreateAnimation(animationName);
		var view = dispatcherThread.CreateAnimatedView();
		var originalValues = CaptureValues(view);

		await Task.Run(() => animation.Animate(view, TestContext.Current.CancellationToken)).WaitAsync(waitTimeout, TestContext.Current.CancellationToken);

		dispatcherThread.AssertNoChangeOffTheDispatcherThread("while the animation played");
		AssertValuesEqual(view, originalValues);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationNames))]
	public Task Animate_StartedOffTheDispatcherThreadAndCancelled_ChangesTheViewOnlyOnTheDispatcherThreadAndEndsCanceled(string animationName) => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var animation = CreateAnimation(animationName);
		var view = dispatcherThread.CreateAnimatedView();
		var originalValues = CaptureValues(view);
		using var cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		var firstChange = dispatcherThread.WaitForChangeAsync(view);
		var run = Task.Run(() => animation.Animate(view, cancellationTokenSource.Token));
		await firstChange;

		// Cancel, not CancelAsync: MAUI's animation bookkeeping is not thread-safe, so the abort must run on the thread that ticks the animations
		cancellationTokenSource.Cancel();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(waitTimeout, TestContext.Current.CancellationToken));

		Assert.True(run.IsCanceled, $"The run ended {run.Status}, expected Canceled.");
		dispatcherThread.AssertNoChangeOffTheDispatcherThread("while the animation was cancelled");
		AssertValuesEqual(view, originalValues);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationNames))]
	public Task Animate_StartedOffTheDispatcherThreadWhileTheDispatcherRefusesTheWork_Faults(string animationName) => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var animation = CreateAnimation(animationName);
		var view = dispatcherThread.CreateAnimatedView();
		dispatcherThread.ShouldRefuseDispatch = true;

		var run = Task.Run(() => animation.Animate(view, TestContext.Current.CancellationToken));

		await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(waitTimeout, TestContext.Current.CancellationToken));
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task Animate_SupersededRunCancelledOffTheDispatcherThread_DoesNotAbortTheNewRun() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		using var supersededRunTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChange = dispatcherThread.WaitForChangeAsync(view);
		var supersededRun = new TadaAnimation { Length = 2000 }.Animate(view, supersededRunTokenSource.Token);
		await firstChange;

		// The dispatcher must not run the abort that the pool thread's cancellation queues until the new run has taken the handle
		dispatcherThread.ShouldWaitForDispatchedWork = false;
		Task.Run(supersededRunTokenSource.Cancel, token).Wait(token);
		var newRun = new TadaAnimation { Length = animationLength }.Animate(view, token);
		await Task.Yield();
		await Task.Yield();

		Assert.True(view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle), "the superseded run's token aborted the new run");
		await newRun.WaitAsync(waitTimeout, token);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => supersededRun.WaitAsync(waitTimeout, token));
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task Animate_SupersededFadeScaleOrRotateRunCancelledOffTheDispatcherThread_DoesNotAbortTheNewRun(string animationName) => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		var originalValues = CaptureValues(view);
		var (property, peak) = GetFadeScaleOrRotatePropertyAndPeak(animationName, view);
		using var supersededRunTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChange = dispatcherThread.WaitForChangeAsync(view);
		var supersededRun = CreateFadeScaleOrRotateAnimation(animationName, 2000).Animate(view, supersededRunTokenSource.Token);
		await firstChange;

		// The dispatcher must not run the abort that the pool thread's cancellation queues until the new run has taken the handle
		dispatcherThread.ShouldWaitForDispatchedWork = false;
		Task.Run(supersededRunTokenSource.Cancel, token).Wait(token);
		var elapsedMillisecondsBeforeTheNewRun = view.GetElapsedAnimationMilliseconds();
		var peakReachedTask = WaitForValueAsync(view, property, value => Math.Abs(value - peak) <= precision, token);
		var newRun = CreateFadeScaleOrRotateAnimation(animationName, animationLength).Animate(view, token);

		await newRun.WaitAsync(waitTimeout, token);
		await peakReachedTask;
		Assert.True(view.GetElapsedAnimationMilliseconds() - elapsedMillisecondsBeforeTheNewRun >= animationLength, "the superseded run's token aborted the new run before its full length");
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => supersededRun.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, originalValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task Animate_CancelledWhileItsStartWaitsOnABusyDispatcher_DoesNotStopTheRunningAnimationOrAnimateTheView() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		var translationYChanges = new ConcurrentQueue<double>();
		using var runningAnimationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		using var cancelledAnimationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChange = dispatcherThread.WaitForChangeAsync(view);
		var runningAnimation = new TadaAnimation { Length = 2000 }.Animate(view, runningAnimationTokenSource.Token);
		await firstChange;
		view.PropertyChanged += RecordTranslationY;

		// The pool thread's dispatch only queues the start, and this turn keeps the dispatcher from running it until the token is cancelled
		dispatcherThread.ShouldWaitForDispatchedWork = false;
		Task? cancelledAnimationTask = null;
		Task.Run(() =>
		{
			cancelledAnimationTask = new BounceAnimation { Length = animationLength }.Animate(view, cancelledAnimationTokenSource.Token);
		}, token).Wait(token);
		Task.Run(cancelledAnimationTokenSource.Cancel, token).Wait(token);

		Assert.NotNull(cancelledAnimationTask);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelledAnimationTask.WaitAsync(waitTimeout, token));
		Assert.True(cancelledAnimationTask.IsCanceled, $"The cancelled run ended {cancelledAnimationTask.Status}, expected Canceled.");
		Assert.False(runningAnimation.IsCompleted, "The cancelled run's start stopped the animation that was running.");
		await dispatcherThread.WaitForChangeAsync(view);
		Assert.True(view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle), "The animation that was running no longer runs.");
		Assert.Empty(translationYChanges);

		dispatcherThread.ShouldWaitForDispatchedWork = true;
		await runningAnimationTokenSource.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runningAnimation.WaitAsync(waitTimeout, token));

		void RecordTranslationY(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == VisualElement.TranslationYProperty.PropertyName)
			{
				translationYChanges.Enqueue(view.TranslationY);
			}
		}
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(FadeAnimation))]
	[InlineData(nameof(ScaleAnimation))]
	public Task AnimationBehaviorTriggeredOffTheDispatcherThreadMidRun_RestartsWithoutReturningTheViewToRestAndChangesItOnlyOnTheDispatcherThread(string animationName) => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		var originalValues = CaptureValues(view);
		var (property, target) = GetFadeScaleOrRotatePropertyAndTarget(animationName);
		var originalValue = (double)view.GetValue(property);
		var behavior = new AnimationBehavior { AnimationType = CreateFadeScaleOrRotateAnimation(animationName, 1000) };
		view.Behaviors.Add(behavior);

		var firstChange = dispatcherThread.WaitForChangeAsync(view);
		behavior.AnimateCommand.Execute(CancellationToken.None);
		await firstChange;

		var valuesFromTheReTrigger = new List<double>();
		view.PropertyChanged += RecordValue;
		var peakReachedTask = WaitForValueAsync(view, property, value => Math.Abs(value - target) <= precision, token);
		// The dispatcher thread stays free: only a stop and start in one turn keeps the view from returning to rest in between
		await Task.Run(() => behavior.AnimateCommand.Execute(CancellationToken.None), token);
		await peakReachedTask;
		view.PropertyChanged -= RecordValue;

		Assert.DoesNotContain(originalValue, valuesFromTheReTrigger);

		await WaitForValueAsync(view, property, value => value == originalValue, token);
		dispatcherThread.AssertNoChangeOffTheDispatcherThread("while the re-triggered animation replaced the run");
		AssertValuesEqual(view, originalValues);

		void RecordValue(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == property.PropertyName)
			{
				valuesFromTheReTrigger.Add((double)view.GetValue(property));
			}
		}
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(FadeAnimation))]
	[InlineData(nameof(ScaleAnimation))]
	public Task AnimationBehaviorTriggeredOffTheDispatcherThreadWithACancelledTokenMidRun_StopsTheRunningAnimationWithoutAnException(string animationName) => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		var originalValues = CaptureValues(view);
		var (property, _) = GetFadeScaleOrRotatePropertyAndTarget(animationName);
		var originalValue = (double)view.GetValue(property);
		var behavior = new AnimationBehavior { AnimationType = CreateFadeScaleOrRotateAnimation(animationName, lengthLongerThanTheWaitTimeout) };
		view.Behaviors.Add(behavior);
		using var cancelledTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		await cancelledTokenSource.CancelAsync();

		var firstChange = dispatcherThread.WaitForChangeAsync(view);
		behavior.AnimateCommand.Execute(CancellationToken.None);
		await firstChange;

		var backAtRestTask = WaitForValueAsync(view, property, value => value == originalValue, token);
		await Task.Run(() => behavior.AnimateCommand.Execute(cancelledTokenSource.Token), token);

		await backAtRestTask;
		Assert.False(view.AnimationIsRunning(nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync)) || view.AnimationIsRunning(nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync)));
		dispatcherThread.AssertNoChangeOffTheDispatcherThread("while the cancelled trigger stopped the animation");
		AssertValuesEqual(view, originalValues);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(FadeAnimation))]
	[InlineData(nameof(ScaleAnimation))]
	public Task AnimationBehaviorTriggeredOffTheDispatcherThreadMidRun_StartsTheNewRunOnTheDispatcherThread(string animationName) => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		var (property, _) = GetFadeScaleOrRotatePropertyAndTarget(animationName);
		var animation = new StartRecordingAnimation(CreateFadeScaleOrRotateAnimation(animationName, 1000));
		var behavior = new AnimationBehavior { AnimationType = animation };
		view.Behaviors.Add(behavior);

		var firstChange = dispatcherThread.WaitForChangeAsync(view);
		behavior.AnimateCommand.Execute(CancellationToken.None);
		await firstChange;

		await Task.Run(() => behavior.AnimateCommand.Execute(CancellationToken.None), token);
		var valueWhenReTriggered = (double)view.GetValue(property);
		await WaitForValueAsync(view, property, value => Math.Abs(value - valueWhenReTriggered) > precision, token);

		Assert.Equal([false, false], animation.IsDispatchRequiredAtEachStart);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationNames))]
	public Task Animate_StartedOffTheDispatcherThread_PlaysWithTheLengthAndEasingTheAnimationHasWhenItsStartRuns(string animationName) => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var animation = CreateAnimation(animationName);
		animation.Length = lengthLongerThanTheWaitTimeout;
		animation.Easing = Easing.Linear;
		var view = dispatcherThread.CreateAnimatedView();
		var originalValues = CaptureValues(view);
		var easingCallCount = 0;

		dispatcherThread.ShouldWaitForDispatchedWork = false;
		Task? run = null;
		Task.Run(() => { run = animation.Animate(view, token); }, token).Wait(token);

		animation.Length = animationLength;
		animation.Easing = new Easing(progress =>
		{
			Interlocked.Increment(ref easingCallCount);
			return progress;
		});
		dispatcherThread.ShouldWaitForDispatchedWork = true;

		Assert.NotNull(run);
		await run.WaitAsync(waitTimeout, token);

		Assert.True(easingCallCount > 0, "The run did not play with the Easing the animation had when its start ran.");
		dispatcherThread.AssertNoChangeOffTheDispatcherThread("while the animation played");
		AssertValuesEqual(view, originalValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ShakeAnimation_StartedOffTheDispatcherThreadWithItsReducingAmountSetTo0BeforeItsStartRuns_FaultsWithoutMovingTheView() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var animation = new ShakeAnimation { ReducingAmount = 5, Length = animationLength };
		var view = dispatcherThread.CreateAnimatedView();
		var originalValues = CaptureValues(view);
		var translationXChangeCount = 0;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == VisualElement.TranslationXProperty.PropertyName)
			{
				Interlocked.Increment(ref translationXChangeCount);
			}
		};

		dispatcherThread.ShouldWaitForDispatchedWork = false;
		Task? run = null;
		Task.Run(() => { run = animation.Animate(view, token); }, token).Wait(token);

		animation.ReducingAmount = 0;
		dispatcherThread.ShouldWaitForDispatchedWork = true;

		Assert.NotNull(run);
		var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => run.WaitAsync(waitTimeout, token));

		Assert.Equal(nameof(ShakeAnimation.ReducingAmount), exception.ParamName);
		Assert.Equal(0, translationXChangeCount);
		AssertValuesEqual(view, originalValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimationBehaviorTriggeredOffTheDispatcherThread_PlaysTheAnimationTypeTheBehaviorHasWhenItsStartRuns() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		var replacedAnimation = new StartRecordingAnimation(CreateFadeScaleOrRotateAnimation(nameof(FadeAnimation), lengthLongerThanTheWaitTimeout));
		var replacingAnimation = new StartRecordingAnimation(CreateFadeScaleOrRotateAnimation(nameof(FadeAnimation), animationLength));
		var behavior = new AnimationBehavior { AnimationType = replacedAnimation };
		view.Behaviors.Add(behavior);

		dispatcherThread.ShouldWaitForDispatchedWork = false;
		Task.Run(() => behavior.AnimateCommand.Execute(CancellationToken.None), token).Wait(token);

		behavior.AnimationType = replacingAnimation;
		dispatcherThread.ShouldWaitForDispatchedWork = true;
		await WaitForValueAsync(view, VisualElement.OpacityProperty, value => Math.Abs(value - 0.2) <= precision, token);

		Assert.Empty(replacedAnimation.IsDispatchRequiredAtEachStart);
		Assert.Single(replacingAnimation.IsDispatchRequiredAtEachStart);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimationBehaviorTriggeredOffTheDispatcherThreadAndDetachedBeforeItsStartRuns_DoesNotAnimateTheView() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var view = dispatcherThread.CreateAnimatedView();
		var originalValues = CaptureValues(view);
		var animation = new StartRecordingAnimation(CreateFadeScaleOrRotateAnimation(nameof(FadeAnimation), lengthLongerThanTheWaitTimeout));
		var behavior = new AnimationBehavior { AnimationType = animation };
		view.Behaviors.Add(behavior);

		dispatcherThread.ShouldWaitForDispatchedWork = false;
		Task.Run(() => behavior.AnimateCommand.Execute(CancellationToken.None), token).Wait(token);

		view.Behaviors.Remove(behavior);
		dispatcherThread.ShouldWaitForDispatchedWork = true;
		await Task.Yield();
		await Task.Yield();

		Assert.Empty(animation.IsDispatchRequiredAtEachStart);
		Assert.False(view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle) || view.AnimationIsRunning(nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync)));
		AssertValuesEqual(view, originalValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimationBehaviorTriggeredOffTheDispatcherThreadAndMovedToAnotherViewBeforeItsStartRuns_AnimatesNeitherView() => RunOnDispatcherThreadAsync(async dispatcherThread =>
	{
		var token = TestContext.Current.CancellationToken;
		var triggeredView = dispatcherThread.CreateAnimatedView();
		var nextView = dispatcherThread.CreateAnimatedView();
		var originalValuesOfTheTriggeredView = CaptureValues(triggeredView);
		var originalValuesOfTheNextView = CaptureValues(nextView);
		var animation = new StartRecordingAnimation(CreateFadeScaleOrRotateAnimation(nameof(FadeAnimation), lengthLongerThanTheWaitTimeout));
		var behavior = new AnimationBehavior { AnimationType = animation };
		triggeredView.Behaviors.Add(behavior);

		dispatcherThread.ShouldWaitForDispatchedWork = false;
		Task.Run(() => behavior.AnimateCommand.Execute(CancellationToken.None), token).Wait(token);

		triggeredView.Behaviors.Remove(behavior);
		nextView.Behaviors.Add(behavior);
		dispatcherThread.ShouldWaitForDispatchedWork = true;
		await Task.Yield();
		await Task.Yield();

		Assert.Empty(animation.IsDispatchRequiredAtEachStart);
		Assert.False(nextView.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle) || nextView.AnimationIsRunning(nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync)));
		AssertValuesEqual(triggeredView, originalValuesOfTheTriggeredView);
		AssertValuesEqual(nextView, originalValuesOfTheNextView);
	}, TestContext.Current.CancellationToken);

	static Task WaitForValueAsync(VisualElement view, BindableProperty property, Func<double, bool> isExpectedValue, CancellationToken token)
	{
		var conditionMetSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		view.PropertyChanged += HandlePropertyChanged;

		return conditionMetSource.Task.WaitAsync(waitTimeout, token);

		void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == property.PropertyName && isExpectedValue((double)view.GetValue(property)))
			{
				view.PropertyChanged -= HandlePropertyChanged;
				conditionMetSource.TrySetResult();
			}
		}
	}

	static (BindableProperty Property, double Target) GetFadeScaleOrRotatePropertyAndTarget(string animationName) => animationName switch
	{
		nameof(FadeAnimation) => (VisualElement.OpacityProperty, 0.2),
		nameof(ScaleAnimation) => (VisualElement.ScaleProperty, 1.6),
		_ => throw new NotSupportedException(animationName)
	};

	static BaseAnimation CreateFadeScaleOrRotateAnimation(string animationName, uint length) => animationName switch
	{
		nameof(FadeAnimation) => new FadeAnimation { Opacity = 0.2, Length = length },
		nameof(ScaleAnimation) => new ScaleAnimation { Scale = 1.6, Length = length },
		nameof(RotateAnimation) => new RotateAnimation { Rotation = 180, Length = length },
		nameof(FlipHorizontalAnimation) => new FlipHorizontalAnimation { Rotation = 90, Length = length },
		nameof(FlipVerticalAnimation) => new FlipVerticalAnimation { Rotation = 90, Length = length },
		_ => throw new NotSupportedException(animationName)
	};

	static (BindableProperty Property, double Peak) GetFadeScaleOrRotatePropertyAndPeak(string animationName, VisualElement view) => animationName switch
	{
		nameof(FadeAnimation) => (VisualElement.OpacityProperty, 0.2),
		nameof(ScaleAnimation) => (VisualElement.ScaleProperty, 1.6),
		nameof(RotateAnimation) => (VisualElement.RotationProperty, view.Rotation + 180),
		nameof(FlipHorizontalAnimation) => (VisualElement.RotationYProperty, 90),
		nameof(FlipVerticalAnimation) => (VisualElement.RotationXProperty, 90),
		_ => throw new NotSupportedException(animationName)
	};

	static BaseAnimation CreateAnimation(string animationName) => animationName switch
	{
		nameof(FadeAnimation) => new FadeAnimation { Opacity = 0.2, Length = animationLength },
		nameof(ScaleAnimation) => new ScaleAnimation { Scale = 1.6, Length = animationLength },
		nameof(RotateAnimation) => new RotateAnimation { Rotation = 180, Length = animationLength },
		nameof(FlipHorizontalAnimation) => new FlipHorizontalAnimation { Rotation = 90, Length = animationLength },
		nameof(FlipVerticalAnimation) => new FlipVerticalAnimation { Rotation = 90, Length = animationLength },
		nameof(ShakeAnimation) => new ShakeAnimation { Length = animationLength },
		nameof(TadaAnimation) => new TadaAnimation { Length = animationLength },
		nameof(HeartbeatAnimation) => new HeartbeatAnimation { Length = animationLength },
		nameof(RubberBandAnimation) => new RubberBandAnimation { Length = animationLength },
		nameof(BounceAnimation) => new BounceAnimation { Length = animationLength },
		nameof(SwingAnimation) => new SwingAnimation { Length = animationLength },
		nameof(WobbleAnimation) => new WobbleAnimation { Length = animationLength },
		_ => throw new NotSupportedException(animationName)
	};

	static (BindableProperty Property, double Value)[] CaptureValues(VisualElement view) =>
		[.. animatedProperties.Select(property => (property, (double)view.GetValue(property)))];

	static void AssertValuesEqual(VisualElement view, (BindableProperty Property, double Value)[] expectedValues)
	{
		foreach (var (property, expectedValue) in expectedValues)
		{
			var actualValue = (double)view.GetValue(property);
			Assert.True(Math.Abs(actualValue - expectedValue) <= precision, $"{property.PropertyName} is {actualValue}, expected {expectedValue}.");
		}
	}

	static Task RunOnDispatcherThreadAsync(Func<DispatcherThread, Task> runTest, CancellationToken token) =>
		Task.Run(() => UndisposedAsyncContext.Run(() => runTest(new DispatcherThread())), token);

	sealed class StartRecordingAnimation(BaseAnimation inner) : BaseAnimation
	{
		readonly ConcurrentQueue<bool> isDispatchRequiredAtEachStart = new();

		public IReadOnlyCollection<bool> IsDispatchRequiredAtEachStart => isDispatchRequiredAtEachStart;

		public override Task Animate(VisualElement view, CancellationToken token = default)
		{
			isDispatchRequiredAtEachStart.Enqueue(view.Dispatcher.IsDispatchRequired);
			return inner.Animate(view, token);
		}
	}

	// Stands for the UI thread of an app: its SynchronizationContext is not the default one, and a dispatch from any other thread queues to it.
	// Unless told otherwise, that thread runs the dispatched action, and everything the action queued, before the dispatching thread goes on
	sealed class DispatcherThread : IDispatcher
	{
		readonly int threadId = Environment.CurrentManagedThreadId;
		readonly SynchronizationContext synchronizationContext = SynchronizationContext.Current ?? throw new InvalidOperationException("Run on an AsyncContext.");
		readonly ConcurrentQueue<string> changesOffTheDispatcherThread = new();

		public DispatcherThread() => DispatcherProvider.SetCurrent(new Provider(this));

		public bool ShouldRefuseDispatch { get; set; }

		public bool ShouldWaitForDispatchedWork { get; set; } = true;

		public bool IsDispatchRequired => Environment.CurrentManagedThreadId != threadId;

		public Label CreateAnimatedView()
		{
			var label = new Label
			{
				Opacity = 0.9,
				Scale = 0.8,
				Rotation = 30,
				RotationX = 20,
				RotationY = 10,
				ScaleX = 1.1,
				ScaleY = 0.9,
				TranslationX = 12,
				TranslationY = 7,
				AnchorY = 0.7
			};
			label.EnableAnimations();
			label.PropertyChanged += RecordChangeOffTheDispatcherThread;

			return label;
		}

		public Task WaitForChangeAsync(VisualElement view)
		{
			var changeSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			view.PropertyChanged += HandlePropertyChanged;

			return changeSource.Task.WaitAsync(waitTimeout, TestContext.Current.CancellationToken);

			void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e)
			{
				view.PropertyChanged -= HandlePropertyChanged;
				changeSource.TrySetResult();
			}
		}

		public void AssertNoChangeOffTheDispatcherThread(string moment) =>
			Assert.True(changesOffTheDispatcherThread.IsEmpty, $"The view changed off the dispatcher thread {moment}: {string.Join(", ", changesOffTheDispatcherThread)}.");

		public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

		public bool Dispatch(Action action)
		{
			if (ShouldRefuseDispatch)
			{
				return false;
			}

			if (!IsDispatchRequired || !ShouldWaitForDispatchedWork)
			{
				synchronizationContext.Post(_ => action(), null);
				return true;
			}

			using var dispatchedWorkRanSignal = new ManualResetEventSlim();
			synchronizationContext.Post(_ =>
			{
				try
				{
					action();
				}
				finally
				{
					synchronizationContext.Post(_ => dispatchedWorkRanSignal.Set(), null);
				}
			}, null);

			if (!dispatchedWorkRanSignal.Wait(waitTimeout))
			{
				throw new TimeoutException("The dispatcher thread did not run the dispatched action.");
			}

			return true;
		}

		public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);

		void RecordChangeOffTheDispatcherThread(object? sender, PropertyChangedEventArgs e)
		{
			if (IsDispatchRequired)
			{
				changesOffTheDispatcherThread.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{e.PropertyName} on thread {Environment.CurrentManagedThreadId}"));
			}
		}

		sealed class Provider(IDispatcher dispatcher) : IDispatcherProvider
		{
			public IDispatcher GetForCurrentThread() => dispatcher;
		}
	}
}