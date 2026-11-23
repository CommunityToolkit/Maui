using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

public class AnimationBehaviorTriggerTests : BaseAnimationTest
{
	const int framesBeforeTheTrigger = 5;

	public enum ReactionStarter
	{
		ViewPropertyChanged,
		TwoWayBoundViewModelSetter,
	}

	public static TheoryData<string, ReactionStarter, string> AttentionSeekersWithEveryReactionStarterAndTickerTiming { get; } = BuildAttentionSeekersWithEveryReactionStarterAndTickerTiming();

	// The trigger stops the seeker inside its own abort, so a seeker that the stopped one's return to rest starts must not be ended by that abort (AnimationWriteContract.md P0-d, L3)
	[Theory]
	[MemberData(nameof(AttentionSeekersWithEveryReactionStarterAndTickerTiming))]
	public void AnimateCommand_WhileAnAttentionSeekerRuns_LetsTheSeekerStartedFromItsReturnToRestPlay(string seekerName, ReactionStarter reactionStarter, string tickerTimingName)
	{
		var seeker = Enum.Parse<MatrixAnimation>(seekerName);
		var reaction = GetReactionThatSharesNoPropertyWith(seeker);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var behavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(MatrixAnimation.Fade) };
		view.Behaviors.Add(behavior);
		var seekerProperty = MatrixAnimations.GetPrimaryProperty(seeker);
		var reactionProperty = MatrixAnimations.GetPrimaryProperty(reaction);
		var seekerRestValue = rig.GetValue(seekerProperty);
		var reactionRestValue = rig.GetValue(reactionProperty);
		var viewModel = new ViewModel { Value = seekerRestValue };

		if (reactionStarter is ReactionStarter.TwoWayBoundViewModelSetter)
		{
			view.BindingContext = viewModel;
			view.SetBinding(seekerProperty, new Binding(nameof(ViewModel.Value), BindingMode.TwoWay));
		}

		var seekerTask = MatrixAnimations.Create(seeker).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= framesBeforeTheTrigger && rig.GetValue(seekerProperty) != seekerRestValue);

		Task? reactionTask = null;

		if (reactionStarter is ReactionStarter.ViewPropertyChanged)
		{
			view.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == seekerProperty.PropertyName)
				{
					StartTheReactionAtRest(rig.GetValue(seekerProperty));
				}
			};
		}
		else
		{
			viewModel.ValueSet += StartTheReactionAtRest;
		}

		behavior.AnimateCommand.Execute(CancellationToken.None);
		rig.RunPostedWork();

		Assert.NotNull(reactionTask);
		var isTheReactionRunningRightAfterTheTrigger = !reactionTask.IsCompleted;
		var framesAwayFromRest = 0;

		rig.PumpUntil(() =>
		{
			if (rig.GetValue(reactionProperty) != reactionRestValue)
			{
				framesAwayFromRest++;
			}

			return reactionTask.IsCompleted && seekerTask.IsCompleted && view.GetTickingAnimationCount() is 0;
		});

		var description = FormattableString.Invariant($"{seeker} stopped by the trigger, {reaction} started from {reactionStarter}: running right after the trigger {isTheReactionRunningRightAfterTheTrigger}, frames away from rest {framesAwayFromRest}, {reaction} {reactionTask.Status}, {rig.DescribeSync(reactionProperty)}");
		Assert.True(isTheReactionRunningRightAfterTheTrigger, description);
		Assert.True(framesAwayFromRest > 2, description);
		Assert.Equal(TaskStatus.RanToCompletion, reactionTask.Status);
		Assert.Equal(reactionRestValue, rig.GetValue(reactionProperty));
		Assert.True(rig.IsInSync(reactionProperty), description);
		Assert.Empty(rig.EscapedExceptions);

		void StartTheReactionAtRest(double value)
		{
			if (reactionTask is null && value == seekerRestValue)
			{
				reactionTask = MatrixAnimations.Create(reaction).Animate(view);
			}
		}
	}

	// CancelAnimations stops only .NET MAUI's own animations, which the Toolkit's To animations use; an animation under another handle, such as BackgroundColorTo, keeps running
	[Theory]
	[InlineData(nameof(MatrixAnimation.Scale), true)]
	[InlineData(nameof(MatrixAnimation.Tada), true)]
	[InlineData(nameof(ColorAnimationExtensions.BackgroundColorTo), false)]
	public void AnimateCommand_StopsMauisOwnAnimationsAndTheAttentionSeekers(string runningAnimationName, bool shouldTheTriggerStopIt)
	{
		using var rig = new ManualFrameRig(TickerTiming.TickerFiresOnTheNextFrame);
		var view = rig.View;
		var behavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(MatrixAnimation.Fade) };
		view.Behaviors.Add(behavior);
		var runningTask = runningAnimationName is nameof(ColorAnimationExtensions.BackgroundColorTo)
			? (Task)view.BackgroundColorTo(Colors.Red, length: 10 * MatrixAnimations.Length, token: TestContext.Current.CancellationToken)
			: CreateARunThatOutlastsTheTrigger(Enum.Parse<MatrixAnimation>(runningAnimationName)).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= framesBeforeTheTrigger);
		Assert.False(runningTask.IsCompleted);

		behavior.AnimateCommand.Execute(TestContext.Current.CancellationToken);
		rig.RunPostedWork();
		rig.FireFrame();

		Assert.Equal(shouldTheTriggerStopIt, runningTask.IsCompleted);
		rig.PumpUntil(() => runningTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		Assert.Empty(rig.EscapedExceptions);
	}

	static BaseAnimation CreateARunThatOutlastsTheTrigger(MatrixAnimation animation)
	{
		var created = MatrixAnimations.Create(animation);
		created.Length = 10 * MatrixAnimations.Length;

		return created;
	}

	static MatrixAnimation GetReactionThatSharesNoPropertyWith(MatrixAnimation seeker) =>
		MatrixAnimations.GetAnimatedProperties(seeker).Contains(VisualElement.ScaleProperty) ? MatrixAnimation.Bounce : MatrixAnimation.Heartbeat;

	static TheoryData<string, ReactionStarter, string> BuildAttentionSeekersWithEveryReactionStarterAndTickerTiming()
	{
		var rows = new TheoryData<string, ReactionStarter, string>();

		foreach (var seeker in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.ToAnimation))
		{
			foreach (var reactionStarter in Enum.GetValues<ReactionStarter>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(seeker.ToString(), reactionStarter, timing.ToString());
				}
			}
		}

		return rows;
	}

	sealed class ViewModel : INotifyPropertyChanged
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
		}
	}
}