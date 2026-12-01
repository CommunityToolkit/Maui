using Microsoft.Maui.Handlers;

namespace CommunityToolkit.Maui.Core.Handlers;

/// <summary>
/// Handler for the ColorWell control.
/// </summary>
public partial class ColorWellHandler
{
	/// <summary>
	/// <see cref="PropertyMapper"/> for the ColorWell control.
	/// </summary>
	public static readonly IPropertyMapper<IColorWell, ColorWellHandler> ColorWellMapper = new PropertyMapper<IColorWell, ColorWellHandler>(ViewMapper)
	{
		[nameof(IColorWell.SupportsAlpha)] = MapSupportsAlpha,
		[nameof(IColorWell.Title)] = MapTitle,
		[nameof(IColorWell.SelectedColor)] = MapSelectedColor,
		[nameof(IView.Semantics)] = MapSemantics,
		[nameof(IToolTipElement.ToolTip)] = MapToolTip,
	};

	/// <summary>
	/// <see cref="CommandMapper"/> for the ColorWell control.
	/// </summary>
	public static readonly CommandMapper<IColorWell, ColorWellHandler> ColorWellCommandMapper = new(ViewCommandMapper);

	/// <summary>
	/// Initializes a new instance of <see cref="ColorWellHandler"/>.
	/// </summary>
	/// <param name="mapper">Custom instance of <see cref="PropertyMapper"/>, if it's null the <see cref="ColorWellMapper"/> will be used</param>
	/// <param name="commandMapper">Custom instance of <see cref="CommandMapper"/>, if it's null the <see cref="ColorWellCommandMapper"/> will be used</param>
	public ColorWellHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
		: base(mapper ?? ColorWellMapper, commandMapper ?? ColorWellCommandMapper)
	{
	}

	/// <summary>
	/// Initializes a new instance of <see cref="ColorWellHandler"/>.
	/// </summary>
	public ColorWellHandler() : this(ColorWellMapper, ColorWellCommandMapper)
	{
	}

	/// <summary>
	/// Maps <see cref="IView.Semantics"/>, then gives the platform view the accessible name and description of the ColorWell where the semantics don't set them.
	/// </summary>
	/// <param name="handler">An instance of <see cref="ColorWellHandler"/>.</param>
	/// <param name="colorWell">An instance of <see cref="IColorWell"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="colorWell"/> is <see langword="null"/>.</exception>
	public static void MapSemantics(ColorWellHandler handler, IColorWell colorWell)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(colorWell);

		ViewHandler.MapSemantics(handler, colorWell);
		handler.UpdateAccessibilityDefaults(colorWell);
	}

	/// <summary>
	/// Maps <see cref="IToolTipElement.ToolTip"/>, then shows <see cref="IColorWell.Title"/> as the tooltip where the app sets none.
	/// </summary>
	/// <param name="handler">An instance of <see cref="ColorWellHandler"/>.</param>
	/// <param name="colorWell">An instance of <see cref="IColorWell"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="colorWell"/> is <see langword="null"/>.</exception>
	public static void MapToolTip(ColorWellHandler handler, IColorWell colorWell)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(colorWell);

		ViewHandler.MapToolTip(handler, colorWell);
		handler.UpdateAccessibilityDefaults(colorWell);
	}

	/// <summary>
	/// Clamps the components of a color picked on the platform, which can be outside of the sRGB range (for example a Display P3 color on iOS), to the 0 to 1 range of <see cref="Color"/>.
	/// </summary>
	internal static Color ClampToStandardRange(float red, float green, float blue, float alpha, bool supportsAlpha)
		=> new(Math.Clamp(red, 0f, 1f), Math.Clamp(green, 0f, 1f), Math.Clamp(blue, 0f, 1f), supportsAlpha ? Math.Clamp(alpha, 0f, 1f) : 1f);

	internal static void UpdateVirtualViewColor(IColorWell colorWell, Color pickedColor)
	{
		if (!AreEquivalent(colorWell.SelectedColor, pickedColor))
		{
			colorWell.SelectedColor = pickedColor;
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
	static string? GetAccessibleName(IColorWell colorWell) =>
		colorWell.Semantics is Semantics { Description: string description } && description.Length > 0 ? description : colorWell.Title;
#endif

	partial void UpdateAccessibilityDefaults(IColorWell colorWell);
}