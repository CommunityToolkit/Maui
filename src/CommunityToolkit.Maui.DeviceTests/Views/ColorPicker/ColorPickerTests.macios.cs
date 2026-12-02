using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ColorPickerTests
{
	[Fact]
	public async Task PropertiesAreMappedToTheUIColorWell()
	{
		SetupBuilder();
		var colorPicker = new ColorPicker
		{
			SelectedColor = Colors.Green,
			SupportsAlpha = false,
			Title = "Accent color",
		};

		var handler = await CreateHandlerAsync<ColorPickerHandler>(colorPicker);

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

	static void PickColorOnThePlatformView(ColorPickerHandler handler, Color color)
	{
		handler.PlatformView.SelectedColor = color.ToPlatform();
		handler.PlatformView.SendActionForControlEvents(UIControlEvent.ValueChanged);
	}

	[Fact]
	public async Task SemanticDescriptionTakesPrecedenceOverTheTitle()
	{
		SetupBuilder();
		var colorPicker = new ColorPicker { Title = "Accent color" };
		SemanticProperties.SetDescription(colorPicker, "Brand color");

		var handler = await CreateHandlerAsync<ColorPickerHandler>(colorPicker);

		await InvokeOnMainThreadAsync(() =>
		{
			colorPicker.Title = "Theme color";
			Assert.Equal("Theme color", handler.PlatformView.Title);
			Assert.Equal("Brand color", handler.PlatformView.AccessibilityLabel);

			colorPicker.ClearValue(SemanticProperties.DescriptionProperty);
			Assert.Equal("Theme color", handler.PlatformView.AccessibilityLabel);
		});
	}
}