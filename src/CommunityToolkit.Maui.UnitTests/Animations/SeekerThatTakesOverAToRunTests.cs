using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// An attention seeker that app code starts while a ScaleAnimation or RotateAnimation of its property runs takes that animation over: it is relative to,
// and returns to, the value the view had before that animation started. Over the app's own .NET MAUI animation it is relative to the value it found
public class SeekerThatTakesOverAToRunTests : BaseAnimationTest
{
	public static TheoryData<string, string, string> SeekersAndTheToRunsOfTheirPropertiesWithEveryTickerTiming { get; } = BuildSeekersAndToRunsWithEveryTickerTiming();

	public static TheoryData<string> EveryTickerTiming { get; } = [.. Enum.GetValues<TickerTiming>().Select(timing => timing.ToString())];

	[Theory]
	[MemberData(nameof(SeekersAndTheToRunsOfTheirPropertiesWithEveryTickerTiming))]
	public void Animate_SeekerStartedByCodeWhileAToRunOfItsPropertyRuns_ReturnsToTheValueBeforeTheToRunStarted(string toRunName, string seekerName, string tickerTimingName)
	{
		var toRun = Enum.Parse<MatrixAnimation>(toRunName);
		var seeker = Enum.Parse<MatrixAnimation>(seekerName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var property = MatrixAnimations.GetPrimaryProperty(toRun);
		var originalValue = rig.GetValue(property);
		var toRunTask = MatrixAnimations.Create(toRun).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= 5 && Math.Abs(rig.GetValue(property) - originalValue) > Math.Abs(originalValue) * 0.05);
		var valueWhenTheSeekerStarts = rig.GetValue(property);
		var seekersFirstFrame = double.NaN;

		void RecordTheFirstFrame(object? sender, PropertyChangedEventArgs e)
		{
			if (double.IsNaN(seekersFirstFrame) && e.PropertyName == property.PropertyName)
			{
				seekersFirstFrame = rig.GetValue(property);
			}
		}

		rig.View.PropertyChanged += RecordTheFirstFrame;
		var seekerTask = MatrixAnimations.Create(seeker).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => seekerTask.IsCompleted && toRunTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();
		rig.View.PropertyChanged -= RecordTheFirstFrame;

		var description = FormattableString.Invariant($"{seeker} started at {valueWhenTheSeekerStarts} while {toRun} ran from {originalValue}: first frame {seekersFirstFrame}, end {rig.DescribeSync(property)}, {toRun} {toRunTask.Status}, {seeker} {seekerTask.Status}");
		Assert.True(rig.GetValue(property) == originalValue, "the seeker returns to the value before the To run started: " + description);
		Assert.True(Math.Abs(seekersFirstFrame - valueWhenTheSeekerStarts) > 1e-9, "the first frame moves the view from where the To run left it: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, seekerTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// The trigger stops the To run first, which returns the view to its original value, so the seeker starts from there
	[Theory]
	[MemberData(nameof(SeekersAndTheToRunsOfTheirPropertiesWithEveryTickerTiming))]
	public void Animate_SeekerStartedByAnAnimationBehaviorWhileAToRunOfItsPropertyRuns_ReturnsToTheValueBeforeTheToRunStarted(string toRunName, string seekerName, string tickerTimingName)
	{
		var toRun = Enum.Parse<MatrixAnimation>(toRunName);
		var seeker = Enum.Parse<MatrixAnimation>(seekerName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var property = MatrixAnimations.GetPrimaryProperty(toRun);
		var originalValue = rig.GetValue(property);
		var toRunTask = MatrixAnimations.Create(toRun).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= 5 && Math.Abs(rig.GetValue(property) - originalValue) > Math.Abs(originalValue) * 0.05);
		Task? seekerTask = null;
		var seekerToPlay = MatrixAnimations.Create(seeker);
		var behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((view, token) => seekerTask = seekerToPlay.Animate(view, token)) };
		rig.View.Behaviors.Add(behavior);

		behavior.AnimateCommand.Execute(CancellationToken.None);
		rig.PumpUntil(() => seekerTask?.IsCompleted is true && toRunTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{seeker} started by a trigger while {toRun} ran from {originalValue}: end {rig.DescribeSync(property)}");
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
		var scaleWhenTheSeekerStarts = rig.View.Scale;

		var seekerTask = new HeartbeatAnimation { Length = 200 }.Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => seekerTask.IsCompleted && appsScaleTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		Assert.True(rig.View.Scale == scaleWhenTheSeekerStarts, FormattableString.Invariant($"the scale found at {scaleWhenTheSeekerStarts}, from {originalScale}: end {rig.DescribeSync(VisualElement.ScaleProperty)}"));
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
		var rotationWhenTheSeekerStarts = rig.View.Rotation;

		var seekerTask = new SwingAnimation { Length = 200 }.Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => seekerTask.IsCompleted && appsRotateTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		Assert.True(rig.View.Rotation == rotationWhenTheSeekerStarts, FormattableString.Invariant($"the rotation found at {rotationWhenTheSeekerStarts}, from {originalRotation}: end {rig.DescribeSync(VisualElement.RotationProperty)}"));
		Assert.Empty(rig.EscapedExceptions);
	}

	static TheoryData<string, string, string> BuildSeekersAndToRunsWithEveryTickerTiming()
	{
		var rows = new TheoryData<string, string, string>();
		(MatrixAnimation ToRun, MatrixAnimation Seeker)[] pairs =
		[
			(MatrixAnimation.Scale, MatrixAnimation.Heartbeat),
			(MatrixAnimation.Scale, MatrixAnimation.Tada),
			(MatrixAnimation.Rotate, MatrixAnimation.Swing),
			(MatrixAnimation.Rotate, MatrixAnimation.Tada),
			(MatrixAnimation.Rotate, MatrixAnimation.Wobble),
		];

		foreach (var (toRun, seeker) in pairs)
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(toRun.ToString(), seeker.ToString(), timing.ToString());
			}
		}

		return rows;
	}
}