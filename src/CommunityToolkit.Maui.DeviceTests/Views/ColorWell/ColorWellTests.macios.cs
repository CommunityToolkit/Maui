using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ColorWellTests
{
	[Fact]
	public async Task PropertiesAreMappedToTheUIColorWell()
	{
		SetupBuilder();
		var colorWell = new ColorWell
		{
			Color = Colors.Green,
			SupportsAlpha = false,
			Title = "Accent color",
		};

		var handler = await CreateHandlerAsync<ColorWellHandler>(colorWell);

		await InvokeOnMainThreadAsync(() =>
		{
			var platformView = Assert.IsType<UIColorWell>(handler.PlatformView);
			Assert.False(platformView.SupportsAlpha);
			Assert.Equal("Accent color", platformView.Title);
			Assert.Equal("Accent color", platformView.AccessibilityLabel);
			Assert.NotNull(platformView.SelectedColor);
			AssertColorsAreEquivalent(Colors.Green, platformView.SelectedColor.ToColor());
		});
	}

	static void PickColorOnThePlatformView(ColorWellHandler handler, Color color)
	{
		handler.PlatformView.SelectedColor = color.ToPlatform();
		handler.PlatformView.SendActionForControlEvents(UIControlEvent.ValueChanged);
	}
}