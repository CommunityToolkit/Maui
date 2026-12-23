using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A keyframe animation that app code starts while a ScaleAnimation or RotateAnimation of its property runs stops that animation: it is relative to,
// and returns to, the value the view had before that animation started. Over the app's own .NET MAUI animation it is relative to the value it found
public class KeyframeAnimationStartedDuringAScaleOrRotateRunTests : BaseAnimationTest
{
	public static TheoryData<string, string, string> KeyframeAnimationsAndTheScaleOrRotateRunsOfTheirPropertiesWithEveryTickerTiming { get; } = BuildKeyframeAnimationsAndScaleOrRotateRunsWithEveryTickerTiming();

	public static TheoryData<string> EveryTickerTiming { get; } = [.. Enum.GetValues<TickerTiming>().Select(timing => timing.ToString())];

	[Theory]
	[MemberData(nameof(KeyframeAnimationsAndTheScaleOrRotateRunsOfTheirPropertiesWithEveryTickerTiming))]
	public void Animate_KeyframeAnimationStartedByCodeWhileAScaleOrRotateRunOfItsPropertyRuns_ReturnsToTheValueBeforeThatRunStarted(string scaleOrRotateRunName, string keyframeAnimationName, string tickerTimingName)
	{
		var scaleOrRotateRun = Enum.Parse<MatrixAnimation>(scaleOrRotateRunName);
		var keyframeAnimation = Enum.Parse<MatrixAnimation>(keyframeAnimationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var property = MatrixAnimations.GetPrimaryProperty(scaleOrRotateRun);
		var originalValue = rig.GetValue(property);
		var scaleOrRotateRunTask = MatrixAnimations.Create(scaleOrRotateRun).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= 5 && Math.Abs(rig.GetValue(property) - originalValue) > Math.Abs(originalValue) * 0.05);
		var valueWhenTheKeyframeAnimationStarts = rig.GetValue(property);
		var keyframeAnimationsFirstFrame = double.NaN;

		void RecordTheFirstFrame(object? sender, PropertyChangedEventArgs e)
		{
			if (double.IsNaN(keyframeAnimationsFirstFrame) && e.PropertyName == property.PropertyName)
			{
				keyframeAnimationsFirstFrame = rig.GetValue(property);
			}
		}

		rig.View.PropertyChanged += RecordTheFirstFrame;
		var keyframeAnimationTask = MatrixAnimations.Create(keyframeAnimation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => keyframeAnimationTask.IsCompleted && scaleOrRotateRunTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();
		rig.View.PropertyChanged -= RecordTheFirstFrame;

		var description = FormattableString.Invariant($"{keyframeAnimation} started at {valueWhenTheKeyframeAnimationStarts} while {scaleOrRotateRun} ran from {originalValue}: first frame {keyframeAnimationsFirstFrame}, end {rig.DescribeSync(property)}, {scaleOrRotateRun} {scaleOrRotateRunTask.Status}, {keyframeAnimation} {keyframeAnimationTask.Status}");
		Assert.True(rig.GetValue(property) == originalValue, "the keyframe animation returns to the value before the Scale or Rotate run started: " + description);
		Assert.True(Math.Abs(keyframeAnimationsFirstFrame - valueWhenTheKeyframeAnimationStarts) > 1e-9, "the first frame moves the view from where the Scale or Rotate run left it: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, keyframeAnimationTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// The trigger stops the Scale or Rotate run first, which returns the view to its original value, so the keyframe animation starts from there
	[Theory]
	[MemberData(nameof(KeyframeAnimationsAndTheScaleOrRotateRunsOfTheirPropertiesWithEveryTickerTiming))]
	public void Animate_KeyframeAnimationStartedByAnAnimationBehaviorWhileAScaleOrRotateRunOfItsPropertyRuns_ReturnsToTheValueBeforeThatRunStarted(string scaleOrRotateRunName, string keyframeAnimationName, string tickerTimingName)
	{
		var scaleOrRotateRun = Enum.Parse<MatrixAnimation>(scaleOrRotateRunName);
		var keyframeAnimation = Enum.Parse<MatrixAnimation>(keyframeAnimationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var property = MatrixAnimations.GetPrimaryProperty(scaleOrRotateRun);
		var originalValue = rig.GetValue(property);
		var scaleOrRotateRunTask = MatrixAnimations.Create(scaleOrRotateRun).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= 5 && Math.Abs(rig.GetValue(property) - originalValue) > Math.Abs(originalValue) * 0.05);
		Task? keyframeAnimationTask = null;
		var keyframeAnimationToPlay = MatrixAnimations.Create(keyframeAnimation);
		var behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((view, token) => keyframeAnimationTask = keyframeAnimationToPlay.Animate(view, token)) };
		rig.View.Behaviors.Add(behavior);

		behavior.AnimateCommand.Execute(CancellationToken.None);
		rig.PumpUntil(() => keyframeAnimationTask?.IsCompleted is true && scaleOrRotateRunTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{keyframeAnimation} started by a trigger while {scaleOrRotateRun} ran from {originalValue}: end {rig.DescribeSync(property)}");
		Assert.True(rig.GetValue(property) == originalValue, description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(EveryTickerTiming))]
	public void Animate_HeartbeatStartedWhileTheAppsOwnScaleToAsyncRuns_ReturnsToTheScaleItFound(string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var originalScale = rig.View.Scale;
		var appsScaleTask = rig.View.ScaleToAsync(2, 200, Easing.Linear, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= 5 && Math.Abs(rig.View.Scale - originalScale) > 0.1);
		var scaleWhenTheKeyframeAnimationStarts = rig.View.Scale;

		var keyframeAnimationTask = new HeartbeatAnimation { Length = 200 }.Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => keyframeAnimationTask.IsCompleted && appsScaleTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		Assert.True(rig.View.Scale == scaleWhenTheKeyframeAnimationStarts, FormattableString.Invariant($"the scale found at {scaleWhenTheKeyframeAnimationStarts}, from {originalScale}: end {rig.DescribeSync(VisualElement.ScaleProperty)}"));
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(EveryTickerTiming))]
	public void Animate_SwingStartedWhileTheAppsOwnRotateToAsyncRuns_ReturnsToTheRotationItFound(string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var originalRotation = rig.View.Rotation;
		var appsRotateTask = rig.View.RotateToAsync(90, 200, Easing.Linear, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= 5 && Math.Abs(rig.View.Rotation - originalRotation) > 5);
		var rotationWhenTheKeyframeAnimationStarts = rig.View.Rotation;

		var keyframeAnimationTask = new SwingAnimation { Length = 200 }.Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => keyframeAnimationTask.IsCompleted && appsRotateTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		Assert.True(rig.View.Rotation == rotationWhenTheKeyframeAnimationStarts, FormattableString.Invariant($"the rotation found at {rotationWhenTheKeyframeAnimationStarts}, from {originalRotation}: end {rig.DescribeSync(VisualElement.RotationProperty)}"));
		Assert.Empty(rig.EscapedExceptions);
	}

	static TheoryData<string, string, string> BuildKeyframeAnimationsAndScaleOrRotateRunsWithEveryTickerTiming()
	{
		var rows = new TheoryData<string, string, string>();
		(MatrixAnimation ScaleOrRotateRun, MatrixAnimation KeyframeAnimation)[] pairs =
		[
			(MatrixAnimation.Scale, MatrixAnimation.Heartbeat),
			(MatrixAnimation.Scale, MatrixAnimation.Tada),
			(MatrixAnimation.Rotate, MatrixAnimation.Swing),
			(MatrixAnimation.Rotate, MatrixAnimation.Tada),
			(MatrixAnimation.Rotate, MatrixAnimation.Wobble),
		];

		foreach (var (scaleOrRotateRun, keyframeAnimation) in pairs)
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(scaleOrRotateRun.ToString(), keyframeAnimation.ToString(), timing.ToString());
			}
		}

		return rows;
	}
}