using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class SegmentedControlHandler
{
	// UIKit's UISegmentedControlNoSegment constant, which the .NET bindings don't expose
	const nint noSegment = -1;

	/// <inheritdoc/>
	protected override UISegmentedControl CreatePlatformView() => new();

	/// <inheritdoc/>
	protected override void ConnectHandler(UISegmentedControl platformView)
	{
		base.ConnectHandler(platformView);
		platformView.ValueChanged += OnPlatformValueChanged;
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(UISegmentedControl platformView)
	{
		platformView.ValueChanged -= OnPlatformValueChanged;
		base.DisconnectHandler(platformView);
	}

	static nint GetPlatformSelectedSegment(ISegmentedControl view) =>
		IsInRange(view.SelectedIndex, view.Segments.Count) ? view.SelectedIndex : noSegment;

	// UIKit raises ValueChanged only when the user selects a segment, not when SelectedSegment is set
	void OnPlatformValueChanged(object? sender, EventArgs e)
	{
		if (VirtualView is ISegmentedControl view)
		{
			view.SelectedIndex = (int)PlatformView.SelectedSegment;
		}
	}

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
}
