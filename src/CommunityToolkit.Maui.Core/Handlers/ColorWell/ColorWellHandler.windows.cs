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
		handler.UpdateAccessibilityDefaults(colorWell);
	}

	/// <summary>Maps <see cref="IColorWell.Title"/>.</summary>
	public static void MapTitle(ColorWellHandler handler, IColorWell colorWell)
	{
		handler.UpdateAccessibilityDefaults(colorWell);
	}

	/// <summary>Maps <see cref="IColorWell.SelectedColor"/>.</summary>
	public static void MapSelectedColor(ColorWellHandler handler, IColorWell colorWell)
	{
		handler.PlatformView.UpdateSwatch(colorWell.SelectedColor);
		handler.UpdateAccessibilityDefaults(colorWell);

		var picker = handler.PlatformView.Picker;
		if (AreEquivalent(ToColor(picker.Color, true), colorWell.SelectedColor))
		{
			return;
		}

		// ColorPicker raises ColorChanged for programmatic changes too: without the flag, a color with an opacity mapped while SupportsAlpha is false would come back opaque and overwrite the bound value
		handler.isMappingColor = true;
		try
		{
			picker.Color = colorWell.SelectedColor.ToWindowsColor();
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

		// The flyout stays open while the button stays in the window, but the color it picks would no longer reach the ColorWell
		platformView.Flyout?.Hide();

		base.DisconnectHandler(platformView);
	}

	static Color ToColor(global::Windows.UI.Color platformColor, bool supportsAlpha)
		=> Color.FromRgba(platformColor.R, platformColor.G, platformColor.B, supportsAlpha ? platformColor.A : byte.MaxValue);

	// The app's SemanticProperties and ToolTipProperties take precedence: the Title and the hexadecimal value are only their defaults
	partial void UpdateAccessibilityDefaults(IColorWell colorWell)
	{
		AutomationProperties.SetName(PlatformView, GetAccessibleName(colorWell));

		var hint = colorWell.Semantics?.Hint;
		AutomationProperties.SetHelpText(PlatformView, string.IsNullOrEmpty(hint) ? ColorWellHex.Format(colorWell.SelectedColor, colorWell.SupportsAlpha) : hint);

		if (colorWell is not IToolTipElement { ToolTip.Content: not null })
		{
			ToolTipService.SetToolTip(PlatformView, colorWell.Title);
		}
	}

	void OnPickerColorChanged(ColorPicker sender, WinUIColorChangedEventArgs args)
	{
		if (!isMappingColor && VirtualView is IColorWell colorWell)
		{
			UpdateVirtualViewColor(colorWell, ToColor(args.NewColor, colorWell.SupportsAlpha));
		}
	}
}