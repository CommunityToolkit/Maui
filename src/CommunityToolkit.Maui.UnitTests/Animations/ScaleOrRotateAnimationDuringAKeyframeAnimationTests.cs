using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A ScaleAnimation or RotateAnimation and a keyframe animation that write the same property would fight over it every frame
public class ScaleOrRotateAnimationDuringAKeyframeAnimationTests : BaseAnimationTest
{
	const double originalAnchorY = 0.7;
	const uint keyframeAnimationLength = 2000;

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ScaleAnimation_StartedWhileHeartbeatRuns_StopsHeartbeatAndLeavesTheViewAtItsOriginalValues() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var firstChange = WaitForAnyChangeAsync(view, startingValues, token);
		var heartbeatRun = new HeartbeatAnimation { Length = keyframeAnimationLength }.Animate(view, token);
		await firstChange;

		var scaleRun = new ScaleAnimation { Scale = 1.6, Length = functionalTestLength }.Animate(view, token);

		await heartbeatRun.WaitAsync(waitTimeout, token);
		heartbeatRun.IsCompletedSuccessfully.Should().BeTrue();
		scaleRun.IsCompleted.Should().BeFalse("Heartbeat ends when Scale starts, not at its own end");
		await scaleRun.WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 5, token);

		AssertValuesEqual(view, startingValues);
		view.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle).Should().BeFalse();
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(SwingAnimation))]
	[InlineData(nameof(TadaAnimation))]
	[InlineData(nameof(WobbleAnimation))]
	public Task RotateAnimation_StartedWhileAKeyframeAnimationRotatesTheView_StopsItAndTurnsRelativeToTheOriginalRotation(string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var originalRotation = view.Rotation;
		var firstChange = WaitForAnyChangeAsync(view, startingValues, token);
		var keyframeAnimationRun = CreateKeyframeAnimation(keyframeAnimationName).Animate(view, token);
		await firstChange;

		using var rotations = new ExtremeValueRecorder(view, VisualElement.RotationProperty);
		var rotateRun = new RotateAnimation { Rotation = 180, Length = functionalTestLength }.Animate(view, token);

		view.AnchorY.Should().Be(originalAnchorY, "stopping the keyframe animation returns the anchor it moved before Rotate starts");
		await keyframeAnimationRun.WaitAsync(waitTimeout, token);
		keyframeAnimationRun.IsCompletedSuccessfully.Should().BeTrue();
		rotateRun.IsCompleted.Should().BeFalse("the keyframe animation ends when Rotate starts, not at its own end");
		await rotateRun.WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 5, token);

		rotations.Max.Should().BeApproximately(originalRotation + 180, precision);
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task FadeAnimation_StartedWhileTadaRuns_LeavesTadaRunningToItsFullLength() => RunOnSingleThreadAsync(async token =>
	{
		const uint tadaLength = 640;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var firstChange = WaitForAnyChangeAsync(view, startingValues, token);
		var elapsedMillisecondsBeforeTada = view.GetElapsedAnimationMilliseconds();
		var tadaRun = new TadaAnimation { Length = tadaLength }.Animate(view, token);
		await firstChange;

		await new FadeAnimation { Opacity = 0.2, Length = 96 }.Animate(view, token).WaitAsync(waitTimeout, token);
		tadaRun.IsCompleted.Should().BeFalse("Tada animates other properties than the opacity, so Fade does not stop it");
		await tadaRun.WaitAsync(waitTimeout, token);

		(view.GetElapsedAnimationMilliseconds() - elapsedMillisecondsBeforeTada).Should().BeGreaterThanOrEqualTo(tadaLength);
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ScaleAnimation_StartedWhileAKeyframeAnimationRunsThatAnotherKeyframeAnimationsStartAlsoStarted_StopsTheOneItEnded() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		Task? keyframeAnimationStartedDuringTheStart = null;
		var appRotation = view.RotateToAsync(view.Rotation, keyframeAnimationLength, Easing.Linear, token);
		_ = appRotation.ContinueWith(_ => keyframeAnimationStartedDuringTheStart = new TadaAnimation { Length = keyframeAnimationLength }.Animate(view, token), token, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

		// Tada's start aborts the app's RotateToAsync, whose continuation starts a keyframe animation that Tada's own animation then aborts, after Tada recorded its run
		var keyframeAnimationRun = new TadaAnimation { Length = keyframeAnimationLength }.Animate(view, token);
		var scaleRun = new ScaleAnimation { Scale = 1.6, Length = functionalTestLength }.Animate(view, token);

		await keyframeAnimationRun.WaitAsync(waitTimeout, token);
		scaleRun.IsCompleted.Should().BeFalse("the keyframe animation ends when Scale starts, not at its own end");
		await Task.WhenAll(keyframeAnimationStartedDuringTheStart ?? throw new InvalidOperationException("The aborted RotateToAsync did not start a keyframe animation."), scaleRun).WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 5, token);

		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation), nameof(HeartbeatAnimation))]
	[InlineData(nameof(RotateAnimation), nameof(SwingAnimation))]
	public Task ScaleOrRotateAnimation_StartedWhileTheContinuationOfTheAppsOwnMauiAnimationStartsAKeyframeAnimation_StopsIt(string scaleOrRotateAnimationName, string keyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		Task? keyframeAnimationStartedByTheApp = null;
		var appCode = AnimateThenStartAKeyframeAnimationAsync();

		// The Scale or Rotate run's start aborts the app's animation, whose continuation starts the keyframe animation inside that abort
		var scaleOrRotateRunTask = CreateFadeScaleOrRotateAnimation(scaleOrRotateAnimationName).Animate(view, token);
		var keyframeAnimationRun = keyframeAnimationStartedByTheApp ?? throw new InvalidOperationException("The aborted app animation did not start a keyframe animation.");

		await keyframeAnimationRun.WaitAsync(waitTimeout, token);
		keyframeAnimationRun.IsCompletedSuccessfully.Should().BeTrue();
		scaleOrRotateRunTask.IsCompleted.Should().BeFalse("the keyframe animation ends when the Scale or Rotate run starts, not at its own end");
		await Task.WhenAll(scaleOrRotateRunTask, appCode).WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 5, token);

		AssertValuesEqual(view, startingValues);

		async Task AnimateThenStartAKeyframeAnimationAsync()
		{
			await (scaleOrRotateAnimationName is nameof(ScaleAnimation)
				? view.ScaleToAsync(view.Scale, keyframeAnimationLength, Easing.Linear, token)
				: view.RotateToAsync(view.Rotation, keyframeAnimationLength, Easing.Linear, token));
			keyframeAnimationStartedByTheApp = (keyframeAnimationName is nameof(HeartbeatAnimation) ? new HeartbeatAnimation { Length = keyframeAnimationLength } : CreateKeyframeAnimation(keyframeAnimationName)).Animate(view, token);
		}
	}, TestContext.Current.CancellationToken);

	static BaseAnimation CreateFadeScaleOrRotateAnimation(string scaleOrRotateAnimationName) => scaleOrRotateAnimationName switch
	{
		nameof(ScaleAnimation) => new ScaleAnimation { Scale = 1.6, Length = functionalTestLength },
		nameof(RotateAnimation) => new RotateAnimation { Rotation = 180, Length = functionalTestLength },
		_ => throw new NotSupportedException(scaleOrRotateAnimationName)
	};

	static BaseAnimation CreateKeyframeAnimation(string keyframeAnimationName) => keyframeAnimationName switch
	{
		nameof(SwingAnimation) => new SwingAnimation { Length = keyframeAnimationLength },
		nameof(TadaAnimation) => new TadaAnimation { Length = keyframeAnimationLength },
		nameof(WobbleAnimation) => new WobbleAnimation { Length = keyframeAnimationLength },
		_ => throw new NotSupportedException(keyframeAnimationName)
	};
}