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
			SelectedColor = Colors.Green,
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
			var selectedColor = platformView.SelectedColor.ToColor();
			Assert.NotNull(selectedColor);
			AssertColorsAreEquivalent(Colors.Green, selectedColor);
		});
	}

	static void PickColorOnThePlatformView(ColorWellHandler handler, Color color)
	{
		handler.PlatformView.SelectedColor = color.ToPlatform();
		handler.PlatformView.SendActionForControlEvents(UIControlEvent.ValueChanged);
	}

	[Fact]
	public async Task SemanticDescriptionTakesPrecedenceOverTheTitle()
	{
		SetupBuilder();
		var colorWell = new ColorWell { Title = "Accent color" };
		SemanticProperties.SetDescription(colorWell, "Brand color");

		var handler = await CreateHandlerAsync<ColorWellHandler>(colorWell);

		await InvokeOnMainThreadAsync(() =>
		{
			colorWell.Title = "Theme color";
			Assert.Equal("Theme color", handler.PlatformView.Title);
			Assert.Equal("Brand color", handler.PlatformView.AccessibilityLabel);

			colorWell.ClearValue(SemanticProperties.DescriptionProperty);
			Assert.Equal("Theme color", handler.PlatformView.AccessibilityLabel);
		});
	}
}