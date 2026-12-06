using System.ComponentModel;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// ClearValue, a VisualState left and a Trigger left are never queued (AnimationWriteContract.md M4): inside a frame's PropertyChanged they remove the frame at once,
// and when the value they reveal is the frame's value no PropertyChanged tells of it. An app's handler usually runs before the Toolkit's, which subscribes in Animate
public class RevealOfTheFramesValueInsideAFrameTests : BaseAnimationTest
{
	const int frameOfTheFirstWrite = 3;
	const string stateEnteredByTheExternalWrite = "Selected";

	public enum RevealingWrite
	{
		VisualStateLeft,
		DataTriggerLeft,
		AppWriteClearedOverTheDefaultValue,
		AppWriteClearedOverAStyle,
	}

	public enum Subscription
	{
		BeforeTheRun,
		AfterAnimateReturns,
	}

	public enum RunEnding
	{
		NaturalEnd,
		TokenCancelledAfterTheReveal,
	}

	public static TheoryData<string, RevealingWrite, Subscription, RunEnding, string> AnimationsWithAFrameThatShowsTheRevealedValue { get; } = BuildRows();

	[Theory]
	[MemberData(nameof(AnimationsWithAFrameThatShowsTheRevealedValue))]
	public void Animate_FramesValueRevealedByAnExternalWriteInsideItsPropertyChanged_EndsAtTheRevealedValueInSync(string animationName, RevealingWrite revealingWrite, Subscription subscription, RunEnding runEnding, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var doesTheRevealShowALocalValue = revealingWrite is RevealingWrite.VisualStateLeft or RevealingWrite.DataTriggerLeft;
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: doesTheRevealShowALocalValue);
		var view = rig.View;
		var shadow = new ShadowLabel(property);
		var trigger = new TriggerSwitch();

		if (doesTheRevealShowALocalValue)
		{
			shadow.View.SetValue(property, rig.GetValue(property));
		}

		ArrangeTheRevealingWrite(view, property, revealingWrite, trigger);
		ArrangeTheRevealingWrite(shadow.View, property, revealingWrite, trigger);
		shadow.RecordTheValueAsTheLastPropertyChanged();

		var revealedValue = rig.GetValue(property);
		var enteredValue = doesTheRevealShowALocalValue ? MatrixValues.GetEnteredStateValue(property) : MatrixValues.GetExternalWritesValue(property, revealedValue);
		var frameOfTheEntry = -1;
		var frameOfTheReveal = -1;
		var wasTheTokenCancelledBeforeTheRunEnded = false;
		using var cancellation = new CancellationTokenSource();

