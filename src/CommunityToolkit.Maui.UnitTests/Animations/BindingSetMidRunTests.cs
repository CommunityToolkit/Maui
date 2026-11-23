using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// .NET MAUI's SetBinding, which a Style's or VisualState's setter whose value is a binding goes through too, keeps the frame the view shows under the binding (AnimationWriteContract.md L8)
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

	public static TheoryData<string, BindingMode, StepAfterTheEnd, string> AnimationsWithEveryBindingModeLaterStepAndTickerTiming { get; } = BuildAnimationsWithEveryBindingModeLaterStepAndTickerTiming();

	public static TheoryData<string, string> AnimationsWithEveryTickerTiming { get; } = BuildAnimationsWithEveryTickerTiming();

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
		var source = new MatrixBindingSource { Value = MatrixValues.GetOtherWritersValue(property, originalValue) };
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

	// The setter's binding ranks below the kept frame, so the run never sees it, and a later change of its source is stored under that frame
	[Theory]
	[MemberData(nameof(AnimationsWithEveryTickerTiming))]
	public void Animate_StyleWhoseSetterIsABindingAssignedMidRun_NeverShowsTheSettersValue(string animationName, string tickerTimingName)
	{
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		using var rig = new ManualFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), shouldStartFromLocalValues: false);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var originalValue = rig.GetValue(property);
		var settersSource = new MatrixBindingSource { Value = MatrixValues.GetOtherWritersValue(property, originalValue) };
		var frameKeptUnderTheBinding = double.NaN;

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0, () =>
		{
			if (double.IsNaN(frameKeptUnderTheBinding) && rig.FrameCount >= frameOfTheBinding)
			{
				frameKeptUnderTheBinding = rig.GetValue(property);
				rig.View.Style = new Style(typeof(Label)) { Setters = { new Setter { Property = property, Value = new Binding(nameof(MatrixBindingSource.Value), BindingMode.OneWay, source: settersSource) } } };
			}
		});
		rig.PumpQuietFrames();

		var descriptionAtTheEnd = FormattableString.Invariant($"{animation}, Style whose setter binds {settersSource.Value} assigned over the frame {frameKeptUnderTheBinding}: original {originalValue}, at the end {rig.DescribeSync(property)}");
		Assert.True(rig.GetValue(property) == originalValue, "the run never saw the setter, so it ends at its original value: " + descriptionAtTheEnd);
		Assert.True(rig.IsInSync(property), descriptionAtTheEnd);

		settersSource.Value = MatrixValues.GetLaterValue(property);
		rig.RunPostedWork();

		var description = FormattableString.Invariant($"{descriptionAtTheEnd}; after the setter's source changed to {settersSource.Value}: {rig.DescribeSync(property)}");
		Assert.True(rig.GetValue(property) == frameKeptUnderTheBinding, "the view shows the frame the binding kept under it: " + description);
		Assert.True(rig.GetPlatformValue(property) == originalValue && rig.GetLastNotifiedValue(property) == originalValue, "the change is stored without a PropertyChanged, so the platform view keeps the end value: " + description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);
	}

	// Leaving the state removes the setter's binding and shows the frame kept under it, which the run takes for another writer's value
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