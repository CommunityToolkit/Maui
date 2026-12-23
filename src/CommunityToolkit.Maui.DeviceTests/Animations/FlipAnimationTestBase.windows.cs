using Microsoft.UI.Xaml.Media;

namespace CommunityToolkit.Maui.DeviceTests;

public abstract partial class FlipAnimationTestBase<TAnimation>
{
	// A flip that never turns the view never makes .NET MAUI write a projection, so a projection the app set itself is not stale
	[Fact]
	public Task FlipThatNeverTurnsTheViewKeepsAnAppSuppliedMatrix3DProjection() => AssertFlipThatNeverTurnsTheViewKeepsAppProjectionAsync(static () => new Matrix3DProjection());

	// .NET MAUI's own projection is a PlaneProjection too, so only the instance tells the app's apart from a stale one
	[Fact]
	public Task FlipThatNeverTurnsTheViewKeepsAnAppSuppliedPlaneProjection() => AssertFlipThatNeverTurnsTheViewKeepsAppProjectionAsync(static () => new PlaneProjection());

	// .NET MAUI replaces the app's projection as soon as the view turns, and keeps its own once the view is back at 0 with other transforms set
	[Fact]
	public async Task FlipThatTurnsTheViewClearsTheStaleProjectionThatReplacedAnAppSuppliedOne()
	{
		SetupBuilder();

		var originalValues = OriginalValuesFromZeroWithOtherTransformsSet;
		var view = CreateAnimatedView(originalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			var appProjection = new PlaneProjection();
			GetTransformedView(handler).Projection = appProjection;

			await CreateAnimation().Animate(view).WaitAsync(waitTimeout);

			await AssertStaysAtOriginalValuesAsync(handler, view, originalValues, nativeStateAtRest, "after a flip that replaced an app-supplied projection");
		});
	}

	// Set while the flip runs: a snapshot taken when the flip starts cannot tell it apart from MAUI's.
	// In the turn that started the flip, on the UI thread: no frame can end the flip before the app sets it
	[Fact]
	public async Task FlipThatNeverTurnsTheViewKeepsAPlaneProjectionTheAppSetWhileTheFlipRuns()
	{
		SetupBuilder();

		var originalValues = OriginalValuesFromZeroWithOtherTransformsSet;
		var view = CreateAnimatedView(originalValues);

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var animation = CreateAnimation();
			animation.Rotation = 0;
			var runTask = animation.Animate(view);

			var appProjection = new PlaneProjection();
			GetTransformedView(handler).Projection = appProjection;
			Assert.False(runTask.IsCompleted, "The flip ended before the app set its projection.");

			await runTask.WaitAsync(waitTimeout);

			Assert.Equal(0, (double)view.GetValue(PeakProperty));
			Assert.Same(appProjection, GetTransformedView(handler).Projection);
		});
	}

	// .NET MAUI leaves the projection alone once the view is back at 0 with other transforms set, so the one the app sets there stays with MAUI's own animations
	[Fact]
	public async Task FlipThatTheAppStopsKeepsThePlaneProjectionTheAppSetAfterReturningTheViewToZero()
	{
		SetupBuilder();

		var originalValues = OriginalValuesFromZeroWithOtherTransformsSet;
		var view = CreateAnimatedView(originalValues);

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var appProjection = new PlaneProjection();
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				view.CancelAnimations();
				view.SetValue(PeakProperty, 0d);
				GetTransformedView(handler).Projection = appProjection;
			});

			await runTask.WaitAsync(waitTimeout);

			Assert.Equal(0, (double)view.GetValue(PeakProperty));
			Assert.Same(appProjection, GetTransformedView(handler).Projection);
		});
	}

	// The flip's own return to 0 takes .NET MAUI's path that leaves the projection alone, so the app's projection is the one left, not a stale one of MAUI's
	[Fact]
	public async Task FlipThatTheAppStopsKeepsThePlaneProjectionTheAppSetWhileTheViewWasTurned()
	{
		SetupBuilder();

		var originalValues = OriginalValuesFromZeroWithOtherTransformsSet;
		var view = CreateAnimatedView(originalValues);

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var appProjection = new PlaneProjection();
			var runTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				view.CancelAnimations();
				GetTransformedView(handler).Projection = appProjection;
			});

			await runTask.WaitAsync(waitTimeout);

			Assert.Equal(0, (double)view.GetValue(PeakProperty));
			Assert.Same(appProjection, GetTransformedView(handler).Projection);
		});
	}

	// Whichever way the replacing flip's first frame lands, the projection MAUI left from the flip it replaced must be cleared
	[Fact]
	public async Task FlipToZeroStartedDuringATurningFlipClearsTheProjectionMauiLeft()
	{
		SetupBuilder();

		var originalValues = OriginalValuesFromZeroWithOtherTransformsSet;
		var view = CreateAnimatedView(originalValues);

		await RunLoadedAsync(view, async (handler, nativeStateAtRest) =>
		{
			Task? replacingFlipTask = null;
			var turningFlipRunTask = await StartAndActMidRunAsync(view, () => CreateAnimation().Animate(view), () =>
			{
				var replacingFlip = CreateAnimation();
				replacingFlip.Rotation = 0;
				replacingFlip.Length = 20;
				replacingFlipTask = replacingFlip.Animate(view);
			});

			Assert.NotNull(replacingFlipTask);
			await Task.WhenAll(turningFlipRunTask, replacingFlipTask).WaitAsync(waitTimeout);
			await AssertStaysAtOriginalValuesAsync(handler, view, originalValues, nativeStateAtRest, "after a flip to 0 that replaced a turning flip");
		});
	}

	async Task AssertFlipThatNeverTurnsTheViewKeepsAppProjectionAsync(Func<Projection> createAppProjection)
	{
		SetupBuilder();

		var originalValues = OriginalValuesFromZeroWithOtherTransformsSet;
		var view = CreateAnimatedView(originalValues);

		await RunLoadedAsync(view, async (handler, _) =>
		{
			var appProjection = createAppProjection();
			GetTransformedView(handler).Projection = appProjection;

			var animation = CreateAnimation();
			animation.Rotation = 0;
			await animation.Animate(view).WaitAsync(waitTimeout);

			Assert.Equal(0, (double)view.GetValue(PeakProperty));
			Assert.Same(appProjection, GetTransformedView(handler).Projection);
		});
	}
}