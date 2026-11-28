using System.ComponentModel;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// .NET MAUI's finished step plays the animation's step again at progress 1 while it still holds the handle, then removes the handle (AnimationWriteContract.md M10)
public class MauisFinishedStepReplayTests : BaseAnimationTest
{
	const int framesOfTheSecondAnimationBeforeItsTokenIsCancelled = 3;

	public enum ProgressEasing
	{
		SinIn,
		EndsJustBelowOne,
	}

	public enum SecondAnimationStarter
	{
		ViewPropertyChanged,
		AnimationBehaviorCommand,
		TwoWayBoundViewModelSetter,
	}

	public enum SecondAnimationEnding
	{
		PlaysToItsEnd,
		TokenCancelledMidRun,
	}

	public static TheoryData<string, ProgressEasing, SecondAnimationStarter, SecondAnimationEnding, string> KeyframeAnimationsWithEveryEasingStarterEndingAndTickerTiming { get; } = BuildKeyframeAnimationRows();

	public static TheoryData<string, SecondAnimationStarter, string> FadeScaleOrRotateAnimationsWithEveryStarterAndTickerTiming { get; } = BuildFadeScaleOrRotateRows();

	// An easing whose Ease(1) is below 1 leaves the last keyframe a step short in the last frame, which the finished step would then play to its end
	[Theory]
	[MemberData(nameof(KeyframeAnimationsWithEveryEasingStarterEndingAndTickerTiming))]
	public void Animate_SecondAnimationStartedWhereAKeyframeAnimationIsBackAtRest_PlaysAndEnds(string keyframeAnimationName, ProgressEasing progressEasing, SecondAnimationStarter secondAnimationStarter, SecondAnimationEnding secondAnimationEnding, string tickerTimingName)
	{
		var keyframeAnimation = Enum.Parse<MatrixAnimation>(keyframeAnimationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var easing = CreateEasing(progressEasing);
		var secondAnimation = GetASecondAnimationThatSharesNoPropertyWith(keyframeAnimation);
		var keyframeAnimationsProperty = MatrixAnimations.GetPrimaryProperty(keyframeAnimation);
		var secondAnimationsProperty = MatrixAnimations.GetPrimaryProperty(secondAnimation);
		var frameOfTheLastChange = MeasureTheFrameOfTheLastChange(keyframeAnimation, easing, timing);

		using var rig = new ManualFrameRig(timing);
		var view = rig.View;
		var restValue = rig.GetValue(keyframeAnimationsProperty);
		var secondAnimationsRestValue = rig.GetValue(secondAnimationsProperty);
		using var secondAnimationCancellation = new CancellationTokenSource();
		var starter = new SecondAnimationStarterRig(rig, secondAnimationStarter, keyframeAnimationsProperty, secondAnimation, secondAnimationCancellation.Token);
		var secondAnimationsValues = new List<double>();

		starter.StartWhen(value => rig.FrameCount >= frameOfTheLastChange && value == restValue);
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == secondAnimationsProperty.PropertyName && starter.SecondAnimationTask is not null)
			{
				secondAnimationsValues.Add(rig.GetValue(secondAnimationsProperty));
			}
		};

		var keyframeAnimationToPlay = MatrixAnimations.Create(keyframeAnimation);
		keyframeAnimationToPlay.Easing = easing;
		var keyframeAnimationTask = keyframeAnimationToPlay.Animate(view, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => keyframeAnimationTask.IsCompleted && starter.SecondAnimationTask is not null);

		var secondAnimationTask = starter.SecondAnimationTask;
		Assert.NotNull(secondAnimationTask);

		if (secondAnimationEnding is SecondAnimationEnding.TokenCancelledMidRun)
		{
			PumpFramesUntil(rig, () => secondAnimationsValues.Count(value => value != secondAnimationsRestValue) >= framesOfTheSecondAnimationBeforeItsTokenIsCancelled || secondAnimationTask.IsCompleted);
			secondAnimationCancellation.Cancel();
		}

