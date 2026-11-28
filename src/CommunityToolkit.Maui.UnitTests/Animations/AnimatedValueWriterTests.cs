using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;
using MauiViewExtensions = Microsoft.Maui.Controls.ViewExtensions;

namespace CommunityToolkit.Maui.UnitTests.Animations;

public class AnimatedValueWriterTests : BaseAnimationTest
{
	const double appsValue = 0.45;
	const double laterSourceValue = 0.35;
	const double stateValue = 0.95;
	const double valueBeforeTheRun = 0.8;
	const int frameToActOn = 3;

	public static TheoryData<string, string> TheFirstAnimatedPropertyOfEveryAnimation { get; } = new()
	{
		{ nameof(FadeAnimation), nameof(VisualElement.Opacity) },
		{ nameof(ScaleAnimation), nameof(VisualElement.Scale) },
		{ nameof(RotateAnimation), nameof(VisualElement.Rotation) },
		{ nameof(FlipHorizontalAnimation), nameof(VisualElement.RotationY) },
		{ nameof(FlipVerticalAnimation), nameof(VisualElement.RotationX) },
		{ nameof(BounceAnimation), nameof(VisualElement.TranslationY) },
		{ nameof(HeartbeatAnimation), nameof(VisualElement.Scale) },
		{ nameof(RubberBandAnimation), nameof(VisualElement.ScaleX) },
		{ nameof(ShakeAnimation), nameof(VisualElement.TranslationX) },
		{ nameof(SwingAnimation), nameof(VisualElement.Rotation) },
		{ nameof(TadaAnimation), nameof(VisualElement.Scale) },
		{ nameof(WobbleAnimation), nameof(VisualElement.Rotation) },
	};

