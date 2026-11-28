using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A token cancelled before the Task ended ends the run canceled, also when the run had already reached its end (AnimationWriteContract.md P0-d, Task status)
public class CancellationAtTheNaturalEndTests : BaseAnimationTest
{
	const int frameOfTheSourceChange = 3;

	public static TheoryData<string, string> AnimationsWhoseFinalFrameShowsTheOriginalValueWithEveryTickerTiming { get; } = BuildRows(MatrixAnimations.All.Where(animation => animation is not MatrixAnimation.Rotate && MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.Translation));

	public static TheoryData<string, string> KeyframeAnimationsWithEveryTickerTiming { get; } = BuildRows(MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.FadeScaleOrRotate));

	public static TheoryData<string, string> TranslationsWithEveryTickerTiming { get; } = BuildRows(MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation));

	public static TheoryData<string> TickerTimings { get; } = [.. Enum.GetNames<TickerTiming>()];

	// A source change mid-run makes the end write move the view from the final frame's original value to the source's value, inside the run
	[Theory]
	[MemberData(nameof(AnimationsWhoseFinalFrameShowsTheOriginalValueWithEveryTickerTiming))]
	public void Animate_TokenCancelledInsideTheEndWriteOfANaturalEnd_EndsCanceledAtTheSourcesValue(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var source = new MatrixBindingSource { Value = originalValue };
		rig.View.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: source));
		var sourcesNewValue = MatrixValues.GetExternalWritesValue(property, originalValue);
		using var cancellation = new CancellationTokenSource();

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, cancellation.Token);
		rig.PumpUntil(() => rig.FrameCount >= frameOfTheSourceChange);
		source.Value = sourcesNewValue;

		var wasThePendingRunCancelledInsideTheEndWrite = CancelInsideTheChangeFrom(rig, property, originalValue, sourcesNewValue, cancellation, runTask);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}: {runTask.Status}, {rig.DescribeSync(property)}");
		Assert.True(wasThePendingRunCancelledInsideTheEndWrite(), description);
		Assert.Equal(TaskStatus.Canceled, runTask.Status);
		Assert.Equal(sourcesNewValue, rig.GetValue(property));
		Assert.True(rig.IsInSync(property), description);
		Assert.Empty(rig.EscapedExceptions);
	}

	// A translation adds its offsets to the source's value, so its final frame, not its end write, is the last change: the token is cancelled inside that frame, before the Task ended
	[Theory]
	[MemberData(nameof(TranslationsWithEveryTickerTiming))]
	public void Animate_TokenCancelledInsideTheLastChangeOfANaturalEndOfATranslation_EndsCanceledAtTheSourcesValue(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var source = new MatrixBindingSource { Value = originalValue };
		rig.View.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: source));
		var sourcesNewValue = MatrixValues.GetExternalWritesValue(property, originalValue);
		using var cancellation = new CancellationTokenSource();
		var hasTheSourceChanged = false;
		var wasTheRunPendingAtTheCancel = false;
		var wasTheCancelInsideAFrame = false;

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, cancellation.Token);
		rig.View.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && hasTheSourceChanged && !cancellation.IsCancellationRequested && rig.GetValue(property) == sourcesNewValue)
			{
				wasTheRunPendingAtTheCancel = !runTask.IsCompleted;
				wasTheCancelInsideAFrame = rig.IsFiringAFrame;
				cancellation.Cancel();
			}
		};

		rig.PumpUntil(() => rig.FrameCount >= frameOfTheSourceChange);
		source.Value = sourcesNewValue;
		hasTheSourceChanged = true;
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}: {runTask.Status}, {rig.DescribeSync(property)}");
		Assert.True(cancellation.IsCancellationRequested, "no PropertyChanged showed the source's value: " + description);
		Assert.True(wasTheRunPendingAtTheCancel, "the run's Task had ended before the cancel: " + description);
		Assert.True(wasTheCancelInsideAFrame, "the last change was not a frame: " + description);
		Assert.Equal(TaskStatus.Canceled, runTask.Status);
		Assert.Equal(sourcesNewValue, rig.GetValue(property));
		Assert.True(rig.IsInSync(property), description);
		Assert.Empty(rig.EscapedExceptions);
	}

	// Rotate's final frame shows the original rotation turned by its full Rotation, so its end write changes the value even when nothing else wrote it
	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void RotateAnimation_TokenCancelledInsideTheEndWriteOfANaturalEnd_EndsCanceledAtTheOriginalRotation(string tickerTimingName)
	{
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var property = VisualElement.RotationProperty;
		var originalValue = rig.GetValue(property);
		var rotateAnimation = (RotateAnimation)MatrixAnimations.Create(MatrixAnimation.Rotate);
		using var cancellation = new CancellationTokenSource();

		var runTask = rotateAnimation.Animate(rig.View, cancellation.Token);
		var wasThePendingRunCancelledInsideTheEndWrite = CancelInsideTheChangeFrom(rig, property, originalValue + rotateAnimation.Rotation, originalValue, cancellation, runTask);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"Rotate: {runTask.Status}, {rig.DescribeSync(property)}");
		Assert.True(wasThePendingRunCancelledInsideTheEndWrite(), description);
		Assert.Equal(TaskStatus.Canceled, runTask.Status);
		Assert.Equal(originalValue, rig.GetValue(property));
		Assert.True(rig.IsInSync(property), description);
		Assert.Empty(rig.EscapedExceptions);
	}

	// A keyframe run's end write lands in the frame that ends it, but its Task completes in a later turn
	[Theory]
	[MemberData(nameof(KeyframeAnimationsWithEveryTickerTiming))]
	public void Animate_TokenCancelledAfterTheNaturalEndBeforeTheTaskEnded_EndsCanceledAtTheOriginalValues(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var originalValues = MatrixAnimations.GetAnimatedProperties(animation).ToDictionary(property => property, rig.GetValue);
		using var cancellation = new CancellationTokenSource();
		var wasThePendingRunCancelledAfterItsEnd = false;

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, cancellation.Token);
		rig.RunPostedWork();

		while (!runTask.IsCompleted && rig.FrameCount < 1500)
		{
			rig.Ticker.FireFrame();

			if (!wasThePendingRunCancelledAfterItsEnd && !rig.View.AnimationIsRunning(KeyframeAnimationExtensions.AnimationHandle) && !runTask.IsCompleted)
			{
				wasThePendingRunCancelledAfterItsEnd = true;
				cancellation.Cancel();
			}

			rig.RunPostedWork();
		}

		rig.PumpQuietFrames();

		Assert.True(wasThePendingRunCancelledAfterItsEnd, $"{animation}: the token was not cancelled between the end and the Task's completion");
		Assert.Equal(TaskStatus.Canceled, runTask.Status);

		foreach (var (property, originalValue) in originalValues)
		{
			Assert.Equal(originalValue, rig.GetValue(property));
			Assert.True(rig.IsInSync(property), rig.DescribeSync(property));
		}

		Assert.Empty(rig.EscapedExceptions);
	}

	// Cancels once, inside the PropertyChanged of the first change from one value to the other, while the run's Task is still pending
	static Func<bool> CancelInsideTheChangeFrom(ManualFrameRig rig, BindableProperty property, double valueBefore, double valueAfter, CancellationTokenSource cancellation, Task runTask)
	{
		var wasThePendingRunCancelled = false;
		var previousValue = double.NaN;

		rig.View.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			var value = rig.GetValue(property);

			if (!cancellation.IsCancellationRequested && previousValue == valueBefore && value == valueAfter)
			{
				wasThePendingRunCancelled = !runTask.IsCompleted;
				cancellation.Cancel();
			}

			previousValue = value;
		};

		return () => wasThePendingRunCancelled;
	}

	static TheoryData<string, string> BuildRows(IEnumerable<MatrixAnimation> animations)
	{
		var rows = new TheoryData<string, string>();

		foreach (var animation in animations)
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(animation.ToString(), timing.ToString());
			}
		}

		return rows;
	}
}