using System.ComponentModel;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// BindableObject queues a handler's write inside a frame and lands it after that frame's handlers returned. A run that a handler starts in the PropertyChanged
// of that landed write writes the value it shows as its first frame, queued behind it, so that value is still the handler's (AnimationWriteContract.md, External write)
public class RunStartedWhereAWriteInsideAFrameLandsTests : BaseAnimationTest
{
	const int frameOfAWriteInTheMiddleOfTheRun = 6;

	public enum FrameOfTheWrite
	{
		FinalFrame,
		FrameInTheMiddleOfTheRun,
	}

	public enum Subscription
	{
		BeforeTheRun,
		AfterAnimateReturns,
	}

	public static TheoryData<string, FrameOfTheWrite, Subscription, string> AnimationsWithEveryFrameSubscriptionAndTickerTiming { get; } = BuildRows();

	// A run of the same animation continues the chain of a Fade, Scale or Rotate run, and a keyframe animation starts a new chain from the handler's value
	[Theory]
	[MemberData(nameof(AnimationsWithEveryFrameSubscriptionAndTickerTiming))]
	public void Animate_HandlerWritesInsideAFrameAndStartsARunWhereItsWriteLands_EndsAtTheHandlersValue(string animationName, FrameOfTheWrite frameOfTheWrite, Subscription subscription, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var valueOfTheFinalFrame = animation is MatrixAnimation.Rotate ? originalValue + MatrixAnimations.RotationOfARotateRun : originalValue;
		var handlersValue = MatrixValues.GetExternalWritesValue(property, originalValue);
		var hasTheRunLeftTheValueOfTheFinalFrame = false;
		var hasTheHandlerWritten = false;
		var valuesAfterTheHandlersWrite = new List<double>();
		Task? runStartedWhereTheWriteLandedTask = null;

		PropertyChangedEventHandler writeThenStartARunWhereTheWriteLands = (_, e) =>
		{
			if (e.PropertyName != property.PropertyName || !rig.IsFiringAFrame)
			{
				return;
			}

			var value = rig.GetValue(property);

			if (hasTheHandlerWritten)
			{
				valuesAfterTheHandlersWrite.Add(value);

				if (runStartedWhereTheWriteLandedTask is null && value == handlersValue)
				{
					runStartedWhereTheWriteLandedTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
				}

				return;
			}

			hasTheRunLeftTheValueOfTheFinalFrame |= value != valueOfTheFinalFrame;
			var isTheFrameOfTheWrite = frameOfTheWrite is FrameOfTheWrite.FinalFrame
				? hasTheRunLeftTheValueOfTheFinalFrame && value == valueOfTheFinalFrame
				: rig.FrameCount >= frameOfAWriteInTheMiddleOfTheRun && value != originalValue;

			if (isTheFrameOfTheWrite)
			{
				hasTheHandlerWritten = true;
				view.SetValue(property, handlersValue);
			}
		};

		if (subscription is Subscription.BeforeTheRun)
		{
			view.PropertyChanged += writeThenStartARunWhereTheWriteLands;
		}

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);

		if (subscription is Subscription.AfterAnimateReturns)
		{
			view.PropertyChanged += writeThenStartARunWhereTheWriteLands;
		}

		rig.PumpUntil(() => runTask.IsCompleted && (runStartedWhereTheWriteLandedTask?.IsCompleted ?? true) && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, the handler wrote {handlersValue} inside the {frameOfTheWrite}, subscribed {subscription}: run {runTask.Status}, run started where the write landed {runStartedWhereTheWriteLandedTask?.Status.ToString() ?? "none"}, values after the write {string.Join(", ", valuesAfterTheHandlersWrite)}, {rig.DescribeSync(property)}");
		Assert.True(runStartedWhereTheWriteLandedTask is not null, "no run started where the handler's write landed: " + description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Equal(TaskStatus.RanToCompletion, runStartedWhereTheWriteLandedTask.Status);
		Assert.True(valuesAfterTheHandlersWrite.Exists(value => value != handlersValue), "the run started where the write landed never moved the view: " + description);
		Assert.True(rig.GetValue(property) == handlersValue, "P2-external-write: the chain ends at the handler's value: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Empty(rig.EscapedExceptions);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "after a later Style: " + rig.DescribeSync(property) + ": " + description);
	}

	static TheoryData<string, FrameOfTheWrite, Subscription, string> BuildRows()
	{
		var rows = new TheoryData<string, FrameOfTheWrite, Subscription, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var frameOfTheWrite in Enum.GetValues<FrameOfTheWrite>())
			{
				foreach (var subscription in Enum.GetValues<Subscription>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), frameOfTheWrite, subscription, timing.ToString());
					}
				}
			}
		}

		return rows;
	}
}