	public static TheoryData<string> FadeScaleOrRotateAnimations { get; } = new()
	{
		nameof(FadeAnimation),
		nameof(ScaleAnimation),
		nameof(RotateAnimation),
		nameof(FlipHorizontalAnimation),
		nameof(FlipVerticalAnimation),
	};

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TheFirstAnimatedPropertyOfEveryAnimation))]
	public Task Animate_WithAnotherWriteWhileItRunsOnAOneWayBoundProperty_RaisesPropertyChangedForEveryLaterChange(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, property);
		var lastNotifiedValue = (double)view.GetValue(property);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == propertyName ? (double)view.GetValue(property) : lastNotifiedValue;
		var frames = 0;

		using (view.ObserveAnimationFrames(_ =>
		{
			if (++frames == frameToActOn)
			{
				view.SetValue(property, appsValue);
			}
		}))
		{
			await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		}

		source.Value = laterSourceValue;

		frames.Should().BeGreaterThan(frameToActOn);
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TheFirstAnimatedPropertyOfEveryAnimation))]
	public Task Animate_WhenAPropertyChangedHandlerMakesALocalWriteInsideAnAnimatedWrite_RaisesPropertyChangedForEveryLaterChange(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		const double valueTheHandlerClampsTo = 0.85;
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, property);
		var valueBeforeTheRun = (double)view.GetValue(property);
		var lastNotifiedValue = valueBeforeTheRun;
		var hasClamped = false;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != propertyName)
			{
				return;
			}

			if (!hasClamped && Math.Abs((double)view.GetValue(property) - valueBeforeTheRun) > 0.05 && Math.Abs((double)view.GetValue(property) - valueTheHandlerClampsTo) > precision)
			{
				hasClamped = true;
				view.SetValue(property, valueTheHandlerClampsTo);
			}

			lastNotifiedValue = (double)view.GetValue(property);
		};

		await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		hasClamped.Should().BeTrue();
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue, "the platform view must see the value the view reports");
	}, TestContext.Current.CancellationToken);

	[Fact]
	public void ReturnToUnderlyingValue_AfterAnAppWriteBetweenTheStartAndTheFirstFrame_LeavesTheViewInSyncWithTheLastNotifiedValue()
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var lastNotifiedValue = view.Scale;
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == nameof(VisualElement.Scale) ? view.Scale : lastNotifiedValue;
		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.ScaleProperty);
		tracker.StartAnimationAndGetOriginalValue(view.Scale);

		view.SetValue(VisualElement.ScaleProperty, appsValue);
		tracker.Writer.WriteFrame(1.1);
		tracker.TryReturnToUnderlyingValue();
		source.Value = laterSourceValue;

		view.Scale.Should().Be(lastNotifiedValue);
	}

	[Fact]
	public void ReturnToUnderlyingValue_SettledByAPropertyChangedHandlerInsideItsOwnWrite_LetsTheBindingFollowItsSource()
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var lastNotifiedValue = view.Scale;
		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.ScaleProperty);
		tracker.StartAnimationAndGetOriginalValue(view.Scale);
		var hasRestored = false;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != nameof(VisualElement.Scale))
			{
				return;
			}

			if (!hasRestored && Math.Abs(view.Scale - 1.1) < precision)
			{
				hasRestored = true;
				AnimatedWriteScope.SettleAfterTheOutermostScope(() => tracker.TryReturnToUnderlyingValue());
			}

			lastNotifiedValue = view.Scale;
		};

		tracker.Writer.WriteFrame(1.1);
		source.Value = laterSourceValue;

		hasRestored.Should().BeTrue();
		view.Scale.Should().Be(lastNotifiedValue);
		view.Scale.Should().Be(laterSourceValue, "the restore was the run's own, so the binding keeps following its source");
	}

	[Fact]
	public void ReturnToUnderlyingValue_SettledByAPropertyChangedHandlerInsideItsOwnWrite_LetsTheBindingKeepFollowingItsSourceInTheNextRun()
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.ScaleProperty);
		var (firstRunId, _) = tracker.StartAnimationAndGetOriginalValue(view.Scale);
		var hasRestored = false;
		view.PropertyChanged += (_, e) =>
		{
			if (!hasRestored && e.PropertyName == nameof(VisualElement.Scale) && Math.Abs(view.Scale - 1.1) < precision)
			{
				hasRestored = true;
				AnimatedWriteScope.SettleAfterTheOutermostScope(() =>
				{
					tracker.TryReturnToUnderlyingValue();
					tracker.EndAnimation(firstRunId, view.Scale);
				});
			}
		};
		tracker.Writer.WriteFrame(1.1);

		var (nextRunId, _) = tracker.StartAnimationAndGetOriginalValue(view.Scale);
		tracker.Writer.WriteFrame(1.2);
		tracker.TryReturnToUnderlyingValue();
		tracker.EndAnimation(nextRunId, view.Scale);
		source.Value = laterSourceValue;

		hasRestored.Should().BeTrue();
		view.Scale.Should().Be(laterSourceValue, "both restores were the chain's own, so the binding keeps following its source");
	}

	[Fact]
	public void ReturnToUnderlyingValue_SettledInsideItsOwnWrite_WritesOnlyAfterThatWriteHasReturned()
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.ScaleProperty);
		tracker.StartAnimationAndGetOriginalValue(view.Scale);
		double? scaleWhenTheSettlementWasRequested = null;
		double? scaleWhenTheSettlementRan = null;
		view.PropertyChanged += (_, e) =>
		{
			if (scaleWhenTheSettlementWasRequested is null && e.PropertyName == nameof(VisualElement.Scale))
			{
				scaleWhenTheSettlementWasRequested = view.Scale;
				AnimatedWriteScope.SettleAfterTheOutermostScope(() =>
				{
					scaleWhenTheSettlementRan = view.Scale;
					tracker.TryReturnToUnderlyingValue();
				});
			}
		};

		tracker.Writer.WriteFrame(1.1);

		scaleWhenTheSettlementWasRequested.Should().Be(1.1);
		scaleWhenTheSettlementRan.Should().Be(1.1, "the settlement waits until the write that requested it returned");
		view.Scale.Should().Be(valueBeforeTheRun);
	}

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ScaleAnimation))]
	[InlineData(nameof(HeartbeatAnimation))]
	[InlineData(nameof(TadaAnimation))]
	public Task TadaAnimation_ReplacedFromAScalePropertyChangedHandlerOnAOneWayBoundScale_LetsLaterSourceChangesReachTheView(string replacingAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		var firstChange = WaitForAnyChangeAsync(view, CaptureValues(view), token);
		Task? replacingRunTask = null;

		var runTask = new TadaAnimation().Animate(view, token);
		await firstChange;
		view.PropertyChanged += (_, e) =>
		{
			if (replacingRunTask is null && e.PropertyName == nameof(VisualElement.Scale))
			{
				replacingRunTask = CreateAnimation(replacingAnimationName).Animate(view, token);
			}
		};

		await runTask.WaitAsync(waitTimeout, token);
		await (replacingRunTask ?? throw new InvalidOperationException("The Scale PropertyChanged handler did not start the replacing run.")).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(laterSourceValue);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_CancelledFromAScalePropertyChangedHandlerOnAOneWayBoundScale_LetsLaterSourceChangesReachTheViewAfterTheNextRun() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, VisualElement.ScaleProperty);
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChange = WaitForAnyChangeAsync(view, CaptureValues(view), token);

		var runTask = new TadaAnimation().Animate(view, runTokenSource.Token);
		await firstChange;
		view.PropertyChanged += (_, e) =>
		{
			if (!runTokenSource.IsCancellationRequested && e.PropertyName == nameof(VisualElement.Scale))
			{
				runTokenSource.Cancel();
			}
		};

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		await CreateAnimation(nameof(HeartbeatAnimation)).Animate(view, token).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(laterSourceValue);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TheFirstAnimatedPropertyOfEveryAnimation))]
	public Task Animate_WithAVisualStateEnteredWhileItRuns_RaisesPropertyChangedForEveryLaterChange(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateViewInAVisualStateThatSets(property, stateValue);
		view.EnableAnimations();
		VisualStateManager.GoToState(view, "Normal").Should().BeTrue();
		view.SetValue(property, valueBeforeTheRun);
		var lastNotifiedValue = (double)view.GetValue(property);
		view.PropertyChanged += (_, e) => lastNotifiedValue = e.PropertyName == propertyName ? (double)view.GetValue(property) : lastNotifiedValue;
		var frames = 0;

		using (view.ObserveAnimationFrames(_ =>
		{
			if (++frames == frameToActOn)
			{
				VisualStateManager.GoToState(view, "Pressed");
			}
		}))
		{
			await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		}

		var valueAfterTheRun = (double)view.GetValue(property);
		var notifiedValueAfterTheRun = lastNotifiedValue;
		VisualStateManager.GoToState(view, "Normal");

		frames.Should().BeGreaterThan(frameToActOn);
		valueAfterTheRun.Should().Be(notifiedValueAfterTheRun, "the platform view must see the value the view reports");
		((double)view.GetValue(property)).Should().Be(lastNotifiedValue);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TheFirstAnimatedPropertyOfEveryAnimation))]
	public Task Animate_OnAPropertyThatAStyleSets_LetsTheNextStyleApplyAfterTheRun(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		view.ClearValue(property);
		view.Style = CreateStyleThatSets(property, valueBeforeTheRun);

		await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		view.Style = CreateStyleThatSets(property, laterSourceValue);

		((double)view.GetValue(property)).Should().Be(laterSourceValue);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TheFirstAnimatedPropertyOfEveryAnimation))]
	public Task Animate_OnAPropertyWithAnEarlierAppValueUnderAOneWayBinding_KeepsTheAppValueAboveTheBinding(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, property);
		view.SetValue(property, valueBeforeTheRun);

		await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		((double)view.GetValue(property)).Should().Be(valueBeforeTheRun, "an earlier app value outranks a OneWay binding and the run leaves it as it found it");
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TheFirstAnimatedPropertyOfEveryAnimation))]
	public Task Animate_OnATwoWayBoundProperty_EndsWithTheSourceAtTheOriginalValue(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalValue = (double)view.GetValue(property);
		var source = new BindingSource { Value = originalValue };
		view.SetBinding(property, new Binding(nameof(BindingSource.Value), BindingMode.TwoWay, source: source));

		await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);

		source.Value.Should().Be(originalValue);
		((double)view.GetValue(property)).Should().Be(originalValue);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TheFirstAnimatedPropertyOfEveryAnimation))]
	public Task Animate_CancelledWhileItRunsOnAOneWayBoundProperty_LetsLaterSourceChangesReachTheView(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, property);
		var originalValue = (double)view.GetValue(property);
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);

		var runTask = CreateAnimation(animationName).Animate(view, cancellation.Token);
		await WaitForFramesAsync(view, frameToActOn, token);
		await cancellation.CancelAsync();
		var exception = await Record.ExceptionAsync(() => runTask.WaitAsync(waitTimeout, token));
		source.Value = laterSourceValue;

		exception.Should().BeAssignableTo<OperationCanceledException>();
		originalValue.Should().NotBe(laterSourceValue);
		((double)view.GetValue(property)).Should().Be(laterSourceValue);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(TheFirstAnimatedPropertyOfEveryAnimation))]
	public Task Animate_InterruptedByCancelAnimationsOnAOneWayBoundProperty_LetsLaterSourceChangesReachTheView(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWayAndGetSource(view, property);

		var runTask = CreateAnimation(animationName).Animate(view, token);
		await WaitForFramesAsync(view, frameToActOn, token);
		view.CancelAnimations();
		await runTask.WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		((double)view.GetValue(property)).Should().Be(laterSourceValue);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(FadeScaleOrRotateAnimations))]
	public Task FadeScaleOrRotateAnimation_WhileItRuns_IsRunningUnderMauisHandleAndStopsForCancelAnimations(string animationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var (property, handle) = GetPropertyAndMauiHandle(animationName);
		var originalValue = (double)view.GetValue(property);

		var runTask = CreateAnimation(animationName).Animate(view, token);
		await WaitForFramesAsync(view, frameToActOn, token);
		var wasRunningUnderMauisHandle = view.AnimationIsRunning(handle);
		view.CancelAnimations();
		await runTask.WaitAsync(waitTimeout, token);

		wasRunningUnderMauisHandle.Should().BeTrue();
		view.AnimationIsRunning(handle).Should().BeFalse();
		((double)view.GetValue(property)).Should().Be(originalValue);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ScaleAnimation_WhenTheAppStartsItsOwnScaleToAsync_LeavesTheScaleToTheApp() => RunOnSingleThreadAsync(async token =>
	{
		const double appsTargetScale = 1.7;
		var view = CreateAnimatedViewWithNonDefaultValues();

		var runTask = new ScaleAnimation { Length = functionalTestLength }.Animate(view, token);
		await WaitForFramesAsync(view, frameToActOn, token);
		await MauiViewExtensions.ScaleToAsync(view, appsTargetScale, 64, Easing.Linear, token).WaitAsync(waitTimeout, token);
		await runTask.WaitAsync(waitTimeout, token);

		view.Scale.Should().BeApproximately(appsTargetScale, precision);
	}, TestContext.Current.CancellationToken);

	static (BindableProperty Property, string Handle) GetPropertyAndMauiHandle(string animationName) => animationName switch
	{
		nameof(FadeAnimation) => (VisualElement.OpacityProperty, nameof(MauiViewExtensions.FadeToAsync)),
		nameof(ScaleAnimation) => (VisualElement.ScaleProperty, nameof(MauiViewExtensions.ScaleToAsync)),
		nameof(RotateAnimation) => (VisualElement.RotationProperty, nameof(MauiViewExtensions.RotateToAsync)),
		nameof(FlipHorizontalAnimation) => (VisualElement.RotationYProperty, nameof(MauiViewExtensions.RotateYToAsync)),
		nameof(FlipVerticalAnimation) => (VisualElement.RotationXProperty, nameof(MauiViewExtensions.RotateXToAsync)),
		_ => throw new ArgumentOutOfRangeException(nameof(animationName), animationName, null)
	};

	static Label CreateViewInAVisualStateThatSets(BindableProperty property, double value)
	{
		var view = new Label();
		var pressedState = new VisualState { Name = "Pressed" };
		pressedState.Setters.Add(new Setter { Property = property, Value = value });
		VisualStateManager.SetVisualStateGroups(view, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = "Normal" }, pressedState } }]);

		return view;
	}

	static Style CreateStyleThatSets(BindableProperty property, double value) => new(typeof(Label))
	{
		Setters = { new Setter { Property = property, Value = value } }
	};

	static BindingSource BindOneWayAndGetSource(VisualElement view, BindableProperty property)
	{
		var source = new BindingSource { Value = (double)view.GetValue(property) };
		view.SetBinding(property, new Binding(nameof(BindingSource.Value), BindingMode.OneWay, source: source));

		return source;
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
			nameof(BounceAnimation) => new BounceAnimation(),
			nameof(HeartbeatAnimation) => new HeartbeatAnimation(),
			nameof(RubberBandAnimation) => new RubberBandAnimation(),
			nameof(ShakeAnimation) => new ShakeAnimation(),
			nameof(SwingAnimation) => new SwingAnimation(),
			nameof(TadaAnimation) => new TadaAnimation(),
			nameof(WobbleAnimation) => new WobbleAnimation(),
			_ => throw new ArgumentOutOfRangeException(nameof(animationName), animationName, null)
		};
		animation.Length = Math.Min(animation.Length, functionalTestLength);

		return animation;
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