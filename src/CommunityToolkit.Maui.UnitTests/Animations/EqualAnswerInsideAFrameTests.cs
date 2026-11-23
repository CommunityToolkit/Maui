using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A PropertyChanged handler that writes back the value it was told, inside the animated write (AnimationWriteContract.md L2)
public class EqualAnswerInsideAFrameTests : BaseAnimationTest
{
	const int frameOfTheAnswer = 3;

	public enum EqualAnswer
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

	public static TheoryData<string, EqualAnswer, StartingValue, Subscription, string> AnimationsWithEveryEqualAnswerStartSubscriptionAndTickerTiming { get; } = BuildAnimationsWithEveryEqualAnswerStartSubscriptionAndTickerTiming();

	[Theory]
	[MemberData(nameof(AnimationsWithEveryEqualAnswerStartSubscriptionAndTickerTiming))]
	public void Animate_HandlerThatWritesBackTheValueItWasToldInsideAFrame_EndsAsDocumented(string animationName, EqualAnswer equalAnswer, StartingValue startingValue, Subscription subscription, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var runWithoutTheHandler = Play(animation, timing, startingValue, equalAnswer: null, subscription);
		var run = Play(animation, timing, startingValue, equalAnswer, subscription);
		var originalValue = run.NotifiedValues[0];
		var isTheAnswerTheAnimationsOwn = equalAnswer is not EqualAnswer.OnceInsideFrame3 || startingValue is StartingValue.TwoWayBinding || MatrixValues.IsTranslation(property);
		var expectedEndValue = isTheAnswerTheAnimationsOwn ? originalValue : run.AnsweredValue;
		var description = FormattableString.Invariant($"{animation}, {equalAnswer} over a {startingValue}, handler subscribed {subscription}: answered {run.AnsweredValue}, original {originalValue}, {run.Sync}; frames {string.Join(", ", run.NotifiedValues.Skip(1))}; without the handler {string.Join(", ", runWithoutTheHandler.NotifiedValues.Skip(1))}");

		Assert.False(double.IsNaN(run.AnsweredValue), "the handler must answer a frame: " + description);
		Assert.True(run.EndValue == expectedEndValue, "the run ends as AnimationWriteContract.md L2 documents: " + description);
		Assert.True(run.IsInSync, description);
		Assert.Equal(TaskStatus.RanToCompletion, run.Status);
		Assert.Empty(run.EscapedExceptions);

		// Riding on an answer to its own frame would add the run's offset twice
		if (MatrixValues.IsTranslation(property))
		{
			Assert.True(run.NotifiedValues.SequenceEqual(runWithoutTheHandler.NotifiedValues), "a translation plays the frames of a run without the handler: " + description);
		}
	}

	// The notified values start with the original value and go on until the run ended and the view stopped ticking
	static PlayedRun Play(MatrixAnimation animation, TickerTiming timing, StartingValue startingValue, EqualAnswer? equalAnswer, Subscription subscription)
	{
		using var rig = new ManualFrameRig(timing);
		var view = rig.View;
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var notifiedValues = new List<double> { originalValue };
		var answered = double.NaN;
		var isAnswering = false;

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
			view.PropertyChanged += AnswerInsideAFrame;
		}

		var runTask = MatrixAnimations.Create(animation).Animate(view);

		if (subscription is Subscription.AfterAnimateReturns)
		{
			view.PropertyChanged += AnswerInsideAFrame;
		}

		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		return new PlayedRun(notifiedValues, answered, rig.GetValue(property), rig.IsInSync(property), rig.DescribeSync(property), runTask.Status, [.. rig.EscapedExceptions]);

		void AnswerInsideAFrame(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName != property.PropertyName || equalAnswer is null || isAnswering || !rig.IsFiringAFrame)
			{
				return;
			}

			var value = rig.GetValue(property);
			var shouldAnswer = equalAnswer switch
			{
				EqualAnswer.OnceInsideFrame3 => double.IsNaN(answered) && rig.FrameCount >= frameOfTheAnswer,
				EqualAnswer.OnceInsideTheFirstChange => double.IsNaN(answered) && value != originalValue,
				_ => rig.FrameCount >= frameOfTheAnswer
			};

			if (!shouldAnswer)
			{
				return;
			}

			answered = double.IsNaN(answered) ? value : answered;
			isAnswering = true;

			try
			{
				view.SetValue(property, value);
			}
			finally
			{
				isAnswering = false;
			}
		}
	}

	static TheoryData<string, EqualAnswer, StartingValue, Subscription, string> BuildAnimationsWithEveryEqualAnswerStartSubscriptionAndTickerTiming()
	{
		var rows = new TheoryData<string, EqualAnswer, StartingValue, Subscription, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var equalAnswer in Enum.GetValues<EqualAnswer>())
			{
				foreach (var startingValue in Enum.GetValues<StartingValue>())
				{
					foreach (var subscription in Enum.GetValues<Subscription>())
					{
						// A handler subscribed after Animate returned may miss the first change, which plays inside Animate with the mock ticker
						if (equalAnswer is EqualAnswer.OnceInsideTheFirstChange && subscription is Subscription.AfterAnimateReturns)
						{
							continue;
						}

						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), equalAnswer, startingValue, subscription, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	sealed record PlayedRun(IReadOnlyList<double> NotifiedValues, double AnsweredValue, double EndValue, bool IsInSync, string Sync, TaskStatus Status, IReadOnlyList<Exception> EscapedExceptions);
}