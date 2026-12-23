using System.ComponentModel;
using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

public class AnimatedPropertyBindingTests : BaseAnimationTest
{
	const double laterSourceValue = 0.35;

	public static TheoryData<string, string> AnimatedPropertiesOfEveryAnimation { get; } = new()
	{
		{ nameof(FadeAnimation), nameof(VisualElement.Opacity) },
		{ nameof(ScaleAnimation), nameof(VisualElement.Scale) },
		{ nameof(RotateAnimation), nameof(VisualElement.Rotation) },
		{ nameof(FlipHorizontalAnimation), nameof(VisualElement.RotationY) },
		{ nameof(FlipVerticalAnimation), nameof(VisualElement.RotationX) },
		{ nameof(BounceAnimation), nameof(VisualElement.TranslationY) },
		{ nameof(HeartbeatAnimation), nameof(VisualElement.Scale) },
		{ nameof(RubberBandAnimation), nameof(VisualElement.ScaleX) },
		{ nameof(RubberBandAnimation), nameof(VisualElement.ScaleY) },
		{ nameof(ShakeAnimation), nameof(VisualElement.TranslationX) },
		{ nameof(SwingAnimation), nameof(VisualElement.Rotation) },
		{ nameof(SwingAnimation), nameof(VisualElement.AnchorY) },
		{ nameof(TadaAnimation), nameof(VisualElement.Scale) },
		{ nameof(TadaAnimation), nameof(VisualElement.Rotation) },
		{ nameof(WobbleAnimation), nameof(VisualElement.TranslationX) },
		{ nameof(WobbleAnimation), nameof(VisualElement.Rotation) },
	};

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimatedPropertiesOfEveryAnimation))]
	public Task Animate_OnAOneWayBoundProperty_LaterSourceChangesStillReachTheView(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWay(view, property);
		var animation = CreateAnimation(animationName);

		await animation.Animate(view, token).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		((double)view.GetValue(property)).Should().Be(laterSourceValue);
	}, TestContext.Current.CancellationToken);

	[Theory(Timeout = (int)TestDuration.Long)]
	[MemberData(nameof(AnimatedPropertiesOfEveryAnimation))]
	public Task Animate_TwiceWithAnEqualSourceRefreshBetween_LaterSourceChangesStillReachTheView(string animationName, string propertyName) => RunOnSingleThreadAsync(async token =>
	{
		var property = GetAnimatableProperty(propertyName);
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWay(view, property);

		await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);

		// A view model that refreshes a property with its current value makes the binding store a new box without a PropertyChanged on the view
		source.Value = (double)view.GetValue(property);
		await CreateAnimation(animationName).Animate(view, token).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		((double)view.GetValue(property)).Should().Be(laterSourceValue);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task FadeAnimation_TwiceWithABindingContextOfAnEqualValueBetween_LaterBindingContextsStillReachTheView() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		view.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(BindingSource.Value), BindingMode.OneWay));
		view.BindingContext = new BindingSource { Value = view.Opacity };

		await CreateAnimation(nameof(FadeAnimation)).Animate(view, token).WaitAsync(waitTimeout, token);

		// A recycled CollectionView cell gets the next item, which can hold the same value
		view.BindingContext = new BindingSource { Value = view.Opacity };
		await CreateAnimation(nameof(FadeAnimation)).Animate(view, token).WaitAsync(waitTimeout, token);
		view.BindingContext = new BindingSource { Value = laterSourceValue };

		view.Opacity.Should().Be(laterSourceValue);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task HeartbeatAnimationThroughAnimationBehavior_OnAOneWayBoundScale_LaterSourceChangesStillReachTheView() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWay(view, VisualElement.ScaleProperty);
		var animation = new ObservedAnimation(new HeartbeatAnimation { Length = functionalTestLength });
		view.Behaviors.Add(new AnimationBehavior { AnimationType = animation });

		((AnimationBehavior)view.Behaviors[0]).AnimateCommand.Execute(token);
		await animation.WaitForEndedAnimationsAsync(1, token);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(laterSourceValue);
	}, TestContext.Current.CancellationToken);

	// What .NET MAUI's own animations do in the same situation: ScaleToAsync writes through the CLR setter, so the binding stays but is outranked
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task MauiScaleToAsync_ThereAndBack_OnAOneWayBoundScale_LaterSourceChangesNoLongerReachTheView() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalScale = view.Scale;
		var source = BindOneWay(view, VisualElement.ScaleProperty);

		await view.ScaleToAsync(1.5, functionalTestLength / 2, Easing.Linear, token).WaitAsync(waitTimeout, token);
		await view.ScaleToAsync(originalScale, functionalTestLength / 2, Easing.Linear, token).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(originalScale);
	}, TestContext.Current.CancellationToken);

	// The exact calls of v17.0.0's FadeAnimation: FadeToAsync to Opacity, then FadeToAsync back to the original opacity
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task MauiFadeToAsync_ThereAndBackLikeV17FadeAnimation_OnAOneWayBoundOpacity_LaterSourceChangesNoLongerReachTheView() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalOpacity = view.Opacity;
		var source = BindOneWay(view, VisualElement.OpacityProperty);

		await view.FadeToAsync(0.3, functionalTestLength / 2, Easing.Linear, token).WaitAsync(waitTimeout, token);
		await view.FadeToAsync(originalOpacity, functionalTestLength / 2, Easing.Linear, token).WaitAsync(waitTimeout, token);
		source.Value = laterSourceValue;

		view.Opacity.Should().Be(originalOpacity);
	}, TestContext.Current.CancellationToken);

	[Fact]
	public void ManualWrite_OnAOneWayBoundProperty_OutranksTheBindingWithoutRemovingIt()
	{
		var view = new Label();
		var source = BindOneWay(view, VisualElement.ScaleProperty);

		view.Scale = 2;
		source.Value = laterSourceValue;
		var scaleWhileOutranked = view.Scale;
		view.ClearValue(VisualElement.ScaleProperty);

		scaleWhileOutranked.Should().Be(2);
		view.Scale.Should().Be(laterSourceValue);
	}

	[Fact]
	public void SetValueFromRenderer_OnAOneWayBoundProperty_GivesWayToTheNextSourceChange()
	{
		var view = new Label();
		var source = BindOneWay(view, VisualElement.ScaleProperty);

		view.SetValueFromRenderer(VisualElement.ScaleProperty, 2.0);
		var scaleAfterWrite = view.Scale;
		source.Value = laterSourceValue;

		scaleAfterWrite.Should().Be(2);
		view.Scale.Should().Be(laterSourceValue);
	}

	[Fact]
	public void SetValueFromRenderer_OverAManualWriteThatOutranksTheBinding_KeepsTheManualWriteAboveTheBinding()
	{
		var view = new Label();
		var source = BindOneWay(view, VisualElement.ScaleProperty);
		view.Scale = 2;

		view.SetValueFromRenderer(VisualElement.ScaleProperty, 3.0);
		source.Value = laterSourceValue;

		view.Scale.Should().Be(2);
	}

	[Fact]
	public void SetValueFromRenderer_OnATwoWayBoundProperty_StillWritesTheSource()
	{
		var view = new Label();
		var source = new BindingSource { Value = 1 };
		view.SetBinding(VisualElement.ScaleProperty, new Binding(nameof(BindingSource.Value), BindingMode.TwoWay, source: source));

		view.SetValueFromRenderer(VisualElement.ScaleProperty, 2.0);

		source.Value.Should().Be(2);
	}

	[Fact]
	public void ManualWrite_OverAStyleSetter_OutranksTheNextStyle()
	{
		var view = new Label { Style = CreateScaleStyle(1.5) };

		view.Scale = 2;
		view.Style = CreateScaleStyle(laterSourceValue);

		view.Scale.Should().Be(2);
	}

	[Fact]
	public void SetValueFromRenderer_OverAStyleSetter_GivesWayToTheNextStyle()
	{
		var view = new Label { Style = CreateScaleStyle(1.5) };

		view.SetValueFromRenderer(VisualElement.ScaleProperty, 2.0);
		view.Style = CreateScaleStyle(laterSourceValue);

		view.Scale.Should().Be(laterSourceValue);
	}

	[Fact]
	public void ManualWrite_OnADynamicResource_DropsTheResourceLink()
	{
		var view = new Label { Resources = new ResourceDictionary { ["scale"] = 1.5 } };
		view.SetDynamicResource(VisualElement.ScaleProperty, "scale");

		view.Scale = 2;
		view.Resources["scale"] = laterSourceValue;

		view.Scale.Should().Be(2);
	}

	[Fact]
	public void SetValueFromRenderer_OnADynamicResource_DropsTheResourceLinkLikeAManualWrite()
	{
		var view = new Label { Resources = new ResourceDictionary { ["scale"] = 1.5 } };
		view.SetDynamicResource(VisualElement.ScaleProperty, "scale");

		view.SetValueFromRenderer(VisualElement.ScaleProperty, 2.0);
		view.Resources["scale"] = laterSourceValue;

		view.Scale.Should().Be(2);
	}

	// The red rows set their values locally before binding: SetBinding must hand the property to the binding, or those rows would fail without any animation
	[Fact]
	public void SourceChange_OnAOneWayBindingThatReplacedLocalValues_ReachesTheViewWithoutAnyAnimation()
	{
		foreach (var (name, property) in animatableProperties)
		{
			var view = CreateAnimatedViewWithNonDefaultValues();
			var source = BindOneWay(view, property);

			source.Value = laterSourceValue;

			((double)view.GetValue(property)).Should().Be(laterSourceValue, name);
		}
	}

	// A value whose change raises no PropertyChanged never reaches the platform view, whose handler only hears PropertyChanged
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task HeartbeatAnimation_WithAnAppWriteWhileItRunsOnAOneWayBoundScale_RaisesPropertyChangedForEveryLaterChangeOfTheScale() => RunOnSingleThreadAsync(async token =>
	{
		const double appsScale = 2;
		var view = CreateAnimatedViewWithNonDefaultValues();
		var source = BindOneWay(view, VisualElement.ScaleProperty);
		var lastNotifiedScale = view.Scale;
		view.PropertyChanged += (_, e) => lastNotifiedScale = e.PropertyName == nameof(VisualElement.Scale) ? view.Scale : lastNotifiedScale;
		var frames = 0;

		using (view.ObserveAnimationFrames(_ =>
		{
			if (++frames == 3)
			{
				view.Scale = appsScale;
			}
		}))
		{
			await new HeartbeatAnimation { Length = functionalTestLength }.Animate(view, token).WaitAsync(waitTimeout, token);
		}

		source.Value = laterSourceValue;

		frames.Should().BeGreaterThan(3);
		view.Scale.Should().Be(lastNotifiedScale);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task HeartbeatAnimation_WithAVisualStateChangeWhileItRuns_RaisesPropertyChangedForEveryLaterChangeOfTheScale() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateViewInAVisualStateThatSetsScale(0.95);
		view.EnableAnimations();
		VisualStateManager.GoToState(view, "Normal").Should().BeTrue();
		view.Scale = 0.8;
		var lastNotifiedScale = view.Scale;
		view.PropertyChanged += (_, e) => lastNotifiedScale = e.PropertyName == nameof(VisualElement.Scale) ? view.Scale : lastNotifiedScale;
		var frames = 0;

		using (view.ObserveAnimationFrames(_ =>
		{
			if (++frames == 3)
			{
				VisualStateManager.GoToState(view, "Pressed");
			}
		}))
		{
			await new HeartbeatAnimation { Length = functionalTestLength }.Animate(view, token).WaitAsync(waitTimeout, token);
		}

		var scaleAfterTheRun = view.Scale;
		var notifiedScaleAfterTheRun = lastNotifiedScale;
		VisualStateManager.GoToState(view, "Normal");

		frames.Should().BeGreaterThan(3);
		scaleAfterTheRun.Should().Be(0.95, "the pressed state still applies after the run");
		scaleAfterTheRun.Should().Be(notifiedScaleAfterTheRun);
		view.Scale.Should().Be(lastNotifiedScale);
		view.Scale.Should().Be(0.8);
	}, TestContext.Current.CancellationToken);

	[Fact]
	public void SetValueFromRenderer_OverAnAppWriteMadeMeanwhile_LetsTheNextOneWaySourceChangeSurfaceTheAppWriteWithoutPropertyChanged()
	{
		var view = new Label();
		var source = BindOneWay(view, VisualElement.ScaleProperty);
		view.SetValueFromRenderer(VisualElement.ScaleProperty, 3.0);
		view.Scale = 2;
		view.SetValueFromRenderer(VisualElement.ScaleProperty, 1.0);
		var scaleChanges = 0;
		view.PropertyChanged += (_, e) => scaleChanges += e.PropertyName == nameof(VisualElement.Scale) ? 1 : 0;

		source.Value = laterSourceValue;

		view.Scale.Should().Be(2);
		scaleChanges.Should().Be(0);
	}

	[Fact]
	public void SetValueFromRenderer_OverAOneWaySourceChangeMadeMeanwhile_LetsTheNextStyleSurfaceTheSourceValueWithoutPropertyChanged()
	{
		var view = new Label();
		var source = BindOneWay(view, VisualElement.ScaleProperty);
		view.SetValueFromRenderer(VisualElement.ScaleProperty, 3.0);
		source.Value = laterSourceValue;
		view.SetValueFromRenderer(VisualElement.ScaleProperty, 3.0);
		view.SetValueFromRenderer(VisualElement.ScaleProperty, 1.0);
		var scaleChanges = 0;
		view.PropertyChanged += (_, e) => scaleChanges += e.PropertyName == nameof(VisualElement.Scale) ? 1 : 0;

		view.Style = CreateScaleStyle(1.5);

		view.Scale.Should().Be(laterSourceValue);
		scaleChanges.Should().Be(0);
	}

	[Fact]
	public void ManualWrite_UnderAVisualStateSetter_StaysHidden()
	{
		var view = CreateViewInAVisualStateThatSetsScale(0.9);

		view.Scale = 2;

		view.Scale.Should().Be(0.9);
	}

	[Fact]
	public void SetValueFromRenderer_UnderAVisualStateSetter_Shows()
	{
		var view = CreateViewInAVisualStateThatSetsScale(0.9);

		view.SetValueFromRenderer(VisualElement.ScaleProperty, 2.0);

		view.Scale.Should().Be(2);
	}

	[Fact]
	public void SetValueFromRenderer_WriteOfTheCurrentValue_StoresANewBoxWithoutRaisingPropertyChanged()
	{
		var view = new Label();
		view.SetValueFromRenderer(VisualElement.TranslationYProperty, 5.0);
		var storedValue = view.GetValue(VisualElement.TranslationYProperty);
		var translationYChanges = 0;
		view.PropertyChanged += (_, e) => translationYChanges += e.PropertyName == nameof(VisualElement.TranslationY) ? 1 : 0;

		view.SetValueFromRenderer(VisualElement.TranslationYProperty, 5.0);

		translationYChanges.Should().Be(0);
		view.GetValue(VisualElement.TranslationYProperty).Should().NotBeSameAs(storedValue);
	}

	static Label CreateViewInAVisualStateThatSetsScale(double scale)
	{
		var view = new Label();
		var pressedState = new VisualState { Name = "Pressed" };
		pressedState.Setters.Add(new Setter { Property = VisualElement.ScaleProperty, Value = scale });
		VisualStateManager.SetVisualStateGroups(view, [new VisualStateGroup { Name = "CommonStates", States = { new VisualState { Name = "Normal" }, pressedState } }]);
		VisualStateManager.GoToState(view, "Pressed").Should().BeTrue();

		return view;
	}

	static Style CreateScaleStyle(double scale) => new(typeof(Label))
	{
		Setters = { new Setter { Property = VisualElement.ScaleProperty, Value = scale } }
	};

	static BindingSource BindOneWay(VisualElement view, BindableProperty property)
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