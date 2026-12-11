using Microsoft.UI.Xaml.Media;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WRect = Windows.Foundation.Rect;
using WUIElement = Microsoft.UI.Xaml.UIElement;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ExpanderAnimationBehaviorTests
{
	// The element that .NET MAUI positions: the container when the handler has one, as for a view with a Shadow
	static WFrameworkElement? TryGetOutermostPlatformView(IView view) => (view.Handler?.ContainerView ?? view.Handler?.PlatformView) as WFrameworkElement;

	static WFrameworkElement GetOutermostPlatformView(IView view) => TryGetOutermostPlatformView(view) ?? throw new InvalidOperationException($"{view.GetType().Name} has no platform view.");

	internal static bool IsPlatformViewVisible(IView view) => GetOutermostPlatformView(view).Visibility == WVisibility.Visible;

	internal static Rect GetPlatformRect(IView view) => GetRectInWindow(GetOutermostPlatformView(view));

	// WinUI draws an element only inside the Clip of every ancestor
	static Rect? GetVisibleRect(IView view)
	{
		var element = GetOutermostPlatformView(view);

		if (!element.IsLoaded || element.Visibility != WVisibility.Visible)
		{
			return null;
		}

		Rect? visibleRect = GetRectInWindow(element);

		for (var ancestor = VisualTreeHelper.GetParent(element); ancestor is not null && visibleRect is Rect rect; ancestor = VisualTreeHelper.GetParent(ancestor))
		{
			if (ancestor is WUIElement { Clip: RectangleGeometry clip } clippingElement)
			{
				var clipRect = ToRect(clippingElement.TransformToVisual(null).TransformBounds(clip.Rect));
				visibleRect = rect.IntersectsWith(clipRect) ? rect.Intersect(clipRect) : null;
			}
		}

		return visibleRect;
	}

	static Rect? GetPlatformClip(IView view) =>
		GetOutermostPlatformView(view).Clip is RectangleGeometry clip ? ToRect(clip.Rect) : null;

	static bool IsDirectPlatformChild(IView child, IView parent) =>
		TryGetOutermostPlatformView(child) is WFrameworkElement childElement && TryGetOutermostPlatformView(parent) is WFrameworkElement parentElement && ReferenceEquals(VisualTreeHelper.GetParent(childElement), parentElement);

	static Rect GetRectInWindow(WFrameworkElement element) =>
		ToRect(element.TransformToVisual(null).TransformBounds(new WRect(0, 0, element.ActualWidth, element.ActualHeight)));

	static Rect ToRect(WRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}