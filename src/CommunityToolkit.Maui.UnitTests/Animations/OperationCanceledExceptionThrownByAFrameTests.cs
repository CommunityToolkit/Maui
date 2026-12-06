using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// An OperationCanceledException that a PropertyChanged handler or the Easing throws ends the Task Canceled instead of Faulted, as in any async method, and awaiting it throws that exception.
// The view ends as it does for any other exception (AnimationWriteContract.md P0-d)
public class OperationCanceledExceptionThrownByAFrameTests : BaseAnimationTest
{
	public static TheoryData<string, string> EveryAnimationWithEveryTickerTiming { get; } = BuildRows();

	[Theory]
	[MemberData(nameof(EveryAnimationWithEveryTickerTiming))]
	public void Animate_HandlerThrowsAnOperationCanceledException_EndsCanceledWithThatExceptionAndTheViewEndsAsForAnyOtherException(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var operationCanceled = new OperationCanceledException("Thrown by the app's PropertyChanged handler");

		var withTheCancellation = RunWithAHandlerThatThrows(animation, timing, operationCanceled);
		var withAnotherException = RunWithAHandlerThatThrows(animation, timing, new InvalidOperationException("Thrown by the app's PropertyChanged handler"));

		Assert.True(withTheCancellation.Status is TaskStatus.Canceled && withTheCancellation.RunTask.Exception is null, FormattableString.Invariant($"{animation}: {withTheCancellation.Status}"));
		Assert.True(ReferenceEquals(withTheCancellation.AwaitedException, operationCanceled), "awaiting the Task throws the handler's exception: " + animation);
		Assert.Equal(TaskStatus.Faulted, withAnotherException.Status);
		Assert.Equal(withAnotherException.EndValues, withTheCancellation.EndValues);
		Assert.Empty(withTheCancellation.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(EveryAnimationWithEveryTickerTiming))]
	public void Animate_EasingThrowsAnOperationCanceledException_EndsCanceledWithThatExceptionAndTheViewReturnsToItsOriginalValues(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var operationCanceled = new OperationCanceledException("Thrown by the animation's Easing");

		var withTheCancellation = RunWithAnEasingThatThrows(animation, timing, operationCanceled);
		var withAnotherException = RunWithAnEasingThatThrows(animation, timing, new InvalidOperationException("Thrown by the animation's Easing"));

		Assert.True(withTheCancellation.Status is TaskStatus.Canceled && withTheCancellation.RunTask.Exception is null, FormattableString.Invariant($"{animation}: {withTheCancellation.Status}"));
		Assert.True(ReferenceEquals(withTheCancellation.AwaitedException, operationCanceled), "awaiting the Task throws the Easing's exception: " + animation);
		Assert.Equal(TaskStatus.Faulted, withAnotherException.Status);
		Assert.Equal(withAnotherException.EndValues, withTheCancellation.EndValues);
		Assert.True(withTheCancellation.AreTheEndValuesTheOriginalValues, FormattableString.Invariant($"{animation}: the view returns to its original values: {string.Join(", ", withTheCancellation.EndValues)}"));
		Assert.Empty(withTheCancellation.EscapedExceptions);
	}

	static ThrownRun RunWithAHandlerThatThrows(MatrixAnimation animation, TickerTiming timing, Exception exceptionToThrow)
	{
		using var rig = new ManualFrameRig(timing);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var changeCount = 0;
		rig.View.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && ++changeCount is 3)
			{
				throw exceptionToThrow;
			}
		};

		return Finish(rig, animation, MatrixAnimations.Create(animation));
	}

	static ThrownRun RunWithAnEasingThatThrows(MatrixAnimation animation, TickerTiming timing, Exception exceptionToThrow)
	{
		using var rig = new ManualFrameRig(timing);
		var run = MatrixAnimations.Create(animation);
		run.Easing = new Easing(progress => progress >= 0.5 ? throw exceptionToThrow : progress);

		return Finish(rig, animation, run);
	}

	static ThrownRun Finish(ManualFrameRig rig, MatrixAnimation animation, BaseAnimation run)
	{
		var originalValues = MatrixAnimations.GetAnimatedProperties(animation).Select(rig.GetValue).ToArray();
		var runTask = run.Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();
		var endValues = MatrixAnimations.GetAnimatedProperties(animation).Select(rig.GetValue).ToArray();

		return new ThrownRun(runTask, runTask.Status, GetTheAwaitedException(runTask), endValues, endValues.SequenceEqual(originalValues), [.. rig.EscapedExceptions]);
	}

	static Exception? GetTheAwaitedException(Task task)
	{
		try
		{
			task.GetAwaiter().GetResult();
			return null;
		}
		catch (Exception exception)
		{
			return exception;
		}
	}

	static TheoryData<string, string> BuildRows()
	{
		var rows = new TheoryData<string, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(animation.ToString(), timing.ToString());
			}
		}

		return rows;
	}

	sealed record ThrownRun(Task RunTask, TaskStatus Status, Exception? AwaitedException, double[] EndValues, bool AreTheEndValuesTheOriginalValues, Exception[] EscapedExceptions);
}