		PropertyChangedEventHandler revealTheFramesValue = (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && frameOfTheEntry >= 0 && frameOfTheReveal < 0 && rig.IsFiringAFrame && rig.FrameCount > frameOfTheEntry && rig.GetValue(property) == revealedValue)
			{
				frameOfTheReveal = rig.FrameCount;
				Reveal(view, property, revealingWrite, trigger);
				Reveal(shadow.View, property, revealingWrite, trigger);
			}
		};

		if (subscription is Subscription.BeforeTheRun)
		{
			view.PropertyChanged += revealTheFramesValue;
		}

		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);

		if (subscription is Subscription.AfterAnimateReturns)
		{
			view.PropertyChanged += revealTheFramesValue;
		}

		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (frameOfTheEntry < 0 && rig.FrameCount >= frameOfTheFirstWrite && rig.GetValue(property) != revealedValue)
			{
				frameOfTheEntry = rig.FrameCount;
				Enter(view, property, revealingWrite, trigger, enteredValue);
				Enter(shadow.View, property, revealingWrite, trigger, enteredValue);
			}

			if (runEnding is RunEnding.TokenCancelledAfterTheReveal && frameOfTheReveal >= 0 && !cancellation.IsCancellationRequested)
			{
				wasTheTokenCancelledBeforeTheRunEnded = !runTask.IsCompleted;
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, {revealingWrite} reveals {revealedValue} in frame {frameOfTheReveal} after entering {enteredValue} in frame {frameOfTheEntry}, handler subscribed {subscription}, {runEnding}: {runTask.Status}, {rig.DescribeSync(property)}, shadow {shadow.Value}");
		Assert.True(frameOfTheReveal >= 0, "no frame showed the revealed value: " + description);
		Assert.True(rig.GetValue(property) == revealedValue, "P2-external-write: the run ends at the value the reveal left: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(wasTheTokenCancelledBeforeTheRunEnded ? TaskStatus.Canceled : TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);

		ApplyALaterStyle(view, property);
		ApplyALaterStyle(shadow.View, property);
		rig.RunPostedWork();
		var descriptionAfterALaterStyle = FormattableString.Invariant($"after a later Style: {rig.DescribeSync(property)}, shadow {shadow.Value}: ") + description;
		Assert.True(rig.IsInSync(property), descriptionAfterALaterStyle);
		Assert.True(rig.GetValue(property) == shadow.Value, descriptionAfterALaterStyle);
	}

	static void ArrangeTheRevealingWrite(Label target, BindableProperty property, RevealingWrite revealingWrite, TriggerSwitch trigger)
	{
		switch (revealingWrite)
		{
			case RevealingWrite.VisualStateLeft:
				var enteredState = new VisualState { Name = stateEnteredByTheExternalWrite, Setters = { new Setter { Property = property, Value = MatrixValues.GetEnteredStateValue(property) } } };
				VisualStateManager.SetVisualStateGroups(target, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, enteredState } }]);
				VisualStateManager.GoToState(target, MatrixValues.NormalState);
				break;

			case RevealingWrite.DataTriggerLeft:
				var dataTrigger = new DataTrigger(typeof(Label)) { Binding = new Binding(nameof(TriggerSwitch.IsOn), source: trigger), Value = true };
				dataTrigger.Setters.Add(new Setter { Property = property, Value = MatrixValues.GetEnteredStateValue(property) });
				target.Triggers.Add(dataTrigger);
				break;

			case RevealingWrite.AppWriteClearedOverAStyle:
				target.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLocalStartValue(property) } } };
				break;
		}
	}

	static void Enter(Label target, BindableProperty property, RevealingWrite revealingWrite, TriggerSwitch trigger, double enteredValue)
	{
		switch (revealingWrite)
		{
			case RevealingWrite.VisualStateLeft:
				VisualStateManager.GoToState(target, stateEnteredByTheExternalWrite);
				break;

			// Both labels follow the one switch, so only the first call sets it
			case RevealingWrite.DataTriggerLeft:
				trigger.IsOn = true;
				break;

			default:
				target.SetValue(property, enteredValue);
				break;
		}
	}

	static void Reveal(Label target, BindableProperty property, RevealingWrite revealingWrite, TriggerSwitch trigger)
	{
		switch (revealingWrite)
		{
			case RevealingWrite.VisualStateLeft:
				VisualStateManager.GoToState(target, MatrixValues.NormalState);
				break;

			case RevealingWrite.DataTriggerLeft:
				trigger.IsOn = false;
				break;

			default:
				target.ClearValue(property);
				break;
		}
	}

	static void ApplyALaterStyle(Label view, BindableProperty property) =>
		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };

	// Only these animations show, after an external value, a frame that equals the value underneath: Rotate's final frame is turned by its full Rotation,
	// and a translation's frames are added on top of the external write's value
	static TheoryData<string, RevealingWrite, Subscription, RunEnding, string> BuildRows()
	{
		var rows = new TheoryData<string, RevealingWrite, Subscription, RunEnding, string>();

		foreach (var animation in MatrixAnimations.All.Where(animation => animation is not MatrixAnimation.Rotate && MatrixAnimations.GetKind(animation) is not AnimatedPropertyKind.Translation))
		{
			foreach (var revealingWrite in Enum.GetValues<RevealingWrite>())
			{
				foreach (var subscription in Enum.GetValues<Subscription>())
				{
					foreach (var runEnding in Enum.GetValues<RunEnding>())
					{
						foreach (var timing in Enum.GetValues<TickerTiming>())
						{
							rows.Add(animation.ToString(), revealingWrite, subscription, runEnding, timing.ToString());
						}
					}
				}
			}
		}

		return rows;
	}

	// The same writes without the run's: what the view shows when nothing animates it
	sealed class ShadowLabel
	{
		readonly BindableProperty property;

		public ShadowLabel(BindableProperty property)
		{
			this.property = property;
			View.PropertyChanged += (_, e) => LastNotifiedValue = e.PropertyName == property.PropertyName ? Value : LastNotifiedValue;
		}

		public Label View { get; } = new();

		public double Value => (double)View.GetValue(property);

		public double LastNotifiedValue { get; private set; }

		public void RecordTheValueAsTheLastPropertyChanged() => LastNotifiedValue = Value;
	}

	sealed class TriggerSwitch : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public bool IsOn
		{
			get;
			set
			{
				if (field == value)
				{
					return;
				}

				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOn)));
			}
		}
	}
}