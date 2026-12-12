using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// .NET MAUI's SetBinding, which a VisualState's or Trigger's setter whose value is a binding goes through too, keeps the frame the view shows under the binding, and so does a Style's on .NET MAUI 11.0.10 (AnimationWriteContract.md L8)
public class BindingSetMidRunTests : BaseAnimationTest
{
	const int frameOfTheBinding = 3;
	const int frameThatLeavesTheVisualState = 5;
	const string stateWithABindingSetter = "StateWithABindingSetter";

	public enum StepAfterTheEnd
	{
		StyleAssigned,
		ValueCleared,
	}

	public enum SetterOwner
	{
		VisualState,
		DataTrigger,
	}

	public static TheoryData<string, BindingMode, StepAfterTheEnd, string> AnimationsWithEveryBindingModeLaterStepAndTickerTiming { get; } = BuildAnimationsWithEveryBindingModeLaterStepAndTickerTiming();

	public static TheoryData<string, string> AnimationsWithEveryTickerTiming { get; } = BuildAnimationsWithEveryTickerTiming();

	public static TheoryData<string, bool, StepAfterTheEnd, string> AnimationsWithEveryStartLaterStepAndTickerTiming { get; } = BuildAnimationsWithEveryStartLaterStepAndTickerTiming();

	// The binding's value or the run's end write sits above the kept frame, so a later Style, which ranks below both, is stored under the frame without a PropertyChanged,
	// and a later ClearValue removes the value above it and shows it
	[Theory]
	[MemberData(nameof(AnimationsWithEveryBindingModeLaterStepAndTickerTiming))]
	public void Animate_BindingSetMidRunOverTheDefaultValue_KeepsTheFrameUnderTheBinding(string animationName, BindingMode bindingMode, StepAfterTheEnd laterStep, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var source = new MatrixBindingSource { Value = MatrixValues.GetExternalWritesValue(property, originalValue) };
		var bindingsValue = source.Value;
		var frameKeptUnderTheBinding = double.NaN;

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0, () =>
		{
			if (double.IsNaN(frameKeptUnderTheBinding) && rig.FrameCount >= frameOfTheBinding)
			{
				frameKeptUnderTheBinding = rig.GetValue(property);
				rig.View.SetBinding(property, new Binding(nameof(MatrixBindingSource.Value), bindingMode, source: source));
			}
		});
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var expectedEndValue = bindingMode is BindingMode.TwoWay ? bindingsValue : originalValue;
		var descriptionAtTheEnd = FormattableString.Invariant($"{animation}, {bindingMode} binding set mid-run over the frame {frameKeptUnderTheBinding}: original {originalValue}, at the end {rig.DescribeSync(property)}");
		Assert.True(endValue == expectedEndValue, "the run ends at the binding's value, or at the original value when the binding writes nothing to the view: " + descriptionAtTheEnd);
		Assert.True(rig.IsInSync(property), descriptionAtTheEnd);

		if (laterStep is StepAfterTheEnd.StyleAssigned)
		{
			rig.View.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		}
		else
		{
			rig.View.ClearValue(property);
		}

		rig.RunPostedWork();

		var description = FormattableString.Invariant($"{descriptionAtTheEnd}; after a later {laterStep}: {rig.DescribeSync(property)}");
		Assert.True(rig.GetValue(property) == frameKeptUnderTheBinding, "the view shows the frame the binding kept under it: " + description);

