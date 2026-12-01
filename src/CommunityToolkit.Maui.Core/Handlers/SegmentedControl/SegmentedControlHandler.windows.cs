using CommunityToolkit.Maui.Core.Views;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class SegmentedControlHandler
{
	/// <inheritdoc/>
	protected override MauiSegmentedControl CreatePlatformView() => new();

	/// <inheritdoc/>
	protected override void ConnectHandler(MauiSegmentedControl platformView)
	{
		base.ConnectHandler(platformView);
		platformView.SelectedIndexChanged += OnPlatformSelectedIndexChanged;
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(MauiSegmentedControl platformView)
	{
		platformView.SelectedIndexChanged -= OnPlatformSelectedIndexChanged;
		base.DisconnectHandler(platformView);
	}

	void OnPlatformSelectedIndexChanged(object? sender, EventArgs e)
	{
		if (VirtualView is ISegmentedControl view)
		{
			view.SelectedIndex = PlatformView.SelectedIndex;
		}
	}

	partial void UpdateSegments(ISegmentedControl view)
	{
		PlatformView.SetSegments(view.Segments, view.SelectedIndex, TakeSegmentsChanges());
	}

	partial void UpdateSelectedIndex(ISegmentedControl view)
	{
		PlatformView.SetSelectedIndex(view.SelectedIndex);
	}

	partial void UpdateColors(ISegmentedControl view)
	{
		PlatformView.SetColors(view.TextColor, view.SelectedTextColor, view.SelectedSegmentColor);
	}

	partial void UpdateIsEnabled(ISegmentedControl view)
	{
		PlatformView.AreSegmentsEnabled = view.IsEnabled;
	}
}