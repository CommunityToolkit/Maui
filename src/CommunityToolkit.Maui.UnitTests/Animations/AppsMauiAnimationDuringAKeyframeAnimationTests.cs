using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;
using MauiViewExtensions = Microsoft.Maui.Controls.ViewExtensions;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// An app's own .NET MAUI animation, such as ScaleToAsync, that starts during a keyframe animation usually ticks after it, and writes the property as an absolute value
public class AppsMauiAnimationDuringAKeyframeAnimationTests : BaseAnimationTest
{
	const uint keyframeAnimationLength = 640;
	const uint appsAnimationLength = 160;
	const int framesBeforeTheAppsAnimation = 3;
	const int appsAnimationFrames = (int)(appsAnimationLength / 16);

	public static TheoryData<string, string> KeyframeAnimationsAndTheAppsMauiAnimationsOfTheirProperties { get; } = new()
	{
		{ nameof(HeartbeatAnimation), nameof(MauiViewExtensions.ScaleToAsync) },
		{ nameof(HeartbeatAnimation), nameof(MauiViewExtensions.RelScaleToAsync) },
		{ nameof(TadaAnimation), nameof(MauiViewExtensions.ScaleToAsync) },
		{ nameof(TadaAnimation), nameof(MauiViewExtensions.RotateToAsync) },
		{ nameof(RubberBandAnimation), nameof(MauiViewExtensions.ScaleXToAsync) },
		{ nameof(RubberBandAnimation), nameof(MauiViewExtensions.ScaleYToAsync) },
		{ nameof(SwingAnimation), nameof(MauiViewExtensions.RotateToAsync) },
		{ nameof(SwingAnimation), nameof(MauiViewExtensions.RelRotateToAsync) },
		{ nameof(WobbleAnimation), nameof(MauiViewExtensions.RotateToAsync) },
	};

	public static TheoryData<string, string> KeyframeAnimationsWithOneOrTwoProperties { get; } = new()
	{
		{ nameof(HeartbeatAnimation), nameof(MauiViewExtensions.ScaleToAsync) },
		{ nameof(TadaAnimation), nameof(MauiViewExtensions.RotateToAsync) },
	};

