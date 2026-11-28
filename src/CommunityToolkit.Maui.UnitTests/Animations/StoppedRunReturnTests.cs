using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A Fade, Scale or Rotate run that CancelAnimations or an AnimationBehavior trigger stops between frames returns the view in the next turn of the UI thread, so code in the stopping turn still reads
// the reached value and can replace the run (AnimationWriteContract.md P0-d). A keyframe animation returns at once, and .NET MAUI's own animations stay where they were stopped
public class StoppedRunReturnTests : BaseAnimationTest
{
	public static TheoryData<string, string> FadeScaleOrRotateRunsWithEveryTickerTiming { get; } = BuildRows(["Fade", "Scale", "Rotate", "FlipHorizontal", "FlipVertical"]);

	public static TheoryData<string, string> EveryAnimationWithEveryTickerTiming { get; } = BuildRows(Enum.GetNames<MatrixAnimation>());

	public static TheoryData<string> EveryTickerTiming { get; } = [.. Enum.GetValues<TickerTiming>().Select(timing => timing.ToString())];

	[Theory]
	[MemberData(nameof(FadeScaleOrRotateRunsWithEveryTickerTiming))]
	public void CancelAnimations_BetweenFramesOfAFadeScaleOrRotateRun_ReturnsTheViewInTheNextTurnAndThenCompletesTheTask(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= 5 && Math.Abs(rig.GetValue(property) - originalValue) > 1e-3);
		var reachedValue = rig.GetValue(property);

		rig.View.CancelAnimations();
		var valueRightAfter = rig.GetValue(property);
		var isTaskCompleteRightAfter = runTask.IsCompleted;
		rig.RunPostedWork();

		var description = FormattableString.Invariant($"{animation}: original {originalValue}, reached {reachedValue}, right after {valueRightAfter} (complete {isTaskCompleteRightAfter}), after the turn {rig.DescribeSync(property)}, Task {runTask.Status}");
		Assert.True(valueRightAfter == reachedValue && isTaskCompleteRightAfter is false, "the stopping turn still reads the reached value: " + description);
		Assert.True(rig.GetValue(property) == originalValue && rig.IsInSync(property), "the next turn returns the view in sync: " + description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);

		rig.PumpQuietFrames();
		Assert.True(rig.GetValue(property) == originalValue, description);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(EveryAnimationWithEveryTickerTiming))]
	public void AnimationBehavior_TriggeredBetweenFramesOfARun_ReturnsAStoppedKeyframeAnimationAtOnceAndAStoppedFadeScaleOrRotateRunInTheNextTurn(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var isAFadeScaleOrRotateRun = MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.FadeScaleOrRotate;
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= 5 && Math.Abs(rig.GetValue(property) - originalValue) > 1e-3);
		var reachedValue = rig.GetValue(property);
		var behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((_, _) => Task.CompletedTask) };
		rig.View.Behaviors.Add(behavior);

		behavior.AnimateCommand.Execute(CancellationToken.None);
		var valueRightAfter = rig.GetValue(property);
		rig.RunPostedWork();

		var description = FormattableString.Invariant($"{animation}: original {originalValue}, reached {reachedValue}, right after the trigger {valueRightAfter}, after the turn {rig.DescribeSync(property)}, Task {runTask.Status}");
		Assert.True(valueRightAfter == (isAFadeScaleOrRotateRun ? reachedValue : originalValue), description);
		Assert.True(rig.GetValue(property) == originalValue && rig.IsInSync(property), description);

		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();
		Assert.True(rig.GetValue(property) == originalValue, description);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(EveryTickerTiming))]
	public void AnimationBehavior_TriggeredDuringTheAppsOwnFadeToAsync_LeavesTheOpacityWhereItWasStopped(string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var originalOpacity = rig.View.Opacity;
		var appsFadeTask = rig.View.FadeToAsync(0.2, 300, Easing.Linear, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= 6 && Math.Abs(rig.View.Opacity - originalOpacity) > 0.05);
		var behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((_, _) => Task.CompletedTask) };
		rig.View.Behaviors.Add(behavior);

		behavior.AnimateCommand.Execute(CancellationToken.None);
		var opacityWhereItWasStopped = rig.View.Opacity;
		rig.PumpUntil(() => appsFadeTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"original {originalOpacity}, stopped at {opacityWhereItWasStopped}, end {rig.DescribeSync(VisualElement.OpacityProperty)}");
		Assert.True(opacityWhereItWasStopped != originalOpacity && rig.View.Opacity == opacityWhereItWasStopped, description);
		Assert.Empty(rig.EscapedExceptions);
	}

	static TheoryData<string, string> BuildRows(IEnumerable<string> animations)
	{
		var rows = new TheoryData<string, string>();

		foreach (var animation in animations)
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(animation, timing.ToString());
			}
		}

		return rows;
	}
}