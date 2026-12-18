using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace CommunityToolkit.Maui.Core.Views;

static class ColorPickerHex
{
	public static string Format(Color color, bool includeAlpha)
	{
		color.ToRgba(out var red, out var green, out var blue, out var alpha);

		return includeAlpha
			? string.Create(CultureInfo.InvariantCulture, $"#{alpha:X2}{red:X2}{green:X2}{blue:X2}")
			: string.Create(CultureInfo.InvariantCulture, $"#{red:X2}{green:X2}{blue:X2}");
	}

	public static bool TryParse(string? text, bool includeAlpha, [NotNullWhen(true)] out Color? color)
	{
		color = null;

		var digits = text.AsSpan().Trim().TrimStart('#');
		var expectedLength = includeAlpha ? 8 : 6;
		if (digits.Length != expectedLength
			|| !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
		{
			return false;
		}

		var alpha = includeAlpha ? (int)(value >> 24) : 255;
		color = Color.FromRgba((int)(value >> 16) & 0xFF, (int)(value >> 8) & 0xFF, (int)value & 0xFF, alpha);
		return true;
	}
}