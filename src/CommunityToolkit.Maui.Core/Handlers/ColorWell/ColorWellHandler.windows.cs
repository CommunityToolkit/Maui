using CommunityToolkit.Maui.Core.Views;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using ColorPicker = Microsoft.UI.Xaml.Controls.ColorPicker;
using WinUIColorChangedEventArgs = Microsoft.UI.Xaml.Controls.ColorChangedEventArgs;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class ColorWellHandler : ViewHandler<IColorWell, MauiColorWell>
{
	bool isMappingColor;

	/// <summary>Maps <see cref="IColorWell.SupportsAlpha"/>.</summary>
	public static void MapSupportsAlpha(ColorWellHandler handler, IColorWell colorWell)
	{
		var picker = handler.PlatformView.Picker;
		picker.IsAlphaEnabled = colorWell.SupportsAlpha;
		picker.IsAlphaSliderVisible = colorWell.SupportsAlpha;
		picker.IsAlphaTextInputVisible = colorWell.SupportsAlpha;
		handler.PlatformView.UpdateSwatch(colorWell.Color, colorWell.SupportsAlpha);
	}

	/// <summary>Maps <see cref="IColorWell.Title"/>.</summary>
	public static void MapTitle(ColorWellHandler handler, IColorWell colorWell)
	{
		AutomationProperties.SetName(handler.PlatformView, colorWell.Title);
		ToolTipService.SetToolTip(handler.PlatformView, colorWell.Title);
	}

	/// <summary>Maps <see cref="IColorWell.Color"/>.</summary>
	public static void MapColor(ColorWellHandler handler, IColorWell colorWell)
	{
		handler.PlatformView.UpdateSwatch(colorWell.Color, colorWell.SupportsAlpha);

		var picker = handler.PlatformView.Picker;
		if (AreEquivalent(ToColor(picker.Color, true), colorWell.Color))
		{
			return;
		}

		// ColorPicker raises ColorChanged for programmatic changes too: without the flag, a color with an opacity mapped while SupportsAlpha is false would come back opaque and overwrite the bound value
		handler.isMappingColor = true;
		try
		{
			picker.Color = colorWell.Color.ToWindowsColor();
		}
		finally
		{
			handler.isMappingColor = false;
		}
	}

	/// <inheritdoc/>
	protected override MauiColorWell CreatePlatformView() => new();

	/// <inheritdoc/>
	protected override void ConnectHandler(MauiColorWell platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Picker.ColorChanged += OnPickerColorChanged;
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(MauiColorWell platformView)
	{
		platformView.Picker.ColorChanged -= OnPickerColorChanged;
		base.DisconnectHandler(platformView);
	}

	static Color ToColor(global::Windows.UI.Color platformColor, bool supportsAlpha)
		=> Color.FromRgba(platformColor.R, platformColor.G, platformColor.B, supportsAlpha ? platformColor.A : byte.MaxValue);

	void OnPickerColorChanged(ColorPicker sender, WinUIColorChangedEventArgs args)
	{
		if (!isMappingColor && VirtualView is IColorWell colorWell)
		{
			UpdateVirtualViewColor(colorWell, ToColor(args.NewColor, colorWell.SupportsAlpha));
		}
	}
}