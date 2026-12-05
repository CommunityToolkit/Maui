using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.Behaviors;

namespace CommunityToolkit.Maui.DeviceTests;

// An AnimationBehavior triggered again during its animation (a second tap) cancels the running animation and starts a new one, and the
// cancelled animation continues on the UI thread from inside that cancellation. So the tests need the platform's own animation ticker and
// UI thread.
[Category(TestCategory.FadeAnimation)]
[Collection(TestCollections.DisableParallelization)]
public class FadeAnimationTests : FadeScaleOrRotateAnimationTestBase<FadeAnimation>
{
	const double originalOpacity = 0.9;
	const double fadedOpacity = 0.2;
	const double opacityTolerance = 0.001;

	// Length covers fading out and back (discussions/1231): 800 ms each way gives the Fade-only tests below more frames in each fade, to start the next animation in the middle of it or to show the easing's overshoot, even on a slow emulator
	const uint fadeLength = 1600;

	protected override IReadOnlyList<(BindableProperty Property, double Value)> OriginalValues { get; } = [(VisualElement.OpacityProperty, originalOpacity)];

	protected override BindableProperty PeakProperty => VisualElement.OpacityProperty;

	protected override double PeakValue => fadedOpacity;

	protected override string MauiAnimationHandle => nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync);

	// .NET MAUI clamps Opacity to 0..1, so a frame that overshoots it must not come back as an external value (AnimationWriteContract.md M11)
	[Theory]
	[InlineData(0.8, 0.0)]
	[InlineData(0.2, 1.0)]
	public async Task FadeWhoseEasingOvershootsPastZeroOrOneEndsAtTheOriginalOpacity(double originalOpacityOfTheView, double opacityToFadeTo)
	{
		SetupBuilder();

		IReadOnlyList<(BindableProperty Property, double Value)> originalValues = [(VisualElement.OpacityProperty, originalOpacityOfTheView)];
		var view = CreateAnimatedView(originalValues);
		var lastNotifiedOpacity = view.Opacity;
		view.PropertyChanged += (_, e) => lastNotifiedOpacity = e.PropertyName == nameof(VisualElement.Opacity) ? view.Opacity : lastNotifiedOpacity;

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			await new FadeAnimation { Opacity = opacityToFadeTo, Easing = Easing.SpringOut, Length = fadeLength }.Animate(view).WaitAsync(waitTimeout);

			await AssertStaysAtOriginalValuesAsync(handler, view, originalValues, nativeStateAtRest, "after a fade whose easing overshot past 0 or 1");
			Assert.Equal(lastNotifiedOpacity, view.Opacity);

			view.Style = new Style(view.GetType()) { Setters = { new Setter { Property = VisualElement.OpacityProperty, Value = 0.5 } } };

			var mismatch = FindNativeMismatch(handler, view);
			Assert.True(mismatch is null, $"{mismatch} (after a later Style)");
			Assert.Equal(originalOpacityOfTheView, view.Opacity, opacityTolerance);
			Assert.Equal(lastNotifiedOpacity, view.Opacity);
		});
	}

	// An animation started mid-fade must not take the partially faded opacity as the one to return to: the view would stay dim, also after
	// every later animation.
	[Fact]
	public async Task AnimationBehaviorTriggeredWhileFadingOutReturnsToOriginalOpacity()
	{
		SetupBuilder();

		var animation = new ObservedAnimation(new FadeAnimation { Opacity = fadedOpacity, Length = fadeLength });
		var behavior = new AnimationBehavior { AnimationType = animation };
		var border = CreateBorder(behavior);

		await AttachAndRun(border, async handler =>
		{
			await border.OnLoadedAsync();
			await EnableAnimationsAsync(handler);

			Task? fadedAgainTask = null;
			await StartAndActMidRunAsync(border, VisualElement.OpacityProperty,
				opacities => opacities.All(opacity => opacity > fadedOpacity + opacityTolerance) && opacities[^1] < originalOpacity - 0.2,
				() => animation.Trigger(behavior, CancellationToken.None), () => fadedAgainTask = TriggerAgainAndWaitForFadeOutAsync(border, behavior), _ => animation.WaitForEndedAnimationsAsync(1));

			Assert.NotNull(fadedAgainTask);
			await AssertOriginalOpacityAfterTriggeredAgainAsync(handler, border, behavior, animation, fadedAgainTask);
		});
	}

	[Fact]
	public async Task AnimationBehaviorTriggeredWhileFadingBackReturnsToOriginalOpacity()
	{
		SetupBuilder();

		var animation = new ObservedAnimation(new FadeAnimation { Opacity = fadedOpacity, Length = fadeLength });
		var behavior = new AnimationBehavior { AnimationType = animation };
		var border = CreateBorder(behavior);

		await AttachAndRun(border, async handler =>
		{
			await border.OnLoadedAsync();
			await EnableAnimationsAsync(handler);

			Task? fadedAgainTask = null;
			await StartAndActMidRunAsync(border, VisualElement.OpacityProperty,
				opacities => opacities.Any(opacity => opacity <= fadedOpacity + opacityTolerance) && opacities[^1] >= fadedOpacity + 0.3 && opacities[^1] < originalOpacity - opacityTolerance,
				() => animation.Trigger(behavior, CancellationToken.None), () => fadedAgainTask = TriggerAgainAndWaitForFadeOutAsync(border, behavior), _ => animation.WaitForEndedAnimationsAsync(1));

			Assert.NotNull(fadedAgainTask);
			await AssertOriginalOpacityAfterTriggeredAgainAsync(handler, border, behavior, animation, fadedAgainTask);
		});
	}

	// Without AnimationBehavior nothing cancels the running animation first; the replaced animation must also not fade the view back over
	// the new one.
	[Fact]
	public async Task FadeAnimationStartedWhileAnotherFadesTheViewReturnsToOriginalOpacity()
	{
		SetupBuilder();

		var firstAnimation = new FadeAnimation { Opacity = fadedOpacity, Length = fadeLength };
		var secondAnimation = new FadeAnimation { Opacity = fadedOpacity, Length = fadeLength };
		var border = CreateBorder();

		await AttachAndRun(border, async handler =>
		{
			await border.OnLoadedAsync();
			await EnableAnimationsAsync(handler);

			Task? fadedAgainTask = null;
			Task? secondFade = null;

			// Started at the faded opacity, the second animation would fade to the opacity the view already has, which raises no PropertyChanged
			var firstFade = await StartAndActMidRunAsync(border, VisualElement.OpacityProperty, opacity => opacity < originalOpacity - 0.2 && opacity > fadedOpacity + opacityTolerance,
				() => firstAnimation.Animate(border), () =>
				{
					fadedAgainTask = WaitForOpacityAsync(border, opacity => opacity <= fadedOpacity + opacityTolerance);
					secondFade = secondAnimation.Animate(border);
				});
			Assert.NotNull(secondFade);
			Assert.NotNull(fadedAgainTask);
			await Task.WhenAll(firstFade, secondFade).WaitAsync(waitTimeout);

			// The wait task completes through a continuation, so it can trail the end of the run by a moment
			Assert.True(await Record.ExceptionAsync(() => fadedAgainTask) is null, "The second animation did not fade the view out.");
			AssertOpacity(handler, border, originalOpacity, "after both animations ended");
		});
	}

	protected override FadeAnimation CreateAnimation() => new() { Opacity = fadedOpacity, Length = runLength };

	protected override Task<bool> StartAppsMauiAnimation(VisualElement view, double target) => view.FadeToAsync(target, runLength, Easing.Linear);

	static Task TriggerAgainAndWaitForFadeOutAsync(VisualElement view, AnimationBehavior behavior)
	{
		var fadedAgainTask = WaitForOpacityAsync(view, opacity => opacity <= fadedOpacity + opacityTolerance);
		behavior.AnimateCommand.Execute(CancellationToken.None);
		return fadedAgainTask;
	}

	static async Task AssertOriginalOpacityAfterTriggeredAgainAsync(IPlatformViewHandler handler, VisualElement view, AnimationBehavior behavior, ObservedAnimation animation, Task fadedAgainTask)
	{
		await animation.WaitForEndedAnimationsAsync(2);

		// The wait task completes through a continuation, so it can trail the end of the run by a moment
		Assert.True(await Record.ExceptionAsync(() => fadedAgainTask) is null, "The animation triggered again did not fade the view out.");
		AssertOpacity(handler, view, originalOpacity, "after the animation triggered again");

		behavior.AnimateCommand.Execute(CancellationToken.None);
		await animation.WaitForEndedAnimationsAsync(1);

		AssertOpacity(handler, view, originalOpacity, "after a later animation");
	}

	static Border CreateBorder(AnimationBehavior? behavior = null)
	{
		var border = new Border
		{
			WidthRequest = 100,
			HeightRequest = 100,
			BackgroundColor = Colors.Green,
			Opacity = originalOpacity
		};

		if (behavior is not null)
		{
			border.Behaviors.Add(behavior);
		}

		return border;
	}

	static void AssertOpacity(IPlatformViewHandler handler, VisualElement view, double expected, string when)
	{
		Assert.True(Math.Abs(view.Opacity - expected) <= opacityTolerance, $"The view's Opacity is {view.Opacity} {when}, expected {expected}.");

		var nativeOpacity = GetNativeOpacity(handler);
		Assert.True(Math.Abs(nativeOpacity - expected) <= opacityTolerance, $"The platform view's opacity is {nativeOpacity} {when}, expected {expected}.");
	}

	static Task WaitForOpacityAsync(VisualElement view, params Func<double, bool>[] conditionsInOrder) => WaitForValueAsync(view, VisualElement.OpacityProperty, conditionsInOrder);
}