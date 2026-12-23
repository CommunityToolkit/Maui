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

	public enum SecondAnimationStarter
	{
		ViewPropertyChanged,
		TwoWayBoundViewModelSetter,
	}

	public static TheoryData<string, SecondAnimationStarter, string> KeyframeAnimationsWithEverySecondAnimationStarterAndTickerTiming { get; } = BuildKeyframeAnimationsWithEverySecondAnimationStarterAndTickerTiming();

	// The trigger stops the keyframe animation inside its own abort, so a keyframe animation that the stopped one's return to rest starts must not be ended by that abort (AnimationWriteContract.md P0-d, L3)
	[Theory]
	[MemberData(nameof(KeyframeAnimationsWithEverySecondAnimationStarterAndTickerTiming))]
	public void AnimateCommand_WhileAKeyframeAnimationRuns_LetsASecondAnimationStartedFromItsReturnToRestPlay(string keyframeAnimationName, SecondAnimationStarter secondAnimationStarter, string tickerTimingName)
	{
		var keyframeAnimation = Enum.Parse<MatrixAnimation>(keyframeAnimationName);
		var secondAnimation = GetASecondAnimationThatSharesNoPropertyWith(keyframeAnimation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var view = rig.View;
		var behavior = new AnimationBehavior { AnimationType = MatrixAnimations.Create(MatrixAnimation.Fade) };
		view.Behaviors.Add(behavior);
		var keyframeAnimationsProperty = MatrixAnimations.GetPrimaryProperty(keyframeAnimation);
		var secondAnimationsProperty = MatrixAnimations.GetPrimaryProperty(secondAnimation);
		var keyframeAnimationsRestValue = rig.GetValue(keyframeAnimationsProperty);
		var secondAnimationsRestValue = rig.GetValue(secondAnimationsProperty);
		var viewModel = new ViewModel { Value = keyframeAnimationsRestValue };

		if (secondAnimationStarter is SecondAnimationStarter.TwoWayBoundViewModelSetter)
		{
			view.BindingContext = viewModel;
			view.SetBinding(keyframeAnimationsProperty, new Binding(nameof(ViewModel.Value), BindingMode.TwoWay));
		}

		var keyframeAnimationTask = MatrixAnimations.Create(keyframeAnimation).Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => rig.FrameCount >= framesBeforeTheTrigger && rig.GetValue(keyframeAnimationsProperty) != keyframeAnimationsRestValue);

		Task? secondAnimationTask = null;

		if (secondAnimationStarter is SecondAnimationStarter.ViewPropertyChanged)
		{
			view.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == keyframeAnimationsProperty.PropertyName)
				{
					StartTheSecondAnimationAtRest(rig.GetValue(keyframeAnimationsProperty));
				}
			};
		}
		else
		{
			viewModel.ValueSet += StartTheSecondAnimationAtRest;
		}

		behavior.AnimateCommand.Execute(CancellationToken.None);
		rig.RunPostedWork();

		Assert.NotNull(secondAnimationTask);
		var isTheSecondAnimationRunningRightAfterTheTrigger = !secondAnimationTask.IsCompleted;
		var framesAwayFromRest = 0;

		rig.PumpUntil(() =>
		{
			if (rig.GetValue(secondAnimationsProperty) != secondAnimationsRestValue)
			{
				framesAwayFromRest++;
			}

			return secondAnimationTask.IsCompleted && keyframeAnimationTask.IsCompleted && view.GetTickingAnimationCount() is 0;
		});

		var description = FormattableString.Invariant($"{keyframeAnimation} stopped by the trigger, {secondAnimation} started from {secondAnimationStarter}: running right after the trigger {isTheSecondAnimationRunningRightAfterTheTrigger}, frames away from rest {framesAwayFromRest}, {secondAnimation} {secondAnimationTask.Status}, {rig.DescribeSync(secondAnimationsProperty)}");
		Assert.True(isTheSecondAnimationRunningRightAfterTheTrigger, description);
		Assert.True(framesAwayFromRest > 2, description);
		Assert.Equal(TaskStatus.RanToCompletion, secondAnimationTask.Status);
		Assert.Equal(secondAnimationsRestValue, rig.GetValue(secondAnimationsProperty));
		Assert.True(rig.IsInSync(secondAnimationsProperty), description);
		Assert.Empty(rig.EscapedExceptions);

		void StartTheSecondAnimationAtRest(double value)
		{
			if (secondAnimationTask is null && value == keyframeAnimationsRestValue)
			{
				secondAnimationTask = MatrixAnimations.Create(secondAnimation).Animate(view);
			}
		}
	}

	// CancelAnimations stops only .NET MAUI's own animations, which the Toolkit's Fade, Scale or Rotate runs use; an animation under another handle, such as BackgroundColorTo, keeps running
	[Theory]
	[InlineData(nameof(MatrixAnimation.Scale), true)]
	[InlineData(nameof(MatrixAnimation.Tada), true)]
	[InlineData(nameof(ColorAnimationExtensions.BackgroundColorTo), false)]
	public void AnimateCommand_StopsMauisOwnAnimationsAndTheKeyframeAnimations(string runningAnimationName, bool shouldTheTriggerStopIt)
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

	static MatrixAnimation GetASecondAnimationThatSharesNoPropertyWith(MatrixAnimation keyframeAnimation) =>
		MatrixAnimations.GetAnimatedProperties(keyframeAnimation).Contains(VisualElement.ScaleProperty) ? MatrixAnimation.Bounce : MatrixAnimation.Heartbeat;

	static TheoryData<string, SecondAnimationStarter, string> BuildKeyframeAnimationsWithEverySecondAnimationStarterAndTickerTiming()
	{
		var rows = new TheoryData<string, SecondAnimationStarter, string>();

		foreach (var keyframeAnimation in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.FadeScaleOrRotate))
		{
			foreach (var secondAnimationStarter in Enum.GetValues<SecondAnimationStarter>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(keyframeAnimation.ToString(), secondAnimationStarter, timing.ToString());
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