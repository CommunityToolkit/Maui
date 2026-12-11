using Android.Views;
using AView = Android.Views.View;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ExpanderAnimationBehaviorTests
{
	// The view that .NET MAUI positions: the container when the handler has one, as for a view with a Shadow
	static AView? TryGetOutermostPlatformView(IView view) => (view.Handler?.ContainerView ?? view.Handler?.PlatformView) as AView;

	static AView GetOutermostPlatformView(IView view) => TryGetOutermostPlatformView(view) ?? throw new InvalidOperationException($"{view.GetType().Name} has no platform view.");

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
		TryGetOutermostPlatformView(child) is AView childView && TryGetOutermostPlatformView(parent) is AView parentView && childView.Parent is AView childParent && childParent.Equals(parentView);
}