		if (laterStep is StepAfterTheEnd.StyleAssigned)
		{
			Assert.True(rig.GetPlatformValue(property) == endValue && rig.GetLastNotifiedValue(property) == endValue, "the Style is stored without a PropertyChanged, so the platform view keeps the end value: " + description);
		}
		else
		{
			Assert.True(rig.IsInSync(property), "the clear shows the frame with a PropertyChanged: " + description);
		}

		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// A Style's setter ranks below a binding's slot. .NET MAUI 11.0.10 still moved the run's frame into that slot, over the setter's value, so the run never saw the setter;
	// from 11.0.20 on (dotnet/maui#40327) the setter replaces the frame as a plain setter does, an external write (AnimationWriteContract.md L8)
	[Theory]
	[MemberData(nameof(AnimationsWithEveryTickerTiming))]
	public void Animate_StyleWhoseSetterIsABindingAssignedMidRun_EndsAtTheSettersValueUnlessMauiStoresItUnderTheFrame(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var settersValue = MatrixValues.GetExternalWritesValue(property, originalValue);
		var settersSource = new MatrixBindingSource { Value = settersValue };
		var frameShownWhenTheStyleWasAssigned = double.NaN;

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0, () =>
		{
			if (double.IsNaN(frameShownWhenTheStyleWasAssigned) && rig.FrameCount >= frameOfTheBinding)
			{
				frameShownWhenTheStyleWasAssigned = rig.GetValue(property);
				rig.View.Style = CreateStyleWhoseSetterBindsTo(property, settersSource);
			}
		});
		rig.PumpQuietFrames();

		Assert.NotEqual(settersValue, frameShownWhenTheStyleWasAssigned);
		var doesMauiStoreTheSetterUnderTheFrame = DoesMauiStoreAStyleSettersBindingUnderAHandlerValue(property, frameShownWhenTheStyleWasAssigned, settersValue);
		var descriptionAtTheEnd = FormattableString.Invariant($"{animation}, Style whose setter binds {settersValue} assigned over the frame {frameShownWhenTheStyleWasAssigned}, .NET MAUI stores the setter under the frame: {doesMauiStoreTheSetterUnderTheFrame}; original {originalValue}, at the end {rig.DescribeSync(property)}");

		if (doesMauiStoreTheSetterUnderTheFrame)
		{
			Assert.True(rig.GetValue(property) == originalValue, "the run never saw the setter, so it ends at its original value: " + descriptionAtTheEnd);
		}
		else
		{
			Assert.True(rig.GetValue(property) == settersValue, "the setter replaced the frame, an external write, so the run ends at the setter's value: " + descriptionAtTheEnd);
		}

		Assert.True(rig.IsInSync(property), descriptionAtTheEnd);

		var settersLaterValue = MatrixValues.GetLaterValue(property);
		settersSource.Value = settersLaterValue;
		rig.RunPostedWork();

		var description = FormattableString.Invariant($"{descriptionAtTheEnd}; after the setter's source changed to {settersLaterValue}: {rig.DescribeSync(property)}");

