using CommunityToolkit.Maui.Core.Views;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class RangeSliderHandler
{
	/// <inheritdoc/>
	protected override MauiRangeSlider CreatePlatformView() =>
		new(MauiContext?.Context ?? throw new InvalidOperationException("Android Context is null, please ensure your MauiApplication is initialized."));
}