using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class ColorWellTests
{
	[Fact]
	public async Task PropertiesAreMappedToTheMauiColorWell()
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
			var platformView = Assert.IsType<MauiColorWell>(handler.PlatformView);
			Assert.Equal(Colors.Green, platformView.Color);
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
			Color = Color.FromRgb(255, 0, 0),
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
}