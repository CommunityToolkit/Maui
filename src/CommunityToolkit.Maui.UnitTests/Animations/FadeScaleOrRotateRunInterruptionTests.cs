using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

public class FadeScaleOrRotateRunInterruptionTests : BaseAnimationTest
{
	public static TheoryData<string> FadeScaleOrRotateAnimationNames { get; } = [nameof(FadeAnimation), nameof(ScaleAnimation), nameof(RotateAnimation), nameof(FlipHorizontalAnimation), nameof(FlipVerticalAnimation)];

	public static TheoryData<string> RoundTripAnimationNames { get; } = [nameof(FadeAnimation), nameof(ScaleAnimation), nameof(FlipHorizontalAnimation), nameof(FlipVerticalAnimation)];

	public static TheoryData<string, bool> FadeScaleOrRotateAnimationsAndWhetherCancelAnimationsComesFirst { get; } = new()
	{
		{ nameof(FadeAnimation), false }, { nameof(FadeAnimation), true },
		{ nameof(ScaleAnimation), false }, { nameof(ScaleAnimation), true },
		{ nameof(RotateAnimation), false }, { nameof(RotateAnimation), true },
		{ nameof(FlipHorizontalAnimation), false }, { nameof(FlipHorizontalAnimation), true },
		{ nameof(FlipVerticalAnimation), false }, { nameof(FlipVerticalAnimation), true },
	};

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task CancelAnimationsMidRun_ReturnsTheViewToItsStartingValuesAndCompletes(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, handle) = GetPropertyAndHandle(animationName);

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = CreateAnimation(animationName, 1000).Animate(view, token);
		await firstChangeTask;

		using var restores = new OriginalValueWrites(view, property, startingValues[IndexOf(property)]);
		view.CancelAnimations();
		await runTask.WaitAsync(waitTimeout, token);

