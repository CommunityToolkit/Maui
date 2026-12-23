using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// App code that runs while a keyframe animation starts can start another keyframe animation, which the starting keyframe animation's own animation then aborts
public class ReentrantKeyframeAnimationStartTests : BaseAnimationTest
{
	const double originalAnchorY = 0.7;
	const uint keyframeAnimationLength = 2000;

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(HeartbeatAnimation))]
	[InlineData(nameof(SwingAnimation))]
	public Task SwingAnimation_WhoseAnchorChangeStartsAnotherKeyframeAnimation_KeepsItsTopEdgeAnchorAndRotateAnimationStillStopsIt(string anchorChangeKeyframeAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		Task? keyframeAnimationStartedDuringSwingsStart = null;
		view.PropertyChanged += StartAKeyframeAnimationWhenTheAnchorMovesToTheTopEdge;
		Task swingRunTask;

		try
		{
			// Swing moves the anchor while it creates its keyframes, before its animation starts and aborts the keyframe animation the handler started
			swingRunTask = new SwingAnimation { Length = keyframeAnimationLength }.Animate(view, token);
		}
		finally
		{
			view.PropertyChanged -= StartAKeyframeAnimationWhenTheAnchorMovesToTheTopEdge;
		}

		await (keyframeAnimationStartedDuringSwingsStart ?? throw new InvalidOperationException("The anchor change did not start a keyframe animation.")).WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 3, token);

		swingRunTask.IsCompleted.Should().BeFalse();
		view.AnchorY.Should().Be(0, "the running Swing pivots on the view's top edge");

		var rotateRunTask = new RotateAnimation { Rotation = 180, Length = functionalTestLength }.Animate(view, token);

		view.AnchorY.Should().Be(originalAnchorY, "Rotate stops the running Swing, which returns the anchor before Rotate starts");
		await swingRunTask.WaitAsync(waitTimeout, token);
		rotateRunTask.IsCompleted.Should().BeFalse("Swing ends when Rotate starts, not at its own end");
		await rotateRunTask.WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 5, token);

		AssertValuesEqual(view, startingValues);

		void StartAKeyframeAnimationWhenTheAnchorMovesToTheTopEdge(object? sender, PropertyChangedEventArgs e)
		{
			if (keyframeAnimationStartedDuringSwingsStart is null && e.PropertyName == VisualElement.AnchorYProperty.PropertyName && view.AnchorY == 0)
			{
				keyframeAnimationStartedDuringSwingsStart = CreateKeyframeAnimation(anchorChangeKeyframeAnimationName).Animate(view, token);
			}
		}
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task SwingAnimation_WhoseStartAbortsARotateToAsyncWhoseContinuationStartsAnotherSwing_KeepsItsTopEdgeAnchorUntilItEnds() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		Task? swingStartedDuringTheStart = null;
		var appRotation = view.RotateToAsync(view.Rotation, keyframeAnimationLength, Easing.Linear, token);
		_ = appRotation.ContinueWith(_ => swingStartedDuringTheStart = new SwingAnimation { Length = keyframeAnimationLength }.Animate(view, token), token, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

		// The Swing's start aborts the app's RotateToAsync, whose continuation starts a Swing that the first Swing's own animation then aborts.
		var swingRunTask = new SwingAnimation { Length = 3 * functionalTestLength }.Animate(view, token);

		await (swingStartedDuringTheStart ?? throw new InvalidOperationException("The aborted RotateToAsync did not start a Swing.")).WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 3, token);

		swingRunTask.IsCompleted.Should().BeFalse();
		view.AnchorY.Should().Be(0, "the running Swing pivots on the view's top edge");

		await swingRunTask.WaitAsync(waitTimeout, token);
		await WaitForTickerFramesAsync(view, 5, token);

		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	static BaseAnimation CreateKeyframeAnimation(string keyframeAnimationName) => keyframeAnimationName switch
	{
		nameof(HeartbeatAnimation) => new HeartbeatAnimation { Length = keyframeAnimationLength },
		nameof(SwingAnimation) => new SwingAnimation { Length = keyframeAnimationLength },
		_ => throw new NotSupportedException(keyframeAnimationName)
	};
}