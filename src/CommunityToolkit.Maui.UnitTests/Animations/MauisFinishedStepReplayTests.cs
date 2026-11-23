using System.ComponentModel;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// .NET MAUI's finished step plays the animation's step again at progress 1 while it still holds the handle, then removes the handle (AnimationWriteContract.md M10)
public class MauisFinishedStepReplayTests : BaseAnimationTest
{
	const int framesOfTheReactionBeforeItsTokenIsCancelled = 3;

	public enum ProgressEasing
	{
		SinIn,
		EndsJustBelowOne,
	}

	public enum ReactionStarter
	{
		ViewPropertyChanged,
		AnimationBehaviorCommand,
		TwoWayBoundViewModelSetter,
	}

	public enum ReactionEnding
	{
		PlaysToItsEnd,
		TokenCancelledMidRun,
	}

	public static TheoryData<string, ProgressEasing, ReactionStarter, ReactionEnding, string> AttentionSeekersWithEveryEasingStarterEndingAndTickerTiming { get; } = BuildAttentionSeekerRows();

	public static TheoryData<string, ReactionStarter, string> ToAnimationsWithEveryStarterAndTickerTiming { get; } = BuildToAnimationRows();

	// An easing whose Ease(1) is below 1 leaves the last keyframe a step short in the last frame, which the finished step would then play to its end
	[Theory]
	[MemberData(nameof(AttentionSeekersWithEveryEasingStarterEndingAndTickerTiming))]
	public void Animate_SeekerStartedWhereTheAttentionSeekerIsBackAtRest_PlaysAndEnds(string seekerName, ProgressEasing progressEasing, ReactionStarter reactionStarter, ReactionEnding reactionEnding, string tickerTimingName)
	{
		var seeker = Enum.Parse<MatrixAnimation>(seekerName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var easing = CreateEasing(progressEasing);
		var reaction = GetReactionThatSharesNoPropertyWith(seeker);
		var seekerProperty = MatrixAnimations.GetPrimaryProperty(seeker);
		var reactionProperty = MatrixAnimations.GetPrimaryProperty(reaction);
		var frameOfTheLastChange = MeasureTheFrameOfTheLastChange(seeker, easing, timing);

		using var rig = new ManualFrameRig(timing);
		var view = rig.View;
		var restValue = rig.GetValue(seekerProperty);
		var reactionRestValue = rig.GetValue(reactionProperty);
		using var reactionCancellation = new CancellationTokenSource();
		var starter = new ReactionStarterRig(rig, reactionStarter, seekerProperty, reaction, reactionCancellation.Token);
		var reactionValues = new List<double>();

		starter.StartWhen(value => rig.FrameCount >= frameOfTheLastChange && value == restValue);
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == reactionProperty.PropertyName && starter.ReactionTask is not null)
			{
				reactionValues.Add(rig.GetValue(reactionProperty));
			}
		};

