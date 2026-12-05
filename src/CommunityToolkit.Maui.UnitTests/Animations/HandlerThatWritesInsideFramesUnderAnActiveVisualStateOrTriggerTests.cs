using System.ComponentModel;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// Limit L12: under an active VisualState or Trigger setter of the animated property, a handler's local nested write inside a frame removes the frame without a PropertyChanged and goes under the setter (M2, M3),
// so the view shows the setter's value while the last PropertyChanged, and a TwoWay source, keep the frame. The run still hands that value to the platform view (AnimationWriteContract.md L12)
public class HandlerThatWritesInsideFramesUnderAnActiveVisualStateOrTriggerTests : BaseAnimationTest
{
	const int frameOfTheStatesEntry = 3;
	const int frameOfTheCancellation = 7;
	const string triggerIsOn = "on";
	const string triggerIsOff = "off";

	public enum FrameHandler
	{
		SetsEveryValueAgain,
		ClampsFrames,
		RejectsFramesWithThePreviousValue,
		RoundsFramesThatLeaveTheGrid,
	}

	public enum StateUse
	{
		ActiveAtTheStart,
		EnteredBetweenFrames,
		EnteredInsideAFramesPropertyChanged,
		TriggerActiveAtTheStart,
	}

	public enum ValueUnderTheState
	{
		LocalValue,
		PlainTwoWayBinding,
	}

