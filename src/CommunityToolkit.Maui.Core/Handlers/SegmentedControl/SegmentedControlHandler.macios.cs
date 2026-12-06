using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class SegmentedControlHandler
{
	// UIKit's UISegmentedControlNoSegment constant, which the .NET bindings don't expose
	const nint noSegment = -1;

	readonly PlatformValueChangedProxy platformValueChangedProxy = new();

	/// <inheritdoc/>
	protected override UISegmentedControl CreatePlatformView() => new();

	/// <inheritdoc/>
	protected override void ConnectHandler(UISegmentedControl platformView)
	{
		base.ConnectHandler(platformView);
		platformValueChangedProxy.Connect(this, platformView);
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(UISegmentedControl platformView)
	{
		platformValueChangedProxy.Disconnect(platformView);
		base.DisconnectHandler(platformView);
	}

	static nint GetPlatformSelectedSegment(ISegmentedControl view) =>
		IsInRange(view.SelectedIndex, view.Segments.Count) ? view.SelectedIndex : noSegment;

	partial void UpdateSegments(ISegmentedControl view)
	{
		PlatformView.RemoveAllSegments();

		for (var index = 0; index < view.Segments.Count; index++)
		{
			PlatformView.InsertSegment(view.Segments[index], index, false);
		}

		PlatformView.SelectedSegment = GetPlatformSelectedSegment(view);
	}

	partial void UpdateSelectedIndex(ISegmentedControl view)
	{
		PlatformView.SelectedSegment = GetPlatformSelectedSegment(view);
	}

	partial void UpdateColors(ISegmentedControl view)
	{
		PlatformView.SetTitleTextAttributes(CreateTitleTextAttributes(view.TextColor), UIControlState.Normal);
		PlatformView.SetTitleTextAttributes(CreateTitleTextAttributes(view.SelectedTextColor ?? view.TextColor), UIControlState.Selected);
		PlatformView.SelectedSegmentTintColor = view.SelectedSegmentColor?.ToPlatform();
	}

	static UIStringAttributes CreateTitleTextAttributes(Color? textColor) => textColor is null
		? new UIStringAttributes()
		: new UIStringAttributes { ForegroundColor = textColor.ToPlatform() };

	// The UISegmentedControl keeps its ValueChanged handler alive, so the handler must not be its target: the native view would keep the handler,
	// the virtual view and its binding context alive in a cycle that the garbage collector can't break. The proxy reads the handler's current
	// VirtualView on each event, because .NET MAUI can give the handler another view without connecting it again.
	sealed class PlatformValueChangedProxy
	{
		WeakReference<SegmentedControlHandler>? handlerReference;

		public void Connect(SegmentedControlHandler handler, UISegmentedControl platformView)
		{
			handlerReference = new(handler);
			platformView.ValueChanged += OnPlatformValueChanged;
		}

		public void Disconnect(UISegmentedControl platformView)
		{
			platformView.ValueChanged -= OnPlatformValueChanged;
			handlerReference = null;
		}

		// UIKit raises ValueChanged only when the user selects a segment, not when SelectedSegment is set
		void OnPlatformValueChanged(object? sender, EventArgs e)
		{
			if (sender is UISegmentedControl platformView
				&& handlerReference?.TryGetTarget(out var handler) is true
				&& ((IElementHandler)handler).VirtualView is ISegmentedControl virtualView)
			{
				virtualView.SelectedIndex = (int)platformView.SelectedSegment;
			}
		}
	}
}