		if (doesMauiStoreTheSetterUnderTheFrame)
		{
			Assert.True(rig.GetValue(property) == frameShownWhenTheStyleWasAssigned, "the view shows the frame the binding kept under it: " + description);
			Assert.True(rig.GetPlatformValue(property) == originalValue && rig.GetLastNotifiedValue(property) == originalValue, "the change is stored without a PropertyChanged, so the platform view keeps the end value: " + description);
		}
		else
		{
			Assert.True(rig.GetValue(property) == settersLaterValue, "the setter's binding keeps following its source: " + description);
			Assert.True(rig.IsInSync(property), description);
		}

		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// Leaving the state removes the setter's binding and shows the frame kept under it, which the run takes for an external value
	[Theory]
	[MemberData(nameof(AnimationsWithEveryTickerTiming))]
	public void Animate_VisualStateWhoseSetterIsABindingEnteredAndLeftMidRun_EndsAtTheFrameKeptUnderTheBinding(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var state = new VisualState { Name = stateWithABindingSetter };
		state.Setters.Add(new Setter { Property = property, Value = new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: new MatrixBindingSource { Value = MatrixValues.GetEnteredStateValue(property) }) });
		VisualStateManager.SetVisualStateGroups(rig.View, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, state } }]);
		VisualStateManager.GoToState(rig.View, MatrixValues.NormalState);
		var frameKeptUnderTheBinding = double.NaN;
		var hasLeftTheState = false;

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0, () =>
		{
			if (double.IsNaN(frameKeptUnderTheBinding) && rig.FrameCount >= frameOfTheBinding)
			{
				frameKeptUnderTheBinding = rig.GetValue(property);
				VisualStateManager.GoToState(rig.View, stateWithABindingSetter);
			}
			else if (!hasLeftTheState && rig.FrameCount >= frameThatLeavesTheVisualState)
			{
				hasLeftTheState = true;
				VisualStateManager.GoToState(rig.View, MatrixValues.NormalState);
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, VisualState whose setter is a binding entered over the frame {frameKeptUnderTheBinding} and left: original {originalValue}, at the end {rig.DescribeSync(property)}");
		Assert.True(hasLeftTheState, description);
		Assert.True(rig.GetValue(property) == frameKeptUnderTheBinding, "the run ends at the frame the binding kept under it: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// A DataTrigger's setter is applied by Setter.Apply through SetBinding too, so it behaves as the VisualState's does (limit L8)
	[Theory]
	[MemberData(nameof(AnimationsWithEveryTickerTiming))]
	public void Animate_DataTriggerWhoseSetterIsABindingEnteredAndLeftMidRun_EndsAtTheFrameKeptUnderTheBinding(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		AddTheDataTriggerWithABindingSetter(rig, property, "on");
		var frameKeptUnderTheBinding = double.NaN;
		var hasLeftTheTrigger = false;

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0, () =>
		{
			if (double.IsNaN(frameKeptUnderTheBinding) && rig.FrameCount >= frameOfTheBinding)
			{
				frameKeptUnderTheBinding = rig.GetValue(property);
				rig.View.StyleId = "on";
			}
			else if (!hasLeftTheTrigger && rig.FrameCount >= frameThatLeavesTheVisualState)
			{
				hasLeftTheTrigger = true;
				rig.View.StyleId = string.Empty;
			}
		});
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}, DataTrigger whose setter is a binding entered over the frame {frameKeptUnderTheBinding} and left: original {originalValue}, at the end {rig.DescribeSync(property)}");
		Assert.True(hasLeftTheTrigger, description);
		Assert.True(rig.GetValue(property) == frameKeptUnderTheBinding, "the run ends at the frame the binding kept under it: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// Entered during the run and left after its end, a trigger's setter and a VisualState's end at the same values, also under a later Style or ClearValue
	[Theory]
	[MemberData(nameof(AnimationsWithEveryStartLaterStepAndTickerTiming))]
	public void Animate_DataTriggerWhoseSetterIsABindingEnteredMidRunAndLeftAfterTheEnd_EndsLikeAVisualStateDoes(string animationName, bool shouldStartFromLocalValues, StepAfterTheEnd laterStep, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);

		var withTheVisualState = RunWithASetterThatIsABinding(animation, timing, shouldStartFromLocalValues, laterStep, SetterOwner.VisualState);
		var withTheDataTrigger = RunWithASetterThatIsABinding(animation, timing, shouldStartFromLocalValues, laterStep, SetterOwner.DataTrigger);

		Assert.Equal(withTheVisualState, withTheDataTrigger);
	}

	static string RunWithASetterThatIsABinding(MatrixAnimation animation, TickerTiming timing, bool shouldStartFromLocalValues, StepAfterTheEnd laterStep, SetterOwner owner)
	{
		using var rig = new ManualFrameRig(timing, shouldStartFromLocalValues);
		var property = MatrixAnimations.GetPrimaryProperty(animation);

		if (owner is SetterOwner.VisualState)
		{
			var state = new VisualState { Name = stateWithABindingSetter };
			state.Setters.Add(new Setter { Property = property, Value = new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: new MatrixBindingSource { Value = MatrixValues.GetEnteredStateValue(property) }) });
			VisualStateManager.SetVisualStateGroups(rig.View, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = MatrixValues.NormalState }, state } }]);
			VisualStateManager.GoToState(rig.View, MatrixValues.NormalState);
		}
		else
		{
			AddTheDataTriggerWithABindingSetter(rig, property, "on");
		}

		var hasEntered = false;
		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0, () =>
		{
			if (!hasEntered && rig.FrameCount >= frameOfTheBinding)
			{
				hasEntered = true;
				EnterOrLeave(rig, owner, isEntering: true);
			}
		});
		rig.PumpQuietFrames();
		var valueAtTheEnd = rig.GetValue(property);
		var platformValueAtTheEnd = rig.GetPlatformValue(property);

		EnterOrLeave(rig, owner, isEntering: false);
		rig.RunPostedWork();
		var valueAfterLeaving = rig.GetValue(property);

		if (laterStep is StepAfterTheEnd.StyleAssigned)
		{
			rig.View.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = MatrixValues.GetLaterStyleValue(property) } } };
		}
		else
		{
			rig.View.ClearValue(property);
		}

		rig.RunPostedWork();

		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);

		return FormattableString.Invariant($"{animation} at the end {valueAtTheEnd} (platform {platformValueAtTheEnd}), after leaving {valueAfterLeaving}, after the later step {rig.GetValue(property)} (platform {rig.GetPlatformValue(property)})");
	}

	static void EnterOrLeave(ManualFrameRig rig, SetterOwner owner, bool isEntering)
	{
		if (owner is SetterOwner.VisualState)
		{
			VisualStateManager.GoToState(rig.View, isEntering ? stateWithABindingSetter : MatrixValues.NormalState);
		}
		else
		{
			rig.View.StyleId = isEntering ? "on" : string.Empty;
		}
	}

	static void AddTheDataTriggerWithABindingSetter(ManualFrameRig rig, BindableProperty property, string valueWhenOn)
	{
		var dataTrigger = new DataTrigger(typeof(Label)) { Binding = new Binding(nameof(VisualElement.StyleId), source: RelativeBindingSource.Self), Value = valueWhenOn };
		dataTrigger.Setters.Add(new Setter { Property = property, Value = new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: new MatrixBindingSource { Value = MatrixValues.GetEnteredStateValue(property) }) });
		rig.View.Triggers.Add(dataTrigger);
	}

	// Asks .NET MAUI itself, on a view that no run writes, rather than reading its version: a servicing release changed this (dotnet/maui#40327, 11.0.20)
	static bool DoesMauiStoreAStyleSettersBindingUnderAHandlerValue(BindableProperty property, double handlerValue, double settersValue)
	{
		var viewWithoutARun = new Label();
		viewWithoutARun.SetValueFromRenderer(property, handlerValue);
		viewWithoutARun.Style = CreateStyleWhoseSetterBindsTo(property, new MatrixBindingSource { Value = settersValue });

		var shownValue = (double)viewWithoutARun.GetValue(property);
		Assert.True(shownValue == handlerValue || shownValue == settersValue, FormattableString.Invariant($".NET MAUI shows neither the handler value {handlerValue} nor the setter's value {settersValue}, but {shownValue}"));

		return shownValue == handlerValue;
	}

	static Style CreateStyleWhoseSetterBindsTo(BindableProperty property, MatrixBindingSource source) =>
		new(typeof(Label)) { Setters = { new Setter { Property = property, Value = new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: source) } } };

	static TheoryData<string, bool, StepAfterTheEnd, string> BuildAnimationsWithEveryStartLaterStepAndTickerTiming()
	{
		var rows = new TheoryData<string, bool, StepAfterTheEnd, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var shouldStartFromLocalValues in new[] { false, true })
			{
				foreach (var laterStep in Enum.GetValues<StepAfterTheEnd>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), shouldStartFromLocalValues, laterStep, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, BindingMode, StepAfterTheEnd, string> BuildAnimationsWithEveryBindingModeLaterStepAndTickerTiming()
	{
		var rows = new TheoryData<string, BindingMode, StepAfterTheEnd, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var bindingMode in new[] { BindingMode.TwoWay, BindingMode.OneWayToSource })
			{
				foreach (var laterStep in Enum.GetValues<StepAfterTheEnd>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), bindingMode, laterStep, timing.ToString());
					}
				}
			}
		}

		return rows;
	}

	static TheoryData<string, string> BuildAnimationsWithEveryTickerTiming()
	{
		var rows = new TheoryData<string, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var timing in Enum.GetValues<TickerTiming>())
			{
				rows.Add(animation.ToString(), timing.ToString());
			}
		}

		return rows;
	}
}