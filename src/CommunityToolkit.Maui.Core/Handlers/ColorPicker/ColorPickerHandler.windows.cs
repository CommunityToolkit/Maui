using CommunityToolkit.Maui.Core.Views;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using WinUIColorChangedEventArgs = Microsoft.UI.Xaml.Controls.ColorChangedEventArgs;
using WinUIColorPicker = Microsoft.UI.Xaml.Controls.ColorPicker;

namespace CommunityToolkit.Maui.Core.Handlers;

public partial class ColorPickerHandler : ViewHandler<IColorPicker, MauiColorPicker>
{
	bool isMappingColor;

	/// <summary>Maps <see cref="IColorPicker.SupportsAlpha"/>.</summary>
	public static void MapSupportsAlpha(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		var picker = handler.PlatformView.Picker;
		picker.IsAlphaEnabled = colorPicker.SupportsAlpha;
		picker.IsAlphaSliderVisible = colorPicker.SupportsAlpha;
		picker.IsAlphaTextInputVisible = colorPicker.SupportsAlpha;
		handler.UpdateAccessibilityDefaults(colorPicker);
	}

	/// <summary>Maps <see cref="IColorPicker.Title"/>.</summary>
	public static void MapTitle(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		handler.UpdateAccessibilityDefaults(colorPicker);
	}

	/// <summary>Maps <see cref="IColorPicker.SelectedColor"/>.</summary>
	public static void MapSelectedColor(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		handler.PlatformView.UpdateSwatch(colorPicker.SelectedColor);
		handler.UpdateAccessibilityDefaults(colorPicker);

		var picker = handler.PlatformView.Picker;
		if (AreEquivalent(ToColor(picker.Color, true), colorPicker.SelectedColor))
		{
			return;
		}

		// The WinUI ColorPicker raises ColorChanged for programmatic changes too: without the flag, a color with an opacity mapped while SupportsAlpha is false would come back opaque and overwrite the bound value
		handler.isMappingColor = true;
		try
		{
			picker.Color = colorPicker.SelectedColor.ToWindowsColor();
		}
		finally
		{
			handler.isMappingColor = false;
		}
	}

	/// <inheritdoc/>
	protected override MauiColorPicker CreatePlatformView() => new();

	/// <inheritdoc/>
	protected override void ConnectHandler(MauiColorPicker platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Picker.ColorChanged += OnPickerColorChanged;
	}

	/// <inheritdoc/>
	protected override void DisconnectHandler(MauiColorPicker platformView)
	{
		platformView.Picker.ColorChanged -= OnPickerColorChanged;

		// The flyout stays open while the button stays in the window, but the color it picks would no longer reach the virtual view
		platformView.Flyout?.Hide();

		base.DisconnectHandler(platformView);
	}

	static Color ToColor(global::Windows.UI.Color platformColor, bool supportsAlpha)
		=> Color.FromRgba(platformColor.R, platformColor.G, platformColor.B, supportsAlpha ? platformColor.A : byte.MaxValue);

	// The app's SemanticProperties and ToolTipProperties take precedence: the Title and the hexadecimal value are only their defaults
	partial void UpdateAccessibilityDefaults(IColorPicker colorPicker)
	{
		AutomationProperties.SetName(PlatformView, GetAccessibleName(colorPicker));

		var hint = colorPicker.Semantics?.Hint;
		AutomationProperties.SetHelpText(PlatformView, string.IsNullOrEmpty(hint) ? ColorPickerHex.Format(colorPicker.SelectedColor, colorPicker.SupportsAlpha) : hint);

		if (colorPicker is not IToolTipElement { ToolTip.Content: not null })
		{
			ToolTipService.SetToolTip(PlatformView, colorPicker.Title);
		}
	}

	void OnPickerColorChanged(WinUIColorPicker sender, WinUIColorChangedEventArgs args)
	{
		if (!isMappingColor && VirtualView is IColorPicker colorPicker)
		{
			UpdateVirtualViewColor(colorPicker, ToColor(args.NewColor, colorPicker.SupportsAlpha));
		}
	}
}