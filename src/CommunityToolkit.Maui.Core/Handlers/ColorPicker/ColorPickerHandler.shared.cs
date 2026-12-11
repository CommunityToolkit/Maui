using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.Core.Handlers;

/// <summary>
/// Handler of the toolkit's ColorPicker: a UIColorWell on iOS and Mac Catalyst, and a <c>MauiColorPicker</c> swatch button on Android and
/// Windows, which opens a dialog with sliders and a hexadecimal field on Android and the WinUI ColorPicker in a flyout on Windows.
/// </summary>
public partial class ColorPickerHandler
{
	/// <summary>
	/// <see cref="PropertyMapper"/> for the ColorPicker control.
	/// </summary>
	public static readonly IPropertyMapper<IColorPicker, ColorPickerHandler> ColorPickerMapper = new PropertyMapper<IColorPicker, ColorPickerHandler>(ViewMapper)
	{
		[nameof(IColorPicker.SupportsAlpha)] = MapSupportsAlpha,
		[nameof(IColorPicker.Title)] = MapTitle,
		[nameof(IColorPicker.SelectedColor)] = MapSelectedColor,
		[nameof(IView.Semantics)] = MapSemantics,
		[nameof(IToolTipElement.ToolTip)] = MapToolTip,
	};

	/// <summary>
	/// <see cref="CommandMapper"/> for the ColorPicker control.
	/// </summary>
	public static readonly CommandMapper<IColorPicker, ColorPickerHandler> ColorPickerCommandMapper = new(ViewCommandMapper);

	/// <summary>
	/// Initializes a new instance of <see cref="ColorPickerHandler"/>.
	/// </summary>
	/// <param name="mapper">Custom instance of <see cref="PropertyMapper"/>, if it's null the <see cref="ColorPickerMapper"/> will be used</param>
	/// <param name="commandMapper">Custom instance of <see cref="CommandMapper"/>, if it's null the <see cref="ColorPickerCommandMapper"/> will be used</param>
	public ColorPickerHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
		: base(mapper ?? ColorPickerMapper, commandMapper ?? ColorPickerCommandMapper)
	{
	}

	/// <summary>
	/// Initializes a new instance of <see cref="ColorPickerHandler"/>.
	/// </summary>
	public ColorPickerHandler() : this(ColorPickerMapper, ColorPickerCommandMapper)
	{
	}

	/// <summary>
	/// Maps <see cref="IView.Semantics"/>, then gives the platform view the accessible name and description of the ColorPicker where the semantics don't set them.
	/// </summary>
	/// <param name="handler">An instance of <see cref="ColorPickerHandler"/>.</param>
	/// <param name="colorPicker">An instance of <see cref="IColorPicker"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="colorPicker"/> is <see langword="null"/>.</exception>
	public static void MapSemantics(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(colorPicker);

		ViewHandler.MapSemantics(handler, colorPicker);
		handler.UpdateAccessibilityDefaults(colorPicker);
	}

	/// <summary>
	/// Maps <see cref="IToolTipElement.ToolTip"/>, then shows <see cref="IColorPicker.Title"/> as the tooltip where the app sets none.
	/// </summary>
	/// <param name="handler">An instance of <see cref="ColorPickerHandler"/>.</param>
	/// <param name="colorPicker">An instance of <see cref="IColorPicker"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="colorPicker"/> is <see langword="null"/>.</exception>
	public static void MapToolTip(ColorPickerHandler handler, IColorPicker colorPicker)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(colorPicker);

		ViewHandler.MapToolTip(handler, colorPicker);
		handler.UpdateAccessibilityDefaults(colorPicker);
	}

	/// <summary>
	/// Clamps the components of a color picked on the platform, which can be outside of the sRGB range (for example a Display P3 color on iOS), to the 0 to 1 range of <see cref="Color"/>.
	/// </summary>
	internal static Color ClampToStandardRange(float red, float green, float blue, float alpha, bool supportsAlpha)
		=> new(Math.Clamp(red, 0f, 1f), Math.Clamp(green, 0f, 1f), Math.Clamp(blue, 0f, 1f), supportsAlpha ? Math.Clamp(alpha, 0f, 1f) : 1f);

	internal static void UpdateVirtualViewColor(IColorPicker colorPicker, Color pickedColor)
	{
		if (!AreEquivalent(colorPicker.SelectedColor, pickedColor))
		{
			colorPicker.SelectedColor = pickedColor;
		}
	}

#if IOS || MACCATALYST
	// UIKit stores the components as floats, so a color read back from the platform view differs slightly from the color that was set
	internal static bool AreEquivalent(Color first, Color second)
	{
		const float tolerance = 0.5f / 255f;

		return Math.Abs(first.Red - second.Red) <= tolerance
			&& Math.Abs(first.Green - second.Green) <= tolerance
			&& Math.Abs(first.Blue - second.Blue) <= tolerance
			&& Math.Abs(first.Alpha - second.Alpha) <= tolerance;
	}
#else
	// Android and Windows store the components as bytes, which .NET MAUI truncates from the float components: two colors look the same there
	// only when their truncated bytes are equal, and a float tolerance would both drop a one-byte edit and report an unchanged byte as a change
	internal static bool AreEquivalent(Color first, Color second)
	{
		first.ToRgba(out var firstRed, out var firstGreen, out var firstBlue, out var firstAlpha);
		second.ToRgba(out var secondRed, out var secondGreen, out var secondBlue, out var secondAlpha);

		return firstRed == secondRed && firstGreen == secondGreen && firstBlue == secondBlue && firstAlpha == secondAlpha;
	}
#endif

#if IOS || MACCATALYST || WINDOWS
	// SemanticProperties.Description names the control when the app sets it; the Title is only the default name
	static string? GetAccessibleName(IColorPicker colorPicker) =>
		colorPicker.Semantics is Semantics { Description: string description } && description.Length > 0 ? description : colorPicker.Title;
#endif

	partial void UpdateAccessibilityDefaults(IColorPicker colorPicker);
}