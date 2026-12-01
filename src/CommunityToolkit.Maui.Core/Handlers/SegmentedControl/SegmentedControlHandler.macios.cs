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
		platformValueChangedProxy.Connect(VirtualView, platformView);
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
	// the virtual view and its binding context alive in a cycle that the garbage collector can't break
	sealed class PlatformValueChangedProxy
	{
		WeakReference<ISegmentedControl>? virtualViewReference;

		public void Connect(ISegmentedControl virtualView, UISegmentedControl platformView)
		{
			virtualViewReference = new(virtualView);
			platformView.ValueChanged += OnPlatformValueChanged;
		}

		public void Disconnect(UISegmentedControl platformView)
		{
			platformView.ValueChanged -= OnPlatformValueChanged;
			virtualViewReference = null;
		}

		// UIKit raises ValueChanged only when the user selects a segment, not when SelectedSegment is set
		void OnPlatformValueChanged(object? sender, EventArgs e)
		{
			if (sender is UISegmentedControl platformView && virtualViewReference?.TryGetTarget(out var virtualView) is true)
			{
				virtualView.SelectedIndex = (int)platformView.SelectedSegment;
			}
		}
	}
}