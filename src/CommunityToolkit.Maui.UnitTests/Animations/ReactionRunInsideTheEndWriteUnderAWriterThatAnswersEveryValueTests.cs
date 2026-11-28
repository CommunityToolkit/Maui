using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// A run started inside the end write of a run under a writer that answers every value writes its first frame inside that write, so the answer to the end write
// is unknown there: the run that started continues the chain, and its own end write ends it (AnimationWriteContract.md, Other writer)
public class ReactionRunInsideTheEndWriteUnderAWriterThatAnswersEveryValueTests : BaseAnimationTest
{
	const int frameOfTheEnding = 7;

	public enum Answerer
	{
		IntViewModel,
		RoundingConverter,
		HandlerThatSnapsEveryValue,
		HandlerThatSnapsOnlyOffGridValues,
		PlainTwoWayBinding,
		NoOtherWriter,
	}

	public enum Ending
	{
		TokenCancelledBetweenFrames,
		CancelAnimationsBetweenFrames,
		AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames,
		NaturalEnd,
	}

	public enum Reaction
	{
		SameAnimationStartedInTheRestoresPropertyChanged,
		AnimationBehaviorTriggeredInTheRestoresPropertyChanged,
		NoReaction,
	}

	// Each ends the run started in the restore before the writer could learn the answering writer again from that run's frames
	public enum ReactionStop
	{
		CancelAnimationsAfterItsFirstFrame,
		TokenCancelledAfterItsFirstFrame,
		TokenCancelledInTheRestoresPropertyChanged,
		SystemAnimationsSwitchedOffAsItStarts,
		LengthOfZero,
	}

	// Android's ticker fires inside Start with no time passed (AnimationWriteContract.md L4)
	public enum FrameTiming
	{
		TickerRestartsInsideStart,
		TickerFiresOnTheNextFrame,
		AndroidTickerThatFiresInsideStartWithNoTimePassed,
	}

	public static TheoryData<string, Answerer, Ending, Reaction, string> SameAnimationRows { get; } = BuildSameAnimationRows();

	public static TheoryData<string, string, Answerer, Ending, string> AnotherAnimationRows { get; } = BuildAnotherAnimationRows();

	public static TheoryData<string, Ending, string> ViewModelRows { get; } = BuildViewModelRows();

	public static TheoryData<string, Answerer, Ending, ReactionStop, FrameTiming> StoppedReactionRows { get; } = BuildStoppedReactionRows();

	[Theory]
	[MemberData(nameof(SameAnimationRows))]
	public void Animate_SameAnimationStartedInsideTheEndWrite_EndsAtTheAnswerToTheOriginalValue(string animationName, Answerer answerer, Ending ending, Reaction reaction, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		PlayAndAssertTheEnd(animation, reaction is Reaction.NoReaction ? null : animation, reaction is Reaction.AnimationBehaviorTriggeredInTheRestoresPropertyChanged, answerer, ending, Enum.Parse<FrameTiming>(tickerTimingName), null);
	}

