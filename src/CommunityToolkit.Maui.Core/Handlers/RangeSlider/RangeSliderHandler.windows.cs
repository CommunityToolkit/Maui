using CommunityToolkit.Maui.Core.Views;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class RangeSliderHandler
{
	/// <inheritdoc/>
	protected override MauiRangeSlider CreatePlatformView() => new();

	// .NET MAUI waits for an answer to its focus request
	static void MapFocus(RangeSliderHandler handler, IRangeSlider view, object? args) => (args as FocusRequest)?.TrySetResult(false);
}