		var seekerAnimation = MatrixAnimations.Create(seeker);
		seekerAnimation.Easing = easing;
		var seekerTask = seekerAnimation.Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => seekerTask.IsCompleted && starter.ReactionTask is not null);

		var reactionTask = starter.ReactionTask;
		Assert.NotNull(reactionTask);

		if (reactionEnding is ReactionEnding.TokenCancelledMidRun)
		{
			PumpFramesUntil(rig, () => reactionValues.Count(value => value != reactionRestValue) >= framesOfTheReactionBeforeItsTokenIsCancelled || reactionTask.IsCompleted);
			reactionCancellation.Cancel();
		}

		PumpFramesUntil(rig, () => reactionTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{seeker} with {progressEasing}, {reaction} started from {reactionStarter}: seeker {seekerTask.Status}, reaction {reactionTask.Status}, values of the reaction {string.Join(", ", reactionValues)}, {rig.DescribeSync(reactionProperty)}");
		Assert.Equal(TaskStatus.RanToCompletion, seekerTask.Status);
		Assert.True(reactionValues.Count(value => value != reactionRestValue) >= framesOfTheReactionBeforeItsTokenIsCancelled, "the reaction never played: " + description);
		Assert.True(reactionTask.IsCompleted, "the reaction never ended: " + description);
		Assert.Equal(reactionEnding is ReactionEnding.PlaysToItsEnd ? TaskStatus.RanToCompletion : TaskStatus.Canceled, reactionTask.Status);
		Assert.Equal(reactionRestValue, rig.GetValue(reactionProperty));
		Assert.Equal(restValue, rig.GetValue(seekerProperty));
		Assert.True(rig.IsInSync(reactionProperty), description);
		Assert.True(rig.IsInSync(seekerProperty), description);
		Assert.Empty(rig.EscapedExceptions);

		AssertALaterRunAnimatesAroundTheAppsNewValue(rig, reaction, timing);
	}

	// Another writer's value in the final frame makes the finished step's write a change, whose PropertyChanged would start a run under the same handle.
	// Under a TwoWay binding the end write itself leaves the app's value once and returns to it, so that the source gets it: a run started there ends
	[Theory]
	[MemberData(nameof(ToAnimationsWithEveryStarterAndTickerTiming))]
	public void Animate_AppWritesInTheFinalFrameOfAToAnimation_EndsAtTheAppsValueWithoutWritingTheFrameAgain(string animationName, ReactionStarter reactionStarter, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var frameOfTheLastChange = MeasureTheFrameOfTheLastChange(animation, Easing.Linear, timing);

		using var rig = new ManualFrameRig(timing);
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var appsValue = MatrixValues.GetOtherWritersValue(property, originalValue);
		using var restartCancellation = new CancellationTokenSource();
		var starter = new ReactionStarterRig(rig, reactionStarter, property, animation, restartCancellation.Token);
		var frameOfTheAppsWrite = -1;
		var valueOfTheFinalFrame = double.NaN;
		var hasTheAppsValueLanded = false;
		var restartValues = new List<double>();

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			hasTheAppsValueLanded |= frameOfTheAppsWrite >= 0 && rig.GetValue(property) == appsValue;

			if (starter.ReactionTask is not null)
			{
				restartValues.Add(rig.GetValue(property));
			}

			if (frameOfTheAppsWrite < 0 && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheLastChange)
			{
				frameOfTheAppsWrite = rig.FrameCount;
				valueOfTheFinalFrame = rig.GetValue(property);
				view.SetValue(property, appsValue);
			}
		};
		starter.StartWhen(value => hasTheAppsValueLanded && rig.IsFiringAFrame && rig.FrameCount == frameOfTheAppsWrite && value == valueOfTheFinalFrame);

		var runTask = MatrixAnimations.Create(animation).Animate(view, TestContext.Current.CancellationToken);
		PumpFramesUntil(rig, () => runTask.IsCompleted && (starter.ReactionTask?.IsCompleted ?? true) && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var restartTask = starter.ReactionTask;
		var description = FormattableString.Invariant($"{animation}: the app wrote {appsValue} in frame {frameOfTheAppsWrite}, whose value was {valueOfTheFinalFrame}; run {runTask.Status}, restart {restartTask?.Status.ToString() ?? "none"} with values {string.Join(", ", restartValues)}, {rig.DescribeSync(property)}");
		Assert.True(frameOfTheAppsWrite >= 0, "no PropertyChanged came in the final frame: " + description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.True(rig.IsInSync(property), description);
		Assert.Empty(rig.EscapedExceptions);

		if (reactionStarter is ReactionStarter.TwoWayBoundViewModelSetter)
		{
			Assert.True(restartTask is null || restartTask.Status is TaskStatus.RanToCompletion, "the run started where the frame was written again never ended: " + description);
		}
		else
		{
			Assert.True(restartTask is null, "the frame was written again after the app's write in the same frame: " + description);
			Assert.Equal(appsValue, rig.GetValue(property));
		}

		AssertALaterRunAnimatesAroundTheAppsNewValue(rig, animation, timing);
	}

	// A run that never ended would keep its chain open, so the next run would animate around the original value from before it
	static void AssertALaterRunAnimatesAroundTheAppsNewValue(ManualFrameRig rig, MatrixAnimation animation, TickerTiming timing)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var newValue = MatrixValues.GetOtherWritersSecondValue(property, rig.GetValue(property));
		rig.View.SetValue(property, newValue);
		var valuesOfTheLaterRun = PlayAndRecord(rig, animation, Easing.Linear);

		using var freshRig = new ManualFrameRig(timing);
		freshRig.View.SetValue(property, newValue);
		var valuesOfARunOnAFreshView = PlayAndRecord(freshRig, animation, Easing.Linear);

		var description = FormattableString.Invariant($"{animation} from {newValue}: later run {string.Join(", ", valuesOfTheLaterRun)}; on a fresh view {string.Join(", ", valuesOfARunOnAFreshView)}");
		Assert.True(valuesOfTheLaterRun.SequenceEqual(valuesOfARunOnAFreshView), description);
		Assert.Equal(newValue, rig.GetValue(property));
		Assert.True(rig.IsInSync(property), description);
	}

	static List<double> PlayAndRecord(ManualFrameRig rig, MatrixAnimation animation, Easing easing)
	{
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var values = new List<double>();
		PropertyChangedEventHandler record = (_, e) =>
		{
			if (e.PropertyName == property.PropertyName)
			{
				values.Add(rig.GetValue(property));
			}
		};

		rig.View.PropertyChanged += record;

		try
		{
			var created = MatrixAnimations.Create(animation);
			created.Easing = easing;
			var runTask = created.Animate(rig.View, TestContext.Current.CancellationToken);
			PumpFramesUntil(rig, () => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0);
			rig.PumpQuietFrames();
			Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		}
		finally
		{
			rig.View.PropertyChanged -= record;
		}

		return values;
	}

	static int MeasureTheFrameOfTheLastChange(MatrixAnimation animation, Easing easing, TickerTiming timing)
	{
		using var rig = new ManualFrameRig(timing);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var frameOfTheLastChange = -1;
		rig.View.PropertyChanged += (_, e) => frameOfTheLastChange = e.PropertyName == property.PropertyName ? rig.FrameCount : frameOfTheLastChange;
		PlayAndRecord(rig, animation, easing);

		return frameOfTheLastChange;
	}

	// The reaction can stall forever, so the frames stop at a bound instead of failing the wait
	static void PumpFramesUntil(ManualFrameRig rig, Func<bool> isDone)
	{
		for (var frame = 0; frame < 400 && !isDone(); frame++)
		{
			rig.RunPostedWork();

			if (rig.Ticker.IsRunning)
			{
				rig.Ticker.FireFrame();
			}
		}

		rig.RunPostedWork();
	}

	static Easing CreateEasing(ProgressEasing progressEasing) => progressEasing switch
	{
		ProgressEasing.SinIn => Easing.SinIn,
		ProgressEasing.EndsJustBelowOne => new Easing(progress => progress * (1 - 1e-9)),
		_ => throw new ArgumentOutOfRangeException(nameof(progressEasing), progressEasing, null)
	};

	static MatrixAnimation GetReactionThatSharesNoPropertyWith(MatrixAnimation seeker) =>
		MatrixAnimations.GetAnimatedProperties(seeker).Contains(VisualElement.ScaleProperty) ? MatrixAnimation.Bounce : MatrixAnimation.Heartbeat;

	static TheoryData<string, ProgressEasing, ReactionStarter, ReactionEnding, string> BuildAttentionSeekerRows()
	{
		var rows = new TheoryData<string, ProgressEasing, ReactionStarter, ReactionEnding, string>();

		foreach (var seeker in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.ToAnimation))
		{
			foreach (var progressEasing in Enum.GetValues<ProgressEasing>())
			{
				foreach (var reactionStarter in Enum.GetValues<ReactionStarter>())
				{
					foreach (var reactionEnding in Enum.GetValues<ReactionEnding>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(seeker.ToString(), progressEasing, reactionStarter, reactionEnding, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, ReactionStarter, string> BuildToAnimationRows()
	{
		var rows = new TheoryData<string, ReactionStarter, string>();

		foreach (var animation in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.ToAnimation))
		{
			foreach (var reactionStarter in Enum.GetValues<ReactionStarter>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), reactionStarter, timing.ToString());
				}
			}
		}

		return rows;
	}

	// Starts the reaction once, from the view's PropertyChanged, from an AnimationBehavior's command there, or from the setter of a view model that a TwoWay binding writes
	sealed class ReactionStarterRig
	{
		readonly ManualFrameRig rig;
		readonly ReactionStarter reactionStarter;
		readonly BindableProperty watchedProperty;
		readonly MatrixAnimation reaction;
		readonly CancellationToken reactionToken;
		readonly AnimationBehavior behavior;
		Func<double, bool> shouldStart = static _ => false;

		public ReactionStarterRig(ManualFrameRig rig, ReactionStarter reactionStarter, BindableProperty watchedProperty, MatrixAnimation reaction, CancellationToken reactionToken)
		{
			this.rig = rig;
			this.reactionStarter = reactionStarter;
			this.watchedProperty = watchedProperty;
			this.reaction = reaction;
			this.reactionToken = reactionToken;
			behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation(StartTheReactionRun) };

			if (reactionStarter is not ReactionStarter.ViewPropertyChanged)
			{
				rig.View.Behaviors.Add(behavior);
			}

			if (reactionStarter is ReactionStarter.TwoWayBoundViewModelSetter)
			{
				var viewModel = new ViewModel(rig.GetValue(watchedProperty));
				viewModel.ValueSet += TryStart;
				rig.View.SetBinding(watchedProperty, new Binding(nameof(ViewModel.Value), BindingMode.TwoWay, source: viewModel));
			}
			else
			{
				rig.View.PropertyChanged += (_, e) =>
				{
					if (e.PropertyName == watchedProperty.PropertyName)
					{
						TryStart(rig.GetValue(watchedProperty));
					}
				};
			}
		}

		public Task? ReactionTask { get; private set; }

		public void StartWhen(Func<double, bool> shouldStart) => this.shouldStart = shouldStart;

		void TryStart(double value)
		{
			if (ReactionTask is not null || !shouldStart(value))
			{
				return;
			}

			if (reactionStarter is ReactionStarter.ViewPropertyChanged)
			{
				ReactionTask = StartTheReactionRun(rig.View, reactionToken);
			}
			else
			{
				behavior.AnimateCommand.Execute(reactionToken);
			}
		}

		Task StartTheReactionRun(VisualElement view, CancellationToken token) => ReactionTask = MatrixAnimations.Create(reaction).Animate(view, token);
	}

	sealed class ViewModel(double value) : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public event Action<double>? ValueSet;

		public double Value
		{
			get;
			set
			{
				if (field.Equals(value))
				{
					return;
				}

				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
				ValueSet?.Invoke(value);
			}
		} = value;
	}
}