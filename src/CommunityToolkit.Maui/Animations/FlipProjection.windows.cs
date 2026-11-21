using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace CommunityToolkit.Maui.Animations;

sealed partial class FlipProjection
{
	FrameworkElement? observedElement;
	long projectionChangedToken;
	PlaneProjection? lastProjectionWrittenByMaui;
	EventHandler? handlerChangedHandler;

	// .NET MAUI's mappers write the transforms to the container view when the handler has one
	static FrameworkElement? GetTransformedView(VisualElement view) =>
		view.Handler is IPlatformViewHandler handler ? (handler.ContainerView ?? handler.PlatformView) as FrameworkElement : null;

	partial void StartTrackingPlatformProjection(VisualElement view)
	{
		ObserveTransformedView(view);
		handlerChangedHandler = (_, _) => ObserveTransformedView(view);
		view.HandlerChanged += handlerChangedHandler;
	}

	// MAUI keeps its last PlaneProjection when X and Y return to 0 while another transform is set.
	// Only the instance MAUI wrote during the flip is known not to be the app's.
	partial void StopTrackingAndRemoveStalePlatformProjection(VisualElement view)
	{
		var element = observedElement;
		StopObservingTransformedView();

		if (handlerChangedHandler is not null)
		{
			view.HandlerChanged -= handlerChangedHandler;
			handlerChangedHandler = null;
		}

		var isViewAtRest = view.RotationX == 0 && view.RotationY == 0;
		if (isViewAtRest
			&& lastProjectionWrittenByMaui is not null
			&& element?.Projection is PlaneProjection current
			&& ReferenceEquals(current, lastProjectionWrittenByMaui))
		{
			element.Projection = null;
		}

		lastProjectionWrittenByMaui = null;
	}

	void ObserveTransformedView(VisualElement view)
	{
		StopObservingTransformedView();

		observedElement = GetTransformedView(view);
		if (observedElement is null)
		{
			return;
		}

		projectionChangedToken = observedElement.RegisterPropertyChangedCallback(UIElement.ProjectionProperty, (sender, _) => RecordIfWrittenByMaui(view, ((UIElement)sender).Projection));
		RecordIfWrittenByMaui(view, observedElement.Projection);
	}

	void StopObservingTransformedView()
	{
		observedElement?.UnregisterPropertyChangedCallback(UIElement.ProjectionProperty, projectionChangedToken);
		observedElement = null;
	}

	void RecordIfWrittenByMaui(VisualElement view, Projection? projection)
	{
		if (projection is PlaneProjection plane && IsWhatMauiWritesFor(view, plane.RotationX, plane.RotationY, plane.RotationZ))
		{
			lastProjectionWrittenByMaui = plane;
		}
	}
}
