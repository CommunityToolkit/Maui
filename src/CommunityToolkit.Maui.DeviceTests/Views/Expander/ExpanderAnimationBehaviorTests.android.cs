using Android.Views;
using AView = Android.Views.View;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ExpanderAnimationBehaviorTests
{
	// Android rejects a layout request from another thread and then stalls every later layout of the run, so only Android can fail this
	[Fact]
	public async Task IsExpandedSetOnAWorkerThreadAfterLayoutShowsTheStateAtOnce()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			using var sampler = new FractionSampler<double>(expander, static () => 0);

			// Act
			await Task.Run(() => expander.IsExpanded = true);

			// Assert
			Assert.False(IsInTransition(expander), "A transition started on a worker thread.");
			AotSafeAssert.Equal(0, sampler.Samples.Count);
			await WaitForPlatformHeightAsync(expander, expandedHeight);
			await WaitForContentVisibilityAsync(expander, isVisible: true);

			// Act & Assert
			await TapAndWaitForTheEndAsync(expander, expectedHeight: headerHeight);
		});
	}

	// Android rejects a layout change from another thread and then stalls every later layout of the run, so only Android can fail this, and a failure can also fail the tests after it
	[Fact]
	public async Task IsExpandedSetOnAWorkerThreadMidRunShowsTheStateAtOnce()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			Exception? exceptionFromTheWorkerThread = null;
			var didTheWorkerFinish = false;

			var runTask = await StartTransitionAndActMidRunAsync(expander, () =>
			{
				// Act
				var workerTask = Task.Run(() => expander.IsExpanded = false);

				try
				{
					didTheWorkerFinish = workerTask.Wait(waitTimeout);
				}
				catch (AggregateException exception)
				{
					exceptionFromTheWorkerThread = exception.GetBaseException();
				}
			});
			await runTask.WaitAsync(waitTimeout);

			// Assert
			Assert.True(exceptionFromTheWorkerThread is null, $"Setting IsExpanded on a worker thread mid-run threw {exceptionFromTheWorkerThread}.");
			Assert.True(didTheWorkerFinish, "Setting IsExpanded on a worker thread mid-run did not finish in time.");
			await WaitForPlatformHeightAsync(expander, headerHeight);
			await WaitForContentVisibilityAsync(expander, isVisible: false);

			// Act & Assert
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);
		});
	}

	// The view that .NET MAUI positions: the container when the handler has one, as for a view with a Shadow
	static AView? FindOutermostPlatformView(IView view) => (view.Handler?.ContainerView ?? view.Handler?.PlatformView) as AView;

	static AView GetOutermostPlatformView(IView view) => FindOutermostPlatformView(view) ?? throw new InvalidOperationException($"{view.GetType().Name} has no platform view.");

	static float GetDensity(AView platformView) => platformView.Context?.Resources?.DisplayMetrics?.Density ?? throw new InvalidOperationException("The platform view has no display metrics.");

	internal static bool IsPlatformViewVisible(IView view) => GetOutermostPlatformView(view).Visibility == ViewStates.Visible;

	internal static Rect GetPlatformRect(IView view)
	{
		var platformView = GetOutermostPlatformView(view);
		var density = GetDensity(platformView);
		var locationInWindow = new int[2];
		platformView.GetLocationInWindow(locationInWindow);
		return new Rect(locationInWindow[0] / density, locationInWindow[1] / density, platformView.Width / density, platformView.Height / density);
	}

	// Android cuts the rect by every ancestor's bounds and ClipBounds, which is what the user sees
	static Rect? GetVisibleRect(IView view)
	{
		var platformView = GetOutermostPlatformView(view);
		var density = GetDensity(platformView);
		var visibleRect = new Android.Graphics.Rect();

		return platformView.GetGlobalVisibleRect(visibleRect)
			? new Rect(visibleRect.Left / density, visibleRect.Top / density, visibleRect.Width() / density, visibleRect.Height() / density)
			: null;
	}

	static Rect? GetPlatformClip(IView view)
	{
		var platformView = GetOutermostPlatformView(view);
		var density = GetDensity(platformView);
		return platformView.ClipBounds is Android.Graphics.Rect clip ? new Rect(clip.Left / density, clip.Top / density, clip.Width() / density, clip.Height() / density) : null;
	}

	static bool IsDirectPlatformChild(IView child, IView parent) =>
		FindOutermostPlatformView(child) is AView childView && FindOutermostPlatformView(parent) is AView parentView && childView.Parent is AView childParent && childParent.Equals(parentView);
}