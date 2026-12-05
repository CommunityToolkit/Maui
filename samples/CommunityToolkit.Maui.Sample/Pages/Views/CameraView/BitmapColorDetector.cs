using System.Buffers.Binary;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

static class BitmapColorDetector
{
	public const double MinimumColorProportion = 0.01;

	const double hueTolerance = 10;

	static readonly (string ColorName, Color Color, double Hue)[] palette = CreatePalette();

	public static IReadOnlyList<(string ColorName, Color Color, double Proportion)> Detect(Stream bitmap, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		Span<byte> header = stackalloc byte[54];
		bitmap.ReadExactly(header);
		if (header[0] != 'B' || header[1] != 'M')
		{
			throw new InvalidDataException("Expected a BMP image.");
		}

		var pixelOffset = BinaryPrimitives.ReadInt32LittleEndian(header[10..]);
		var headerSize = BinaryPrimitives.ReadInt32LittleEndian(header[14..]);
		var width = BinaryPrimitives.ReadInt32LittleEndian(header[18..]);
		var height = BinaryPrimitives.ReadInt32LittleEndian(header[22..]);
		var compression = BinaryPrimitives.ReadInt32LittleEndian(header[30..]);
		if (headerSize < 40 || pixelOffset < 14L + headerSize
			|| width <= 0 || height is 0 or int.MinValue
			|| BinaryPrimitives.ReadUInt16LittleEndian(header[26..]) != 1)
		{
			throw new InvalidDataException("The BMP header is invalid.");
		}

		if (BinaryPrimitives.ReadUInt16LittleEndian(header[28..]) != 32 || compression is not (0 or 3))
		{
			throw new NotSupportedException("Expected an uncompressed 32-bit RGB or bitfield BMP image.");
		}

		var red = 2;
		var green = 1;
		var blue = 0;
		var bytesRead = header.Length;
		Span<byte> buffer = stackalloc byte[4096];
		if (compression == 3)
		{
			if (pixelOffset < 66)
			{
				throw new InvalidDataException("The BMP color masks are missing.");
			}

			bitmap.ReadExactly(buffer[..12]);
			// Explicit masks distinguish Android RGBA from BGRA without a platform-specific decoder.
			red = GetChannelOffset(BinaryPrimitives.ReadUInt32LittleEndian(buffer));
			green = GetChannelOffset(BinaryPrimitives.ReadUInt32LittleEndian(buffer[4..]));
			blue = GetChannelOffset(BinaryPrimitives.ReadUInt32LittleEndian(buffer[8..]));
			if (red == green || red == blue || green == blue)
			{
				throw new InvalidDataException("The BMP color masks overlap.");
			}

			bytesRead += 12;
		}

		var bytesToSkip = pixelOffset - bytesRead;
		while (bytesToSkip > 0)
		{
			token.ThrowIfCancellationRequested();
			var count = Math.Min(bytesToSkip, buffer.Length);
			bitmap.ReadExactly(buffer[..count]);
			bytesToSkip -= count;
		}

		var counts = new long[palette.Length];
		var pixelCount = (long)width * Math.Abs(height);
		var remainingPixels = pixelCount;
		// Row order does not affect a histogram, and 32-bit BMP rows need no padding.
		while (remainingPixels > 0)
		{
			token.ThrowIfCancellationRequested();
			var count = (int)Math.Min(remainingPixels, buffer.Length / 4);
			bitmap.ReadExactly(buffer[..(count * 4)]);
			for (var offset = 0; offset < count * 4; offset += 4)
			{
				var r = buffer[offset + red];
				var g = buffer[offset + green];
				var b = buffer[offset + blue];
				var maximum = Math.Max(r, Math.Max(g, b));
				var minimum = Math.Min(r, Math.Min(g, b));
				var range = maximum - minimum;
				if (maximum <= 38)
				{
					counts[^2]++;
					continue;
				}

				if (maximum >= 217 && range <= maximum * 0.2)
				{
					counts[^1]++;
					continue;
				}

				// Neutral midtones have no hue; assigning them one would inflate a color count.
				if (range == 0)
				{
					continue;
				}

				var hue = maximum == r ? 60d * (g - b) / range
					: maximum == g ? 120 + 60d * (b - r) / range
					: 240 + 60d * (r - g) / range;
				hue = (hue + 360) % 360;
				for (var index = 0; index < palette.Length - 2; index++)
				{
					var distance = Math.Abs(hue - palette[index].Hue);
					if (Math.Min(distance, 360 - distance) <= hueTolerance)
					{
						counts[index]++;
					}
				}
			}

			remainingPixels -= count;
		}

		// A pixel can match multiple palette colors, so percentages can sum to more than 100%.
		return palette
			.Select((color, index) => (color.ColorName, color.Color, Proportion: (double)counts[index] / pixelCount))
			.Where(color => color.Proportion >= MinimumColorProportion)
			.OrderByDescending(color => color.Proportion)
			.Take(10)
			.ToArray();
	}