	public static TheoryData<string, string> KeyframeAnimationsAndTheAppsMauiAnimationsOfAPropertyTheyDoNotAnimate { get; } = new()
	{
		{ nameof(HeartbeatAnimation), nameof(MauiViewExtensions.RotateToAsync) },
		{ nameof(HeartbeatAnimation), nameof(MauiViewExtensions.ScaleXToAsync) },
		{ nameof(TadaAnimation), nameof(MauiViewExtensions.ScaleYToAsync) },
		{ nameof(RubberBandAnimation), nameof(MauiViewExtensions.ScaleToAsync) },
		{ nameof(RubberBandAnimation), nameof(MauiViewExtensions.RotateToAsync) },
		{ nameof(SwingAnimation), nameof(MauiViewExtensions.ScaleToAsync) },
		{ nameof(WobbleAnimation), nameof(MauiViewExtensions.ScaleToAsync) },
		{ nameof(BounceAnimation), nameof(MauiViewExtensions.RotateToAsync) },
		{ nameof(ShakeAnimation), nameof(MauiViewExtensions.ScaleToAsync) },
	};

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(KeyframeAnimationsAndTheAppsMauiAnimationsOfTheirProperties))]
	public Task AppsMauiAnimation_StartedWhileAKeyframeAnimationAnimatesItsProperty_ReachesItsTarget(string keyframeAnimationName, string appsAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var property = GetAnimatedProperty(appsAnimationName);
		var otherKeyframeAnimationProperties = GetKeyframeAnimationProperties(keyframeAnimationName).Where(keyframeAnimationsProperty => keyframeAnimationsProperty != property).ToArray();
		var originalValue = (double)view.GetValue(property);
		var valuesAtEachFrame = new List<double>();
		var otherValuesAtEachFrame = new List<double[]>();
		var isTheKeyframeAnimationRunningAtEachFrame = new List<bool>();
		var (appsStart, appsTarget) = (double.NaN, double.NaN);
		var appsAnimationStartedSource = new TaskCompletionSource<Task<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
		var writesAfterTheAppsStart = new List<double>();

		void RecordWrite(object? sender, PropertyChangedEventArgs e)
		{
			if (appsAnimationStartedSource.Task.IsCompleted && e.PropertyName == property.PropertyName)
			{
				writesAfterTheAppsStart.Add((double)view.GetValue(property));
			}
		}

		view.PropertyChanged += RecordWrite;
		Task keyframeAnimationRunTask;
		using (view.ObserveAnimationFrames(_ =>
		{
			valuesAtEachFrame.Add((double)view.GetValue(property));
			otherValuesAtEachFrame.Add([.. otherKeyframeAnimationProperties.Select(otherProperty => (double)view.GetValue(otherProperty))]);
			isTheKeyframeAnimationRunningAtEachFrame.Add(view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle));
			if (valuesAtEachFrame.Count == framesBeforeTheAppsAnimation)
			{
				appsStart = (double)view.GetValue(property);
				appsTarget = ChooseTargetAwayFromTheOriginal(property, originalValue, appsStart);
				appsAnimationStartedSource.SetResult(StartAppsAnimation(view, appsAnimationName, appsTarget, appsAnimationLength, token));
			}
		}))
		{
			keyframeAnimationRunTask = CreateKeyframeAnimation(keyframeAnimationName).Animate(view, token);
			var appsAnimationTask = await appsAnimationStartedSource.Task.WaitAsync(waitTimeout, token);
			var wasAppsAnimationInterrupted = await appsAnimationTask.WaitAsync(waitTimeout, token);
			wasAppsAnimationInterrupted.Should().BeFalse();
			await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);
			await WaitForTickerFramesAsync(view, 3, token);
		}

		view.PropertyChanged -= RecordWrite;

		keyframeAnimationRunTask.IsCompletedSuccessfully.Should().BeTrue("a keyframe animation that another animation stops completes, like one a ScaleAnimation or RotateAnimation stops");
		isTheKeyframeAnimationRunningAtEachFrame[framesBeforeTheAppsAnimation].Should().BeFalse("the keyframe animation ends in the first frame the app's animation ticks");
		for (var frame = framesBeforeTheAppsAnimation; frame < valuesAtEachFrame.Count; frame++)
		{
			var progress = Math.Min(1, (frame - framesBeforeTheAppsAnimation + 1) / (double)appsAnimationFrames);
			valuesAtEachFrame[frame].Should().BeApproximately(appsStart + ((appsTarget - appsStart) * progress), precision, $"frame {frame} shows the app's animation");
			for (var i = 0; i < otherKeyframeAnimationProperties.Length; i++)
			{
				otherValuesAtEachFrame[frame][i].Should().BeApproximately(startingValues[IndexOf(otherKeyframeAnimationProperties[i])], precision, $"frame {frame} shows {otherKeyframeAnimationProperties[i].PropertyName} back at its original value");
			}
		}

		var appsFrameValues = CalculateAppsFrameValues(appsStart, appsTarget);
		writesAfterTheAppsStart.Should().OnlyContain(value => IsOneOf(value, appsFrameValues), "nothing but the app's animation writes the property after it started");
		AssertValuesEqual(view, ReplaceValue(startingValues, property, appsTarget));
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(KeyframeAnimationsWithOneOrTwoProperties))]
	public Task AppsMauiAnimationToTheCurrentValue_StartedWhileAKeyframeAnimationRuns_HoldsTheViewAtThatValue(string keyframeAnimationName, string appsAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var property = GetAnimatedProperty(appsAnimationName);
		var (keyframeAnimationRunTask, appsAnimationTask, appsStart) = await StartTheAppsAnimationDuringAKeyframeAnimationAndGetItsStartValueAsync(view, keyframeAnimationName, appsAnimationName, (_, currentValue) => currentValue, appsAnimationLength, token);

		(await appsAnimationTask.WaitAsync(waitTimeout, token)).Should().BeFalse();
		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 3, token);

		keyframeAnimationRunTask.IsCompletedSuccessfully.Should().BeTrue();
		AssertValuesEqual(view, ReplaceValue(startingValues, property, appsStart));
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(KeyframeAnimationsWithOneOrTwoProperties))]
	public Task AppsZeroLengthMauiAnimation_StartedWhileAKeyframeAnimationRuns_LeavesTheViewAtItsTarget(string keyframeAnimationName, string appsAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var property = GetAnimatedProperty(appsAnimationName);
		var appsTarget = double.NaN;
		var (keyframeAnimationRunTask, appsAnimationTask, _) = await StartTheAppsAnimationDuringAKeyframeAnimationAndGetItsStartValueAsync(view, keyframeAnimationName, appsAnimationName, (originalValue, currentValue) => appsTarget = ChooseTargetAwayFromTheOriginal(property, originalValue, currentValue), 0, token);

		(await appsAnimationTask.WaitAsync(waitTimeout, token)).Should().BeFalse();
		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 3, token);

		keyframeAnimationRunTask.IsCompletedSuccessfully.Should().BeTrue();
		AssertValuesEqual(view, ReplaceValue(startingValues, property, appsTarget));
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(KeyframeAnimationsWithOneOrTwoProperties))]
	public Task AppsMauiAnimationCancelledAfterItStartedDuringAKeyframeAnimation_LeavesTheValueItReached(string keyframeAnimationName, string appsAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		using var appsTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var property = GetAnimatedProperty(appsAnimationName);
		var (keyframeAnimationRunTask, appsAnimationTask, _) = await StartTheAppsAnimationDuringAKeyframeAnimationAndGetItsStartValueAsync(view, keyframeAnimationName, appsAnimationName, (originalValue, currentValue) => ChooseTargetAwayFromTheOriginal(property, originalValue, currentValue), 10 * appsAnimationLength, token, appsTokenSource.Token);
		await WaitForFramesAsync(view, 3, token);

		await appsTokenSource.CancelAsync();
		var valueWhenCancelled = (double)view.GetValue(property);
		(await appsAnimationTask.WaitAsync(waitTimeout, token)).Should().BeTrue();
		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 3, token);

		keyframeAnimationRunTask.IsCompletedSuccessfully.Should().BeTrue();
		AssertValuesEqual(view, ReplaceValue(startingValues, property, valueWhenCancelled));
	}, TestContext.Current.CancellationToken);

	// Tada stops the app's ScaleToAsync before its RotateToAsync, whose continuation starts a ScaleToAsync that MAUI ticks before Tada in every frame
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AppsScaleToAsyncStartedInsideTheKeyframeAnimationsStart_GetsTheScaleInTheKeyframeAnimationsFirstFrame() => RunOnSingleThreadAsync(async token =>
	{
		const double appsTarget = 1.6;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		Task<bool>? appsScaleStartedInsideTheKeyframeAnimationsStartTask = null;
		var appsStart = double.NaN;
		var isRecordingScaleWrites = false;
		var scaleWritesAfterTheAppsStart = new List<double>();
		void RecordScaleWrite(object? sender, PropertyChangedEventArgs e)
		{
			if (isRecordingScaleWrites && e.PropertyName == VisualElement.ScaleProperty.PropertyName)
			{
				scaleWritesAfterTheAppsStart.Add(view.Scale);
			}
		}

		view.PropertyChanged += RecordScaleWrite;
		var appsRotationTask = view.RotateToAsync(view.Rotation, keyframeAnimationLength, Easing.Linear, token);
		_ = appsRotationTask.ContinueWith(_ =>
		{
			// MAUI writes the app's first frame before ScaleToAsync returns
			appsStart = view.Scale;
			isRecordingScaleWrites = true;
			appsScaleStartedInsideTheKeyframeAnimationsStartTask = view.ScaleToAsync(appsTarget, appsAnimationLength, Easing.Linear, token);
		}, token, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

		var keyframeAnimationRunTask = CreateKeyframeAnimation(nameof(TadaAnimation)).Animate(view, token);
		var appsScaleTask = appsScaleStartedInsideTheKeyframeAnimationsStartTask ?? throw new InvalidOperationException("Tada's start did not abort the app's RotateToAsync.");

		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);
		(await appsScaleTask.WaitAsync(waitTimeout, token)).Should().BeFalse();
		await WaitForTickerFramesAsync(view, 3, token);
		view.PropertyChanged -= RecordScaleWrite;

		keyframeAnimationRunTask.IsCompletedSuccessfully.Should().BeTrue();
		var appsFrameValues = CalculateAppsFrameValues(appsStart, appsTarget);
		scaleWritesAfterTheAppsStart.Should().OnlyContain(value => IsOneOf(value, appsFrameValues), "the keyframe animation writes no scale after the app's ScaleToAsync started");
		AssertValuesEqual(view, ReplaceValue(startingValues, VisualElement.ScaleProperty, appsTarget));
	}, TestContext.Current.CancellationToken);

	// MAUI plays a run's first step inside Commit; stopping the run there would leave Commit to start an animation that keeps ticking for the run's whole length
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AppsScaleToAsyncStartedInsideTheKeyframeAnimationsStart_LeavesNoAnimationTickingAfterItEnds() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		Task<bool>? appsScaleStartedInsideTheKeyframeAnimationsStartTask = null;
		var appsRotationTask = view.RotateToAsync(view.Rotation, keyframeAnimationLength, Easing.Linear, token);
		_ = appsRotationTask.ContinueWith(_ => appsScaleStartedInsideTheKeyframeAnimationsStartTask = view.ScaleToAsync(1.6, appsAnimationLength, Easing.Linear, token), token, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

		var keyframeAnimationRunTask = new TadaAnimation { Length = 60_000 }.Animate(view, token);
		var appsScaleTask = appsScaleStartedInsideTheKeyframeAnimationsStartTask ?? throw new InvalidOperationException("Tada's start did not abort the app's RotateToAsync.");

		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);
		await appsScaleTask.WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 3, token);

		view.GetTickingAnimationCount().Should().Be(0);
	}, TestContext.Current.CancellationToken);

	// Aborted in the turn it started, the app's animation got nothing, but its start wrote the value the view showed as a local value, which is where the keyframe animation ends
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AppsMauiAnimationAbortedBeforeItsFirstFrame_LeavesTheKeyframeAnimationRunningToItsEnd() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var elapsedMillisecondsBeforeTheKeyframeAnimation = view.GetElapsedAnimationMilliseconds();
		// An await between the start and the abort would let the next frame tick the app's animation first
		var (keyframeAnimationRunTask, appsAnimationTask, appsStartValue) = await StartTheAppsAnimationDuringAKeyframeAnimationAndGetItsStartValueAsync(view, nameof(HeartbeatAnimation), nameof(MauiViewExtensions.ScaleToAsync), (_, _) => 1.6, appsAnimationLength, token, actInTheTurnTheAppsAnimationStarts: () => view.AbortAnimation(nameof(MauiViewExtensions.ScaleToAsync)));

		(await appsAnimationTask.WaitAsync(waitTimeout, token)).Should().BeTrue();
		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);

		(view.GetElapsedAnimationMilliseconds() - elapsedMillisecondsBeforeTheKeyframeAnimation).Should().BeGreaterThanOrEqualTo(keyframeAnimationLength);
		view.Scale.Should().Be(appsStartValue, "a run during which an external write landed ends at that write's value");
		AssertValuesEqual(view, ReplaceValue(startingValues, VisualElement.ScaleProperty, appsStartValue));
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AppsDirectWriteWhileAKeyframeAnimationRuns_LeavesItRunningToItsEnd() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var elapsedMillisecondsBeforeTheKeyframeAnimation = view.GetElapsedAnimationMilliseconds();
		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var keyframeAnimationRunTask = CreateKeyframeAnimation(nameof(HeartbeatAnimation)).Animate(view, token);
		await firstChangeTask;

		view.Scale = 1.6;
		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);

		(view.GetElapsedAnimationMilliseconds() - elapsedMillisecondsBeforeTheKeyframeAnimation).Should().BeGreaterThanOrEqualTo(keyframeAnimationLength);
		AssertValuesEqual(view, ReplaceValue(startingValues, VisualElement.ScaleProperty, 1.6));
	}, TestContext.Current.CancellationToken);

	// Only an animation of a property it animates ends a keyframe animation, so the other properties cannot tell its end from its running on
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(KeyframeAnimationsAndTheAppsMauiAnimationsOfAPropertyTheyDoNotAnimate))]
	public Task AppsMauiAnimationOfAPropertyTheKeyframeAnimationDoesNotAnimate_LeavesItRunningToItsEnd(string keyframeAnimationName, string appsAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		const double appsScaleTarget = 1.6;
		const double appsRotationTarget = 90;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var property = GetAnimatedProperty(appsAnimationName);
		var appsTarget = property == VisualElement.RotationProperty ? appsRotationTarget : appsScaleTarget;
		GetKeyframeAnimationProperties(keyframeAnimationName).Should().NotContain(property, "the row is about a property the keyframe animation does not animate");
		var elapsedMillisecondsBeforeTheKeyframeAnimation = view.GetElapsedAnimationMilliseconds();
		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var keyframeAnimationRunTask = CreateKeyframeAnimation(keyframeAnimationName).Animate(view, token);
		await firstChangeTask;

		var appsAnimationTask = StartAppsAnimation(view, appsAnimationName, appsTarget, appsAnimationLength, token);
		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);
		var elapsedMillisecondsWhenTheKeyframeAnimationEnded = view.GetElapsedAnimationMilliseconds() - elapsedMillisecondsBeforeTheKeyframeAnimation;
		(await appsAnimationTask.WaitAsync(waitTimeout, token)).Should().BeFalse();
		await WaitForTickerFramesAsync(view, 3, token);

		elapsedMillisecondsWhenTheKeyframeAnimationEnded.Should().BeGreaterThanOrEqualTo(keyframeAnimationLength, "the app's animation of another property does not end the keyframe animation");
		keyframeAnimationRunTask.IsCompletedSuccessfully.Should().BeTrue();
		AssertValuesEqual(view, ReplaceValue(startingValues, property, appsTarget));
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task RotateAnimation_StartedWhileHeartbeatRuns_LeavesHeartbeatRunningToItsEnd() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var elapsedMillisecondsBeforeTheKeyframeAnimation = view.GetElapsedAnimationMilliseconds();
		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		var keyframeAnimationRunTask = CreateKeyframeAnimation(nameof(HeartbeatAnimation)).Animate(view, token);
		await firstChangeTask;

		var rotateRunTask = new RotateAnimation { Rotation = 90, Length = functionalTestLength }.Animate(view, token);
		await rotateRunTask.WaitAsync(waitTimeout, token);
		keyframeAnimationRunTask.IsCompleted.Should().BeFalse("Rotate does not animate the scale, so it does not end Heartbeat");
		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);
		var elapsedMillisecondsWhenTheKeyframeAnimationEnded = view.GetElapsedAnimationMilliseconds() - elapsedMillisecondsBeforeTheKeyframeAnimation;
		await WaitForTickerFramesAsync(view, 3, token);

		elapsedMillisecondsWhenTheKeyframeAnimationEnded.Should().BeGreaterThanOrEqualTo(keyframeAnimationLength);
		keyframeAnimationRunTask.IsCompletedSuccessfully.Should().BeTrue();
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task KeyframeAnimationStartedWhileTheAppsMauiAnimationRuns_StopsItAndReturnsToTheValueItStoppedAt() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (firstKeyframeAnimationRunTask, appsAnimationTask, _) = await StartTheAppsAnimationDuringAKeyframeAnimationAndGetItsStartValueAsync(view, nameof(TadaAnimation), nameof(MauiViewExtensions.ScaleToAsync), (_, _) => 1.6, 10 * appsAnimationLength, token);
		await WaitForFramesAsync(view, 3, token);

		var scaleWhenTheSecondKeyframeAnimationStarts = view.Scale;
		var secondKeyframeAnimationRunTask = CreateKeyframeAnimation(nameof(HeartbeatAnimation)).Animate(view, token);

		(await appsAnimationTask.WaitAsync(waitTimeout, token)).Should().BeTrue("a keyframe animation stops the app's ScaleToAsync when it starts");
		await Task.WhenAll(firstKeyframeAnimationRunTask, secondKeyframeAnimationRunTask).WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 3, token);

		AssertValuesEqual(view, ReplaceValue(startingValues, VisualElement.ScaleProperty, scaleWhenTheSecondKeyframeAnimationStarts));
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ScaleAnimation_AfterTheAppsScaleToAsyncStartedDuringAKeyframeAnimation_ReturnsToTheAppsTarget() => RunOnSingleThreadAsync(async token =>
	{
		const double appsTarget = 1.6;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (keyframeAnimationRunTask, appsAnimationTask, _) = await StartTheAppsAnimationDuringAKeyframeAnimationAndGetItsStartValueAsync(view, nameof(HeartbeatAnimation), nameof(MauiViewExtensions.ScaleToAsync), (_, _) => appsTarget, appsAnimationLength, token);
		await appsAnimationTask.WaitAsync(waitTimeout, token);
		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);

		await new ScaleAnimation { Scale = 2, Length = functionalTestLength }.Animate(view, token).WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 3, token);

		view.Scale.Should().BeApproximately(appsTarget, precision, "the app's ScaleToAsync left the view at its target, so that was the scale at rest when Scale started");
	}, TestContext.Current.CancellationToken);

	// The scale the app held is the scale the keyframe animation reached, which only RecordHandOverToApp tells apart from a value an interrupted run left behind
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ScaleAnimation_AfterTheAppsScaleToAsyncHeldTheScaleAKeyframeAnimationReached_ReturnsToThatScale() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (keyframeAnimationRunTask, appsAnimationTask, appsStart) = await StartTheAppsAnimationDuringAKeyframeAnimationAndGetItsStartValueAsync(view, nameof(HeartbeatAnimation), nameof(MauiViewExtensions.ScaleToAsync), (_, currentValue) => currentValue, appsAnimationLength, token);
		await appsAnimationTask.WaitAsync(waitTimeout, token);
		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);

		await new ScaleAnimation { Scale = 2, Length = functionalTestLength }.Animate(view, token).WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 3, token);

		view.Scale.Should().BeApproximately(appsStart, precision);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AppsScaleToAsync_StartedWhileAnAnimationBehaviorsKeyframeAnimationRuns_ReachesItsTarget() => RunOnSingleThreadAsync(async token =>
	{
		const double appsTarget = 1.6;
		var animation = new ObservedAnimation(new TadaAnimation { Length = keyframeAnimationLength });
		var behavior = new AnimationBehavior { AnimationType = animation };
		var view = CreateAnimatedViewWithNonDefaultValues();
		view.Behaviors.Add(behavior);
		var startingValues = CaptureValues(view);

		var firstChangeTask = WaitForAnyChangeAsync(view, startingValues, token);
		behavior.AnimateCommand.Execute(token);
		await firstChangeTask;
		await WaitForFramesAsync(view, 2, token);

		var appsAnimationTask = view.ScaleToAsync(appsTarget, appsAnimationLength, Easing.Linear, token);
		await animation.WaitForEndedAnimationsAsync(1, token);
		(await appsAnimationTask.WaitAsync(waitTimeout, token)).Should().BeFalse();
		await WaitForTickerFramesAsync(view, 3, token);

		AssertValuesEqual(view, ReplaceValue(startingValues, VisualElement.ScaleProperty, appsTarget));
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task SystemAnimationsSwitchedOffAfterTheAppsScaleToAsyncStartedDuringAKeyframeAnimation_LeaveTheAppsTarget() => RunOnSingleThreadAsync(async token =>
	{
		const double appsTarget = 1.6;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var (keyframeAnimationRunTask, appsAnimationTask, _) = await StartTheAppsAnimationDuringAKeyframeAnimationAndGetItsStartValueAsync(view, nameof(TadaAnimation), nameof(MauiViewExtensions.ScaleToAsync), (_, _) => appsTarget, 10 * appsAnimationLength, token);
		await WaitForFramesAsync(view, 3, token);

		view.DisableSystemAnimations();
		await appsAnimationTask.WaitAsync(waitTimeout, token);
		await keyframeAnimationRunTask.WaitAsync(waitTimeout, token);

		AssertValuesEqual(view, ReplaceValue(startingValues, VisualElement.ScaleProperty, appsTarget));
	}, TestContext.Current.CancellationToken);

	static async Task<(Task KeyframeAnimationRunTask, Task<bool> AppsAnimationTask, double AppsStart)> StartTheAppsAnimationDuringAKeyframeAnimationAndGetItsStartValueAsync(Label view, string keyframeAnimationName, string appsAnimationName,
		Func<double, double, double> chooseTarget, uint appsLength, CancellationToken token, CancellationToken? appsToken = null, Action? actInTheTurnTheAppsAnimationStarts = null)
	{
		var property = GetAnimatedProperty(appsAnimationName);
		var originalValue = (double)view.GetValue(property);
		var frames = 0;
		var appsStart = double.NaN;
		var appsAnimationStartedSource = new TaskCompletionSource<Task<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
		Task keyframeAnimationRunTask;
		Task<bool> appsAnimationTask;

		using (view.ObserveAnimationFrames(_ =>
		{
			if (++frames == framesBeforeTheAppsAnimation)
			{
				appsStart = (double)view.GetValue(property);
				var startedAppsAnimationTask = StartAppsAnimation(view, appsAnimationName, chooseTarget(originalValue, appsStart), appsLength, appsToken ?? token);
				actInTheTurnTheAppsAnimationStarts?.Invoke();
				appsAnimationStartedSource.SetResult(startedAppsAnimationTask);
			}
		}))
		{
			keyframeAnimationRunTask = CreateKeyframeAnimation(keyframeAnimationName).Animate(view, token);
			appsAnimationTask = await appsAnimationStartedSource.Task.WaitAsync(waitTimeout, token);
		}

		appsStart.Should().NotBe(originalValue, "the keyframe animation has moved the property when the app's animation starts");

		return (keyframeAnimationRunTask, appsAnimationTask, appsStart);
	}

	// On the far side of the value the app's animation starts from, so a write of the original value stands out from every value the app's animation writes
	static double ChooseTargetAwayFromTheOriginal(BindableProperty property, double originalValue, double currentValue)
	{
		var distance = property == VisualElement.RotationProperty ? 90 : 0.6;
		return currentValue + (currentValue >= originalValue ? distance : -distance);
	}

	static double[] CalculateAppsFrameValues(double appsStart, double appsTarget) => [.. Enumerable.Range(0, appsAnimationFrames + 1).Select(step => appsStart + ((appsTarget - appsStart) * step / appsAnimationFrames))];

	static bool IsOneOf(double value, double[] allowedValues) => allowedValues.Any(allowedValue => Math.Abs(allowedValue - value) <= precision);

	static int IndexOf(BindableProperty property) => Array.FindIndex(animatableProperties, animatableProperty => animatableProperty.Property == property);

	static Task<bool> StartAppsAnimation(VisualElement view, string appsAnimationName, double target, uint length, CancellationToken token) => appsAnimationName switch
	{
		nameof(MauiViewExtensions.ScaleToAsync) => view.ScaleToAsync(target, length, Easing.Linear, token),
		nameof(MauiViewExtensions.RelScaleToAsync) => view.RelScaleToAsync(target - view.Scale, length, Easing.Linear, token),
		nameof(MauiViewExtensions.ScaleXToAsync) => view.ScaleXToAsync(target, length, Easing.Linear, token),
		nameof(MauiViewExtensions.ScaleYToAsync) => view.ScaleYToAsync(target, length, Easing.Linear, token),
		nameof(MauiViewExtensions.RotateToAsync) => view.RotateToAsync(target, length, Easing.Linear, token),
		nameof(MauiViewExtensions.RelRotateToAsync) => view.RelRotateToAsync(target - view.Rotation, length, Easing.Linear, token),
		_ => throw new NotSupportedException(appsAnimationName)
	};

	static BindableProperty GetAnimatedProperty(string appsAnimationName) => appsAnimationName switch
	{
		nameof(MauiViewExtensions.ScaleToAsync) or nameof(MauiViewExtensions.RelScaleToAsync) => VisualElement.ScaleProperty,
		nameof(MauiViewExtensions.ScaleXToAsync) => VisualElement.ScaleXProperty,
		nameof(MauiViewExtensions.ScaleYToAsync) => VisualElement.ScaleYProperty,
		nameof(MauiViewExtensions.RotateToAsync) or nameof(MauiViewExtensions.RelRotateToAsync) => VisualElement.RotationProperty,
		_ => throw new NotSupportedException(appsAnimationName)
	};

	static BindableProperty[] GetKeyframeAnimationProperties(string keyframeAnimationName) => keyframeAnimationName switch
	{
		nameof(HeartbeatAnimation) => [VisualElement.ScaleProperty],
		nameof(TadaAnimation) => [VisualElement.ScaleProperty, VisualElement.RotationProperty],
		nameof(RubberBandAnimation) => [VisualElement.ScaleXProperty, VisualElement.ScaleYProperty],
		nameof(SwingAnimation) => [VisualElement.RotationProperty, VisualElement.AnchorYProperty],
		nameof(WobbleAnimation) => [VisualElement.TranslationXProperty, VisualElement.RotationProperty],
		nameof(BounceAnimation) => [VisualElement.TranslationYProperty],
		nameof(ShakeAnimation) => [VisualElement.TranslationXProperty],
		_ => throw new NotSupportedException(keyframeAnimationName)
	};

	static BaseAnimation CreateKeyframeAnimation(string keyframeAnimationName) => keyframeAnimationName switch
	{
		nameof(HeartbeatAnimation) => new HeartbeatAnimation { Length = keyframeAnimationLength },
		nameof(TadaAnimation) => new TadaAnimation { Length = keyframeAnimationLength },
		nameof(RubberBandAnimation) => new RubberBandAnimation { Length = keyframeAnimationLength },
		nameof(SwingAnimation) => new SwingAnimation { Length = keyframeAnimationLength },
		nameof(WobbleAnimation) => new WobbleAnimation { Length = keyframeAnimationLength },
		nameof(BounceAnimation) => new BounceAnimation { Length = keyframeAnimationLength },
		nameof(ShakeAnimation) => new ShakeAnimation { Length = keyframeAnimationLength },
		_ => throw new NotSupportedException(keyframeAnimationName)
	};
}