		PumpFramesUntil(rig, () => secondAnimationTask.IsCompleted && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{keyframeAnimation} with {progressEasing}, {secondAnimation} started from {secondAnimationStarter}: keyframe animation {keyframeAnimationTask.Status}, second animation {secondAnimationTask.Status}, values of the second animation {string.Join(", ", secondAnimationsValues)}, {rig.DescribeSync(secondAnimationsProperty)}");
		Assert.Equal(TaskStatus.RanToCompletion, keyframeAnimationTask.Status);
		Assert.True(secondAnimationsValues.Count(value => value != secondAnimationsRestValue) >= framesOfTheSecondAnimationBeforeItsTokenIsCancelled, "the second animation never played: " + description);
		Assert.True(secondAnimationTask.IsCompleted, "the second animation never ended: " + description);
		Assert.Equal(secondAnimationEnding is SecondAnimationEnding.PlaysToItsEnd ? TaskStatus.RanToCompletion : TaskStatus.Canceled, secondAnimationTask.Status);
		Assert.Equal(secondAnimationsRestValue, rig.GetValue(secondAnimationsProperty));
		Assert.Equal(restValue, rig.GetValue(keyframeAnimationsProperty));
		Assert.True(rig.IsInSync(secondAnimationsProperty), description);
		Assert.True(rig.IsInSync(keyframeAnimationsProperty), description);
		Assert.Empty(rig.EscapedExceptions);

		AssertALaterRunAnimatesAroundTheAppsNewValue(rig, secondAnimation, timing);
	}

