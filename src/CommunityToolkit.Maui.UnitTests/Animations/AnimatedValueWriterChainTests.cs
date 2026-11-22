using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;
using MauiViewExtensions = Microsoft.Maui.Controls.ViewExtensions;

namespace CommunityToolkit.Maui.UnitTests.Animations;

public class AnimatedValueWriterChainTests : BaseAnimationTest
{
	const double appsValue = 0.45;
	const double laterSourceValue = 0.35;
	const double valueBeforeTheRun = 0.8;
	const double stateValue = 0.95;
	const int frameToActOn = 3;

	public static TheoryData<string, string, string, bool> ChainsOfTwoRuns { get; } = BuildChainsOfTwoRuns();

	public static TheoryData<string, string> AnimationsThatEndTheirRunsAtAnOriginalValue { get; } = new()
	{
		{ nameof(FadeAnimation), nameof(VisualElement.Opacity) },
		{ nameof(ScaleAnimation), nameof(VisualElement.Scale) },
		{ nameof(RotateAnimation), nameof(VisualElement.Rotation) },
		{ nameof(FlipHorizontalAnimation), nameof(VisualElement.RotationY) },
		{ nameof(FlipVerticalAnimation), nameof(VisualElement.RotationX) },
		{ nameof(TadaAnimation), nameof(VisualElement.Scale) },
	};

