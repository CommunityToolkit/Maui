using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// MAUI keeps playing the rest of a frame's keyframes after code inside one of its writes aborts the run, and it raises BatchCommitted from a captured invocation list
public class KeyframeAnimationCancelledInsideAFrameTests : BaseAnimationTest
{
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_CancelledByAScalePropertyChangedHandler_ReturnsRotationToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChangeTask = WaitForAnyChangeAsync(view, CaptureValues(view), token);

		var runTask = new TadaAnimation().Animate(view, runTokenSource.Token);
		await firstChangeTask;
		CancelOnNextChange(view, nameof(VisualElement.Scale), runTokenSource);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task RubberBandAnimation_CancelledByAScaleXPropertyChangedHandler_ReturnsScaleYToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChangeTask = WaitForAnyChangeAsync(view, CaptureValues(view), token);

		var runTask = new RubberBandAnimation().Animate(view, runTokenSource.Token);
		await firstChangeTask;
		CancelOnNextChange(view, nameof(VisualElement.ScaleX), runTokenSource);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task WobbleAnimation_CancelledByATranslationXPropertyChangedHandler_ReturnsTranslationXAndRotationToTheirOriginalValues() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChangeTask = WaitForAnyChangeAsync(view, CaptureValues(view), token);

		var runTask = new WobbleAnimation().Animate(view, runTokenSource.Token);
		await firstChangeTask;
		CancelOnNextChange(view, nameof(VisualElement.TranslationX), runTokenSource);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	// 16 ms frames never land exactly on the 0.2 boundary of a 1000 ms run, so the frame that ends the first beat also starts the second
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task HeartbeatAnimation_CancelledByAScalePropertyChangedHandlerInTheFrameThatEndsTheFirstBeat_ReturnsScaleToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var animation = new HeartbeatAnimation { Length = 1000 };
		var beatScale = view.Scale * animation.MaximumScale;
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(VisualElement.Scale) && Math.Abs(view.Scale - beatScale) < 1e-9)
			{
				runTokenSource.Cancel();
			}
		};

		var runTask = animation.Animate(view, runTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task SwingAnimation_CancelledByARotationPropertyChangedHandlerInTheFrameThatEndsTheFirstSwing_ReturnsRotationToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var animation = new SwingAnimation { Length = 1000 };
		var firstSwingRotation = view.Rotation + animation.RotationAngle;
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(VisualElement.Rotation) && Math.Abs(view.Rotation - firstSwingRotation) < 1e-9)
			{
				runTokenSource.Cancel();
			}
		};

		var runTask = animation.Animate(view, runTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	// The frame that writes the first swing's end value also plays the second swing's keyframe, after the cancel inside that write
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ShakeAnimation_CancelledByATranslationXPropertyChangedHandlerInTheFrameThatEndsTheFirstSwing_ReturnsTranslationXToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var animation = new ShakeAnimation { Length = 1000 };
		var firstSwingTranslationX = view.TranslationX - animation.StartFactor;
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(VisualElement.TranslationX) && Math.Abs(view.TranslationX - firstSwingTranslationX) < 1e-9)
			{
				runTokenSource.Cancel();
			}
		};

		var runTask = animation.Animate(view, runTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task ShakeAnimation_CancelledByABatchCommittedHandlerSubscribedBeforeTheRun_ReturnsTranslationXToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var originalTranslationX = view.TranslationX;
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		view.BatchCommitted += (_, _) =>
		{
			if (!runTokenSource.IsCancellationRequested && Math.Abs(view.TranslationX - originalTranslationX) > 1)
			{
				runTokenSource.Cancel();
			}
		};

		var runTask = new ShakeAnimation { Length = 2000 }.Animate(view, runTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task BounceAnimation_CancelledByATranslationYPropertyChangedHandlerInTheFrameThatEndsTheFirstRise_ReturnsTranslationYToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var animation = new BounceAnimation { Length = 1000 };
		var firstRiseTranslationY = view.TranslationY - animation.Distance;
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(VisualElement.TranslationY) && Math.Abs(view.TranslationY - firstRiseTranslationY) < 1e-9)
			{
				runTokenSource.Cancel();
			}
		};

		var runTask = animation.Animate(view, runTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runTask.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_ReplacedByAScaleAnimationStartedFromAScalePropertyChangedHandler_ReturnsTheViewToItsOriginalValues() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var firstChangeTask = WaitForAnyChangeAsync(view, CaptureValues(view), token);
		Task? replacingRunTask = null;

		var runTask = new TadaAnimation().Animate(view, token);
		await firstChangeTask;
		view.PropertyChanged += (_, e) =>
		{
			if (replacingRunTask is null && e.PropertyName == nameof(VisualElement.Scale))
			{
				replacingRunTask = new ScaleAnimation { Length = functionalTestLength }.Animate(view, token);
			}
		};

		await runTask.WaitAsync(waitTimeout, token);
		await (replacingRunTask ?? throw new InvalidOperationException("The Scale PropertyChanged handler did not start the replacing run.")).WaitAsync(waitTimeout, token);
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_ReplacedByAHeartbeatAnimationStartedFromAScalePropertyChangedHandler_ReturnsTheViewToItsOriginalValues() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var firstChangeTask = WaitForAnyChangeAsync(view, CaptureValues(view), token);
		Task? replacingRunTask = null;

		var runTask = new TadaAnimation().Animate(view, token);
		await firstChangeTask;
		view.PropertyChanged += (_, e) =>
		{
			if (replacingRunTask is null && e.PropertyName == nameof(VisualElement.Scale))
			{
				replacingRunTask = new HeartbeatAnimation { Length = functionalTestLength }.Animate(view, token);
			}
		};

		await runTask.WaitAsync(waitTimeout, token);
		await (replacingRunTask ?? throw new InvalidOperationException("The Scale PropertyChanged handler did not start the replacing run.")).WaitAsync(waitTimeout, token);
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	// BindableObject applies the ended run's restore only after the handler returns, so the replacing run starts while the view still shows the ended run's last frame
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(nameof(ShakeAnimation), nameof(VisualElement.TranslationX), nameof(ShakeAnimation))]
	[InlineData(nameof(WobbleAnimation), nameof(VisualElement.TranslationX), nameof(WobbleAnimation))]
	[InlineData(nameof(BounceAnimation), nameof(VisualElement.TranslationY), nameof(BounceAnimation))]
	[InlineData(nameof(WobbleAnimation), nameof(VisualElement.Rotation), nameof(SwingAnimation))]
	[InlineData(nameof(SwingAnimation), nameof(VisualElement.Rotation), nameof(TadaAnimation))]
	[InlineData(nameof(RubberBandAnimation), nameof(VisualElement.ScaleX), nameof(RubberBandAnimation))]
	[InlineData(nameof(TadaAnimation), nameof(VisualElement.Rotation), nameof(RotateAnimation))]
	[InlineData(nameof(TadaAnimation), nameof(VisualElement.Scale), nameof(TadaAnimation))]
	public Task KeyframeAnimation_ReplacedFromAPropertyChangedHandlerOfAPropertyBothAnimate_ReturnsTheViewToItsOriginalValues(string keyframeAnimationName, string propertyName, string replacingAnimationName) => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		var firstChangeTask = WaitForAnyChangeAsync(view, CaptureValues(view), token);
		Task? replacingRunTask = null;

		var runTask = CreateAnimation(keyframeAnimationName, 1000).Animate(view, token);
		await firstChangeTask;
		view.PropertyChanged += (_, e) =>
		{
			if (replacingRunTask is null && e.PropertyName == propertyName)
			{
				replacingRunTask = CreateAnimation(replacingAnimationName, functionalTestLength).Animate(view, token);
			}
		};

		await runTask.WaitAsync(waitTimeout, token);
		await (replacingRunTask ?? throw new InvalidOperationException($"The {propertyName} PropertyChanged handler did not start the replacing run.")).WaitAsync(waitTimeout, token);
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	// Replaced inside its own write, the keyframe animation hands the view over without returning it first (AnimationWriteContract.md, cell "Replaced inside a write"): returning it later would undo the new run's start
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_ReplacedByAScaleAnimationStartedFromAScalePropertyChangedHandler_GrowsTheScaleFromTheScaleTadaWasReplacedAt() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalScale = view.Scale;
		var replacingAnimation = new ScaleAnimation { Length = functionalTestLength };
		var firstChangeTask = WaitForAnyChangeAsync(view, CaptureValues(view), token);
		var scaleTadaWasReplacedAt = double.NaN;
		var scalesWrittenAfterTheReplacement = new List<double>();
		Task? replacingRunTask = null;

		var runTask = new TadaAnimation().Animate(view, token);
		await firstChangeTask;
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName != nameof(VisualElement.Scale))
			{
				return;
			}

			if (replacingRunTask is null)
			{
				scaleTadaWasReplacedAt = view.Scale;
				replacingRunTask = replacingAnimation.Animate(view, token);
			}
			else
			{
				scalesWrittenAfterTheReplacement.Add(view.Scale);
			}
		};

		await runTask.WaitAsync(waitTimeout, token);
		await (replacingRunTask ?? throw new InvalidOperationException("The Scale PropertyChanged handler did not start the replacing run.")).WaitAsync(waitTimeout, token);

		var scalesUpToThePeak = scalesWrittenAfterTheReplacement.TakeWhile(scale => Math.Abs(scale - replacingAnimation.Scale) > precision).ToList();
		scalesUpToThePeak.Count.Should().BeLessThan(scalesWrittenAfterTheReplacement.Count, "the ScaleAnimation reaches its peak");
		scalesUpToThePeak.Should().NotContain(originalScale, "the keyframe animation hands the view over without writing its original scale");
		scalesUpToThePeak.Should().OnlyContain(scale => scale >= scaleTadaWasReplacedAt, "the ScaleAnimation grows from the scale Tada was replaced at").And.BeInAscendingOrder("the ScaleAnimation never shrinks before its peak");
		view.Scale.Should().Be(originalScale, "the run ends at the original scale");
	}, TestContext.Current.CancellationToken);

	// Armed only after the run's first frame: the test ticker plays that frame inside Commit, before the run listens to its token
	static void CancelOnNextChange(VisualElement view, string propertyName, CancellationTokenSource runTokenSource)
	{
		view.PropertyChanged += (_, e) =>
		{
			if (!runTokenSource.IsCancellationRequested && e.PropertyName == propertyName)
			{
				runTokenSource.Cancel();
			}
		};
	}

	static BaseAnimation CreateAnimation(string animationName, uint length) => animationName switch
	{
		nameof(BounceAnimation) => new BounceAnimation { Length = length },
		nameof(RotateAnimation) => new RotateAnimation { Length = length },
		nameof(RubberBandAnimation) => new RubberBandAnimation { Length = length },
		nameof(ShakeAnimation) => new ShakeAnimation { Length = length },
		nameof(SwingAnimation) => new SwingAnimation { Length = length },
		nameof(TadaAnimation) => new TadaAnimation { Length = length },
		nameof(WobbleAnimation) => new WobbleAnimation { Length = length },
		_ => throw new ArgumentOutOfRangeException(nameof(animationName), animationName, null)
	};
}