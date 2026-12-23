using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A PropertyChanged handler that writes back the value it was told, inside the animated write (AnimationWriteContract.md L2)
public class EqualWriteInsideAFrameTests : BaseAnimationTest
{
	const int frameOfTheNestedWrite = 3;

	public enum EqualNestedWrite
	{
		OnceInsideFrame3,
		OnceInsideTheFirstChange,
		InsideEveryFrameFromFrame3,
	}

	public enum StartingValue
	{
		LocalValue,
		OneWayBinding,
		TwoWayBinding,
	}

	public enum Subscription
	{
		BeforeTheRun,
		AfterAnimateReturns,
	}

	public static TheoryData<string, EqualNestedWrite, StartingValue, Subscription, string> AnimationsWithEveryEqualWriteStartSubscriptionAndTickerTiming { get; } = BuildAnimationsWithEveryEqualWriteStartSubscriptionAndTickerTiming();

	[Theory]
	[MemberData(nameof(AnimationsWithEveryEqualWriteStartSubscriptionAndTickerTiming))]
	public void Animate_HandlerThatWritesBackTheValueItWasToldInsideAFrame_EndsAsDocumented(string animationName, EqualNestedWrite equalNestedWrite, StartingValue startingValue, Subscription subscription, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var runWithoutTheHandler = Play(animation, timing, startingValue, equalNestedWrite: null, subscription);
		var run = Play(animation, timing, startingValue, equalNestedWrite, subscription);
		var originalValue = run.NotifiedValues[0];
		var isTheNestedWriteTheAnimationsOwn = equalNestedWrite is not EqualNestedWrite.OnceInsideFrame3 || startingValue is StartingValue.TwoWayBinding || MatrixValues.IsTranslation(property);
		var expectedEndValue = isTheNestedWriteTheAnimationsOwn ? originalValue : run.NestedValue;
		var description = FormattableString.Invariant($"{animation}, {equalNestedWrite} over a {startingValue}, handler subscribed {subscription}: wrote back {run.NestedValue}, original {originalValue}, {run.Sync}; frames {string.Join(", ", run.NotifiedValues.Skip(1))}; without the handler {string.Join(", ", runWithoutTheHandler.NotifiedValues.Skip(1))}");

		Assert.False(double.IsNaN(run.NestedValue), "the handler must write a frame back: " + description);
		Assert.True(run.EndValue == expectedEndValue, "the run ends as AnimationWriteContract.md L2 documents: " + description);
		Assert.True(run.IsInSync, description);
		Assert.Equal(TaskStatus.RanToCompletion, run.Status);
		Assert.Empty(run.EscapedExceptions);

		// Adding the offsets to a nested write of its own frame would add the run's offset twice
		if (MatrixValues.IsTranslation(property))
		{
			Assert.True(run.NotifiedValues.SequenceEqual(runWithoutTheHandler.NotifiedValues), "a translation plays the frames of a run without the handler: " + description);
		}
	}

	// The notified values start with the original value and go on until the run ended and the view stopped ticking
	static PlayedRun Play(MatrixAnimation animation, TickerTiming timing, StartingValue startingValue, EqualNestedWrite? equalNestedWrite, Subscription subscription)
	{
		using var rig = new ManualFrameRig(timing);
		var view = rig.View;
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var notifiedValues = new List<double> { originalValue };
		var nestedValue = double.NaN;
		var isWritingTheValueBack = false;

		if (startingValue is not StartingValue.LocalValue)
		{
			view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), startingValue is StartingValue.TwoWayBinding ? BindingMode.TwoWay : BindingMode.OneWay, source: new MatrixBindingSource { Value = originalValue }));
		}

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName)
			{
				notifiedValues.Add(rig.GetValue(property));
			}
		};

		if (subscription is Subscription.BeforeTheRun)
		{
			view.PropertyChanged += WriteTheValueBackInsideAFrame;
		}

		var runTask = MatrixAnimations.Create(animation).Animate(view);

		if (subscription is Subscription.AfterAnimateReturns)
		{
			view.PropertyChanged += WriteTheValueBackInsideAFrame;
		}

		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		return new PlayedRun(notifiedValues, nestedValue, rig.GetValue(property), rig.IsInSync(property), rig.DescribeSync(property), runTask.Status, [.. rig.EscapedExceptions]);

		void WriteTheValueBackInsideAFrame(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName != property.PropertyName || equalNestedWrite is null || isWritingTheValueBack || !rig.IsFiringAFrame)
			{
				return;
			}

			var value = rig.GetValue(property);
			var shouldWriteTheValueAgain = equalNestedWrite switch
			{
				EqualNestedWrite.OnceInsideFrame3 => double.IsNaN(nestedValue) && rig.FrameCount >= frameOfTheNestedWrite,
				EqualNestedWrite.OnceInsideTheFirstChange => double.IsNaN(nestedValue) && value != originalValue,
				_ => rig.FrameCount >= frameOfTheNestedWrite
			};

			if (!shouldWriteTheValueAgain)
			{
				return;
			}

			nestedValue = double.IsNaN(nestedValue) ? value : nestedValue;
			isWritingTheValueBack = true;

			try
			{
				view.SetValue(property, value);
			}
			finally
			{
				isWritingTheValueBack = false;
			}
		}
	}

	static TheoryData<string, EqualNestedWrite, StartingValue, Subscription, string> BuildAnimationsWithEveryEqualWriteStartSubscriptionAndTickerTiming()
	{
		var rows = new TheoryData<string, EqualNestedWrite, StartingValue, Subscription, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var equalNestedWrite in Enum.GetValues<EqualNestedWrite>())
			{
				foreach (var startingValue in Enum.GetValues<StartingValue>())
				{
					foreach (var subscription in Enum.GetValues<Subscription>())
					{
						// A handler subscribed after Animate returned may miss the first change, which plays inside Animate with the mock ticker
						if (equalNestedWrite is EqualNestedWrite.OnceInsideTheFirstChange && subscription is Subscription.AfterAnimateReturns)
						{
							continue;
						}

						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), equalNestedWrite, startingValue, subscription, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	sealed record PlayedRun(IReadOnlyList<double> NotifiedValues, double NestedValue, double EndValue, bool IsInSync, string Sync, TaskStatus Status, IReadOnlyList<Exception> EscapedExceptions);
}