	public static TheoryData<string, string> ToAnimationsWithTheirAnimatedProperty { get; } = new()
	{
		{ nameof(FadeAnimation), nameof(VisualElement.Opacity) },
		{ nameof(ScaleAnimation), nameof(VisualElement.Scale) },
		{ nameof(RotateAnimation), nameof(VisualElement.Rotation) },
		{ nameof(FlipHorizontalAnimation), nameof(VisualElement.RotationY) },
		{ nameof(FlipVerticalAnimation), nameof(VisualElement.RotationX) },
	};

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(ChainsOfTwoRuns))]
	public Task Animate_AfterAnAppWriteInAnEarlierRunOfTheChain_RaisesPropertyChangedForEveryLaterChange(string firstAnimationName, string secondAnimationName, string propertyName, bool shouldWriteJustBeforeTheSecondRun) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, property);
		var lastNotifiedValue = (double)view.GetValue(property);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == propertyName ? (double)view.GetValue(property) : lastNotifiedValue;

		var firstRunTask = CreateAnimation(firstAnimationName).Animate(view, token);
		await WaitForFramesAsync(view, frameToActOn, token);
		view.SetValue(property, appsValue);

		if (!shouldWriteJustBeforeTheSecondRun)
		{
			await WaitForFramesAsync(view, 2, token);
		}

		var secondRunTask = CreateAnimation(secondAnimationName).Animate(view, token);
		await Task.WhenAll(firstRunTask, secondRunTask).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task AnimationBehavior_TriggeredTwiceWithAnAppWriteBetween_RaisesPropertyChangedForEveryLaterChange() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var lastNotifiedValue = view.Scale;
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == nameof(VisualElement.Scale) ? view.Scale : lastNotifiedValue;
		var behavior = new AnimationBehavior { AnimationType = new ScaleAnimation { Length = functionalTestLength } };
		view.Behaviors.Add(behavior);

		behavior.AnimateCommand.Execute(token);
		await WaitForFramesAsync(view, frameToActOn, token);
		view.Scale = appsValue;
		await WaitForFramesAsync(view, 2, token);
		behavior.AnimateCommand.Execute(token);

		while (view.AnimationIsRunning(nameof(MauiViewExtensions.ScaleToAsync)))
		{
			await WaitForTickerFramesAsync(view, 1, token);
		}

		await WaitForTickerFramesAsync(view, frameToActOn, token);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation))]
	[InlineData(nameof(HeartbeatAnimation))]
	public Task Animate_AfterAVisualStateWasEnteredInAnEarlierRunOfTheChain_KeepsShowingTheState(string secondAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = new Label();
		var pressedState = new VisualState { Name = "Pressed" };
		pressedState.Setters.Add(new Setter { Property = VisualElement.ScaleProperty, Value = stateValue });
		VisualStateManager.SetVisualStateGroups(view, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = "Normal" }, pressedState } }]);
		view.EnableAnimations();
		VisualStateManager.GoToState(view, "Normal").Should().BeTrue();
		view.Scale = valueBeforeTheRun;

		var firstRunTask = CreateAnimation(nameof(ScaleAnimation)).Animate(view, token);
		await WaitForFramesAsync(view, frameToActOn, token);
		VisualStateManager.GoToState(view, "Pressed");
		await WaitForFramesAsync(view, 2, token);
		var secondRunTask = CreateAnimation(secondAnimationName).Animate(view, token);
		await Task.WhenAll(firstRunTask, secondRunTask).WaitAsync(waitTimeout, token);

		view.Scale.Should().Be(stateValue);
	}, TestContext.Current.CancellationToken);

	[Fact]
	public void WriteFrame_WhenAPropertyChangedHandlerRejectsTheWriteByWritingTheLastAcceptedValueBack_LetsTheBindingFollowItsSource()
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var lastNotifiedValue = view.Scale;
		var lastAcceptedValue = view.Scale;
		var writer = new AnimatedValueWriter(view, VisualElement.ScaleProperty);
		view.PropertyChanged += (_, e) => RejectScaleAbove(view, e, ref lastAcceptedValue, ref lastNotifiedValue);

		foreach (var frameValue in new[] { 0.85, 0.88, 0.95, 1.0 })
		{
			writer.WriteFrame(frameValue);
		}

		writer.RestoreValue(valueBeforeTheRun);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task Animate_WhenAPropertyChangedHandlerRejectsFramesByWritingTheLastAcceptedValueBack_LetsTheBindingFollowItsSource() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var lastNotifiedValue = view.Scale;
		var lastAcceptedValue = view.Scale;
		view.PropertyChanged += (_, e) => RejectScaleAbove(view, e, ref lastAcceptedValue, ref lastNotifiedValue);

		await CreateAnimation(nameof(ScaleAnimation)).Animate(view, token).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsThatEndTheirRunsAtAnOriginalValue))]
	public Task Animate_WhenAnAppWriteIsFollowedByAThrowingPropertyChangedHandler_LeavesTheViewAtTheThrowingFramesValue(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var shouldThrow = false;
		var valueOfTheThrowingFrame = double.NaN;
		view.PropertyChanged += (_, e) =>
		{
			if (shouldThrow && e.PropertyName == propertyName)
			{
				shouldThrow = false;
				valueOfTheThrowingFrame = (double)view.GetValue(property);
				throw new InvalidOperationException("The handler of the throwing frame");
			}
		};

		var runTask = CreateAnimation(animationName).Animate(view, token);
		await WaitForFramesAsync(view, 2, token);
		view.SetValue(property, appsValue);
		await WaitForFramesAsync(view, 2, token);
		shouldThrow = true;
		var exception = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout, token));

		exception.Should().BeOfType<InvalidOperationException>();
		((double)view.GetValue(property)).Should().Be(valueOfTheThrowingFrame);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(ToAnimationsWithTheirAnimatedProperty))]
	public Task Animate_AfterARunWhosePropertyChangedHandlerThrewAfterAnAppWrite_LeavesTheViewAtTheThrowingFramesValue(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var shouldThrow = false;
		var valueOfTheThrowingFrame = double.NaN;
		view.PropertyChanged += (_, e) =>
		{
			if (shouldThrow && e.PropertyName == propertyName)
			{
				shouldThrow = false;
				valueOfTheThrowingFrame = (double)view.GetValue(property);
				throw new InvalidOperationException("The handler of the throwing frame");
			}
		};

		var failedRunTask = CreateAnimation(animationName).Animate(view, token);
		await WaitForFramesAsync(view, 2, token);
		view.SetValue(property, appsValue);
		await WaitForFramesAsync(view, 2, token);
		shouldThrow = true;
		var exception = await Record.ExceptionAsync(() => failedRunTask.WaitAsync(waitTimeout, token));
		await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);

		exception.Should().BeOfType<InvalidOperationException>();
		((double)view.GetValue(property)).Should().Be(valueOfTheThrowingFrame, ".NET MAUI leaves a property whose handler threw unable to change, so no later run may move it either");
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation))]
	[InlineData(nameof(HeartbeatAnimation))]
	[InlineData(nameof(TadaAnimation))]
	public Task Animate_StartedFromAPropertyChangedHandlerInsideAFrameOfARunningScaleAnimation_LetsTheBindingFollowItsSource(string secondAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		const double scaleThatStartsTheSecondRun = 0.84;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var lastNotifiedValue = view.Scale;
		Task? secondRunTask = null;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != nameof(VisualElement.Scale))
			{
				return;
			}

			lastNotifiedValue = view.Scale;

			if (secondRunTask is null && view.Scale > scaleThatStartsTheSecondRun)
			{
				secondRunTask = CreateAnimation(secondAnimationName).Animate(view, token);
			}
		};

		await CreateAnimation(nameof(ScaleAnimation)).Animate(view, token).WaitAsync(waitTimeout, token);
		Assert.NotNull(secondRunTask);
		await secondRunTask.WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
		view.Scale.Should().Be(laterSourceValue, "no writer but the two runs wrote the scale, so the binding must stay in charge");
	}, TestContext.Current.CancellationToken);

	// BindableObject drains the app's queued write ahead of the nested run's, so the chain must still see the app's write
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation), true)]
	[InlineData(nameof(HeartbeatAnimation), true)]
	[InlineData(nameof(TadaAnimation), true)]
	[InlineData(nameof(ScaleAnimation), false)]
	[InlineData(nameof(HeartbeatAnimation), false)]
	[InlineData(nameof(TadaAnimation), false)]
	public Task Animate_StartedFromAPropertyChangedHandlerThatAlsoWritesTheScale_KeepsTheScaleInSyncAfterASourceChange(string secondAnimationName, bool shouldWriteBeforeStartingTheRun) => RunOnSingleThreadAsync(async token =>
	{
		const double scaleThatStartsTheSecondRun = 0.84;
		const double appsValue = 0.45;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var lastNotifiedValue = view.Scale;
		Task? secondRunTask = null;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != nameof(VisualElement.Scale))
			{
				return;
			}

			lastNotifiedValue = view.Scale;

			if (secondRunTask is null && view.Scale > scaleThatStartsTheSecondRun)
			{
				if (shouldWriteBeforeStartingTheRun)
				{
					view.Scale = appsValue;
				}

				secondRunTask = CreateAnimation(secondAnimationName).Animate(view, token);

				if (!shouldWriteBeforeStartingTheRun)
				{
					view.Scale = appsValue;
				}
			}
		};

		await CreateAnimation(nameof(ScaleAnimation)).Animate(view, token).WaitAsync(waitTimeout, token);
		Assert.NotNull(secondRunTask);
		await secondRunTask.WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task Animate_CancelledFromAPropertyChangedHandlerThatWroteTheScaleFirst_KeepsTheScaleInSyncAfterASourceChange() => RunOnSingleThreadAsync(async token =>
	{
		const double scaleThatCancelsTheRun = 0.84;
		const double appsValue = 0.45;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var lastNotifiedValue = view.Scale;
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != nameof(VisualElement.Scale))
			{
				return;
			}

			lastNotifiedValue = view.Scale;

			if (!cancellation.IsCancellationRequested && view.Scale > scaleThatCancelsTheRun)
			{
				view.Scale = appsValue;
				cancellation.Cancel();
			}
		};

		await Record.ExceptionAsync(() => CreateAnimation(nameof(ScaleAnimation)).Animate(view, cancellation.Token).WaitAsync(waitTimeout, token));
		source.Value = laterSourceValue;

		view.Scale.Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
	}, TestContext.Current.CancellationToken);

	// The run joins the chain inside the restore write, so the chain's end is recorded before that write; after it, the app's later write would be forgotten
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ScaleAnimation_StartedFromTheRestoreOfACancelledTadaThenWrittenByTheAppAndInterrupted_RaisesPropertyChangedForEveryLaterChange() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalScale = view.Scale;
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var lastNotifiedValue = view.Scale;
		var shouldStartARunOnTheRestore = false;
		Task? runStartedOnTheRestoreTask = null;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != nameof(VisualElement.Scale))
			{
				return;
			}

			lastNotifiedValue = view.Scale;

			if (shouldStartARunOnTheRestore && view.Scale == originalScale)
			{
				shouldStartARunOnTheRestore = false;
				runStartedOnTheRestoreTask = new ScaleAnimation { Length = 2000 }.Animate(view, token);
			}
		};
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

		var tadaRunTask = new TadaAnimation { Length = 2000 }.Animate(view, cancellation.Token);
		await WaitForFramesAsync(view, 6, token);
		shouldStartARunOnTheRestore = true;
		cancellation.Cancel();
		await Record.ExceptionAsync(() => tadaRunTask.WaitAsync(waitTimeout, token));
		Assert.NotNull(runStartedOnTheRestoreTask);
		await WaitForFramesAsync(view, 3, token);
		view.Scale = appsValue;
		await WaitForFramesAsync(view, 3, token);
		var interruptingRunTask = new ScaleAnimation { Length = functionalTestLength }.Animate(view, token);
		await Task.WhenAll(interruptingRunTask, runStartedOnTheRestoreTask).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
	}, TestContext.Current.CancellationToken);

	static void RejectScaleAbove(VisualElement view, PropertyChangedEventArgs e, ref double lastAcceptedValue, ref double lastNotifiedValue)
	{
		const double highestAcceptedScale = 0.9;

		if (e.PropertyName != nameof(VisualElement.Scale))
		{
			return;
		}

		if (view.Scale > highestAcceptedScale)
		{
			view.Scale = lastAcceptedValue;
		}
		else
		{
			lastAcceptedValue = view.Scale;
		}

		lastNotifiedValue = view.Scale;
	}

	static TheoryData<string, string, string, bool> BuildChainsOfTwoRuns()
	{
		var chains = new TheoryData<string, string, string, bool>();
		(string First, string Second, string Property)[] pairs =
		[
			(nameof(FadeAnimation), nameof(FadeAnimation), nameof(VisualElement.Opacity)),
			(nameof(ScaleAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale)),
			(nameof(RotateAnimation), nameof(RotateAnimation), nameof(VisualElement.Rotation)),
			(nameof(FlipHorizontalAnimation), nameof(FlipHorizontalAnimation), nameof(VisualElement.RotationY)),
			(nameof(FlipVerticalAnimation), nameof(FlipVerticalAnimation), nameof(VisualElement.RotationX)),
			(nameof(ScaleAnimation), nameof(HeartbeatAnimation), nameof(VisualElement.Scale)),
			(nameof(ScaleAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale)),
		];

		foreach (var pair in pairs)
		{
			chains.Add(pair.First, pair.Second, pair.Property, false);
			chains.Add(pair.First, pair.Second, pair.Property, true);
		}

		return chains;
	}

	static BindableProperty GetAnimatableProperty(string propertyName) => animatableProperties.Single(animatable => animatable.Name == propertyName).Property;

	static BaseAnimation CreateAnimation(string animationName)
	{
		BaseAnimation animation = animationName switch
		{
			nameof(FadeAnimation) => new FadeAnimation(),
			nameof(ScaleAnimation) => new ScaleAnimation(),
			nameof(RotateAnimation) => new RotateAnimation(),
			nameof(FlipHorizontalAnimation) => new FlipHorizontalAnimation(),
			nameof(FlipVerticalAnimation) => new FlipVerticalAnimation(),
			nameof(HeartbeatAnimation) => new HeartbeatAnimation(),
			nameof(TadaAnimation) => new TadaAnimation(),
			_ => throw new ArgumentOutOfRangeException(nameof(animationName), animationName, null)
		};
		animation.Length = Math.Min(animation.Length, functionalTestLength);

		return animation;
	}

	static BindingSource BindOneWayAndGetSource(VisualElement view, BindableProperty property)
	{
		var source = new BindingSource { Value = (double)view.GetValue(property) };
		view.SetBinding(property, new Binding(nameof(BindingSource.Value), BindingMode.OneWay, source: source));

		return source;
	}

	sealed class BindingSource : INotifyPropertyChanged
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
