using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using WAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ColorWellTests
{
	[Fact]
	public async Task PropertiesAreMappedToTheMauiColorWell()
	{
		SetupBuilder();
		var colorWell = new ColorWell
		{
			Color = Color.FromRgb(255, 0, 0),
			SupportsAlpha = false,
			Title = "Accent color",
		};

		var handler = await CreateHandlerAsync<ColorWellHandler>(colorWell);

		await InvokeOnMainThreadAsync(() =>
		{
			var platformView = Assert.IsType<MauiColorWell>(handler.PlatformView);
			Assert.False(platformView.Picker.IsAlphaEnabled);
			Assert.Equal(Color.FromRgb(255, 0, 0).ToWindowsColor(), platformView.Picker.Color);
			Assert.Equal("Accent color", WAutomationProperties.GetName(platformView));
			Assert.Equal("#FF0000", WAutomationProperties.GetHelpText(platformView));
		});
	}

	static void PickColorOnThePlatformView(ColorWellHandler handler, Color color) => handler.PlatformView.Picker.Color = color.ToWindowsColor();
}