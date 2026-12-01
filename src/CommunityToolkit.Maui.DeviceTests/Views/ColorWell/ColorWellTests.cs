using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.ColorWell)]
[Collection(TestCollections.DisableParallelization)]
public partial class ColorWellTests : CommunityToolkitHandlerTestBase
{
	[Fact]
	public async Task ColorWellResolvesItsToolkitHandler()
	{
		SetupBuilder();
		var colorWell = new ColorWell();

		var handler = await CreateHandlerAsync(colorWell);

		Assert.IsType<ColorWellHandler>(handler);
		Assert.Same(handler, colorWell.Handler);
		Assert.Same(colorWell, handler.VirtualView);
	}

	[Fact]
	public async Task ColorPickedOnThePlatformViewUpdatesTheColor()
	{
		SetupBuilder();
		var colorWell = new ColorWell { SelectedColor = Colors.Red };
		SelectedColorChangedEventArgs? receivedArgs = null;
		colorWell.SelectedColorChanged += (_, args) => receivedArgs = args;
		var handler = await CreateHandlerAsync<ColorWellHandler>(colorWell);

		await InvokeOnMainThreadAsync(() => PickColorOnThePlatformView(handler, Color.FromRgb(0, 128, 255)));

		AssertColorsAreEquivalent(Color.FromRgb(0, 128, 255), colorWell.SelectedColor);
		Assert.NotNull(receivedArgs);
		Assert.Equal(Colors.Red, receivedArgs.OldColor);
	}

	[Fact]
	public async Task ColorPickedWithAnOpacityIsOpaqueWhenAlphaIsNotSupported()
	{
		SetupBuilder();
		var colorWell = new ColorWell { SupportsAlpha = false };
		var handler = await CreateHandlerAsync<ColorWellHandler>(colorWell);

		await InvokeOnMainThreadAsync(() => PickColorOnThePlatformView(handler, Color.FromRgba(0, 128, 255, 64)));

		AssertColorsAreEquivalent(Color.FromRgb(0, 128, 255), colorWell.SelectedColor);
	}

	[Fact]
	public async Task MappingAColorWithAnOpacityDoesNotChangeItWhenAlphaIsNotSupported()
	{
		SetupBuilder();
		var colorWell = new ColorWell { SupportsAlpha = false };
		var handler = await CreateHandlerAsync<ColorWellHandler>(colorWell);
		var translucentColor = Color.FromRgba(255, 0, 0, 128);

		await InvokeOnMainThreadAsync(() => colorWell.SelectedColor = translucentColor);

		Assert.Equal(translucentColor, colorWell.SelectedColor);
	}

#if !(IOS || MACCATALYST)
	// Android and Windows show bytes, which .NET MAUI truncates: 0.25 shows as 63, so picking 64 is a change and picking 63 is not
	[Fact]
	public async Task PickingTheNextByteChangesTheColorAndPickingTheShownByteDoesNot()
	{
		SetupBuilder();
		var colorShownAsByte63 = new Color(0.25f, 0f, 0f);
		var colorWell = new ColorWell { SelectedColor = colorShownAsByte63 };
		var selectedColorChangedCount = 0;
		colorWell.SelectedColorChanged += (_, _) => selectedColorChangedCount++;
		var handler = await CreateHandlerAsync<ColorWellHandler>(colorWell);

		await InvokeOnMainThreadAsync(() => PickColorOnThePlatformView(handler, Color.FromRgb(63, 0, 0)));
		Assert.Equal(colorShownAsByte63, colorWell.SelectedColor);
		Assert.Equal(0, selectedColorChangedCount);

		await InvokeOnMainThreadAsync(() => PickColorOnThePlatformView(handler, Color.FromRgb(64, 0, 0)));
		Assert.Equal(Color.FromRgb(64, 0, 0), colorWell.SelectedColor);
		Assert.Equal(1, selectedColorChangedCount);
	}
#endif

	static void AssertColorsAreEquivalent(Color expected, Color actual)
	{
		const float tolerance = 1f / 255;
		Assert.True(
			Math.Abs(expected.Red - actual.Red) <= tolerance
			&& Math.Abs(expected.Green - actual.Green) <= tolerance
			&& Math.Abs(expected.Blue - actual.Blue) <= tolerance
			&& Math.Abs(expected.Alpha - actual.Alpha) <= tolerance,
			$"Expected {expected.ToArgbHex(true)}, got {actual.ToArgbHex(true)}");
	}
}