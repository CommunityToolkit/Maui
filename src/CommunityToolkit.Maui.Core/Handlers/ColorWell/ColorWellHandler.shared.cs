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
		[nameof(IColorWell.Color)] = MapColor,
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
	/// Clamps the components of a color picked on the platform, which can be outside of the sRGB range (for example a Display P3 color on iOS), to the 0 to 1 range of <see cref="Color"/>.
	/// </summary>
	internal static Color ClampToStandardRange(float red, float green, float blue, float alpha, bool supportsAlpha)
		=> new(Math.Clamp(red, 0f, 1f), Math.Clamp(green, 0f, 1f), Math.Clamp(blue, 0f, 1f), supportsAlpha ? Math.Clamp(alpha, 0f, 1f) : 1f);

	internal static void UpdateVirtualViewColor(IColorWell colorWell, Color pickedColor)
	{
		if (!AreEquivalent(colorWell.Color, pickedColor))
		{
			colorWell.Color = pickedColor;
		}
	}

	// Platforms store components as bytes or as other floats, so a color read back from the platform view differs slightly from the color that was set
	internal static bool AreEquivalent(Color first, Color second)
	{
		const float tolerance = 0.5f / 255f;

		return Math.Abs(first.Red - second.Red) <= tolerance
			&& Math.Abs(first.Green - second.Green) <= tolerance
			&& Math.Abs(first.Blue - second.Blue) <= tolerance
			&& Math.Abs(first.Alpha - second.Alpha) <= tolerance;
	}
}