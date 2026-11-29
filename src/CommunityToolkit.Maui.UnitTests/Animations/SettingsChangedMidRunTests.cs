using CommunityToolkit.Maui.Animations;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

public class SettingsChangedMidRunTests : BaseAnimationTest
{
	const uint startingLength = 400;
	// Only a run that keeps the Length it started with ends within the wait
	const uint lengthLongerThanAnyWait = 60_000;

	public static TheoryData<string> AllAnimationNames { get; } = [nameof(FadeAnimation), nameof(ScaleAnimation), nameof(RotateAnimation), nameof(FlipHorizontalAnimation), nameof(FlipVerticalAnimation), nameof(ShakeAnimation), nameof(TadaAnimation), nameof(HeartbeatAnimation), nameof(RubberBandAnimation), nameof(BounceAnimation), nameof(SwingAnimation), nameof(WobbleAnimation)];

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AllAnimationNames))]
	public Task Animate_EasingAndLengthChangedMidRun_PlaysTheWholeRunWithTheSettingsItStartedWith(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var animation = CreateAnimation(animationName);
		animation.Length = startingLength;
		animation.Easing = Easing.Linear;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var easingCallCount = 0;

		var firstChange = WaitForAnyChangeAsync(view, startingValues, token);
		var run = animation.Animate(view, token);
		await firstChange;

		animation.Easing = new Easing(progress =>
		{
			Interlocked.Increment(ref easingCallCount);
			return progress;
		});
		animation.Length = lengthLongerThanAnyWait;
		await run.WaitAsync(waitTimeout, token);

		Assert.Equal(0, easingCallCount);
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	static BaseAnimation CreateAnimation(string animationName) => animationName switch
	{
		nameof(FadeAnimation) => new FadeAnimation { Opacity = 0.2 },
		nameof(ScaleAnimation) => new ScaleAnimation { Scale = 1.6 },
		nameof(RotateAnimation) => new RotateAnimation { Rotation = 180 },
		nameof(FlipHorizontalAnimation) => new FlipHorizontalAnimation { Rotation = 90 },
		nameof(FlipVerticalAnimation) => new FlipVerticalAnimation { Rotation = 90 },
		nameof(ShakeAnimation) => new ShakeAnimation(),
		nameof(TadaAnimation) => new TadaAnimation(),
		nameof(HeartbeatAnimation) => new HeartbeatAnimation(),
		nameof(RubberBandAnimation) => new RubberBandAnimation(),
		nameof(BounceAnimation) => new BounceAnimation(),
		nameof(SwingAnimation) => new SwingAnimation(),
		nameof(WobbleAnimation) => new WobbleAnimation(),
		_ => throw new NotSupportedException(animationName)
	};
}
