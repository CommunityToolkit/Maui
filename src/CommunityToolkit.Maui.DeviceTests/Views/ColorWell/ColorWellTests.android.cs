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

		await AttachAndRun<ColorWellHandler>(colorWell, handler =>
		{
			AssertTalkBackReads(handler.PlatformView, "Accent color", "#FF0000");
		});
	}

	[Fact]
	public async Task TalkBackReadsTheHexadecimalValueAfterTheSemanticDescription()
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

		await AttachAndRun<ColorWellHandler>(colorWell, handler =>
		{
			colorWell.SelectedColor = Color.FromRgb(0, 0, 255);

			AssertTalkBackReads(handler.PlatformView, "Brand color", "#0000FF", "Opens the color picker");
		});
	}

	[Fact]
	public async Task TalkBackKeepsReadingTheTitleWhenTheAutomationIdIsSetAfterAttaching()
	{
		SetupBuilder();
		var colorWell = new ColorWell
		{
			SelectedColor = Color.FromRgb(255, 0, 0),
			SupportsAlpha = false,
			Title = "Accent color",
		};

		await AttachAndRun<ColorWellHandler>(colorWell, handler =>
		{
			colorWell.AutomationId = "AccentColorWell";

			AssertTalkBackReads(handler.PlatformView, "Accent color", "#FF0000");
		});
	}

	// The node that the view creates is what TalkBack reads. The value is its state description from API 30, and part of its name before;
	// the hint is its hint text from API 26, and part of its name before.
	static void AssertTalkBackReads(MauiColorWell platformView, string name, string value, string? hint = null)
	{
		using var nodeInfo = platformView.CreateAccessibilityNodeInfo() ?? throw new InvalidOperationException("The view created no AccessibilityNodeInfo.");
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			Assert.Equal(name, nodeInfo.ContentDescription);
			Assert.Equal(value, nodeInfo.StateDescription);
		}
		else if (OperatingSystem.IsAndroidVersionAtLeast(26) || hint is null)
		{
			Assert.Equal($"{name}, {value}", nodeInfo.ContentDescription);
		}
		else
		{
			Assert.Equal($"{name}, {value}, {hint}", nodeInfo.ContentDescription);
		}

		if (hint is not null && OperatingSystem.IsAndroidVersionAtLeast(26))
		{
			Assert.Equal(hint, nodeInfo.HintText);
		}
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
			AotSafeAssert.Equal<int?>(Colors.Blue.ToPlatform().ToArgb(), swatch.Color?.DefaultColor);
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