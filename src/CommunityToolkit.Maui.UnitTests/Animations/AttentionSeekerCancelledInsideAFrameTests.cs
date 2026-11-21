using CommunityToolkit.Maui.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// MAUI keeps playing the rest of a frame's keyframes after code inside one of its writes aborts the run, and it raises BatchCommitted from a captured invocation list
public class AttentionSeekerCancelledInsideAFrameTests : BaseAnimationTest
{
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_CancelledByAScalePropertyChangedHandler_ReturnsRotationToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChange = WaitForAnyChangeAsync(view, CaptureValues(view), token);

		var run = new TadaAnimation().Animate(view, runTokenSource.Token);
		await firstChange;
		CancelOnNextChange(view, nameof(VisualElement.Scale), runTokenSource);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	[Fact(Timeout = (int)TestDuration.Long)]
	public Task RubberBandAnimation_CancelledByAScaleXPropertyChangedHandler_ReturnsScaleYToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var startingValues = CaptureValues(view);
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChange = WaitForAnyChangeAsync(view, CaptureValues(view), token);

		var run = new RubberBandAnimation().Animate(view, runTokenSource.Token);
		await firstChange;
		CancelOnNextChange(view, nameof(VisualElement.ScaleX), runTokenSource);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	// Only Rotation is checked: restoring TranslationX inside the composer's own write is a separate defect
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task WobbleAnimation_CancelledByATranslationXPropertyChangedHandler_ReturnsRotationToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalRotation = view.Rotation;
		using var runTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token);
		var firstChange = WaitForAnyChangeAsync(view, CaptureValues(view), token);

		var run = new WobbleAnimation().Animate(view, runTokenSource.Token);
		await firstChange;
		CancelOnNextChange(view, nameof(VisualElement.TranslationX), runTokenSource);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(waitTimeout, token));
		view.Rotation.Should().BeApproximately(originalRotation, precision);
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

		var run = animation.Animate(view, runTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(waitTimeout, token));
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

		var run = animation.Animate(view, runTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	// Goes green only together with the fix for restoring a translation inside the composer's own write; the value it ends at comes from the second swing's write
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

		var run = animation.Animate(view, runTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(waitTimeout, token));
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

		var run = new ShakeAnimation { Length = 2000 }.Animate(view, runTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(waitTimeout, token));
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

		var run = animation.Animate(view, runTokenSource.Token);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(waitTimeout, token));
		AssertValuesEqual(view, startingValues);
	}, TestContext.Current.CancellationToken);

	// Only Rotation is checked: the replacing run reads Scale before BindableObject applies the restore queued inside Scale's own PropertyChanged, a separate defect
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_ReplacedByAScaleAnimationStartedFromAScalePropertyChangedHandler_ReturnsRotationToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalRotation = view.Rotation;
		var firstChange = WaitForAnyChangeAsync(view, CaptureValues(view), token);
		Task? replacingRun = null;

		var run = new TadaAnimation().Animate(view, token);
		await firstChange;
		view.PropertyChanged += (_, e) =>
		{
			if (replacingRun is null && e.PropertyName == nameof(VisualElement.Scale))
			{
				replacingRun = new ScaleAnimation { Length = functionalTestLength }.Animate(view, token);
			}
		};

		await run.WaitAsync(waitTimeout, token);
		await (replacingRun ?? throw new InvalidOperationException("The Scale PropertyChanged handler did not start the replacing run.")).WaitAsync(waitTimeout, token);
		view.Rotation.Should().BeApproximately(originalRotation, precision);
	}, TestContext.Current.CancellationToken);

	// Only Rotation is checked, for the same reason as the ScaleAnimation case
	[Fact(Timeout = (int)TestDuration.Long)]
	public Task TadaAnimation_ReplacedByAHeartbeatAnimationStartedFromAScalePropertyChangedHandler_ReturnsRotationToItsOriginalValue() => RunOnSingleThreadAsync(async token =>
	{
		var view = CreateAnimatedViewWithNonDefaultValues();
		var originalRotation = view.Rotation;
		var firstChange = WaitForAnyChangeAsync(view, CaptureValues(view), token);
		Task? replacingRun = null;

		var run = new TadaAnimation().Animate(view, token);
		await firstChange;
		view.PropertyChanged += (_, e) =>
		{
			if (replacingRun is null && e.PropertyName == nameof(VisualElement.Scale))
			{
				replacingRun = new HeartbeatAnimation { Length = functionalTestLength }.Animate(view, token);
			}
		};

		await run.WaitAsync(waitTimeout, token);
		await (replacingRun ?? throw new InvalidOperationException("The Scale PropertyChanged handler did not start the replacing run.")).WaitAsync(waitTimeout, token);
		view.Rotation.Should().BeApproximately(originalRotation, precision);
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
}
