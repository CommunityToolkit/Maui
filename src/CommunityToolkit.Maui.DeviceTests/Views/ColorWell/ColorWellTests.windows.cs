using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using WAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WToolTipService = Microsoft.UI.Xaml.Controls.ToolTipService;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ColorWellTests
{
	const int flyoutTimeout = 5000;

	[Fact]
	public async Task PropertiesAreMappedToTheMauiColorWell()
	{
		SetupBuilder();
		var colorWell = new ColorWell
		{
			SelectedColor = Color.FromRgb(255, 0, 0),
			SupportsAlpha = false,
			Title = "Accent color",
		};

		var handler = await CreateHandlerAsync<ColorWellHandler>(colorWell);

		await InvokeOnMainThreadAsync(() =>
		{
			var platformView = Assert.IsType<MauiColorWell>(handler.PlatformView);
			Assert.False(platformView.Picker.IsAlphaEnabled);
			AotSafeAssert.Equal(Color.FromRgb(255, 0, 0).ToWindowsColor(), platformView.Picker.Color);
			Assert.Equal("Accent color", WAutomationProperties.GetName(platformView));
			Assert.Equal("#FF0000", WAutomationProperties.GetHelpText(platformView));
		});
	}

	static void PickColorOnThePlatformView(ColorWellHandler handler, Color color) => handler.PlatformView.Picker.Color = color.ToWindowsColor();

	[Fact]
	public async Task SemanticPropertiesAndToolTipTakePrecedenceOverTheTitleAndTheHexadecimalValue()
	{
		SetupBuilder();
		var colorWell = new ColorWell
		{
			SelectedColor = Color.FromRgb(255, 0, 0),
			SupportsAlpha = false,
			Title = "Accent color",
		};
		SemanticProperties.SetDescription(colorWell, "Brand color");
		SemanticProperties.SetHint(colorWell, "Opens the color picker");
		ToolTipProperties.SetText(colorWell, "Pick the brand color");

		var handler = await CreateHandlerAsync<ColorWellHandler>(colorWell);

		await InvokeOnMainThreadAsync(() =>
		{
			colorWell.Title = "Theme color";
			colorWell.SelectedColor = Color.FromRgb(0, 0, 255);

			var platformView = handler.PlatformView;
			Assert.Equal("Brand color", WAutomationProperties.GetName(platformView));
			Assert.Equal("Opens the color picker", WAutomationProperties.GetHelpText(platformView));
			Assert.Equal("Pick the brand color", WToolTipService.GetToolTip(platformView));

			colorWell.SetValue(ToolTipProperties.TextProperty, null);
			Assert.Equal("Theme color", WToolTipService.GetToolTip(platformView));

			ToolTipProperties.SetText(colorWell, "Pick the brand color");
			colorWell.ClearValue(ToolTipProperties.TextProperty);
			Assert.Equal("Theme color", WToolTipService.GetToolTip(platformView));
		});
	}

	[Fact]
	public async Task DisconnectingTheHandlerHidesTheOpenFlyout()
	{
		SetupBuilder();
		var colorWell = new ColorWell();

		await AttachAndRun<ColorWellHandler>(colorWell, async handler =>
		{
			await colorWell.OnLoadedAsync();
			var flyout = handler.PlatformView.Flyout;
			flyout.ShowAt(handler.PlatformView);
			await AssertEventually(() => flyout.IsOpen, timeout: flyoutTimeout, message: "The flyout never opened.");

			((IElementHandler)handler).DisconnectHandler();

			await AssertEventually(() => !flyout.IsOpen, timeout: flyoutTimeout, message: "Disconnecting the handler left the flyout open.");
		});
	}
}