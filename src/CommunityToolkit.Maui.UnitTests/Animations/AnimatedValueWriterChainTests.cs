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
	const double appsValueBesideASourceChange = 0.6;
	const double laterSourceValue = 0.35;
	const double valueBeforeTheRun = 0.8;
	const double stateValue = 0.95;
	const int frameToActOn = 3;
	const string tickerKeeperHandle = "CommunityToolkit.Maui.UnitTests.TickerKeeper";

	static readonly (string Animation, string Property)[] animationsWithAnAnimatedProperty =
	[
		(nameof(FadeAnimation), nameof(VisualElement.Opacity)),
		(nameof(ScaleAnimation), nameof(VisualElement.Scale)),
		(nameof(RotateAnimation), nameof(VisualElement.Rotation)),
		(nameof(FlipHorizontalAnimation), nameof(VisualElement.RotationY)),
		(nameof(FlipVerticalAnimation), nameof(VisualElement.RotationX)),
		(nameof(TadaAnimation), nameof(VisualElement.Scale)),
		(nameof(HeartbeatAnimation), nameof(VisualElement.Scale)),
		(nameof(RubberBandAnimation), nameof(VisualElement.ScaleX)),
		(nameof(SwingAnimation), nameof(VisualElement.Rotation)),
		(nameof(BounceAnimation), nameof(VisualElement.TranslationY)),
		(nameof(ShakeAnimation), nameof(VisualElement.TranslationX)),
		(nameof(WobbleAnimation), nameof(VisualElement.TranslationX)),
	];

	public enum HandlerStepOrder
	{
		ChangeSourceThenWritePropertyThenStartOrCancelRun,
		WritePropertyThenChangeSourceThenStartOrCancelRun,
		ChangeSourceThenStartOrCancelRunThenWriteProperty,
	}

	public enum WriteBetweenFrames
	{
		AppWritesALocalValue,
		AppChangesTheTwoWayBindingsSource,
	}

	public enum TwoWayBindingStartedMidRun
	{
		BySetBinding,
		ByGivingItsBindingContext,
	}

	public enum EndOfTheRun
	{
		NaturalEnd,
		TokenCancelledBetweenFrames,
	}

	public static TheoryData<string, string, string, bool> ChainsOfTwoRuns { get; } = BuildChainsOfTwoRuns();

	public static TheoryData<string, string, bool, bool> AnimationsAndWhetherToCancelTheRunAndToKeepTheTickerRunning { get; } = BuildAnimationsAndWhetherToCancelTheRunAndToKeepTheTickerRunning();

	public static TheoryData<string, string, bool, bool, bool> AnimationsAndWhetherToCancelTheRunToKeepTheTickerRunningAndForTheSourceToIgnoreAnEqualValue { get; } = BuildAnimationsAndWhetherToCancelTheRunToKeepTheTickerRunningAndForTheSourceToIgnoreAnEqualValue();

	public static TheoryData<string, string, HandlerStepOrder, bool, bool> AnimationsWithEveryHandlerStepOrder { get; } = BuildAnimationsWithEveryHandlerStepOrder();

	public static TheoryData<string, string, WriteBetweenFrames, bool> NonTranslationAnimationsWithEveryWriteBetweenFramesAndWhetherTheSourceIgnoresAnEqualValue { get; } = BuildNonTranslationAnimationsWithEveryWriteBetweenFramesAndWhetherTheSourceIgnoresAnEqualValue();

	public static TheoryData<string, string, bool> AnimationsWithAnAnimatedPropertyAndWhetherToKeepTheTickerRunning { get; } = BuildAnimationsWithAnAnimatedPropertyAndWhetherToKeepTheTickerRunning();

	public static TheoryData<string, string> AnimationsWithAnAnimatedProperty { get; } = new(animationsWithAnAnimatedProperty);

	public static TheoryData<string, string, TwoWayBindingStartedMidRun> AnimationsWithEveryWayATwoWayBindingStartsMidRun { get; } = BuildAnimationsWithEveryWayATwoWayBindingStartsMidRun();

	public static TheoryData<string, TwoWayBindingStartedMidRun, EndOfTheRun, string> AnimationsWithEveryWayATwoWayBindingStartsMidRunEveryEndAndTickerTiming { get; } = BuildAnimationsWithEveryWayATwoWayBindingStartsMidRunEveryEndAndTickerTiming();

	public static TheoryData<string, string> AnimationsWithEveryTickerTiming { get; } = BuildAnimationsWithEveryTickerTiming();

	// RotateAnimation's final frame turns the view by its full Rotation, so its end write changes the value again
	public static TheoryData<string, string> AnimationsWhoseFinalFrameWritesTheOriginalValue { get; } = new(animationsWithAnAnimatedProperty.Where(animated => animated.Animation is not nameof(RotateAnimation)));

	public static TheoryData<string, string> AnimationsThatEndTheirRunsAtAnOriginalValue { get; } = new()
	{
		{ nameof(FadeAnimation), nameof(VisualElement.Opacity) },
		{ nameof(ScaleAnimation), nameof(VisualElement.Scale) },
		{ nameof(RotateAnimation), nameof(VisualElement.Rotation) },
		{ nameof(FlipHorizontalAnimation), nameof(VisualElement.RotationY) },
		{ nameof(FlipVerticalAnimation), nameof(VisualElement.RotationX) },
		{ nameof(TadaAnimation), nameof(VisualElement.Scale) },
	};

	public static TheoryData<string, string> FadeScaleOrRotateAnimationsWithTheirAnimatedProperty { get; } = new()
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
		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.ScaleProperty);
		tracker.StartAnimationAndGetOriginalValue(view.Scale);
		view.PropertyChanged += (_, e) => RejectScaleAbove(view, e, ref lastAcceptedValue, ref lastNotifiedValue);

		foreach (var frameValue in new[] { 0.85, 0.88, 0.95, 1.0 })
		{
			tracker.Writer.WriteFrame(frameValue);
		}

		tracker.TryReturnToUnderlyingValue();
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
	[MemberData(nameof(FadeScaleOrRotateAnimationsWithTheirAnimatedProperty))]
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
		view.Scale.Should().Be(laterSourceValue, "nothing but the two runs wrote the scale, so the binding must keep following its source");
	}, TestContext.Current.CancellationToken);

	// BindableObject drains the app's queued write ahead of the nested run's, so the chain must still see the app's write
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), true, false)]
	[InlineData(nameof(ScaleAnimation), nameof(HeartbeatAnimation), nameof(VisualElement.Scale), true, false)]
	[InlineData(nameof(ScaleAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale), true, false)]
	[InlineData(nameof(ScaleAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), false, false)]
	[InlineData(nameof(ScaleAnimation), nameof(HeartbeatAnimation), nameof(VisualElement.Scale), false, false)]
	[InlineData(nameof(ScaleAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale), false, false)]
	[InlineData(nameof(TadaAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale), true, false)]
	[InlineData(nameof(HeartbeatAnimation), nameof(HeartbeatAnimation), nameof(VisualElement.Scale), true, false)]
	[InlineData(nameof(TadaAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), true, false)]
	[InlineData(nameof(HeartbeatAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), true, false)]
	[InlineData(nameof(TadaAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale), false, false)]
	[InlineData(nameof(HeartbeatAnimation), nameof(HeartbeatAnimation), nameof(VisualElement.Scale), false, false)]
	[InlineData(nameof(TadaAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), false, false)]
	[InlineData(nameof(BounceAnimation), nameof(BounceAnimation), nameof(VisualElement.TranslationY), true, false)]
	[InlineData(nameof(BounceAnimation), nameof(BounceAnimation), nameof(VisualElement.TranslationY), false, false)]
	[InlineData(nameof(ShakeAnimation), nameof(ShakeAnimation), nameof(VisualElement.TranslationX), true, false)]
	[InlineData(nameof(ShakeAnimation), nameof(ShakeAnimation), nameof(VisualElement.TranslationX), false, false)]
	[InlineData(nameof(TadaAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale), true, true)]
	[InlineData(nameof(HeartbeatAnimation), nameof(HeartbeatAnimation), nameof(VisualElement.Scale), true, true)]
	[InlineData(nameof(RubberBandAnimation), nameof(RubberBandAnimation), nameof(VisualElement.ScaleX), true, true)]
	[InlineData(nameof(SwingAnimation), nameof(SwingAnimation), nameof(VisualElement.Rotation), true, true)]
	[InlineData(nameof(TadaAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), true, true)]
	[InlineData(nameof(ScaleAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), true, true)]
	[InlineData(nameof(ScaleAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale), true, true)]
	[InlineData(nameof(FadeAnimation), nameof(FadeAnimation), nameof(VisualElement.Opacity), true, true)]
	[InlineData(nameof(BounceAnimation), nameof(BounceAnimation), nameof(VisualElement.TranslationY), true, true)]
	[InlineData(nameof(ShakeAnimation), nameof(ShakeAnimation), nameof(VisualElement.TranslationX), true, true)]
	[InlineData(nameof(TadaAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale), false, true)]
	[InlineData(nameof(HeartbeatAnimation), nameof(HeartbeatAnimation), nameof(VisualElement.Scale), false, true)]
	[InlineData(nameof(BounceAnimation), nameof(BounceAnimation), nameof(VisualElement.TranslationY), false, true)]
	[InlineData(nameof(WobbleAnimation), nameof(WobbleAnimation), nameof(VisualElement.TranslationX), true, true)]
	[InlineData(nameof(WobbleAnimation), nameof(WobbleAnimation), nameof(VisualElement.TranslationX), false, true)]
	public Task Animate_StartedFromAPropertyChangedHandlerThatAlsoWritesTheProperty_KeepsThePropertyInSyncAfterASourceChange(string firstAnimationName, string secondAnimationName, string propertyName, bool shouldWriteBeforeStartingTheRun, bool shouldKeepTheTickerRunning) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var appsWrittenValue = GetValueThatStartsAndOutlastsARun(propertyName, originalValue);
		var source = BindOneWayAndGetSource(view, property);
		var lastNotifiedValue = originalValue;
		var firstRunsFirstFrameValue = double.NaN;
		var secondRunsFirstFrameValue = double.NaN;
		var isWaitingForTheSecondRunsFirstFrame = false;
		Task? secondRunTask = null;

		if (shouldKeepTheTickerRunning)
		{
			KeepTheTickerRunning(view);
		}

		using var frameObservation = view.ObserveAnimationFrames(_ => isWaitingForTheSecondRunsFirstFrame = secondRunTask is not null && double.IsNaN(secondRunsFirstFrameValue));

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			if (double.IsNaN(firstRunsFirstFrameValue))
			{
				firstRunsFirstFrameValue = lastNotifiedValue;
			}

			if (isWaitingForTheSecondRunsFirstFrame)
			{
				isWaitingForTheSecondRunsFirstFrame = false;
				secondRunsFirstFrameValue = lastNotifiedValue;
			}

			if (secondRunTask is null && Math.Abs(lastNotifiedValue - originalValue) > GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				if (shouldWriteBeforeStartingTheRun)
				{
					view.SetValue(property, appsWrittenValue);
				}

				secondRunTask = CreateAnimation(secondAnimationName).Animate(view, token);

				if (!shouldWriteBeforeStartingTheRun)
				{
					view.SetValue(property, appsWrittenValue);
				}
			}
		};

		await CreateAnimation(firstAnimationName).Animate(view, token).WaitAsync(waitTimeout, token);
		Assert.NotNull(secondRunTask);
		await secondRunTask.WaitAsync(waitTimeout, token);
		view.AbortAnimation(tickerKeeperHandle);
		source.Value = GetValueTheSourceChangesTo(propertyName);

		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
		((double)view.GetValue(property)).Should().Be(appsWrittenValue, "a run during which an external write landed ends at that write's value, and the app's local write outranks the binding");

		// Without the kept ticker the second run's first frame plays inside the first run's write, before the app's write lands
		if (IsTranslation(propertyName) && shouldKeepTheTickerRunning)
		{
			(secondRunsFirstFrameValue - firstRunsFirstFrameValue).Should().BeApproximately(appsWrittenValue - originalValue, precision, "the second run's first frame must add its offsets to the app's value, as the first run's first frame added its offsets to the original value");
		}
	}, TestContext.Current.CancellationToken);

	// The cancelled run restores the value it adds its offsets to, which must be the app's value and not the restore that BindableObject drained over it
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(BounceAnimation), nameof(VisualElement.TranslationY))]
	[InlineData(nameof(ShakeAnimation), nameof(VisualElement.TranslationX))]
	[InlineData(nameof(WobbleAnimation), nameof(VisualElement.TranslationX))]
	public Task Animate_StartedFromAPropertyChangedHandlerThatAlsoWroteTheTranslationAndCancelledInsideItsFirstFrame_KeepsTheAppsValueInSyncAfterASourceChange(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var appsWrittenValue = GetValueThatStartsAndOutlastsARun(propertyName, originalValue);
		var source = BindOneWayAndGetSource(view, property);
		var lastNotifiedValue = originalValue;
		var isWaitingForTheSecondRunsFirstFrame = false;
		Task? secondRunTask = null;
		using var secondRunCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
		KeepTheTickerRunning(view);

		using var frameObservation = view.ObserveAnimationFrames(_ => isWaitingForTheSecondRunsFirstFrame = secondRunTask is not null && !secondRunCancellation.IsCancellationRequested);

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			if (isWaitingForTheSecondRunsFirstFrame)
			{
				isWaitingForTheSecondRunsFirstFrame = false;
				secondRunCancellation.Cancel();
			}
			else if (secondRunTask is null && Math.Abs(lastNotifiedValue - originalValue) > GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				view.SetValue(property, appsWrittenValue);
				secondRunTask = CreateAnimation(animationName).Animate(view, secondRunCancellation.Token);
			}
		};

		await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		Assert.NotNull(secondRunTask);
		var secondRunException = await Record.ExceptionAsync(() => secondRunTask.WaitAsync(waitTimeout, token));
		view.AbortAnimation(tickerKeeperHandle);
		source.Value = GetValueTheSourceChangesTo(propertyName);

		secondRunException.Should().BeAssignableTo<OperationCanceledException>();
		secondRunTask.IsCanceled.Should().BeTrue();
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
		((double)view.GetValue(property)).Should().Be(appsWrittenValue, "a translation during whose run an external write landed ends at that write's value");
	}, TestContext.Current.CancellationToken);

	// The app's value that BindableObject drained in the first run's write is older than a value the app writes while the second run plays
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(BounceAnimation), nameof(VisualElement.TranslationY), false)]
	[InlineData(nameof(ShakeAnimation), nameof(VisualElement.TranslationX), false)]
	[InlineData(nameof(WobbleAnimation), nameof(VisualElement.TranslationX), false)]
	[InlineData(nameof(BounceAnimation), nameof(VisualElement.TranslationY), true)]
	[InlineData(nameof(ShakeAnimation), nameof(VisualElement.TranslationX), true)]
	[InlineData(nameof(WobbleAnimation), nameof(VisualElement.TranslationX), true)]
	public Task Animate_StartedFromAPropertyChangedHandlerThatAlsoWroteTheTranslationThenWrittenByTheAppAgain_EndsInSyncAtTheAppsLaterValue(string animationName, string propertyName, bool shouldKeepTheTickerRunning) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var appsWrittenValue = GetValueThatStartsAndOutlastsARun(propertyName, originalValue);
		var appsLaterValue = originalValue + 30.0;
		var source = BindOneWayAndGetSource(view, property);
		var lastNotifiedValue = originalValue;
		var isWaitingForTheSecondRunsFirstWriteAfterTheFirstRun = false;
		var hasTheSecondRunWritten = false;
		var hasTheAppWrittenAgain = false;
		Task? secondRunTask = null;

		if (shouldKeepTheTickerRunning)
		{
			KeepTheTickerRunning(view);
		}

		using var frameObservation = view.ObserveAnimationFrames(_ =>
		{
			if (hasTheSecondRunWritten && !hasTheAppWrittenAgain)
			{
				hasTheAppWrittenAgain = true;
				view.SetValue(property, appsLaterValue);
			}

			isWaitingForTheSecondRunsFirstWriteAfterTheFirstRun = secondRunTask is not null && !hasTheSecondRunWritten;
		});

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			if (isWaitingForTheSecondRunsFirstWriteAfterTheFirstRun)
			{
				isWaitingForTheSecondRunsFirstWriteAfterTheFirstRun = false;
				hasTheSecondRunWritten = true;
			}
			else if (secondRunTask is null && Math.Abs(lastNotifiedValue - originalValue) > GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				view.SetValue(property, appsWrittenValue);
				secondRunTask = CreateAnimation(animationName).Animate(view, token);
			}
		};

		await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		Assert.NotNull(secondRunTask);
		await secondRunTask.WaitAsync(waitTimeout, token);
		view.AbortAnimation(tickerKeeperHandle);
		source.Value = GetValueTheSourceChangesTo(propertyName);

		hasTheAppWrittenAgain.Should().BeTrue();
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
		((double)view.GetValue(property)).Should().Be(appsLaterValue, "a translation ends at the value the last external write wrote during the run");
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), false)]
	[InlineData(nameof(TadaAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale), false)]
	[InlineData(nameof(HeartbeatAnimation), nameof(HeartbeatAnimation), nameof(VisualElement.Scale), false)]
	[InlineData(nameof(TadaAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), false)]
	[InlineData(nameof(BounceAnimation), nameof(BounceAnimation), nameof(VisualElement.TranslationY), false)]
	[InlineData(nameof(ShakeAnimation), nameof(ShakeAnimation), nameof(VisualElement.TranslationX), false)]
	[InlineData(nameof(TadaAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale), true)]
	[InlineData(nameof(HeartbeatAnimation), nameof(HeartbeatAnimation), nameof(VisualElement.Scale), true)]
	[InlineData(nameof(TadaAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), true)]
	[InlineData(nameof(ScaleAnimation), nameof(TadaAnimation), nameof(VisualElement.Scale), true)]
	[InlineData(nameof(ScaleAnimation), nameof(ScaleAnimation), nameof(VisualElement.Scale), true)]
	[InlineData(nameof(SwingAnimation), nameof(SwingAnimation), nameof(VisualElement.Rotation), true)]
	[InlineData(nameof(BounceAnimation), nameof(BounceAnimation), nameof(VisualElement.TranslationY), true)]
	[InlineData(nameof(ShakeAnimation), nameof(ShakeAnimation), nameof(VisualElement.TranslationX), true)]
	[InlineData(nameof(WobbleAnimation), nameof(WobbleAnimation), nameof(VisualElement.TranslationX), true)]
	public Task Animate_StartedFromAPropertyChangedHandlerWithoutAnAppWrite_LetsTheBindingKeepFollowingItsSource(string firstAnimationName, string secondAnimationName, string propertyName, bool shouldKeepTheTickerRunning) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var source = BindOneWayAndGetSource(view, property);
		var lastNotifiedValue = originalValue;
		Task? secondRunTask = null;

		if (shouldKeepTheTickerRunning)
		{
			KeepTheTickerRunning(view);
		}

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			if (secondRunTask is null && Math.Abs(lastNotifiedValue - originalValue) > GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				secondRunTask = CreateAnimation(secondAnimationName).Animate(view, token);
			}
		};

		await CreateAnimation(firstAnimationName).Animate(view, token).WaitAsync(waitTimeout, token);
		Assert.NotNull(secondRunTask);
		await secondRunTask.WaitAsync(waitTimeout, token);
		view.AbortAnimation(tickerKeeperHandle);
		var laterSourceValueOfTheProperty = GetValueTheSourceChangesTo(propertyName);
		source.Value = laterSourceValueOfTheProperty;

		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
		((double)view.GetValue(property)).Should().Be(laterSourceValueOfTheProperty, "nothing but the two runs wrote the property, so the binding must keep following its source");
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

	// A run cancelled inside its own write settles only after the handler's write landed, so it ends at that local value
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsWithAnAnimatedPropertyAndWhetherToKeepTheTickerRunning))]
	public Task Animate_TokenCancelledFromAPropertyChangedHandlerThatAlsoWroteTheProperty_KeepsThePropertyInSyncAfterASourceChange(string animationName, string propertyName, bool shouldKeepTheTickerRunning) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var appsWrittenValue = GetValueThatStartsAndOutlastsARun(propertyName, originalValue);
		var source = BindOneWayAndGetSource(view, property);
		var lastNotifiedValue = originalValue;
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

		if (shouldKeepTheTickerRunning)
		{
			KeepTheTickerRunning(view);
		}

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			if (!cancellation.IsCancellationRequested && Math.Abs(lastNotifiedValue - originalValue) > GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				view.SetValue(property, appsWrittenValue);
				cancellation.Cancel();
			}
		};

		var runTask = CreateAnimation(animationName).Animate(view, cancellation.Token);
		var runException = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout, token));
		view.AbortAnimation(tickerKeeperHandle);
		source.Value = GetValueTheSourceChangesTo(propertyName);

		runException.Should().BeAssignableTo<OperationCanceledException>();
		runTask.IsCanceled.Should().BeTrue();
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
		((double)view.GetValue(property)).Should().Be(appsWrittenValue, "a run during which an external write landed ends at that write's value");
	}, TestContext.Current.CancellationToken);

	// The run's end must wait for the binding's write to land, or it would overwrite the binding's value
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsWithAnAnimatedPropertyAndWhetherToKeepTheTickerRunning))]
	public Task Animate_TokenCancelledInsideThePropertyChangedOfABindingsWrite_EndsInSyncAfterALaterSourceChange(string animationName, string propertyName, bool shouldKeepTheTickerRunning) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var sourcesValue = GetValueThatStartsAndOutlastsARun(propertyName, originalValue);
		var laterSourcesValue = GetValueTheSourceChangesTo(propertyName);
		var source = BindOneWayAndGetSource(view, property);
		var lastNotifiedValue = originalValue;
		var hasChangedTheSource = false;
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

		if (shouldKeepTheTickerRunning)
		{
			KeepTheTickerRunning(view);
		}

		// Between frames, so the binding's write is not inside one of the run's writes
		using var frameObservation = view.ObserveAnimationFrames(_ =>
		{
			if (!hasChangedTheSource && Math.Abs((double)view.GetValue(property) - originalValue) > GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				hasChangedTheSource = true;
				source.Value = sourcesValue;
			}
		});

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			if (hasChangedTheSource && lastNotifiedValue == sourcesValue && !cancellation.IsCancellationRequested)
			{
				cancellation.Cancel();
			}
		};

		var runException = await Record.ExceptionAsync(() => CreateAnimation(animationName).Animate(view, cancellation.Token).WaitAsync(waitTimeout, token));
		view.AbortAnimation(tickerKeeperHandle);

		runException.Should().BeAssignableTo<OperationCanceledException>();
		((double)view.GetValue(property)).Should().Be(sourcesValue, "a run ends at the value the binding wrote during it");
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");

		source.Value = laterSourcesValue;

		((double)view.GetValue(property)).Should().Be(laterSourcesValue, "the binding that wrote keeps following its source");
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports after a later change");
	}, TestContext.Current.CancellationToken);

	// BindableObject drains the binding's write inside the animated write, so the restore that starting or cancelling a run there queues lands over the binding's value
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsAndWhetherToCancelTheRunAndToKeepTheTickerRunning))]
	public Task Animate_WhenAPropertyChangedHandlerChangedTheBindingsSourceThenStartedOrCancelledARun_KeepsThePropertyInSyncAndTheBindingFollowingItsSource(string animationName, string propertyName, bool shouldCancelTheRun, bool shouldKeepTheTickerRunning) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var valueTheSourceChangesToInTheHandler = GetValueThatStartsAndOutlastsARun(propertyName, originalValue);
		var source = BindOneWayAndGetSource(view, property);
		var lastNotifiedValue = originalValue;
		var hasChangedTheSource = false;
		Task? secondRunTask = null;
		using var firstRunCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

		if (shouldKeepTheTickerRunning)
		{
			KeepTheTickerRunning(view);
		}

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			if (!hasChangedTheSource && Math.Abs(lastNotifiedValue - originalValue) > GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				hasChangedTheSource = true;
				source.Value = valueTheSourceChangesToInTheHandler;
				secondRunTask = StartASecondRunOrCancelTheFirstRun(view, animationName, shouldCancelTheRun, firstRunCancellation, token);
			}
		};

		var firstRunException = await Record.ExceptionAsync(() => CreateAnimation(animationName).Animate(view, firstRunCancellation.Token).WaitAsync(waitTimeout, token));

		if (secondRunTask is not null)
		{
			await secondRunTask.WaitAsync(waitTimeout, token);
		}

		view.AbortAnimation(tickerKeeperHandle);
		var endValue = (double)view.GetValue(property);
		var laterSourceValueOfTheProperty = GetValueTheSourceChangesTo(propertyName);
		source.Value = laterSourceValueOfTheProperty;

		hasChangedTheSource.Should().BeTrue();
		AssertTheFirstRunEndedAsAsked(firstRunException, shouldCancelTheRun);
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
		endValue.Should().Be(valueTheSourceChangesToInTheHandler, "a run ends at the value the last external write wrote during the run");
		((double)view.GetValue(property)).Should().Be(laterSourceValueOfTheProperty, "a binding that wrote the property during the run keeps following its source");
	}, TestContext.Current.CancellationToken);

	// BindableObject drains the handler's writes in the handler's order, before or after the restore that starting or cancelling a run queues
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsWithEveryHandlerStepOrder))]
	public Task Animate_WhenAPropertyChangedHandlerChangedTheBindingsSourceAndWroteTheProperty_KeepsThePropertyInSyncAndEndsAtTheAppsValue(string animationName, string propertyName, HandlerStepOrder stepOrder, bool shouldCancelTheRun, bool shouldKeepTheTickerRunning) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var valueTheSourceChangesToInTheHandler = GetValueThatStartsAndOutlastsARun(propertyName, originalValue);
		var appsWrittenValue = IsTranslation(propertyName) ? originalValue - 10.0 : appsValueBesideASourceChange;
		var source = BindOneWayAndGetSource(view, property);
		var lastNotifiedValue = originalValue;
		var hasActed = false;
		Task? secondRunTask = null;
		using var firstRunCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

		if (shouldKeepTheTickerRunning)
		{
			KeepTheTickerRunning(view);
		}

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			if (hasActed || Math.Abs(lastNotifiedValue - originalValue) <= GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				return;
			}

			hasActed = true;

			switch (stepOrder)
			{
				case HandlerStepOrder.ChangeSourceThenWritePropertyThenStartOrCancelRun:
					source.Value = valueTheSourceChangesToInTheHandler;
					view.SetValue(property, appsWrittenValue);
					secondRunTask = StartASecondRunOrCancelTheFirstRun(view, animationName, shouldCancelTheRun, firstRunCancellation, token);
					break;

				case HandlerStepOrder.WritePropertyThenChangeSourceThenStartOrCancelRun:
					view.SetValue(property, appsWrittenValue);
					source.Value = valueTheSourceChangesToInTheHandler;
					secondRunTask = StartASecondRunOrCancelTheFirstRun(view, animationName, shouldCancelTheRun, firstRunCancellation, token);
					break;

				case HandlerStepOrder.ChangeSourceThenStartOrCancelRunThenWriteProperty:
					source.Value = valueTheSourceChangesToInTheHandler;
					secondRunTask = StartASecondRunOrCancelTheFirstRun(view, animationName, shouldCancelTheRun, firstRunCancellation, token);
					view.SetValue(property, appsWrittenValue);
					break;

				default:
					throw new ArgumentOutOfRangeException(nameof(stepOrder), stepOrder, null);
			}
		};

		var firstRunException = await Record.ExceptionAsync(() => CreateAnimation(animationName).Animate(view, firstRunCancellation.Token).WaitAsync(waitTimeout, token));

		if (secondRunTask is not null)
		{
			await secondRunTask.WaitAsync(waitTimeout, token);
		}

		view.AbortAnimation(tickerKeeperHandle);
		var endValue = (double)view.GetValue(property);
		source.Value = GetValueTheSourceChangesTo(propertyName);

		hasActed.Should().BeTrue();
		AssertTheFirstRunEndedAsAsked(firstRunException, shouldCancelTheRun);
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
		((double)view.GetValue(property)).Should().Be(endValue, "the run ends at the app's local value, which outranks a OneWay binding");
		endValue.Should().Be(appsWrittenValue, "the app's local value outranks the binding's, and a run ends at the value an external write left");
	}, TestContext.Current.CancellationToken);

	// A TwoWay binding writes each value that lands in the drain back to its source, and BindableObject drains those writes after the animation's own
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsAndWhetherToCancelTheRunToKeepTheTickerRunningAndForTheSourceToIgnoreAnEqualValue))]
	public Task Animate_WhenAPropertyChangedHandlerChangedATwoWayBindingsSourceThenStartedOrCancelledARun_KeepsTheSourceAndThePropertyInSyncAndATranslationAtTheSourcesValue(string animationName, string propertyName, bool shouldCancelTheRun, bool shouldKeepTheTickerRunning, bool shouldTheSourceIgnoreAnEqualValue) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var valueTheSourceChangesToInTheHandler = GetValueThatStartsAndOutlastsARun(propertyName, originalValue);
		var source = BindTwoWayAndGetSource(view, property, shouldTheSourceIgnoreAnEqualValue);
		var lastNotifiedValue = originalValue;
		var hasChangedTheSource = false;
		Task? secondRunTask = null;
		using var firstRunCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

		if (shouldKeepTheTickerRunning)
		{
			KeepTheTickerRunning(view);
		}

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			if (!hasChangedTheSource && Math.Abs(lastNotifiedValue - originalValue) > GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				hasChangedTheSource = true;
				source.Value = valueTheSourceChangesToInTheHandler;
				secondRunTask = StartASecondRunOrCancelTheFirstRun(view, animationName, shouldCancelTheRun, firstRunCancellation, token);
			}
		};

		var firstRunException = await Record.ExceptionAsync(() => CreateAnimation(animationName).Animate(view, firstRunCancellation.Token).WaitAsync(waitTimeout, token));

		if (secondRunTask is not null)
		{
			await secondRunTask.WaitAsync(waitTimeout, token);
		}

		view.AbortAnimation(tickerKeeperHandle);
		var endValue = (double)view.GetValue(property);
		var lastNotifiedValueAtTheEnd = lastNotifiedValue;
		var sourceValueAtTheEnd = source.Value;
		var laterSourceValueOfTheProperty = GetValueTheSourceChangesTo(propertyName);
		source.Value = laterSourceValueOfTheProperty;

		hasChangedTheSource.Should().BeTrue();
		AssertTheFirstRunEndedAsAsked(firstRunException, shouldCancelTheRun);
		endValue.Should().Be(lastNotifiedValueAtTheEnd, "the platform view must see the value the view reports when the runs end");
		sourceValueAtTheEnd.Should().Be(endValue, "a TwoWay binding's source must hold the value the view shows");
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports after a later source change");

		if (IsTranslation(propertyName))
		{
			endValue.Should().Be(valueTheSourceChangesToInTheHandler, "a translation ends at the value the last external write wrote during the run");
			((double)view.GetValue(property)).Should().Be(laterSourceValueOfTheProperty, "a binding that wrote the translation during the run keeps following its source");
		}
	}, TestContext.Current.CancellationToken);

	// A clear raises PropertyChanged without writing to a TwoWay binding's source, and the value it shows can already be the original value
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(NonTranslationAnimationsWithEveryWriteBetweenFramesAndWhetherTheSourceIgnoresAnEqualValue))]
	public Task Animate_CancelledAfterAnExternalWriteBetweenFrames_ReturnsTheViewAndATwoWayBindingsSourceToThatValue(string animationName, string propertyName, WriteBetweenFrames writeBetweenFrames, bool shouldTheSourceIgnoreAnEqualValue) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var source = BindTwoWayAndGetSource(view, property, shouldTheSourceIgnoreAnEqualValue);
		var lastNotifiedValue = originalValue;
		var hasWrittenBetweenFrames = false;
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == propertyName ? (double)view.GetValue(property) : lastNotifiedValue;

		// The run writes a frame between the other write and the cancellation, which a TwoWay binding writes to its source
		using var frameObservation = view.ObserveAnimationFrames(_ =>
		{
			if (hasWrittenBetweenFrames)
			{
				cancellation.Cancel();
			}
			else if (Math.Abs(lastNotifiedValue - originalValue) > GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				hasWrittenBetweenFrames = true;
				WriteBetweenTwoFrames(view, property, source, writeBetweenFrames);
			}
		});

		var runException = await Record.ExceptionAsync(() => CreateAnimation(animationName).Animate(view, cancellation.Token).WaitAsync(waitTimeout, token));

		hasWrittenBetweenFrames.Should().BeTrue();
		runException.Should().BeAssignableTo<OperationCanceledException>();
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
		((double)view.GetValue(property)).Should().Be(appsValue, "a cancelled run during which an external write landed ends at that write's value");
		source.Value.Should().Be(appsValue, "a TwoWay binding's source must hold the value the view shows");
	}, TestContext.Current.CancellationToken);

	// The final frame then writes exactly the value the clear showed: an equal write, which never reaches the source, as the clear itself never does
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsWithAnAnimatedProperty))]
	public Task Animate_TwoWayClearRightBeforeTheFinalWrite_KeepsTheSourceAndThePlatformViewAtTheViewsValue(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var framesBeforeTheFinalChange = await CountFramesBeforeTheFinalChangeOfATwoWayBoundRunAsync(animationName, property, token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindTwoWayAndGetSource(view, property, shouldIgnoreAnEqualValue: false);
		var lastNotifiedValue = (double)view.GetValue(property);
		var frames = 0;
		var valueTheClearShowed = double.NaN;
		var wasTheRunGoingAtTheClear = false;
		Task? runTask = null;

		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == propertyName ? (double)view.GetValue(property) : lastNotifiedValue;

		using (view.ObserveAnimationFrames(_ =>
		{
			if (++frames == framesBeforeTheFinalChange)
			{
				wasTheRunGoingAtTheClear = runTask?.IsCompleted is not true;
				view.ClearValue(property);
				valueTheClearShowed = (double)view.GetValue(property);
			}
		}))
		{
			runTask = CreateAnimation(animationName).Animate(view, token);
			await runTask.WaitAsync(waitTimeout, token);
		}

		wasTheRunGoingAtTheClear.Should().BeTrue("the clear must land before the run's final write");
		((double)view.GetValue(property)).Should().Be(valueTheClearShowed, "a run ends at the value the clear showed");
		lastNotifiedValue.Should().Be(valueTheClearShowed, "the platform view must see the value the view reports");
		source.Value.Should().Be(valueTheClearShowed, "a TwoWay binding's source must hold the value the view shows");
	}, TestContext.Current.CancellationToken);

	// The run's last change already showed the value the clear shows, but the app's write between them reached the source, which the clear never writes
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(HeartbeatAnimation), nameof(VisualElement.Scale))]
	public Task Animate_TwoWayAppWriteAndClearAfterAMidRunFrameAtTheOriginalValueThenCancelled_KeepsTheSourceAtTheViewsValue(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var source = BindTwoWayAndGetSource(view, property, shouldIgnoreAnEqualValue: false);
		var lastNotifiedValue = originalValue;
		var hasLeftTheOriginalValue = false;
		var valueTheClearShowed = double.NaN;
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == propertyName)
			{
				lastNotifiedValue = (double)view.GetValue(property);
				hasLeftTheOriginalValue |= lastNotifiedValue != originalValue;
			}
		};

		using var frameObservation = view.ObserveAnimationFrames(_ =>
		{
			if (double.IsNaN(valueTheClearShowed) && hasLeftTheOriginalValue && lastNotifiedValue == originalValue)
			{
				view.SetValue(property, appsValue);
				view.ClearValue(property);
				valueTheClearShowed = (double)view.GetValue(property);
				cancellation.Cancel();
			}
		});

		var runException = await Record.ExceptionAsync(() => CreateAnimation(animationName).Animate(view, cancellation.Token).WaitAsync(waitTimeout, token));

		valueTheClearShowed.Should().Be(originalValue, "the run passes its original value mid-run, and the clear shows the value underneath");
		runException.Should().BeAssignableTo<OperationCanceledException>();
		((double)view.GetValue(property)).Should().Be(originalValue, "a cancelled run ends at the value the clear showed");
		lastNotifiedValue.Should().Be(originalValue, "the platform view must see the value the view reports");
		source.Value.Should().Be(originalValue, "a TwoWay binding's source must hold the value the view shows");
	}, TestContext.Current.CancellationToken);

	// AnimationWriteContract.md L7: .NET MAUI never writes a clear to a binding's source, and a source that raises no PropertyChanged never writes back, so the run cannot see that binding
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsWhoseFinalFrameWritesTheOriginalValue))]
	public Task Animate_TwoWayClearRightBeforeTheFinalWriteWithASourceThatRaisesNoPropertyChanged_LeavesTheSourceAtTheRunsLastChange(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var framesBeforeTheFinalChange = await CountFramesBeforeTheFinalChangeOfATwoWayBoundRunAsync(animationName, property, token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = new SourceThatRaisesNoPropertyChanged { Value = (double)view.GetValue(property) };
		view.SetBinding(property, new Binding(nameof(SourceThatRaisesNoPropertyChanged.Value), BindingMode.TwoWay, source: source));
		var lastNotifiedValue = (double)view.GetValue(property);
		var frames = 0;
		var valueOfTheRunsLastChange = double.NaN;
		var valueTheClearShowed = double.NaN;

		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == propertyName ? (double)view.GetValue(property) : lastNotifiedValue;

		using (view.ObserveAnimationFrames(_ =>
		{
			if (++frames == framesBeforeTheFinalChange)
			{
				valueOfTheRunsLastChange = (double)view.GetValue(property);
				view.ClearValue(property);
				valueTheClearShowed = (double)view.GetValue(property);
			}
		}))
		{
			await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		}

		valueOfTheRunsLastChange.Should().NotBe(valueTheClearShowed, "the clear must move the view");
		((double)view.GetValue(property)).Should().Be(valueTheClearShowed, "a run ends at the value the clear showed");
		lastNotifiedValue.Should().Be(valueTheClearShowed, "the platform view must see the value the view reports");
		source.Value.Should().Be(valueOfTheRunsLastChange, "the source keeps the value of the run's last change before the clear (AnimationWriteContract.md L7)");
	}, TestContext.Current.CancellationToken);

	// The app's write reaches the source and the clear after it never does, so the source keeps the app's value, as it would without the run (AnimationWriteContract.md L7)
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsWhoseFinalFrameWritesTheOriginalValue))]
	public Task Animate_TwoWayAppWriteAndClearRightBeforeTheFinalWriteWithASourceThatRaisesNoPropertyChanged_LeavesTheSourceAtTheAppsValue(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var framesBeforeTheFinalChange = await CountFramesBeforeTheFinalChangeOfATwoWayBoundRunAsync(animationName, property, token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = new SourceThatRaisesNoPropertyChanged { Value = (double)view.GetValue(property) };
		view.SetBinding(property, new Binding(nameof(SourceThatRaisesNoPropertyChanged.Value), BindingMode.TwoWay, source: source));
		var lastNotifiedValue = (double)view.GetValue(property);
		var frames = 0;
		var valueOfTheRunsLastChange = double.NaN;
		var valueTheClearShowed = double.NaN;

		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == propertyName ? (double)view.GetValue(property) : lastNotifiedValue;

		using (view.ObserveAnimationFrames(_ =>
		{
			if (++frames == framesBeforeTheFinalChange)
			{
				valueOfTheRunsLastChange = (double)view.GetValue(property);
				view.SetValue(property, appsValue);
				view.ClearValue(property);
				valueTheClearShowed = (double)view.GetValue(property);
			}
		}))
		{
			await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		}

		valueOfTheRunsLastChange.Should().NotBe(appsValue, "the source must tell the app's value from the run's last change");
		valueTheClearShowed.Should().NotBe(appsValue, "the clear must move the view away from the app's value");
		((double)view.GetValue(property)).Should().Be(valueTheClearShowed, "a run ends at the value the clear showed");
		lastNotifiedValue.Should().Be(valueTheClearShowed, "the platform view must see the value the view reports");
		source.Value.Should().Be(appsValue, "the app's write reached the source and the clear never does");
	}, TestContext.Current.CancellationToken);

	// A OneWayToSource binding never writes a value back, so the run cannot see it, and a clear never reaches its source (AnimationWriteContract.md L7)
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsWhoseFinalFrameWritesTheOriginalValue))]
	public Task Animate_OneWayToSourceClearRightBeforeTheFinalWrite_LeavesTheSourceAtTheRunsLastChange(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var framesBeforeTheFinalChange = await CountFramesBeforeTheFinalChangeOfATwoWayBoundRunAsync(animationName, property, token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = new BindingSource { Value = (double)view.GetValue(property) };
		view.SetBinding(property, new Binding(nameof(BindingSource.Value), BindingMode.OneWayToSource, source: source));
		var lastNotifiedValue = (double)view.GetValue(property);
		var frames = 0;
		var valueOfTheRunsLastChange = double.NaN;
		var valueTheClearShowed = double.NaN;

		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == propertyName ? (double)view.GetValue(property) : lastNotifiedValue;

		using (view.ObserveAnimationFrames(_ =>
		{
			if (++frames == framesBeforeTheFinalChange)
			{
				valueOfTheRunsLastChange = (double)view.GetValue(property);
				view.ClearValue(property);
				valueTheClearShowed = (double)view.GetValue(property);
			}
		}))
		{
			await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		}

		valueOfTheRunsLastChange.Should().NotBe(valueTheClearShowed, "the clear must move the view");
		((double)view.GetValue(property)).Should().Be(valueTheClearShowed, "a run ends at the value the clear showed");
		lastNotifiedValue.Should().Be(valueTheClearShowed, "the platform view must see the value the view reports");
		source.Value.Should().Be(valueOfTheRunsLastChange, "the source keeps the value of the run's last change, which the clear never writes");
	}, TestContext.Current.CancellationToken);

	// The run re-asserts its end only after an external write moved the view; a TwoWay binding's write-back of the run's own values is not one
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsWithAnAnimatedProperty))]
	public Task Animate_TwoWayBoundWithoutAnExternalWrite_RaisesThePropertyChangedSequenceOfAViewWithALocalValue(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var viewWithALocalValue = CreateAnimatedViewWithNonDefaultValues();
		var twoWayBoundView = CreateAnimatedViewWithNonDefaultValues();
		var source = BindTwoWayAndGetSource(twoWayBoundView, property, shouldIgnoreAnEqualValue: false);
		var valuesOfTheViewWithALocalValue = RecordNotifiedValues(viewWithALocalValue, property);
		var valuesOfTheTwoWayBoundView = RecordNotifiedValues(twoWayBoundView, property);

		await CreateAnimation(animationName).Animate(viewWithALocalValue, token).WaitAsync(waitTimeout, token);
		await CreateAnimation(animationName).Animate(twoWayBoundView, token).WaitAsync(waitTimeout, token);

		valuesOfTheTwoWayBoundView.Should().Equal(valuesOfTheViewWithALocalValue, "a run that nothing else wrote ends with its final write, without writing a value it already left");
		source.Value.Should().Be((double)twoWayBoundView.GetValue(property), "a TwoWay binding's source must hold the value the view shows");
	}, TestContext.Current.CancellationToken);

	// Such a binding writes back only from then on, so its write-backs of the run's frames are not external equal writes (AnimationWriteContract.md, External write)
	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimationsWithEveryWayATwoWayBindingStartsMidRun))]
	public Task Animate_TwoWayBindingThatStartsWritingBackMidRun_EndsAtTheBindingsValue(string animationName, string propertyName, TwoWayBindingStartedMidRun bindingStart) => RunOnSingleThreadAsync(async token =>
	{
		const double endTolerance = 1e-9;
		var property = GetAnimatableProperty(propertyName);
		var largestDistanceOfARunWithoutAnExternalWrite = await MeasureTheLargestDistanceFromTheOriginalValueAsync(animationName, property, token);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var bindingsValue = GetValueOfATwoWayBindingThatStartsMidRun(propertyName);
		var source = new BindingSource { Value = bindingsValue };

		if (bindingStart is TwoWayBindingStartedMidRun.ByGivingItsBindingContext)
		{
			view.SetBinding(property, new Binding(nameof(BindingSource.Value), BindingMode.TwoWay));
		}

		// Read after SetBinding: a binding without a BindingContext applies the property's default value
		var originalValue = (double)view.GetValue(property);
		var lastNotifiedValue = originalValue;
		var valuesNotifiedSinceTheBindingStarted = new List<double>();
		var hasTheBindingStarted = false;
		var frames = 0;

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			if (hasTheBindingStarted)
			{
				valuesNotifiedSinceTheBindingStarted.Add(lastNotifiedValue);
			}
		};

		using (view.ObserveAnimationFrames(_ =>
		{
			if (++frames == frameToActOn)
			{
				hasTheBindingStarted = true;
				StartATwoWayBinding(view, property, source, bindingStart);
			}
		}))
		{
			await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		}

		hasTheBindingStarted.Should().BeTrue("the binding must start while the run plays");
		originalValue.Should().NotBe(bindingsValue, "the end must tell the binding's value from the original value");
		((double)view.GetValue(property)).Should().BeApproximately(bindingsValue, endTolerance, "a run during which a binding wrote ends at the binding's value (AnimationWriteContract.md P2-external-write)");
		lastNotifiedValue.Should().BeApproximately(bindingsValue, endTolerance, "the platform view must see the value the view reports");
		source.Value.Should().BeApproximately(bindingsValue, endTolerance, "a TwoWay binding's source must hold the value the view shows");

		if (IsTranslation(propertyName))
		{
			valuesNotifiedSinceTheBindingStarted.Should().OnlyContain(value => Math.Abs(value - bindingsValue) <= largestDistanceOfARunWithoutAnExternalWrite + endTolerance,
				"a translation adds its offsets to the binding's value without drifting away from it");
		}
	}, TestContext.Current.CancellationToken);

	// Started inside a frame's write with a source that holds that frame, such a binding's first write-back is an equal write, which looks like an external equal write
	// until the next changed value is written back too (AnimationWriteContract.md, External write)
	[Theory]
	[MemberData(nameof(AnimationsWithEveryWayATwoWayBindingStartsMidRunEveryEndAndTickerTiming))]
	public void Animate_TwoWayBindingWhoseSourceHoldsTheFrameStartedInsideThatFramesPropertyChanged_EndsAtTheOriginalValueOrTheBindingsValue(string animationName, TwoWayBindingStartedMidRun bindingStart, EndOfTheRun endOfTheRun, string tickerTimingName)
	{
		const double endTolerance = 1e-9;
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var largestDistanceOfARunWithoutAnExternalWrite = MeasureTheLargestDistanceFromTheOriginalValue(animation, timing, view => PrepareATwoWayBindingThatStartsMidRun(view, property, bindingStart));
		using var rig = new ManualFrameRig(timing);
		PrepareATwoWayBindingThatStartsMidRun(rig.View, property, bindingStart);
		var originalValue = rig.GetValue(property);
		BindingSource? source = null;
		var bindingsValue = double.NaN;
		var largestDistance = 0.0;
		using var cancellation = new CancellationTokenSource();

		rig.View.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != property.PropertyName)
			{
				return;
			}

			var value = rig.GetValue(property);
			largestDistance = Math.Max(largestDistance, Math.Abs(value - originalValue));

			if (source is null && rig.IsFiringAFrame && rig.FrameCount >= frameToActOn && value != originalValue)
			{
				bindingsValue = value;
				source = new BindingSource { Value = value };
				StartATwoWayBinding(rig.View, property, source, bindingStart);
			}
		};

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, cancellation.Token);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0, () => CancelFromFrame(rig, cancellation, endOfTheRun));
		rig.PumpQuietFrames();

		var endValue = rig.GetValue(property);
		var description = FormattableString.Invariant($"{animation}, binding started {bindingStart} with {bindingsValue}, {endOfTheRun}: original {originalValue}, {rig.DescribeSync(property)}, source {source?.Value}, largest distance {largestDistance} (a run alone {largestDistanceOfARunWithoutAnExternalWrite}), {runTask.Status}");
		Assert.NotNull(source);
		Assert.True(Math.Abs(endValue - originalValue) <= endTolerance || Math.Abs(endValue - bindingsValue) <= endTolerance, "the run ends at the original value or at the binding's value: " + description);
		Assert.True(Math.Abs(source.Value - endValue) <= endTolerance, "the source holds the value the view shows: " + description);
		Assert.True(rig.IsInSync(property), description);
		Assert.Empty(rig.EscapedExceptions);

		if (MatrixValues.IsTranslation(property))
		{
			Assert.True(largestDistance <= largestDistanceOfARunWithoutAnExternalWrite + endTolerance, "a translation does not drift away: " + description);
		}
	}

	// Nothing else writes the property: the source only starts telling the binding about the values the binding wrote to it
	[Theory]
	[MemberData(nameof(AnimationsWithEveryTickerTiming))]
	public void Animate_TwoWayBindingWhoseSourceStartsRaisingPropertyChangedMidRun_EndsAtTheOriginalValue(string animationName, string tickerTimingName)
	{
		const double endTolerance = 1e-9;
		var animation = Enum.Parse<MatrixAnimation>(animationName);
		var timing = Enum.Parse<TickerTiming>(tickerTimingName);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		var largestDistanceOfARunWithoutAnExternalWrite = MeasureTheLargestDistanceFromTheOriginalValue(animation, timing, _ => { });
		using var rig = new ManualFrameRig(timing);
		var originalValue = rig.GetValue(property);
		var source = new SourceThatStartsRaisingPropertyChangedLater { Value = originalValue };
		rig.View.SetBinding(property, new Binding(nameof(SourceThatStartsRaisingPropertyChangedLater.Value), BindingMode.TwoWay, source: source));
		var largestDistance = 0.0;

		rig.View.PropertyChanged += (_, e) => largestDistance = e.PropertyName == property.PropertyName ? Math.Max(largestDistance, Math.Abs(rig.GetValue(property) - originalValue)) : largestDistance;

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View, TestContext.Current.CancellationToken);
		rig.PumpUntil(() => runTask.IsCompleted && rig.View.GetTickingAnimationCount() is 0, () => source.IsRaisingPropertyChanged |= rig.FrameCount >= frameToActOn);
		rig.PumpQuietFrames();

		var description = FormattableString.Invariant($"{animation}: original {originalValue}, {rig.DescribeSync(property)}, source {source.Value}, largest distance {largestDistance} (a run alone {largestDistanceOfARunWithoutAnExternalWrite})");
		Assert.True(Math.Abs(rig.GetValue(property) - originalValue) <= endTolerance, "a run that nothing else wrote returns to the original value: " + description);
		Assert.Equal(rig.GetValue(property), source.Value);
		Assert.True(rig.IsInSync(property), description);
		Assert.Equal(TaskStatus.RanToCompletion, runTask.Status);
		Assert.Empty(rig.EscapedExceptions);

		if (MatrixValues.IsTranslation(property))
		{
			Assert.True(largestDistance <= largestDistanceOfARunWithoutAnExternalWrite + endTolerance, "a translation does not drift away: " + description);
		}
	}

	// BindableObject runs a clear at once, inside the run's write, and the cancelled run settles after that write, so it ends at the value the clear showed
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(BounceAnimation), nameof(VisualElement.TranslationY))]
	[InlineData(nameof(ShakeAnimation), nameof(VisualElement.TranslationX))]
	[InlineData(nameof(WobbleAnimation), nameof(VisualElement.TranslationX))]
	public Task Animate_TokenCancelledFromAPropertyChangedHandlerThatClearedTheTranslation_EndsAtTheClearedValue(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var lastNotifiedValue = originalValue;
		var hasCleared = false;
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
		KeepTheTickerRunning(view);

		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			lastNotifiedValue = (double)view.GetValue(property);

			// The clear raises PropertyChanged inside this handler
			if (!hasCleared && Math.Abs(lastNotifiedValue - originalValue) > GetDistanceAtWhichTheHandlerActs(propertyName))
			{
				hasCleared = true;
				view.ClearValue(property);
				cancellation.Cancel();
			}
		};

		var runTask = CreateAnimation(animationName).Animate(view, cancellation.Token);
		var runException = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout, token));
		view.AbortAnimation(tickerKeeperHandle);

		runException.Should().BeAssignableTo<OperationCanceledException>();
		((double)view.GetValue(property)).Should().Be((double)property.DefaultValue, "the clear is an external write, which the cancelled run ends at");
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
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

	static TheoryData<string, string, bool> BuildAnimationsWithAnAnimatedPropertyAndWhetherToKeepTheTickerRunning()
	{
		var animations = new TheoryData<string, string, bool>();

		foreach (var (animation, property) in animationsWithAnAnimatedProperty)
		{
			animations.Add(animation, property, false);
			animations.Add(animation, property, true);
		}

		return animations;
	}

	static TheoryData<string, string, bool, bool> BuildAnimationsAndWhetherToCancelTheRunAndToKeepTheTickerRunning()
	{
		var animations = new TheoryData<string, string, bool, bool>();

		foreach (var (animation, property) in animationsWithAnAnimatedProperty)
		{
			foreach (var shouldCancelTheRun in new[] { false, true })
			{
				animations.Add(animation, property, shouldCancelTheRun, false);
				animations.Add(animation, property, shouldCancelTheRun, true);
			}
		}

		return animations;
	}

	static TheoryData<string, string, bool, bool, bool> BuildAnimationsAndWhetherToCancelTheRunToKeepTheTickerRunningAndForTheSourceToIgnoreAnEqualValue()
	{
		var animations = new TheoryData<string, string, bool, bool, bool>();

		foreach (var (animation, property) in animationsWithAnAnimatedProperty)
		{
			foreach (var shouldCancelTheRun in new[] { false, true })
			{
				foreach (var shouldKeepTheTickerRunning in new[] { false, true })
				{
					animations.Add(animation, property, shouldCancelTheRun, shouldKeepTheTickerRunning, false);
					animations.Add(animation, property, shouldCancelTheRun, shouldKeepTheTickerRunning, true);
				}
			}
		}

		return animations;
	}

	static TheoryData<string, string, HandlerStepOrder, bool, bool> BuildAnimationsWithEveryHandlerStepOrder()
	{
		var animations = new TheoryData<string, string, HandlerStepOrder, bool, bool>();

		foreach (var (animation, property) in animationsWithAnAnimatedProperty)
		{
			foreach (var stepOrder in Enum.GetValues<HandlerStepOrder>())
			{
				foreach (var shouldCancelTheRun in new[] { false, true })
				{
					animations.Add(animation, property, stepOrder, shouldCancelTheRun, false);
					animations.Add(animation, property, stepOrder, shouldCancelTheRun, true);
				}
			}
		}

		return animations;
	}

	static TheoryData<string, string, WriteBetweenFrames, bool> BuildNonTranslationAnimationsWithEveryWriteBetweenFramesAndWhetherTheSourceIgnoresAnEqualValue()
	{
		var animations = new TheoryData<string, string, WriteBetweenFrames, bool>();

		foreach (var (animation, property) in animationsWithAnAnimatedProperty.Where(animated => !IsTranslation(animated.Property)))
		{
			foreach (var writeBetweenFrames in Enum.GetValues<WriteBetweenFrames>())
			{
				animations.Add(animation, property, writeBetweenFrames, false);
				animations.Add(animation, property, writeBetweenFrames, true);
			}
		}

		return animations;
	}

	static TheoryData<string, string, TwoWayBindingStartedMidRun> BuildAnimationsWithEveryWayATwoWayBindingStartsMidRun()
	{
		var animations = new TheoryData<string, string, TwoWayBindingStartedMidRun>();

		foreach (var (animation, property) in animationsWithAnAnimatedProperty)
		{
			foreach (var bindingStart in Enum.GetValues<TwoWayBindingStartedMidRun>())
			{
				animations.Add(animation, property, bindingStart);
			}
		}

		return animations;
	}

	static TheoryData<string, TwoWayBindingStartedMidRun, EndOfTheRun, string> BuildAnimationsWithEveryWayATwoWayBindingStartsMidRunEveryEndAndTickerTiming()
	{
		var rows = new TheoryData<string, TwoWayBindingStartedMidRun, EndOfTheRun, string>();

		foreach (var animation in MatrixAnimations.All)
		{
			foreach (var bindingStart in Enum.GetValues<TwoWayBindingStartedMidRun>())
			{
				foreach (var endOfTheRun in Enum.GetValues<EndOfTheRun>())
				{
					foreach (var timing in Enum.GetValues<TickerTiming>())
					{
						rows.Add(animation.ToString(), bindingStart, endOfTheRun, timing.ToString());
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

	static void StartATwoWayBinding(VisualElement view, BindableProperty property, BindingSource source, TwoWayBindingStartedMidRun bindingStart)
	{
		switch (bindingStart)
		{
			case TwoWayBindingStartedMidRun.BySetBinding:
				view.SetBinding(property, new Binding(nameof(BindingSource.Value), BindingMode.TwoWay, source: source));
				break;

			case TwoWayBindingStartedMidRun.ByGivingItsBindingContext:
				view.BindingContext = source;
				break;

			default:
				throw new ArgumentOutOfRangeException(nameof(bindingStart), bindingStart, null);
		}
	}

	// A binding declared without a BindingContext applies the property's default value
	static void PrepareATwoWayBindingThatStartsMidRun(VisualElement view, BindableProperty property, TwoWayBindingStartedMidRun bindingStart)
	{
		if (bindingStart is TwoWayBindingStartedMidRun.ByGivingItsBindingContext)
		{
			view.SetBinding(property, new Binding(nameof(BindingSource.Value), BindingMode.TwoWay));
		}
	}

	static void CancelFromFrame(ManualFrameRig rig, CancellationTokenSource cancellation, EndOfTheRun endOfTheRun)
	{
		const int frameOfTheCancel = 7;

		if (endOfTheRun is EndOfTheRun.TokenCancelledBetweenFrames && rig.FrameCount >= frameOfTheCancel && !cancellation.IsCancellationRequested)
		{
			cancellation.Cancel();
		}
	}

	static double MeasureTheLargestDistanceFromTheOriginalValue(MatrixAnimation animation, TickerTiming timing, Action<VisualElement> prepareView)
	{
		using var rig = new ManualFrameRig(timing);
		var property = MatrixAnimations.GetPrimaryProperty(animation);
		prepareView(rig.View);
		var originalValue = rig.GetValue(property);
		var largestDistance = 0.0;

		rig.View.PropertyChanged += (_, e) => largestDistance = e.PropertyName == property.PropertyName ? Math.Max(largestDistance, Math.Abs(rig.GetValue(property) - originalValue)) : largestDistance;

		var runTask = MatrixAnimations.Create(animation).Animate(rig.View);
		rig.PumpUntil(() => runTask.IsCompleted);

		return largestDistance;
	}

	static void WriteBetweenTwoFrames(VisualElement view, BindableProperty property, BindingSource source, WriteBetweenFrames writeBetweenFrames)
	{
		switch (writeBetweenFrames)
		{
			case WriteBetweenFrames.AppWritesALocalValue:
				view.SetValue(property, appsValue);
				break;

			case WriteBetweenFrames.AppChangesTheTwoWayBindingsSource:
				source.Value = appsValue;
				break;

			default:
				throw new ArgumentOutOfRangeException(nameof(writeBetweenFrames), writeBetweenFrames, null);
		}
	}

	static Task? StartASecondRunOrCancelTheFirstRun(VisualElement view, string animationName, bool shouldCancelTheRun, CancellationTokenSource firstRunCancellation, CancellationToken token)
	{
		if (shouldCancelTheRun)
		{
			firstRunCancellation.Cancel();
			return null;
		}

		return CreateAnimation(animationName).Animate(view, token);
	}

	static void AssertTheFirstRunEndedAsAsked(Exception? firstRunException, bool shouldCancelTheRun)
	{
		if (shouldCancelTheRun)
		{
			firstRunException.Should().BeAssignableTo<OperationCanceledException>();
		}
		else
		{
			firstRunException.Should().BeNull();
		}
	}

	// Platform tickers play a run's first frame on a later vsync. Without another animation the mock ticker starts inside the run's start and plays that frame at once
	static void KeepTheTickerRunning(VisualElement view) => new Microsoft.Maui.Controls.Animation(_ => { }).Commit(view, tickerKeeperHandle, length: 60_000);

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
			nameof(RubberBandAnimation) => new RubberBandAnimation(),
			nameof(SwingAnimation) => new SwingAnimation(),
			nameof(BounceAnimation) => new BounceAnimation(),
			nameof(ShakeAnimation) => new ShakeAnimation(),
			nameof(WobbleAnimation) => new WobbleAnimation(),
			_ => throw new ArgumentOutOfRangeException(nameof(animationName), animationName, null)
		};
		animation.Length = Math.Min(animation.Length, functionalTestLength);

		return animation;
	}

	static bool IsTranslation(string propertyName) => propertyName is nameof(VisualElement.TranslationX) or nameof(VisualElement.TranslationY);

	static double GetDistanceAtWhichTheHandlerActs(string propertyName) => IsTranslation(propertyName) ? 2.0 : 0.04;

	static double GetValueThatStartsAndOutlastsARun(string propertyName, double originalValue) => IsTranslation(propertyName) ? originalValue - 20.0 : appsValue;

	static double GetValueTheSourceChangesTo(string propertyName) => IsTranslation(propertyName) ? 40.0 : laterSourceValue;

	static double GetValueOfATwoWayBindingThatStartsMidRun(string propertyName) => propertyName switch
	{
		nameof(VisualElement.TranslationX) or nameof(VisualElement.TranslationY) => 40.0,
		nameof(VisualElement.Rotation) or nameof(VisualElement.RotationX) or nameof(VisualElement.RotationY) => 55.0,
		_ => laterSourceValue
	};

	static BindingSource BindOneWayAndGetSource(VisualElement view, BindableProperty property)
	{
		var source = new BindingSource { Value = (double)view.GetValue(property) };
		view.SetBinding(property, new Binding(nameof(BindingSource.Value), BindingMode.OneWay, source: source));

		return source;
	}

	static BindingSource BindTwoWayAndGetSource(VisualElement view, BindableProperty property, bool shouldIgnoreAnEqualValue)
	{
		var source = new BindingSource { Value = (double)view.GetValue(property), ShouldIgnoreAnEqualValue = shouldIgnoreAnEqualValue };
		view.SetBinding(property, new Binding(nameof(BindingSource.Value), BindingMode.TwoWay, source: source));

		return source;
	}

	// Counted on a TwoWay-bound view, whose frames are those of the run a test then acts in
	static async Task<int> CountFramesBeforeTheFinalChangeOfATwoWayBoundRunAsync(string animationName, BindableProperty property, CancellationToken token)
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		BindTwoWayAndGetSource(view, property, shouldIgnoreAnEqualValue: false);
		var frames = 0;
		var framesBeforeTheLastChange = 0;

		view.PropertyChanged += (_, e) => framesBeforeTheLastChange = e.PropertyName == property.PropertyName ? frames : framesBeforeTheLastChange;

		using (view.ObserveAnimationFrames(_ => frames++))
		{
			await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		}

		return framesBeforeTheLastChange;
	}

	static async Task<double> MeasureTheLargestDistanceFromTheOriginalValueAsync(string animationName, BindableProperty property, CancellationToken token)
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var largestDistance = 0.0;

		view.PropertyChanged += (_, e) => largestDistance = e.PropertyName == property.PropertyName ? Math.Max(largestDistance, Math.Abs((double)view.GetValue(property) - originalValue)) : largestDistance;

		await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);

		return largestDistance;
	}

	static List<double> RecordNotifiedValues(VisualElement view, BindableProperty property)
	{
		var notifiedValues = new List<double>();
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == property.PropertyName)
			{
				notifiedValues.Add((double)view.GetValue(property));
			}
		};

		return notifiedValues;
	}

	sealed class BindingSource : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		// Many view models skip an equal value, so a TwoWay binding's write-back of it raises nothing
		public bool ShouldIgnoreAnEqualValue { get; init; }

		public double Value
		{
			get;
			set
			{
				if (ShouldIgnoreAnEqualValue && field.Equals(value))
				{
					return;
				}

				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
			}
		}
	}

	sealed class SourceThatRaisesNoPropertyChanged
	{
		public double Value { get; set; }
	}

	// A view model that turns its notifications on late hands a TwoWay binding the values it got only from then on
	sealed class SourceThatStartsRaisingPropertyChangedLater : INotifyPropertyChanged
	{
		public event PropertyChangedEventHandler? PropertyChanged;

		public bool IsRaisingPropertyChanged { get; set; }

		public double Value
		{
			get;
			set
			{
				field = value;

				if (IsRaisingPropertyChanged)
				{
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
				}
			}
		}
	}
}