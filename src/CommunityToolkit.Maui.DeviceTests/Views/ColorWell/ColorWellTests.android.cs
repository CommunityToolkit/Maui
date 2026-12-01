using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using Android.Graphics.Drawables;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ColorWellTests
{
	[Fact]
	public async Task PropertiesAreMappedToTheMauiColorWell()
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
			var platformView = Assert.IsType<MauiColorWell>(handler.PlatformView);
			Assert.Equal(Colors.Green, platformView.SelectedColor);
			Assert.False(platformView.SupportsAlpha);
			Assert.Equal("Accent color", platformView.Title);
		});
	}

	[Fact]
	public async Task TalkBackReadsTheTitleAndTheHexadecimalValue()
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
			var platformView = handler.PlatformView;
			if (OperatingSystem.IsAndroidVersionAtLeast(30))
			{
				Assert.Equal("Accent color", platformView.ContentDescription);
				Assert.Equal("#FF0000", platformView.StateDescription);
			}
			else
			{
				Assert.Equal("Accent color, #FF0000", platformView.ContentDescription);
			}
		});
	}

	static void PickColorOnThePlatformView(ColorWellHandler handler, Color color) => handler.PlatformView.RaiseColorPicked(color);

	[Fact]
	public async Task SwatchKeepsShowingTheColorWhenTheBackgroundIsAGradient()
	{
		SetupBuilder();
		var colorWell = new ColorWell
		{
			SelectedColor = Colors.Red,
			Background = new LinearGradientBrush([new GradientStop(Colors.Yellow, 0), new GradientStop(Colors.Green, 1)]),
		};
		var handler = await CreateHandlerAsync<ColorWellHandler>(colorWell);

		await InvokeOnMainThreadAsync(() =>
		{
			colorWell.SelectedColor = Colors.Blue;

			var swatch = Assert.IsType<GradientDrawable>(Assert.IsType<InsetDrawable>(handler.PlatformView.Foreground).Drawable);
			Assert.Equal(Colors.Blue.ToPlatform().ToArgb(), swatch.Color?.DefaultColor);
			Assert.NotSame(handler.PlatformView.Foreground, handler.PlatformView.Background);
		});
	}

	[Fact]
	public async Task DisconnectingTheHandlerDismissesTheOpenPickerDialog()
	{
		SetupBuilder();
		var colorWell = new ColorWell();

		await AttachAndRun<ColorWellHandler>(colorWell, handler =>
		{
			handler.PlatformView.PerformClick();
			var pickerDialog = handler.PlatformView.PickerDialog;
			Assert.NotNull(pickerDialog);
			Assert.True(pickerDialog.IsShowing);

			((IElementHandler)handler).DisconnectHandler();

			Assert.False(pickerDialog.IsShowing);
		});
	}
}