	public enum HandlerEnding
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
		TokenCancelledInsideAFramesPropertyChanged,
	}

	public static TheoryData<string, FrameHandler, StateUse, ValueUnderTheState, HandlerEnding, string> Rows { get; } = BuildRows();

	[Theory]
	[MemberData(nameof(Rows))]
	public void Animate_HandlerThatWritesALocalValueInsideFramesUnderAnActiveVisualStateOrTrigger_EndsAtTheSettersValueWithThePlatformViewInSync(string animationName, FrameHandler frameHandler, StateUse stateUse,
		ValueUnderTheState valueUnderTheState, HandlerEnding ending, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var view = rig.View;
		var stateValue = MatrixValues.GetEnteredStateValue(property);
		var source = SetUp(view, property, stateUse, valueUnderTheState);
		rig.RunPostedWork();

		var originalValue = rig.GetValue(property);
		var handler = new FrameHandlerLog(frameHandler, originalValue, property);
		var hasTheStateBeenEntered = stateUse is StateUse.ActiveAtTheStart or StateUse.TriggerActiveAtTheStart;
		using var cancellation = new CancellationTokenSource();

		// An app subscribes before it starts the animation, so its handlers run before the run's own
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName && stateUse is StateUse.EnteredInsideAFramesPropertyChanged && !hasTheStateBeenEntered && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheStatesEntry)
			{
				hasTheStateBeenEntered = true;
				VisualStateManager.GoToState(view, MatrixValues.StateEnteredByTheExternalWrite);
			}
		};

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			var value = rig.GetValue(property);

			if (handler.RecordAndGetNestedValue(value, hasTheStateBeenEntered) is double nestedWrite)
			{
				view.SetValue(property, nestedWrite);
			}

			if (ending is HandlerEnding.TokenCancelledInsideAFramesPropertyChanged && rig.IsFiringAFrame && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(view, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && view.GetTickingAnimationCount() is 0, () =>
		{
			if (runTask.IsCompleted)
			{
				return;
			}

			if (stateUse is StateUse.EnteredBetweenFrames && !hasTheStateBeenEntered && rig.FrameCount >= frameOfTheStatesEntry)
			{
				hasTheStateBeenEntered = true;
				VisualStateManager.GoToState(view, MatrixValues.StateEnteredByTheExternalWrite);
			}

			if (ending is HandlerEnding.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancellation && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		});
		rig.PumpQuietFrames();

		var lastNotifiedValueAtTheEnd = rig.GetLastNotifiedValue(property);
		var sourceAtTheEnd = source?.Value;
		var expectedStatus = ending is HandlerEnding.NaturalEnd ? TaskStatus.RanToCompletion : TaskStatus.Canceled;
		var description = FormattableString.Invariant($"{animation}, {frameHandler}, {stateUse}, {valueUnderTheState}, {ending}: original {originalValue}, state {stateValue}, {handler}, source {sourceAtTheEnd}, {rig.DescribeSync(property)}, {runTask.Status}");

		Assert.True(hasTheStateBeenEntered, "the state was never entered: " + description);
		Assert.True(handler.NestedWritesUnderTheState > 0, "the handler never wrote inside a frame under the state: " + description);
		Assert.Empty(rig.EscapedExceptions);
		Assert.Equal(expectedStatus, runTask.Status);
		Assert.True(rig.GetValue(property).Equals(stateValue), "the state keeps its value (P2-external-write): " + description);
		Assert.True(rig.GetPlatformValue(property).Equals(stateValue), "L12: the platform view shows the state's value: " + description);
		AssertTheLastPropertyChangedIsInSyncOrTheLastValueTheHandlerSet(lastNotifiedValueAtTheEnd, stateValue, handler, "at the end: " + description);

		if (sourceAtTheEnd is double sourceValue)
		{
			Assert.True(sourceValue.Equals(lastNotifiedValueAtTheEnd), "L12: the TwoWay source holds the last value a PropertyChanged showed: " + description);
		}

		view.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		rig.RunPostedWork();
		var afterALaterStyle = rig.DescribeSync(property);
		Assert.True(rig.GetValue(property).Equals(stateValue) && rig.GetPlatformValue(property).Equals(stateValue) && rig.GetLastNotifiedValue(property).Equals(lastNotifiedValueAtTheEnd),
			"L12 after a later Style, which ranks below the state: " + afterALaterStyle + "; " + description);

		LeaveTheSetter(view, stateUse);
		rig.RunPostedWork();

		// A value under the state equal to the state's own raises no PropertyChanged when the state is left, so the last PropertyChanged stays where L12 left it
		var hasLeavingTheStateChangedTheView = !rig.GetValue(property).Equals(stateValue);
		Assert.True(rig.IsInSync(property) || (!hasLeavingTheStateChangedTheView && rig.GetPlatformValue(property).Equals(stateValue) && rig.GetLastNotifiedValue(property).Equals(lastNotifiedValueAtTheEnd)),
			"P0-a after the state is left, or L12's shape when that changed nothing: " + rig.DescribeSync(property) + "; " + description);

		// .NET MAUI never hands a TwoWay source the value that leaving a VisualState shows (M9), with or without a run
		Assert.True(source?.Value.Equals(sourceAtTheEnd) ?? true, "the TwoWay source keeps its value when the state is left: " + description);
	}

	static void AssertTheLastPropertyChangedIsInSyncOrTheLastValueTheHandlerSet(double lastNotifiedValue, double stateValue, FrameHandlerLog handler, string description)
	{
		if (lastNotifiedValue.Equals(stateValue))
		{
			return;
		}

		Assert.True(handler.LastValueSeen.Equals(lastNotifiedValue) && handler.DidTheHandlerWriteForTheLastValueSeen,
			"L12: out of sync only at the last value the handler set under the state: " + description);
	}

	static void LeaveTheSetter(Label view, StateUse stateUse)
	{
		if (stateUse is StateUse.TriggerActiveAtTheStart)
		{
			view.Text = triggerIsOff;
		}
		else
		{
			VisualStateManager.GoToState(view, MatrixValues.NormalState);
		}
	}

	static PlainSource? SetUp(Label view, BindableProperty property, StateUse stateUse, ValueUnderTheState valueUnderTheState)
	{
		var localValue = MatrixValues.GetLocalStartValue(property);
		view.SetValue(property, localValue);
		PlainSource? source = null;

		if (valueUnderTheState is ValueUnderTheState.PlainTwoWayBinding)
		{
			source = new PlainSource { Value = localValue };
			view.SetBinding(property, new Binding(nameof(PlainSource.Value), BindingMode.TwoWay, source: source));
		}

		// A Trigger's setter ranks above a local value as a VisualState's does
		if (stateUse is StateUse.TriggerActiveAtTheStart)
		{
			view.Triggers.Add(new Trigger(typeof(Label)) { Property = Label.TextProperty, Value = triggerIsOn, Setters = { new Setter { Property = property, Value = MatrixValues.GetEnteredStateValue(property) } } });
			view.Text = triggerIsOn;

			return source;
		}

		var enteredState = new VisualState { Name = MatrixValues.StateEnteredByTheExternalWrite };
		enteredState.Setters.Add(new Setter { Property = property, Value = MatrixValues.GetEnteredStateValue(property) });
		VisualStateManager.SetVisualStateGroups(view, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, enteredState } }]);
		VisualStateManager.GoToState(view, stateUse is StateUse.ActiveAtTheStart ? MatrixValues.StateEnteredByTheExternalWrite : MatrixValues.NormalState);

		return source;
	}

	static TheoryData<string, FrameHandler, StateUse, ValueUnderTheState, HandlerEnding, string> BuildRows()
	{
		var rows = new TheoryData<string, FrameHandler, StateUse, ValueUnderTheState, HandlerEnding, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var frameHandler in Enum.GetValues<FrameHandler>())
			{
				foreach (var stateUse in Enum.GetValues<StateUse>())
				{
					foreach (var valueUnderTheState in Enum.GetValues<ValueUnderTheState>())
					{
						foreach (var ending in Enum.GetValues<HandlerEnding>())
						{
							foreach (var timing in Enum.GetValues<TickerTiming>())
							{
								rows.Add(animation.ToString(), frameHandler, stateUse, valueUnderTheState, ending, timing.ToString());
							}
						}
					}
				}
			}
		}

		return rows;
	}

	sealed class FrameHandlerLog(FrameHandler frameHandler, double originalValue, BindableProperty property)
	{
		readonly double distance = MatrixValues.GetDistanceAtWhichTheHandlerRejectsOrClamps(property);
		readonly double gridStep = MatrixValues.GetGridStep(property);
		readonly Queue<string> recentNestedWrites = new();
		double lastAcceptedValue = originalValue;

		public int NestedWritesUnderTheState { get; private set; }

		public double LastValueSeen { get; private set; } = double.NaN;

		public bool DidTheHandlerWriteForTheLastValueSeen { get; private set; }

		public double? RecordAndGetNestedValue(double value, bool isTheStateActive)
		{
			LastValueSeen = value;
			var nestedWrite = GetNestedValue(value);
			DidTheHandlerWriteForTheLastValueSeen = nestedWrite is not null;

			if (nestedWrite is not null && isTheStateActive)
			{
				NestedWritesUnderTheState++;
			}

			recentNestedWrites.Enqueue(FormattableString.Invariant($"{value}->{nestedWrite}"));

			if (recentNestedWrites.Count > 16)
			{
				recentNestedWrites.Dequeue();
			}

			return nestedWrite;
		}

		public override string ToString() =>
			FormattableString.Invariant($"nested writes under the state {NestedWritesUnderTheState}, last value the handler saw {LastValueSeen} (handler wrote {DidTheHandlerWriteForTheLastValueSeen}), recent nested writes {string.Join(" ", recentNestedWrites)}");

		double? GetNestedValue(double value)
		{
			switch (frameHandler)
			{
				case FrameHandler.SetsEveryValueAgain:
					return value;

				case FrameHandler.RoundsFramesThatLeaveTheGrid:
					var valueOnTheGrid = Math.Round(value / gridStep) * gridStep;
					return valueOnTheGrid == value ? null : valueOnTheGrid;

				default:
					if (Math.Abs(value - originalValue) <= distance)
					{
						lastAcceptedValue = value;
						return null;
					}

					return frameHandler is FrameHandler.RejectsFramesWithThePreviousValue ? lastAcceptedValue : originalValue + (Math.Sign(value - originalValue) * distance);
			}
		}
	}

	sealed class PlainSource : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public double Value
		{
			get;
			set
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}
}