using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using WAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WToolTipService = Microsoft.UI.Xaml.Controls.ToolTipService;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ColorPickerTests
{
	const int flyoutTimeout = 5000;

	[Fact]
	public async Task PropertiesAreMappedToTheMauiColorPicker()
	{
		SetupBuilder();
		var colorPicker = new ColorPicker
		{
			SelectedColor = Color.FromRgb(255, 0, 0),
			SupportsAlpha = false,
			Title = "Accent color",
		};

		var handler = await CreateHandlerAsync<ColorPickerHandler>(colorPicker);

		await InvokeOnMainThreadAsync(() =>
		{
			var platformView = Assert.IsType<MauiColorPicker>(handler.PlatformView);
			Assert.False(platformView.Picker.IsAlphaEnabled);
			AotSafeAssert.Equal(Color.FromRgb(255, 0, 0).ToWindowsColor(), platformView.Picker.Color);
			Assert.Equal("Accent color", WAutomationProperties.GetName(platformView));
			Assert.Equal("#FF0000", WAutomationProperties.GetHelpText(platformView));
		});
	}

	static void PickColorOnThePlatformView(ColorPickerHandler handler, Color color) => handler.PlatformView.Picker.Color = color.ToWindowsColor();

	[Fact]
	public async Task SemanticPropertiesAndToolTipTakePrecedenceOverTheTitleAndTheHexadecimalValue()
	{
		SetupBuilder();
		var colorPicker = new ColorPicker
		{
			SelectedColor = Color.FromRgb(255, 0, 0),
			SupportsAlpha = false,
			Title = "Accent color",
		};
		SemanticProperties.SetDescription(colorPicker, "Brand color");
		SemanticProperties.SetHint(colorPicker, "Opens the color picker");
		ToolTipProperties.SetText(colorPicker, "Pick the brand color");

		var handler = await CreateHandlerAsync<ColorPickerHandler>(colorPicker);

		await InvokeOnMainThreadAsync(() =>
		{
			colorPicker.Title = "Theme color";
			colorPicker.SelectedColor = Color.FromRgb(0, 0, 255);

			var platformView = handler.PlatformView;
			Assert.Equal("Brand color", WAutomationProperties.GetName(platformView));
			Assert.Equal("Opens the color picker", WAutomationProperties.GetHelpText(platformView));
			Assert.Equal("Pick the brand color", WToolTipService.GetToolTip(platformView));

			colorPicker.SetValue(ToolTipProperties.TextProperty, null);
			Assert.Equal("Theme color", WToolTipService.GetToolTip(platformView));

			ToolTipProperties.SetText(colorPicker, "Pick the brand color");
			colorPicker.ClearValue(ToolTipProperties.TextProperty);
			Assert.Equal("Theme color", WToolTipService.GetToolTip(platformView));
		});
	}

	[Fact]
	public async Task DisconnectingTheHandlerHidesTheOpenFlyout()
	{
		SetupBuilder();
		var colorPicker = new ColorPicker();

		await AttachAndRun<ColorPickerHandler>(colorPicker, async handler =>
		{
			await colorPicker.OnLoadedAsync();
			var flyout = handler.PlatformView.Flyout;
			flyout.ShowAt(handler.PlatformView);
			await AssertEventually(() => flyout.IsOpen, timeout: flyoutTimeout, message: "The flyout never opened.");

			((IElementHandler)handler).DisconnectHandler();

			await AssertEventually(() => !flyout.IsOpen, timeout: flyoutTimeout, message: "Disconnecting the handler left the flyout open.");
		});
	}
}