	static (string ColorName, Color Color, double Hue)[] CreatePalette()
	{
		(string ColorName, Color Color)[] basePalette =
		[
			("Red", Colors.Red),
			("Dark Red", Colors.DarkRed),
			("Firebrick", Colors.Firebrick),
			("Brown", Colors.Brown),
			("Indian Red", Colors.IndianRed),
			("Light Coral", Colors.LightCoral),
			("Salmon", Colors.Salmon),
			("Dark Salmon", Colors.DarkSalmon),
			("Light Salmon", Colors.LightSalmon),
			("Crimson", Colors.Crimson),
			("Tomato", Colors.Tomato),
			("Coral", Colors.Coral),
			("Orange Red", Colors.OrangeRed),
			("Dark Orange", Colors.DarkOrange),
			("Orange", Colors.Orange),
			("Sienna", Colors.Sienna),
			("Saddle Brown", Colors.SaddleBrown),
			("Chocolate", Colors.Chocolate),
			("Peru", Colors.Peru),
			("Sandy Brown", Colors.SandyBrown),
			("Burly Wood", Colors.BurlyWood),
			("Tan", Colors.Tan),
			("Rosy Brown", Colors.RosyBrown),
			("Goldenrod", Colors.Goldenrod),
			("Dark Goldenrod", Colors.DarkGoldenrod),
			("Gold", Colors.Gold),
			("Yellow", Colors.Yellow),
			("Khaki", Colors.Khaki),
			("Dark Khaki", Colors.DarkKhaki),
			("Pale Goldenrod", Colors.PaleGoldenrod),
			("Olive", Colors.Olive),
			("Olive Drab", Colors.OliveDrab),
			("Dark Olive Green", Colors.DarkOliveGreen),
			("Yellow Green", Colors.YellowGreen),
			("Green Yellow", Colors.GreenYellow),
			("Chartreuse", Colors.Chartreuse),
			("Lawn Green", Colors.LawnGreen),
			("Lime", Colors.Lime),
			("Lime Green", Colors.LimeGreen),
			("Green", Colors.Green),
			("Dark Green", Colors.DarkGreen),
			("Forest Green", Colors.ForestGreen),
			("Sea Green", Colors.SeaGreen),
			("Medium Sea Green", Colors.MediumSeaGreen),
			("Dark Sea Green", Colors.DarkSeaGreen),
			("Light Green", Colors.LightGreen),
			("Pale Green", Colors.PaleGreen),
			("Spring Green", Colors.SpringGreen),
			("Medium Spring Green", Colors.MediumSpringGreen),
			("Aquamarine", Colors.Aquamarine),
			("Medium Aquamarine", Colors.MediumAquamarine),
			("Turquoise", Colors.Turquoise),
			("Medium Turquoise", Colors.MediumTurquoise),
			("Dark Turquoise", Colors.DarkTurquoise),
			("Light Sea Green", Colors.LightSeaGreen),
			("Teal", Colors.Teal),
			("Dark Cyan", Colors.DarkCyan),
			("Cyan", Colors.Cyan),
			("Pale Turquoise", Colors.PaleTurquoise),
			("Cadet Blue", Colors.CadetBlue),
			("Steel Blue", Colors.SteelBlue),
			("Light Steel Blue", Colors.LightSteelBlue),
			("Light Blue", Colors.LightBlue),
			("Sky Blue", Colors.SkyBlue),
			("Light Sky Blue", Colors.LightSkyBlue),
			("Deep Sky Blue", Colors.DeepSkyBlue),
			("Dodger Blue", Colors.DodgerBlue),
			("Cornflower Blue", Colors.CornflowerBlue),
			("Royal Blue", Colors.RoyalBlue),
			("Blue", Colors.Blue),
			("Medium Blue", Colors.MediumBlue),
			("Dark Blue", Colors.DarkBlue),
			("Navy", Colors.Navy),
			("Midnight Blue", Colors.MidnightBlue),
			("Slate Blue", Colors.SlateBlue),
			("Dark Slate Blue", Colors.DarkSlateBlue),
			("Medium Slate Blue", Colors.MediumSlateBlue),
			("Medium Purple", Colors.MediumPurple),
			("Blue Violet", Colors.BlueViolet),
			("Indigo", Colors.Indigo),
			("Dark Orchid", Colors.DarkOrchid),
			("Dark Violet", Colors.DarkViolet),
			("Medium Orchid", Colors.MediumOrchid),
			("Orchid", Colors.Orchid),
			("Violet", Colors.Violet),
			("Plum", Colors.Plum),
			("Purple", Colors.Purple),
			("Dark Magenta", Colors.DarkMagenta),
			("Magenta", Colors.Magenta),
			("Medium Violet Red", Colors.MediumVioletRed),
			("Pale Violet Red", Colors.PaleVioletRed),
			("Deep Pink", Colors.DeepPink),
			("Hot Pink", Colors.HotPink),
			("Pink", Colors.Pink),
			("Light Pink", Colors.LightPink),
			("Thistle", Colors.Thistle),
			("Lavender", Colors.Lavender),
			("Wheat", Colors.Wheat),
			// Black and white use brightness thresholds rather than hue, so they must stay last.
			("Black", Colors.Black),
			("White", Colors.White)
		];

		// Rounding avoids float hue noise excluding exact boundary matches.
		return basePalette.Select(color => (color.ColorName, color.Color, Hue: Math.Round(color.Color.GetHue() * 360d, 3) % 360)).ToArray();
	}

	static int GetChannelOffset(uint mask) => mask switch
	{
		0x000000FF => 0,
		0x0000FF00 => 1,
		0x00FF0000 => 2,
		0xFF000000 => 3,
		_ => throw new NotSupportedException("Expected byte-aligned 8-bit BMP color channels.")
	};
}