		runTask.IsCompletedSuccessfully.Should().BeTrue();
		AssertValuesEqual(view, startingValues);
		restores.Count.Should().Be(1);
		view.AnimationIsRunning(handle).Should().BeFalse();
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(RoundTripAnimationNames))]
	public Task CancelAnimationsOnTheWayBack_ReturnsTheViewToItsStartingValues(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, _) = GetPropertyAndHandle(animationName);
		var animation = CreateAnimation(animationName, 1000);
		var peak = GetPeak(animationName, animation, startingValues[IndexOf(property)]);
		var originalValue = startingValues[IndexOf(property)];

		var returningTask = WaitForPropertyAsync(view, property, token, value => Math.Abs(value - peak) <= precision, value => Math.Abs(value - peak) > Math.Abs(peak - originalValue) / 3);
		var runTask = animation.Animate(view, token);
		await returningTask;

		view.CancelAnimations();
		await runTask.WaitAsync(waitTimeout, token);

		runTask.IsCompletedSuccessfully.Should().BeTrue();
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task AnimationBehaviorTriggeredAgainMidRun_RestartsWithoutReturningTheViewFirst(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var animation = new ObservedAnimation(CreateAnimation(animationName, 1000));
		var behavior = new AnimationBehavior { AnimationType = animation };
		var view = CreateAnimatedViewWithNonDefaultValues();
		view.Behaviors.Add(behavior);
		var startingValues = CaptureValues(view);
		var (property, _) = GetPropertyAndHandle(animationName);

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		behavior.AnimateCommand.Execute(token);
		await firstChangeTask;

		using (var restores = new OriginalValueWrites(view, property, startingValues[IndexOf(property)]))
		{
			behavior.AnimateCommand.Execute(token);
			await WaitForFramesAsync(view, 3, token);
			restores.Count.Should().Be(0, "the interrupted run must leave the view to the replacing run in the same turn");
		}

		await animation.WaitForEndedAnimationsAsync(2, token);
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation), nameof(TadaAnimation))]
	[InlineData(nameof(ScaleAnimation), nameof(HeartbeatAnimation))]
	[InlineData(nameof(RotateAnimation), nameof(SwingAnimation))]
	[InlineData(nameof(RotateAnimation), nameof(WobbleAnimation))]
	[InlineData(nameof(RotateAnimation), nameof(TadaAnimation))]
	public Task KeyframeAnimationStartedMidRun_StopsTheRunWithoutItReturningTheViewFirst(string fadeScaleOrRotateAnimationName, string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, _) = GetPropertyAndHandle(fadeScaleOrRotateAnimationName);

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var fadeScaleOrRotateRunTask = CreateAnimation(fadeScaleOrRotateAnimationName, 1000).Animate(view, token);
		await firstChangeTask;

		Task keyframeAnimationRunTask;
		using (var restores = new OriginalValueWrites(view, property, startingValues[IndexOf(property)]))
		{
			keyframeAnimationRunTask = CreateAnimation(keyframeAnimationName, functionalTestLength).Animate(view, token);
			await WaitForFramesAsync(view, 3, token);
			restores.Count.Should().Be(0, "the interrupted Fade, Scale or Rotate run must leave the view to the keyframe animation");
		}

		await Task.WhenAll(fadeScaleOrRotateRunTask, keyframeAnimationRunTask).WaitAsync(waitTimeout, token);
		fadeScaleOrRotateRunTask.IsCompletedSuccessfully.Should().BeTrue();
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(true)]
	[InlineData(false)]
	public Task AppFadeToAsyncStartedMidRun_TheInterruptedFadeAnimationDoesNotReturnTheView(bool shouldCancelAnimationsFirst) => RunOnSingleThreadAsync(async token =>
	{
		const double appTarget = 0.5;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var originalOpacity = view.Opacity;

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = new FadeAnimation { Opacity = 0.2, Length = 1000 }.Animate(view, token);
		await firstChangeTask;

		Task<bool> appFadeTask;
		using (var restores = new OriginalValueWrites(view, VisualElement.OpacityProperty, originalOpacity))
		{
			if (shouldCancelAnimationsFirst)
			{
				view.CancelAnimations();
			}

			appFadeTask = view.FadeToAsync(appTarget, functionalTestLength, Easing.Linear, token);
			await WaitForFramesAsync(view, 3, token);
			restores.Count.Should().Be(0, "the app's own FadeToAsync replaced the run");
		}

		await runTask.WaitAsync(waitTimeout, token);
		(await appFadeTask.WaitAsync(waitTimeout, token)).Should().BeFalse();
		view.Opacity.Should().BeApproximately(appTarget, precision);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationsAndWhetherCancelAnimationsComesFirst))]
	public Task AppsOwnMauiAnimationHoldingTheCurrentValueStartedMidRun_TheInterruptedRunDoesNotReturnTheView(string animationName, bool shouldCancelAnimationsFirst) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, _) = GetPropertyAndHandle(animationName);
		var originalValue = startingValues[IndexOf(property)];

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = CreateAnimation(animationName, 1000).Animate(view, token);
		await firstChangeTask;

		Task<bool> appRunTask;
		using (var restores = new OriginalValueWrites(view, property, originalValue))
		{
			if (shouldCancelAnimationsFirst)
			{
				view.CancelAnimations();
			}

			// Targeting the current value keeps the app's frames from changing it, so only the AnimationIsRunning guard can tell the run that another animation replaced it
			appRunTask = StartAppsMauiAnimation(animationName, view, (double)view.GetValue(property), token);
			await runTask.WaitAsync(waitTimeout, token);
			await appRunTask.WaitAsync(waitTimeout, token);
			restores.Count.Should().Be(0, "the app's own .NET MAUI animation replaced the run");
		}
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task CancelAnimationsThenTheAppSetsTheProperty_KeepsTheAppsValue(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		const double appValue = 0.55;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, _) = GetPropertyAndHandle(animationName);

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = CreateAnimation(animationName, 1000).Animate(view, token);
		await firstChangeTask;

		view.CancelAnimations();
		view.SetValue(property, appValue);
		await runTask.WaitAsync(waitTimeout, token);

		runTask.IsCompletedSuccessfully.Should().BeTrue();
		((double)view.GetValue(property)).Should().Be(appValue);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task SecondAnimationBehaviorOnTheSameView_ReturnsThePropertyTheFirstOneAnimated() => RunOnSingleThreadAsync(async token =>
	{
		var scaleAnimation = new ObservedAnimation(new ScaleAnimation { Scale = 1.6, Length = 1000 });
		var fadeAnimation = new ObservedAnimation(new FadeAnimation { Opacity = 0.2, Length = functionalTestLength });
		var scaleBehavior = new AnimationBehavior { AnimationType = scaleAnimation };
		var fadeBehavior = new AnimationBehavior { AnimationType = fadeAnimation };
		var view = CreateAnimatedViewWithNonDefaultValues();
		view.Behaviors.Add(scaleBehavior);
		view.Behaviors.Add(fadeBehavior);
		var startingValues = CaptureValues(view);

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		scaleBehavior.AnimateCommand.Execute(token);
		await firstChangeTask;

		using (var restores = new OriginalValueWrites(view, VisualElement.ScaleProperty, startingValues[IndexOf(VisualElement.ScaleProperty)]))
		{
			fadeBehavior.AnimateCommand.Execute(token);
			await WaitForFramesAsync(view, 3, token);
			restores.Count.Should().Be(1, "nothing else animates the scale, so the interrupted ScaleAnimation returns it");
			view.Scale.Should().Be(startingValues[IndexOf(VisualElement.ScaleProperty)]);
		}

		await scaleAnimation.WaitForEndedAnimationsAsync(1, token);
		await fadeAnimation.WaitForEndedAnimationsAsync(1, token);
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task Animate_AfterTheAppSetTheValueInTheSameTurnAsCancelAnimations_ReturnsToTheAppsValue(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		const double appValue = 0.55;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var property = GetPropertyAndHandle(animationName).Property;

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = CreateAnimation(animationName, 1000).Animate(view, token);
		await firstChangeTask;

		view.CancelAnimations();
		view.SetValue(property, appValue);
		await runTask.WaitAsync(waitTimeout, token);
		((double)view.GetValue(property)).Should().Be(appValue);

		await CreateAnimation(animationName, functionalTestLength).Animate(view, token).WaitAsync(waitTimeout, token);
		((double)view.GetValue(property)).Should().BeApproximately(appValue, precision, "the app's own value was the view's value at rest when the second run started");
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task Animate_AfterTheAppSetTheValueFollowingTheInterruptedRun_ReturnsToTheAppsValue(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		const double appValue = 0.55;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var property = GetPropertyAndHandle(animationName).Property;

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = CreateAnimation(animationName, 1000).Animate(view, token);
		await firstChangeTask;

		view.CancelAnimations();
		await runTask.WaitAsync(waitTimeout, token);
		view.SetValue(property, appValue);

		await CreateAnimation(animationName, functionalTestLength).Animate(view, token).WaitAsync(waitTimeout, token);
		((double)view.GetValue(property)).Should().BeApproximately(appValue, precision);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task AnimationBehavior_AfterTheAppSetTheValueInTheSameTurnAsCancelAnimations_ReturnsToTheAppsValue(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		const double appValue = 0.55;
		var animation = new ObservedAnimation(CreateAnimation(animationName, functionalTestLength));
		var behavior = new AnimationBehavior { AnimationType = animation };
		var view = CreateAnimatedViewWithNonDefaultValues();
		view.Behaviors.Add(behavior);
		var startingValues = CaptureValues(view);
		var property = GetPropertyAndHandle(animationName).Property;

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = CreateAnimation(animationName, 1000).Animate(view, token);
		await firstChangeTask;

		view.CancelAnimations();
		view.SetValue(property, appValue);
		await runTask.WaitAsync(waitTimeout, token);

		behavior.AnimateCommand.Execute(token);
		await animation.WaitForEndedAnimationsAsync(1, token);
		((double)view.GetValue(property)).Should().BeApproximately(appValue, precision);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task Animate_StartedInTheSameTurnAsCancelAnimationsAndTheAppsWrite_ReturnsToTheAppsValue(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		const double appValue = 0.55;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var property = GetPropertyAndHandle(animationName).Property;

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = CreateAnimation(animationName, 1000).Animate(view, token);
		await firstChangeTask;

		view.CancelAnimations();
		view.SetValue(property, appValue);
		var secondRunTask = CreateAnimation(animationName, functionalTestLength).Animate(view, token);
		await Task.WhenAll(runTask, secondRunTask).WaitAsync(waitTimeout, token);
		((double)view.GetValue(property)).Should().BeApproximately(appValue, precision);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation), nameof(TadaAnimation))]
	[InlineData(nameof(ScaleAnimation), nameof(HeartbeatAnimation))]
	[InlineData(nameof(RotateAnimation), nameof(SwingAnimation))]
	[InlineData(nameof(RotateAnimation), nameof(WobbleAnimation))]
	[InlineData(nameof(RotateAnimation), nameof(TadaAnimation))]
	public Task KeyframeAnimationStartedWhileAnotherAnimationKeepsTheTickerRunning_TheInterruptedRunDoesNotRestoreTheView(string fadeScaleOrRotateAnimationName, string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, _) = GetPropertyAndHandle(fadeScaleOrRotateAnimationName);
		var originalValue = (double)view.GetValue(property);

		// A second animation keeps the ticker running, so the keyframe animation's first frame comes a tick later, as on iOS
		var backgroundRunTask = new FadeAnimation { Opacity = 0.2, Length = 700 }.Animate(view, token);
		var changedTask = WaitForPropertyAsync(view, property, token, value => Math.Abs(value - originalValue) > 0.05);
		var fadeScaleOrRotateRunTask = CreateAnimation(fadeScaleOrRotateAnimationName, 600).Animate(view, token);
		await changedTask;

		Task keyframeAnimationRunTask;
		using (var restores = new OriginalValueWrites(view, property, originalValue))
		{
			keyframeAnimationRunTask = CreateAnimation(keyframeAnimationName, 600).Animate(view, token);
			await WaitForFramesAsync(view, 3, token);
			restores.Count.Should().Be(0, "a restore after the yield would undo the keyframe animation's first frames");
		}

		await Task.WhenAll(fadeScaleOrRotateRunTask, keyframeAnimationRunTask, backgroundRunTask).WaitAsync(waitTimeout, token);
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task FadeInterruptedAsItTurnsBackThenTheAppSetsTheTargetValue_NextRunReturnsToTheAppsValue() => RunOnSingleThreadAsync(async token =>
	{
		const double target = 0.0;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalOpacity = view.Opacity;

		// A keyframe animation keeps the ticker running, so the way back's first frame comes a tick after the way out ends, as on a device
		var backgroundRunTask = new ShakeAnimation { Length = 800 }.Animate(view, token);
		var atTargetTask = WaitForPropertyAsync(view, VisualElement.OpacityProperty, token, value => value == target);
		var runTask = new FadeAnimation { Opacity = target, Length = 400 }.Animate(view, token);
		await atTargetTask;
		view.Opacity.Should().Be(target, "still at the turn between the way out and the way back");

		view.CancelAnimations();
		await runTask.WaitAsync(waitTimeout, token);
		view.Opacity.Should().Be(originalOpacity, "nothing replaced the fade, so the interrupted fade returned the view");

		view.Opacity = target;
		await new FadeAnimation { Opacity = 1, Length = functionalTestLength }.Animate(view, token).WaitAsync(waitTimeout, token);

		view.Opacity.Should().BeApproximately(target, precision, "the app's own value was the view's value at rest when the second run started");
		await backgroundRunTask.WaitAsync(waitTimeout, token);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task AppWritesTheInterruptedValueAfterTheRestore_NextRunReturnsToIt(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, _) = GetPropertyAndHandle(animationName);
		var originalValue = (double)view.GetValue(property);

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = CreateAnimation(animationName, 1000).Animate(view, token);
		await firstChangeTask;

		var valueWhenInterrupted = (double)view.GetValue(property);
		view.CancelAnimations();
		await runTask.WaitAsync(waitTimeout, token);
		((double)view.GetValue(property)).Should().Be(originalValue);

		view.SetValue(property, valueWhenInterrupted);
		await CreateAnimation(animationName, functionalTestLength).Animate(view, token).WaitAsync(waitTimeout, token);

		((double)view.GetValue(property)).Should().BeApproximately(valueWhenInterrupted, precision, "the app's value was the view's value at rest when the run started");
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task AppsOwnMauiAnimationStartedAtTheInterruptedValue_NextRunReturnsToThatValue(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, _) = GetPropertyAndHandle(animationName);
		var originalValue = (double)view.GetValue(property);

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var interruptedRunTask = CreateAnimation(animationName, 1000).Animate(view, token);
		await firstChangeTask;

		var valueWhenInterrupted = (double)view.GetValue(property);
		var appRunTask = StartAppsMauiAnimation(animationName, view, valueWhenInterrupted, token);
		await interruptedRunTask.WaitAsync(waitTimeout, token);
		await appRunTask.WaitAsync(waitTimeout, token);
		((double)view.GetValue(property)).Should().BeApproximately(valueWhenInterrupted, precision);
		valueWhenInterrupted.Should().NotBe(originalValue);

		await CreateAnimation(animationName, functionalTestLength).Animate(view, token).WaitAsync(waitTimeout, token);

		((double)view.GetValue(property)).Should().BeApproximately(valueWhenInterrupted, precision, "the app's animation left the view at this value, so it was the view's value at rest when the run started");
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task RunStartedByTheAppAfterItsOwnMauiAnimationEnds_WhileAnotherRunStarts_ReturnsTheViewToItsStartingValues(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, handle) = GetPropertyAndHandle(animationName);
		Task? runStartedByTheAppTask = null;
		var appCodeTask = AnimateThenStartARunAsync();

		// The run's start aborts the app's animation, whose continuation starts a run inside that abort; MAUI then aborts the nested run's animation before it starts the outer run's
		var runTask = CreateAnimation(animationName, functionalTestLength).Animate(view, token);
		runStartedByTheAppTask.Should().NotBeNull("the app's continuation runs inside the abort of its animation");
		Assert.NotNull(runStartedByTheAppTask);

		await Task.WhenAll(runTask, appCodeTask, runStartedByTheAppTask).WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 5, token);

		runTask.IsCompletedSuccessfully.Should().BeTrue();
		runStartedByTheAppTask.IsCompletedSuccessfully.Should().BeTrue();
		view.AnimationIsRunning(handle).Should().BeFalse();
		AssertValuesEqual(view, startingValues);

		async Task AnimateThenStartARunAsync()
		{
			await StartAppsMauiAnimation(animationName, view, (double)view.GetValue(property), token);
			runStartedByTheAppTask = CreateAnimation(animationName, functionalTestLength).Animate(view, token);
		}
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task TokenCancelledWhileTheRunStartsItsAnimation_EndsCanceledWithoutPlayingIt(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		using var cancellation = new CancellationTokenSource();
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, handle) = GetPropertyAndHandle(animationName);

		// The run's animation aborts the app's on the same handle, which resumes the app's task in the turn between the run's check of the token and its registration for it
		var appRunTask = StartAppsMauiAnimation(animationName, view, (double)view.GetValue(property), token);
		_ = appRunTask.ContinueWith(_ => cancellation.Cancel(), token, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		var elapsedMillisecondsBeforeRun = view.GetElapsedAnimationMilliseconds();

		var runTask = CreateAnimation(animationName, functionalTestLength).Animate(view, cancellation.Token);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));

		runTask.IsCanceled.Should().BeTrue();
		AssertValuesEqual(view, startingValues);
		view.AnimationIsRunning(handle).Should().BeFalse();
		(view.GetElapsedAnimationMilliseconds() - elapsedMillisecondsBeforeRun).Should().BeLessThan(functionalTestLength / 2, "a cancelled run aborts its animation before the first frames");
	}, TestContext.Current.CancellationToken);

	// BindableObject queues a write of a property that is being set until that write ends, so a restore made inside its PropertyChanged handler lands only after the handler returns
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task TokenCancelledFromAPropertyChangedHandlerOfTheAnimatedPropertyMidRun_ReturnsTheViewToItsStartingValuesBeforeTheTaskEnds(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, handle) = GetPropertyAndHandle(animationName);
		var originalValue = startingValues[IndexOf(property)];
		var animation = CreateAnimation(animationName, 1000);
		var peak = GetPeak(animationName, animation, originalValue);
		view.PropertyChanged += CancelOnTheFirstWriteAThirdOfTheWayToThePeak;

		var runTask = animation.Animate(view, cancellation.Token);

		// An app that awaits the run on its UI thread resumes as soon as the Task ends
		var valuesWhenTheRunEndedTask = runTask.ContinueWith(_ => CaptureValues(view), token, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		var valuesWhenTheRunEnded = await valuesWhenTheRunEndedTask.WaitAsync(waitTimeout, token);

		cancellation.IsCancellationRequested.Should().BeTrue("the handler cancels the run in the middle of the run");
		runTask.IsCanceled.Should().BeTrue();
		valuesWhenTheRunEnded[IndexOf(property)].Should().BeApproximately(originalValue, precision, "a cancelled run returns the view to its original value before its Task ends");
		AssertValuesEqual(view, startingValues);
		view.AnimationIsRunning(handle).Should().BeFalse();

		await WaitForTickerFramesAsync(view, 3, token);
		AssertValuesEqual(view, startingValues);

		void CancelOnTheFirstWriteAThirdOfTheWayToThePeak(object? sender, PropertyChangedEventArgs e)
		{
			if (!cancellation.IsCancellationRequested && e.PropertyName == property.PropertyName
				&& Math.Abs((double)view.GetValue(property) - originalValue) >= Math.Abs(peak - originalValue) / 3)
			{
				cancellation.Cancel();
			}
		}
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task TokenCancelledAfterCancelAnimationsInTheSameTurn_EndsCanceled(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = CreateAnimation(animationName, 1000).Animate(view, cancellation.Token);
		await firstChangeTask;

		view.CancelAnimations();
		cancellation.Cancel();
		await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout, token));

		runTask.Status.Should().Be(TaskStatus.Canceled, "the token was cancelled before the run's Task ended");
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimationNames))]
	public Task CancelAnimationsThenTheAppSetsTheInterruptedValueInTheSameTurn_KeepsThatValue(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (property, _) = GetPropertyAndHandle(animationName);

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var runTask = CreateAnimation(animationName, 1000).Animate(view, token);
		await firstChangeTask;

		var valueWhenInterrupted = (double)view.GetValue(property);
		view.CancelAnimations();
		view.SetValue(property, valueWhenInterrupted);
		await runTask.WaitAsync(waitTimeout, token);

		((double)view.GetValue(property)).Should().Be(valueWhenInterrupted, "setting the value the view shows counts as an external write, so the run ends there");
	}, TestContext.Current.CancellationToken);

	static BaseAnimation CreateAnimation(string animationName, uint length) => animationName switch
	{
		nameof(FadeAnimation) => new FadeAnimation { Opacity = 0.2, Length = length },
		nameof(ScaleAnimation) => new ScaleAnimation { Scale = 1.6, Length = length },
		nameof(RotateAnimation) => new RotateAnimation { Rotation = 180, Length = length },
		nameof(FlipHorizontalAnimation) => new FlipHorizontalAnimation { Rotation = 90, Length = length },
		nameof(FlipVerticalAnimation) => new FlipVerticalAnimation { Rotation = 90, Length = length },
		nameof(ShakeAnimation) => new ShakeAnimation { Length = length },
		nameof(TadaAnimation) => new TadaAnimation { Length = length },
		nameof(HeartbeatAnimation) => new HeartbeatAnimation { Length = length },
		nameof(RubberBandAnimation) => new RubberBandAnimation { Length = length },
		nameof(BounceAnimation) => new BounceAnimation { Length = length },
		nameof(SwingAnimation) => new SwingAnimation { Length = length },
		nameof(WobbleAnimation) => new WobbleAnimation { Length = length },
		_ => throw new NotSupportedException(animationName)
	};

	static double GetPeak(string animationName, BaseAnimation animation, double originalValue) => animationName switch
	{
		nameof(FadeAnimation) => ((FadeAnimation)animation).Opacity,
		nameof(ScaleAnimation) => ((ScaleAnimation)animation).Scale,
		nameof(FlipHorizontalAnimation) or nameof(FlipVerticalAnimation) => ((RotateAnimation)animation).Rotation,
		nameof(RotateAnimation) => originalValue + ((RotateAnimation)animation).Rotation,
		_ => throw new NotSupportedException(animationName)
	};

	static (BindableProperty Property, string Handle) GetPropertyAndHandle(string animationName) => animationName switch
	{
		nameof(FadeAnimation) => (VisualElement.OpacityProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync)),
		nameof(ScaleAnimation) => (VisualElement.ScaleProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync)),
		nameof(RotateAnimation) => (VisualElement.RotationProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.RotateToAsync)),
		nameof(FlipHorizontalAnimation) => (VisualElement.RotationYProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.RotateYToAsync)),
		nameof(FlipVerticalAnimation) => (VisualElement.RotationXProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.RotateXToAsync)),
		_ => throw new NotSupportedException(animationName)
	};

	static Task<bool> StartAppsMauiAnimation(string animationName, VisualElement view, double target, CancellationToken token) => animationName switch
	{
		nameof(FadeAnimation) => view.FadeToAsync(target, functionalTestLength, Easing.Linear, token),
		nameof(ScaleAnimation) => view.ScaleToAsync(target, functionalTestLength, Easing.Linear, token),
		nameof(RotateAnimation) => view.RotateToAsync(target, functionalTestLength, Easing.Linear, token),
		nameof(FlipHorizontalAnimation) => view.RotateYToAsync(target, functionalTestLength, Easing.Linear, token),
		nameof(FlipVerticalAnimation) => view.RotateXToAsync(target, functionalTestLength, Easing.Linear, token),
		_ => throw new NotSupportedException(animationName)
	};

	static int IndexOf(BindableProperty property) => Array.FindIndex(animatableProperties, animatableProperty => animatableProperty.Property == property);

	// A restore writes the original value itself, while an animation never lands on it exactly in the frames right after another run replaces it.
	// The window ends after frames, not at the next frame: the mock ticker fires inside Start, before an aborted run's posted continuation.
	sealed class OriginalValueWrites : IDisposable
	{
		readonly VisualElement view;
		readonly BindableProperty property;
		readonly double originalValue;

		public OriginalValueWrites(VisualElement view, BindableProperty property, double originalValue)
		{
			this.view = view;
			this.property = property;
			this.originalValue = originalValue;
			view.PropertyChanged += HandlePropertyChanged;
		}

		public int Count { get; private set; }

		public void Dispose() => view.PropertyChanged -= HandlePropertyChanged;

		void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == property.PropertyName && (double)view.GetValue(property) == originalValue)
			{
				Count++;
			}
		}
	}
}