	// An external value in the final frame makes the finished step's write a change, whose PropertyChanged would start a run under the same handle.
	// Under a TwoWay binding the end write itself leaves the app's value once and returns to it, so that the source gets it: a run started there ends
	[Theory]
	[MemberData(nameof(FadeScaleOrRotateAnimationsWithEveryStarterAndTickerTiming))]
	public void Animate_AppWritesInTheFinalFrameOfAFadeScaleOrRotateRun_EndsAtTheAppsValueWithoutWritingTheFrameAgain(string animationName, SecondAnimationStarter secondAnimationStarter, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var frameOfTheLastChange = MeasureTheFrameOfTheLastChange(animation, Easing.Linear, timing);

		using var rig = new ManualFrameRig(timing);
		var view = rig.View;
		var originalValue = rig.GetValue(property);
		var appsValue = MatrixValues.GetExternalWritesValue(property, originalValue);
		using var restartCancellation = new CancellationTokenSource();
		var starter = new SecondAnimationStarterRig(rig, secondAnimationStarter, property, animation, restartCancellation.Token);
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

			if (starter.SecondAnimationTask is not null)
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
		PumpFramesUntil(rig, () => runTask.IsCompleted && (starter.SecondAnimationTask?.IsCompleted ?? true) && view.GetTickingAnimationCount() is 0);
		rig.PumpQuietFrames();

		var restartTask = starter.SecondAnimationTask;
		var description = FormattableString.Invariant($"{animation}: the app wrote {appsValue} in frame {frameOfTheAppsWrite}, whose value was {valueOfTheFinalFrame}; run {runTask.Status}, restart {restartTask?.Status.ToString() ?? "none"} with values {string.Join(", ", restartValues)}, {rig.DescribeSync(property)}");
		Assert.True(frameOfTheAppsWrite >= 0, "no PropertyChanged came in the final frame: " + description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.True(rig.IsInSync(property), description);
		Assert.Empty(rig.EscapedExceptions);

		if (secondAnimationStarter is SecondAnimationStarter.TwoWayBoundViewModelSetter)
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
		var newValue = MatrixValues.GetExternalWritesSecondValue(property, rig.GetValue(property));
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

	// The second animation can stall forever, so the frames stop at a bound instead of failing the wait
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

	static MatrixAnimation GetASecondAnimationThatSharesNoPropertyWith(MatrixAnimation keyframeAnimation) =>
		MatrixAnimations.GetAnimatedProperties(keyframeAnimation).Contains(VisualElement.ScaleProperty) ? MatrixAnimation.Bounce : MatrixAnimation.Heartbeat;

	static TheoryData<string, ProgressEasing, SecondAnimationStarter, SecondAnimationEnding, string> BuildKeyframeAnimationRows()
	{
		var rows = new TheoryData<string, ProgressEasing, SecondAnimationStarter, SecondAnimationEnding, string>();

		foreach (var keyframeAnimation in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.FadeScaleOrRotate))
		{
			foreach (var progressEasing in Enum.GetValues<ProgressEasing>())
			{
				foreach (var secondAnimationStarter in Enum.GetValues<SecondAnimationStarter>())
				{
					foreach (var secondAnimationEnding in Enum.GetValues<SecondAnimationEnding>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(keyframeAnimation.ToString(), progressEasing, secondAnimationStarter, secondAnimationEnding, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, SecondAnimationStarter, string> BuildFadeScaleOrRotateRows()
	{
		var rows = new TheoryData<string, SecondAnimationStarter, string>();

		foreach (var animation in MatrixAnimations.All.Where(animation => MatrixAnimations.GetKind(animation) is AnimatedPropertyKind.FadeScaleOrRotate))
		{
			foreach (var secondAnimationStarter in Enum.GetValues<SecondAnimationStarter>())
			{
				foreach (var timing in Enum.GetValues<TickerTiming>())
				{
					rows.Add(animation.ToString(), secondAnimationStarter, timing.ToString());
				}
			}
		}

		return rows;
	}

	// Starts the second animation once, from the view's PropertyChanged, from an AnimationBehavior's command there, or from the setter of a view model that a TwoWay binding writes
	sealed class SecondAnimationStarterRig
	{
		readonly ManualFrameRig rig;
		readonly SecondAnimationStarter secondAnimationStarter;
		readonly BindableProperty watchedProperty;
		readonly MatrixAnimation secondAnimation;
		readonly CancellationToken secondAnimationToken;
		readonly AnimationBehavior behavior;
		Func<double, bool> shouldStart = static _ => false;

		public SecondAnimationStarterRig(ManualFrameRig rig, SecondAnimationStarter secondAnimationStarter, BindableProperty watchedProperty, MatrixAnimation secondAnimation, CancellationToken secondAnimationToken)
		{
			this.rig = rig;
			this.secondAnimationStarter = secondAnimationStarter;
			this.watchedProperty = watchedProperty;
			this.secondAnimation = secondAnimation;
			this.secondAnimationToken = secondAnimationToken;
			behavior = new AnimationBehavior { AnimationType = new MatrixBehaviorAnimation(StartTheSecondAnimation) };

			if (secondAnimationStarter is not SecondAnimationStarter.ViewPropertyChanged)
			{
				rig.View.Behaviors.Add(behavior);
			}

			if (secondAnimationStarter is SecondAnimationStarter.TwoWayBoundViewModelSetter)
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

		public Task? SecondAnimationTask { get; private set; }

		public void StartWhen(Func<double, bool> shouldStart) => this.shouldStart = shouldStart;

		void TryStart(double value)
		{
			if (SecondAnimationTask is not null || !shouldStart(value))
			{
				return;
			}

			if (secondAnimationStarter is SecondAnimationStarter.ViewPropertyChanged)
			{
				SecondAnimationTask = StartTheSecondAnimation(rig.View, secondAnimationToken);
			}
			else
			{
				behavior.AnimateCommand.Execute(secondAnimationToken);
			}
		}

		Task StartTheSecondAnimation(VisualElement view, CancellationToken token) => SecondAnimationTask = MatrixAnimations.Create(secondAnimation).Animate(view, token);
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