	// The run that stopped first has not ended its Task while its end write lands, whichever way it stopped, so a run started there continues the chain and ends
	// as it would after more frames; ending at that run's own frame, or at R as a handler value over the handler's answer, would be the end of a new chain that saw no answer
	[Theory]
	[MemberData(nameof(StoppedReactionRows))]
	public void Animate_SameAnimationStartedInsideTheEndWriteAndStoppedBeforeItsSecondFrame_EndsAtTheAnswerToTheOriginalValue(string animationName, Answerer answerer, Ending ending, ReactionStop reactionStop, FrameTiming frameTiming)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		PlayAndAssertTheEnd(animation, animation, false, answerer, ending, frameTiming, reactionStop);
	}

	// A seeker's restore that starts a To run of its property, and a To run's restore that starts a seeker of its property
	[Theory]
	[MemberData(nameof(AnotherAnimationRows))]
	public void Animate_AnotherAnimationOfThePropertyStartedInsideTheEndWrite_EndsAtTheAnswerToTheOriginalValue(string animationName, string reactionName, Answerer answerer, Ending ending, string tickerTimingName)
	{
		PlayAndAssertTheEnd(Enum.Parse<MatrixAnimation>(animationName), Enum.Parse<MatrixAnimation>(reactionName), false, answerer, ending, Enum.Parse<FrameTiming>(tickerTimingName), null);
	}

	// An app whose int view model's setter triggers an AnimationBehavior whenever the value comes back to rest
	[Theory]
	[MemberData(nameof(ViewModelRows))]
	public void Animate_IntViewModelWhoseSetterTriggersTheBehaviorWhenTheValueReturns_EndsAtTheOriginalValue(string animationName, Ending ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var originalValue = Math.Round(MatrixValues.GetLocalStartValue(property));
		var behavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(animation) };
		view.Behaviors.Add(behavior);
		var isArmed = false;
		var hasTriggered = false;
		var viewModel = new IntViewModel { Value = (int)originalValue };
		viewModel.ValueSet += value =>
		{
			if (isArmed && !hasTriggered && value == (int)originalValue)
			{
				hasTriggered = true;
				behavior.AnimateCommand.Execute(CancellationToken.None);
			}
		};
		view.SetBinding(property, new Binding(nameof(IntViewModel.Value), BindingMode.TwoWay, new ConverterThatCountsAnswers(value => (int)Math.Round(value, MidpointRounding.ToEven), value => value != Math.Round(value, MidpointRounding.ToEven)), source: viewModel));
		rig.RunPostedWork();

		using var cancellation = new CancellationTokenSource();
		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			// Rotate's frames before its last leave the original value far behind, so the next time the view model gets it is the end write
			if (ending is Ending.NaturalEnd && rig.FrameCount >= 10)
			{
				isArmed = true;
			}

			if (ending is Ending.TokenCancelledBetweenFrames && !isArmed && rig.FrameCount >= frameOfTheEnding && !runTask.IsCompleted)
			{
				isArmed = true;
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, {ending}: original {originalValue}, triggered {hasTriggered}, {rig.DescribeSync(property)}, view model {viewModel.Value}, run {runTask.Status}");
		Assert.True(hasTriggered, description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a: " + description);
		Assert.True(viewModel.Value == (int)Math.Round(rig.GetValue(property), MidpointRounding.ToEven), "P0-b: " + description);
		Assert.True(rig.GetValue(property) == originalValue, "the run ends at the answer to the original value: " + description);
	}

	static void PlayAndAssertTheEnd(MatrixAnimation animation, MatrixAnimation? reactionAnimation, bool shouldReactThroughABehavior, Answerer answerer, Ending ending, FrameTiming frameTiming, ReactionStop? reactionStop)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(frameTiming is FrameTiming.TickerFiresOnTheNextFrame ? TickerTiming.TickerFiresOnTheNextFrame : TickerTiming.TickerRestartsInsideStart, shouldStartFromLocalValues: false,
			doesTheFrameInsideStartSeeNoTimePass: frameTiming is FrameTiming.AndroidTickerThatFiresInsideStartWithNoTimePassed);
		var view = rig.View;
		var (originalValue, readSource, readTheHandlersLastAnswer, hasTheHandlerLeftAFrameUnchangedBetweenItsAnswers) = SetUpTheAnswerer(rig, property, answerer);

		using var cancellation = new CancellationTokenSource();
		using var reactionCancellation = new CancellationTokenSource();
		var stopper = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation((_, _) => Task.CompletedTask) };
		view.Behaviors.Add(stopper);
		var frameCountWhenTheReactionStarted = -1;
		var hasTheReactionBeenStopped = false;
		var hasTheEndingActed = false;
		var valueWhenTheEndingActed = double.NaN;
		var hasShownTheTurnedValue = false;
		var hasTheReactionStarted = false;
		bool? hadTheHandlerLeftAFrameUnchangedBetweenItsAnswersAtTheRestore = null;
		double? handlersLastAnswerAtTheRestore = null;
		Task? reactionTask = null;
		var reactionBehavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(reactionAnimation ?? animation) };
		view.Behaviors.Add(reactionBehavior);

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			var value = rig.GetValue(property);
			hasShownTheTurnedValue |= animation is MatrixAnimation.Rotate && value == originalValue + MatrixAnimations.RotationOfARotateRun;
			var isTheRestore = (ending is Ending.NaturalEnd ? hasShownTheTurnedValue : hasTheEndingActed) && value == originalValue;
			if (isTheRestore && hadTheHandlerLeftAFrameUnchangedBetweenItsAnswersAtTheRestore is null)
			{
				hadTheHandlerLeftAFrameUnchangedBetweenItsAnswersAtTheRestore = hasTheHandlerLeftAFrameUnchangedBetweenItsAnswers();
				handlersLastAnswerAtTheRestore = readTheHandlersLastAnswer();
			}

			if (isTheRestore && !hasTheReactionStarted && reactionAnimation is MatrixAnimation reactionToStart)
			{
				hasTheReactionStarted = true;
				frameCountWhenTheReactionStarted = rig.FrameCount;

				if (shouldReactThroughABehavior)
				{
					reactionBehavior.AnimateCommand.Execute(CancellationToken.None);
				}
				else
				{
					reactionTask = StartTheReaction(rig, reactionToStart, reactionStop, reactionCancellation);
				}
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && (reactionTask?.IsCompleted ?? true) && view.GetTickingAnimationCount() is 0, () =>
		{
			if (reactionStop is (ReactionStop.CancelAnimationsAfterItsFirstFrame or ReactionStop.TokenCancelledAfterItsFirstFrame) && reactionTask?.IsCompleted is false && !hasTheReactionBeenStopped
				&& rig.FrameCount > frameCountWhenTheReactionStarted)
			{
				hasTheReactionBeenStopped = true;

				if (reactionStop is ReactionStop.CancelAnimationsAfterItsFirstFrame)
				{
					view.CancelAnimations();
				}
				else
				{
					reactionCancellation.Cancel();
				}
			}

			if (hasTheEndingActed || rig.FrameCount < frameOfTheEnding || runTask.IsCompleted)
			{
				return;
			}

			if (ending is Ending.TokenCancelledBetweenFrames)
			{
				hasTheEndingActed = true;
				valueWhenTheEndingActed = rig.GetValue(property);
				cancellation.Cancel();
			}
			else if (ending is Ending.CancelAnimationsBetweenFrames)
			{
				hasTheEndingActed = true;
				valueWhenTheEndingActed = rig.GetValue(property);
				view.CancelAnimations();
			}
			else if (ending is Ending.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames)
			{
				hasTheEndingActed = true;
				valueWhenTheEndingActed = rig.GetValue(property);
				stopper.AnimateCommand.Execute(CancellationToken.None);
			}
		});
		rig.PumpQuietFrames();

		// A handler that leaves the end write unanswered ends the run at its own last answer (AnimationWriteContract.md, Other writer)
		var expectedEnd = answerer switch
		{
			Answerer.HandlerThatSnapsOnlyOffGridValues => readTheHandlersLastAnswer() ?? originalValue,
			Answerer.HandlerThatSnapsEveryValue => SnapToTheGrid(originalValue, MatrixValues.GetGridStep(property)),
			_ => originalValue
		};

		// Limit L11: a handler that writes every value, also one it leaves unchanged, answers an end write on its grid with an equal write, which looks like a TwoWay
		// binding's write-back of the run's value until the handler left a frame unchanged between two answers; until then that end write returns to its last answer.
		// A To run started inside the end write writes there too, so its own end write decides, after the answers of the whole chain
		var doesTheRestoreDecideTheEnd = !hasTheReactionStarted || reactionAnimation is not MatrixAnimation startedReaction || MatrixAnimations.GetKind(startedReaction) is not AnimatedPropertyKind.ToAnimation;
		var isTheLimitL11Shape = answerer is Answerer.HandlerThatSnapsEveryValue && (reactionStop is null
			? doesTheRestoreDecideTheEnd && hadTheHandlerLeftAFrameUnchangedBetweenItsAnswersAtTheRestore is false && rig.GetValue(property) == handlersLastAnswerAtTheRestore
			: !hasTheHandlerLeftAFrameUnchangedBetweenItsAnswers() && rig.GetValue(property) == readTheHandlersLastAnswer());
		var description = FormattableString.Invariant($"{animation} then {reactionAnimation} ({reactionStop}), {answerer}, {ending}, {frameTiming}: original {originalValue}, value when the ending acted {valueWhenTheEndingActed}, reaction started {hasTheReactionStarted}, {rig.DescribeSync(property)}, source {readSource()}, handler's last answer {readTheHandlersLastAnswer()} (at the restore {handlersLastAnswerAtTheRestore}), a frame left unchanged between its answers {hasTheHandlerLeftAFrameUnchangedBetweenItsAnswers()} (at the restore {hadTheHandlerLeftAFrameUnchangedBetweenItsAnswersAtTheRestore}), run {runTask.Status}, reaction {reactionTask?.Status}");
		// A source that rounds a scale to whole numbers holds it at its original value, so its restore changes nothing and raises no PropertyChanged
		var doesTheRestoreChangeTheValue = ending is Ending.NaturalEnd || valueWhenTheEndingActed != originalValue;
		Assert.True(reactionAnimation is null || hasTheReactionStarted || !doesTheRestoreChangeTheValue, "the restore's PropertyChanged came: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.True(rig.IsInSync(property), "P0-a: " + description);
		Assert.True(rig.GetValue(property) == expectedEnd || isTheLimitL11Shape, "the chain ends at the answer to the original value: " + description);

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		Assert.True(rig.IsInSync(property), "P0-a after a later Style: " + rig.DescribeSync(property) + "; " + description);
	}

	static (double OriginalValue, Func<double> ReadSource, Func<double?> ReadTheHandlersLastAnswer, Func<bool> HasTheHandlerLeftAFrameUnchangedBetweenItsAnswers) SetUpTheAnswerer(ManualFrameRig rig, BindableProperty property, Answerer answerer)
	{
		var view = rig.View;
		var gridStep = MatrixValues.GetGridStep(property);
		var originalValue = answerer is Answerer.HandlerThatSnapsEveryValue or Answerer.HandlerThatSnapsOnlyOffGridValues
			? SnapToTheGrid(MatrixValues.GetLocalStartValue(property), gridStep)
			: Math.Round(MatrixValues.GetLocalStartValue(property));
		Func<double> readSource = () => double.NaN;
		double? handlersLastAnswer = null;
		double? handlersLastWrite = null;
		var hasTheHandlerLeftAFrameUnchangedBetweenItsAnswers = false;

		switch (answerer)
		{
			case Answerer.IntViewModel:
				var intViewModel = new IntViewModel { Value = (int)originalValue };
				view.SetBinding(property, new Binding(nameof(IntViewModel.Value), BindingMode.TwoWay, new ConverterThatCountsAnswers(value => (int)Math.Round(value, MidpointRounding.ToEven), _ => false), source: intViewModel));
				readSource = () => intViewModel.Value;
				break;

			case Answerer.RoundingConverter:
				var roundingSource = new MatrixBindingSource { Value = originalValue };
				view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, new ConverterThatCountsAnswers(value => Math.Round(value), _ => false), source: roundingSource));
				readSource = () => roundingSource.Value;
				break;

			case Answerer.PlainTwoWayBinding:
				var plainSource = new MatrixBindingSource { Value = originalValue };
				view.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), BindingMode.TwoWay, source: plainSource));
				readSource = () => plainSource.Value;
				break;

			default:
				view.SetValue(property, originalValue);
				break;
		}

		rig.RunPostedWork();

		if (answerer is Answerer.HandlerThatSnapsEveryValue or Answerer.HandlerThatSnapsOnlyOffGridValues)
		{
			view.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != property.PropertyName)
				{
					return;
				}

				var value = rig.GetValue(property);
				var snappedValue = SnapToTheGrid(value, gridStep);

				// Only a value it left unchanged that differs from its previous answer is under the run's write when it answers next (AnimationWriteContract.md L11):
				// the restore of R, followed by an end write of that previous answer, leaves that answer there, as a handler that writes only changed values does
				if (snappedValue != value)
				{
					hasTheHandlerLeftAFrameUnchangedBetweenItsAnswers |= handlersLastAnswer is double previousAnswer && handlersLastWrite != previousAnswer;
					handlersLastAnswer = snappedValue;
				}

				if (answerer is Answerer.HandlerThatSnapsEveryValue || snappedValue != value)
				{
					handlersLastWrite = snappedValue;
					view.SetValue(property, snappedValue);
				}
			};
		}

		return (originalValue, readSource, () => handlersLastAnswer, () => hasTheHandlerLeftAFrameUnchangedBetweenItsAnswers);
	}

	static Task StartTheReaction(ManualFrameRig rig, MatrixAnimation reactionAnimation, ReactionStop? reactionStop, CancellationTokenSource reactionCancellation)
	{
		var animation = MatrixAnimations.Create(reactionAnimation);

		if (reactionStop is ReactionStop.LengthOfZero)
		{
			animation.Length = 0;
		}

		if (reactionStop is ReactionStop.SystemAnimationsSwitchedOffAsItStarts)
		{
			rig.Ticker.SwitchOffSystemAnimations();
		}

		var reactionTask = animation.Animate(rig.View, reactionCancellation.Token);

		if (reactionStop is ReactionStop.TokenCancelledInTheRestoresPropertyChanged)
		{
			reactionCancellation.Cancel();
		}

		return reactionTask;
	}

	static double SnapToTheGrid(double value, double gridStep) => Math.Round(value / gridStep) * gridStep;

	static TheoryData<string, Answerer, Ending, ReactionStop, FrameTiming> BuildStoppedReactionRows()
	{
		var rows = new TheoryData<string, Answerer, Ending, ReactionStop, FrameTiming>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var answerer in Enum.GetValues<Answerer>())
			{
				foreach (var ending in Enum.GetValues<Ending>().Where(ending => CanEnd(animation, ending)))
				{
					foreach (var reactionStop in Enum.GetValues<ReactionStop>())
					{
						foreach (var frameTiming in Enum.GetValues<FrameTiming>().Where(frameTiming => !DoesMauiKeepTheQueuedKeyframesCycling(animation, answerer, reactionStop, frameTiming)))
						{
							rows.Add(animation.ToString(), answerer, ending, reactionStop, frameTiming);
						}
					}
				}
			}
		}

		return rows;
	}

	// A seeker that plays every keyframe at once inside the end write, with the system's animations off or at Length 0 inside Start, queues them all in one drain, where a handler
	// that writes every value it is shown keeps two different queued values cycling for good: .NET MAUI's own FadeToAsync started inside a write livelocks there the same way
	static bool DoesMauiKeepTheQueuedKeyframesCycling(MatrixAnimation animation, Answerer answerer, ReactionStop reactionStop, FrameTiming frameTiming) =>
		answerer is Answerer.HandlerThatSnapsEveryValue && MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.ToAnimation
		&& (reactionStop is ReactionStop.SystemAnimationsSwitchedOffAsItStarts || (reactionStop is ReactionStop.LengthOfZero && frameTiming is FrameTiming.TickerRestartsInsideStart));

	static TheoryData<string, Answerer, Ending, Reaction, string> BuildSameAnimationRows()
	{
		var rows = new TheoryData<string, Answerer, Ending, Reaction, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var answerer in Enum.GetValues<Answerer>())
			{
				foreach (var ending in Enum.GetValues<Ending>().Where(ending => CanEnd(animation, ending)))
				{
					foreach (var reaction in Enum.GetValues<Reaction>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), answerer, ending, reaction, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, string, Answerer, Ending, string> BuildAnotherAnimationRows()
	{
		var rows = new TheoryData<string, string, Answerer, Ending, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var reaction in MatrixAnimations.GetAnimationsSharingThePrimaryProperty(animation).Where(reaction => MatrixAnimations.GetPrimaryProperty(reaction) == MatrixAnimations.GetPrimaryProperty(animation)))
			{
				foreach (var answerer in Enum.GetValues<Answerer>())
				{
					foreach (var ending in Enum.GetValues<Ending>().Where(ending => CanEnd(animation, ending)))
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), reaction.ToString(), answerer, ending, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, Ending, string> BuildViewModelRows()
	{
		var rows = new TheoryData<string, Ending, string>();

		foreach (var animation in new[] { MatrixAnimation.Rotate, MatrixAnimation.Swing, MatrixAnimation.FlipHorizontal, MatrixAnimation.FlipVertical, MatrixAnimation.Bounce, MatrixAnimation.Shake })
		{
			foreach (var ending in new[] { Ending.TokenCancelledBetweenFrames, Ending.NaturalEnd }.Where(ending => ending is not Ending.NaturalEnd || animation is MatrixAnimation.Rotate))
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), ending, timing.ToString());
				}
			}
		}

		return rows;
	}

	// Only Rotate's restore at a natural end is a write of its own that a PropertyChanged can tell apart from its frames, and only a To run that CancelAnimations stops,
	// also through an AnimationBehavior, ends its run before it writes its end a turn later
	static bool CanEnd(MatrixAnimation animation, Ending ending) => ending switch
	{
		Ending.NaturalEnd => animation is MatrixAnimation.Rotate,
		Ending.CancelAnimationsBetweenFrames or Ending.AnimationBehaviorOfAnotherAnimationTriggeredBetweenFrames => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.ToAnimation,
		_ => true
	};

	sealed class IntViewModel : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public event Action<int>? ValueSet;

		public int Value
		{
			get;
			set
			{
				field = value;
				ValueSet?.Invoke(value);
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}

	sealed class ConverterThatCountsAnswers(Func<double, object> convertBack, Func<double, bool> isAnswerWithAnotherValue) : IValueConverter
	{
		public int AnswersWithAnotherValue { get; private set; }

		public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is int number ? (double)number : value;

		public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		{
			if (value is not double number)
			{
				return value;
			}

			AnswersWithAnotherValue += isAnswerWithAnotherValue(number) ? 1 : 0;
			return convertBack(number);
		}
	}
}