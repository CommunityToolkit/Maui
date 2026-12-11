using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// .NET MAUI's CancelAnimations stops only animations under its own handles, which the keyframe runs do not use
public class CancelAnimationsDuringAKeyframeAnimationTests : BaseAnimationTest
{
	const uint keyframeAnimationLength = 640;

	public static TheoryData<string> AnimationsThatCancelAnimationsDoesNotStop { get; } =
	[
		nameof(BounceAnimation), nameof(HeartbeatAnimation), nameof(RubberBandAnimation), nameof(ShakeAnimation),
		nameof(SwingAnimation), nameof(TadaAnimation), nameof(WobbleAnimation)
	];

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsThatCancelAnimationsDoesNotStop))]
	public Task CancelAnimations_WhileAKeyframeAnimationRuns_LetsItPlayToItsEnd(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var elapsedMillisecondsBeforeTheAnimation = view.GetElapsedAnimationMilliseconds();
		var firstChange = WaitForAnyChangeAsync(view, startingValues, token);
		var run = CreateAnimation(animationName).Animate(view, token);
		await firstChange;

		view.CancelAnimations();
		await run.WaitAsync(waitTimeout, token);

		run.Status.Should().Be(TaskStatus.RanToCompletion);
		(view.GetElapsedAnimationMilliseconds() - elapsedMillisecondsBeforeTheAnimation).Should().BeGreaterThanOrEqualTo(keyframeAnimationLength);
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	static BaseAnimation CreateAnimation(string animationName) => animationName switch
	{
		nameof(BounceAnimation) => new BounceAnimation { Length = keyframeAnimationLength },
		nameof(HeartbeatAnimation) => new HeartbeatAnimation { Length = keyframeAnimationLength },
		nameof(RubberBandAnimation) => new RubberBandAnimation { Length = keyframeAnimationLength },
		nameof(ShakeAnimation) => new ShakeAnimation { Length = keyframeAnimationLength },
		nameof(SwingAnimation) => new SwingAnimation { Length = keyframeAnimationLength },
		nameof(TadaAnimation) => new TadaAnimation { Length = keyframeAnimationLength },
		nameof(WobbleAnimation) => new WobbleAnimation { Length = keyframeAnimationLength },
		_ => throw new NotSupportedException(animationName)
	};
}