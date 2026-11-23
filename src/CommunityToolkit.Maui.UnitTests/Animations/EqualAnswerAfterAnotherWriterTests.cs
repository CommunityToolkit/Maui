using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// An equal write inside a frame after another writer wrote in the chain: where the Toolkit can tell it from a binding's write-back, it is another writer's value (AnimationWriteContract.md L2)
public class EqualAnswerAfterAnotherWriterTests : BaseAnimationTest
{
	const int frameOfTheOtherWrite = 3;
	const int framesFromTheOtherWriteToTheEcho = 2;
	const int frameOfTheTakeover = 5;

	public enum StartingValue
	{
		LocalValue,
		OneWayBinding,
		StyleSetter,
	}

	public enum BindingChange
	{
		BindingContextSwitchedToAnItemThatRaisesNoPropertyChanged,
		BindingContextSwitchedToAnItemThatRaisesPropertyChanged,
		SourceChanges,
		BindingContextSetToNull,
		BindingRemovedThenTheAppWritesALocalValue,
	}

	public enum TranslationWriter
	{
		AppWritesALocalValue,
		OneWaySourceChanges,
	}

	public enum Takeover
	{
		RunOfTheSameAnimationStarted,
		AnimationBehaviorTriggeredAgain,
	}

	public static TheoryData<string, StartingValue, string> AnimationsWithEveryStartAndTickerTiming { get; } = BuildRows(MatrixAnimations.All, Enum.GetValues<StartingValue>());

	public static TheoryData<string, BindingChange, int, string> AnimationsWithEveryBindingChangeEchoFrameAndTickerTiming { get; } = BuildBindingChangeRows();

	public static TheoryData<string, TranslationWriter, string> TranslationsWithEveryWriterAndTickerTiming { get; } = BuildRows(MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.Translation), Enum.GetValues<TranslationWriter>());

	public static TheoryData<string, Takeover, string> AnimationsWithEveryTakeoverAndTickerTiming { get; } = BuildRows(MatrixAnimations.All, Enum.GetValues<Takeover>());

	public static TheoryData<string> EveryAnimation { get; } = [.. MatrixAnimations.All.Select(animation => animation.ToString())];

	// The next changed value goes unanswered, so the answer was a one-time write, not a binding that started writing back
	[Theory]
	[MemberData(nameof(AnimationsWithEveryStartAndTickerTiming))]
	public void Animate_AppWritesThenAHandlerAnswersTheNextChangeOnce_EndsAtTheAnswer(string animationName, StartingValue startingValue, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: startingValue is not StartingValue.StyleSetter);
		var view = rig.View;
		var source = ApplyTheStartingValue(view, property, startingValue);
		var originalValue = rig.GetValue(property);
		var appsValue = MatrixValues.GetOtherWritersValue(property, originalValue);
		var hasTheAppWritten = false;
		var answered = double.NaN;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && hasTheAppWritten && double.IsNaN(answered) && rig.IsFiringAFrame && rig.GetValue(property) != appsValue)
			{
				answered = rig.GetValue(property);
				view.SetValue(property, answered);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (!hasTheAppWritten && rig.FrameCount >= frameOfTheOtherWrite && rig.GetValue(property) != originalValue)
			{
				hasTheAppWritten = true;
				view.SetValue(property, appsValue);
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation} over a {startingValue}: app wrote {appsValue}, answered {answered}, {runTask.Status}, {rig.DescribeSync(property)}");
		Assert.False(double.IsNaN(answered), "no change was answered: " + description);
		Assert.True(rig.GetValue(property) == answered, "P2-other-writer: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);

		ApplyALaterChange(view, source, property);
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "after a later change of the starting value source: " + rig.DescribeSync(property));

		ApplyALaterStyle(view, property);
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "after a later Style: " + rig.DescribeSync(property));
		Assert.Empty(rig.EscapedExceptions);
	}

	// The animation's own first change of the value is the chain's first change even after the app's write, so the answer to it counts as the animation's own, for a translation too.
	// On a device the first frame comes after Animate returned, so the app's write lands before it
	[Theory]
	[MemberData(nameof(EveryAnimation))]
	public void Animate_AppWritesBeforeTheFirstFrameThenAHandlerAnswersTheFirstChangeOnce_EndsAtTheAppsValue(string animationName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(TickerTiming.TickerFiresOnTheNextFrame);
		var view = rig.View;
		var appsValue = MatrixValues.GetOtherWritersValue(property, rig.GetValue(property));
		var hasTheAppWritten = false;
		var answered = double.NaN;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && hasTheAppWritten && double.IsNaN(answered) && rig.IsFiringAFrame && rig.GetValue(property) != appsValue)
			{
				answered = rig.GetValue(property);
				view.SetValue(property, answered);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		var framesBeforeTheAppsWrite = rig.FrameCount;
		view.SetValue(property, appsValue);
		hasTheAppWritten = true;
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}: app wrote {appsValue} after {framesBeforeTheAppsWrite} frames, answered {answered}, {runTask.Status}, {rig.DescribeSync(property)}");
		Assert.Equal(0, framesBeforeTheAppsWrite);
		Assert.False(double.IsNaN(answered), "no change was answered: " + description);
		Assert.True(rig.GetValue(property) == appsValue, "the run ends as AnimationWriteContract.md L2 documents: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// A TwoWay binding that keeps writing back makes every equal write inside a frame look like its write-back (limit L2); one that stopped writing back does not,
	// also when it wrote two changed values back before the change and the answer comes in the first changed frame after it
	[Theory]
	[MemberData(nameof(AnimationsWithEveryBindingChangeEchoFrameAndTickerTiming))]
	public void Animate_TwoWayBindingChangesThenAHandlerAnswersAFrameOnce_EndsAsDocumented(string animationName, BindingChange bindingChange, int framesFromTheChangeToTheEcho, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var bindingsValue = MatrixValues.GetOtherWritersValue(property, originalValue);
		var firstItem = new MatrixBindingSource { Value = originalValue };
		view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay));
		view.BindingContext = firstItem;
		var frameOfTheChange = -1;
		var answered = double.NaN;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && frameOfTheChange >= 0 && double.IsNaN(answered) && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheChange + framesFromTheChangeToTheEcho)
			{
				answered = rig.GetValue(property);
				view.SetValue(property, answered);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (frameOfTheChange >= 0 || rig.FrameCount < frameOfTheOtherWrite || rig.GetValue(property) == originalValue)
			{
				return;
			}

			frameOfTheChange = rig.FrameCount;

			switch (bindingChange)
			{
				case BindingChange.BindingContextSwitchedToAnItemThatRaisesNoPropertyChanged:
					view.BindingContext = new ItemThatRaisesNoPropertyChanged { Value = bindingsValue };
					break;
				case BindingChange.BindingContextSwitchedToAnItemThatRaisesPropertyChanged:
					view.BindingContext = new MatrixBindingSource { Value = bindingsValue };
					break;
				case BindingChange.SourceChanges:
					firstItem.Value = bindingsValue;
					break;
				case BindingChange.BindingContextSetToNull:
					view.BindingContext = null;
					break;
				case BindingChange.BindingRemovedThenTheAppWritesALocalValue:
					view.RemoveBinding(property);
					view.SetValue(property, bindingsValue);
					break;
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var doesTheBindingKeepWritingBack = bindingChange is BindingChange.BindingContextSwitchedToAnItemThatRaisesPropertyChanged or BindingChange.SourceChanges;
		var description = FormattableString.Invariant($"{animation}, {bindingChange} in frame {frameOfTheChange}, answer {framesFromTheChangeToTheEcho} frames later: answered {answered}, end {endValue}, {runTask.Status}, {rig.DescribeSync(property)}");
		Assert.False(double.IsNaN(answered), "no frame was answered: " + description);
		Assert.True(endValue == (doesTheBindingKeepWritingBack ? bindingsValue : answered), "the run ends as AnimationWriteContract.md L2 documents: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);

		ApplyALaterStyle(view, property);
		rig.RunPostedWork();
		var hasTheLimitL2Shape = doesTheBindingKeepWritingBack && rig.GetValue(property) == answered && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheLimitL2Shape, "after a later Style: " + rig.DescribeSync(property) + ": " + description);
		Assert.Empty(rig.EscapedExceptions);
	}

	// Another writer's value already sets where a translation ends, so its echo there is that writer's too; the frames keep riding where they rode
	[Theory]
	[MemberData(nameof(TranslationsWithEveryWriterAndTickerTiming))]
	public void Animate_TranslationWithAnotherWriterThenAnEqualAnswerInALaterFrame_EndsAtTheAnswer(string animationName, TranslationWriter writer, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var framesWithoutTheAnswer = PlayATranslation(animation, writer, timing, shouldAnswer: false);
		var played = PlayATranslation(animation, writer, timing, shouldAnswer: true);
		var description = FormattableString.Invariant($"{animation}, {writer}: answered {played.Answered}, end {played.EndValue}, {played.Sync}; after a later Style {played.SyncAfterALaterStyle}; frames {string.Join(", ", played.Frames)}; without the answer {string.Join(", ", framesWithoutTheAnswer.Frames)}");

		Assert.False(double.IsNaN(played.Answered), "no frame was answered: " + description);
		Assert.True(played.EndValue == played.Answered, "P2-other-writer: " + description);
		Assert.True(played.IsInSync, description);
		Assert.True(played.IsInSyncAfterALaterStyle, description);
		Assert.True(played.Frames.Take(framesWithoutTheAnswer.Frames.Count).SequenceEqual(framesWithoutTheAnswer.Frames), "the answer moved the frames: " + description);
		Assert.Equal(TaskStatus.RanToCompletion, played.Status);
	}

	// A run that takes over continues the chain's animations of the property, so its first change is not the chain's first change
	[Theory]
	[MemberData(nameof(AnimationsWithEveryTakeoverAndTickerTiming))]
	public void Animate_HandlerAnswersTheFirstChangeOfARunThatTookOverOnce_EndsAsDocumented(string animationName, Takeover takeover, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var behavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(animation) };
		view.Behaviors.Add(behavior);
		var isWaitingForTheFirstChange = false;
		var answered = double.NaN;
		var runTasks = new List<Task>();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && isWaitingForTheFirstChange && rig.IsFiringAFrame)
			{
				isWaitingForTheFirstChange = false;
				answered = rig.GetValue(property);
				view.SetValue(property, answered);
			}
		};

		runTasks.Add(MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken));
		rig.PumpUntil(() => rig.FrameCount >= frameOfTheTakeover && rig.GetValue(property) != originalValue);
		isWaitingForTheFirstChange = true;

		if (takeover is Takeover.RunOfTheSameAnimationStarted)
		{
			runTasks.Add(MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken));
		}
		else
		{
			behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken);
		}

		rig.PumpUntil(() => runTasks.TrueForAll(runTask => runTask.IsCompleted) && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		// An attention seeker ends the run it takes over first, so the run that took over starts a new chain
		var doesTheRunThatTookOverStartANewChain = MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.ToAnimation;
		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, {takeover}: answered {answered}, end {endValue}, {rig.DescribeSync(property)}");
		Assert.False(double.IsNaN(answered), "no change was answered: " + description);
		Assert.True(endValue == (doesTheRunThatTookOverStartANewChain ? originalValue : answered), "the run ends as AnimationWriteContract.md L2 documents: " + description);
		Assert.True(rig.IsInSync(property), description);

		ApplyALaterStyle(view, property);
		rig.RunPostedWork();
		var hasTheLimitL2Shape = doesTheRunThatTookOverStartANewChain && rig.GetValue(property) == answered && rig.GetPlatformValue(property) == endValue;
		Assert.True(rig.IsInSync(property) || hasTheLimitL2Shape, "after a later Style: " + rig.DescribeSync(property) + ": " + description);
		Assert.Empty(rig.EscapedExceptions);
	}

	static PlayedTranslation PlayATranslation(MatrixAnimation animation, TranslationWriter writer, TickerTiming timing, bool shouldAnswer)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(timing);
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var source = new MatrixBindingSource { Value = originalValue };

		if (writer is TranslationWriter.OneWaySourceChanges)
		{
			view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: source));
		}

		var writersValue = MatrixValues.GetOtherWritersValue(property, originalValue);
		var frameOfTheWrite = -1;
		var answered = double.NaN;
		var frames = new List<double>();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			frames.Add(rig.GetValue(property));

			if (shouldAnswer && frameOfTheWrite >= 0 && double.IsNaN(answered) && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheWrite + framesFromTheOtherWriteToTheEcho)
			{
				answered = rig.GetValue(property);
				view.SetValue(property, answered);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (frameOfTheWrite < 0 && rig.FrameCount >= frameOfTheOtherWrite && rig.GetValue(property) != originalValue)
			{
				frameOfTheWrite = rig.FrameCount;

				if (writer is TranslationWriter.OneWaySourceChanges)
				{
					source.Value = writersValue;
				}
				else
				{
					view.SetValue(property, writersValue);
				}
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var isInSync = rig.IsInSync(property);
		var sync = rig.DescribeSync(property);
		ApplyALaterStyle(view, property);
		rig.RunPostedWork();

		return new PlayedTranslation(answered, endValue, isInSync, sync, rig.IsInSync(property), rig.DescribeSync(property), frames, runTask.Status);
	}

	static MatrixBindingSource? ApplyTheStartingValue(Label view, BindableProperty property, StartingValue startingValue)
	{
		switch (startingValue)
		{
			case StartingValue.StyleSetter:
				view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLocalStartValue(property) } } };
				return null;

			case StartingValue.OneWayBinding:
				var source = new MatrixBindingSource { Value = (double)view.GetValue(property) };
				view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: source));
				return source;

			default:
				return null;
		}
	}

	static void ApplyALaterChange(Label view, MatrixBindingSource? source, BindableProperty property)
	{
		if (source is not null)
		{
			source.Value = MatrixValues.GetLaterValue(property);
		}
		else
		{
			view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterValue(property) } } };
		}
	}

	static void ApplyALaterStyle(Label view, BindableProperty property) =>
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };

	static TheoryData<string, BindingChange, int, string> BuildBindingChangeRows()
	{
		var rows = new TheoryData<string, BindingChange, int, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var bindingChange in Enum.GetValues<BindingChange>())
			{
				foreach (var framesFromTheChangeToTheEcho in new[] { 1, framesFromTheOtherWriteToTheEcho })
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), bindingChange, framesFromTheChangeToTheEcho, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, TDimension, string> BuildRows<TDimension>(IEnumerable<MatrixAnimation> animations, IEnumerable<TDimension> dimension)
	{
		var rows = new TheoryData<string, TDimension, string>();

		foreach (var animation in animations)
		{
			foreach (var value in dimension)
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), value, timing.ToString());
				}
			}
		}

		return rows;
	}

	sealed record PlayedTranslation(double Answered, double EndValue, bool IsInSync, string Sync, bool IsInSyncAfterALaterStyle, string SyncAfterALaterStyle, IReadOnlyList<double> Frames, TaskStatus Status);

	sealed class ItemThatRaisesNoPropertyChanged
	{
		public double Value { get; set; }
	}
}