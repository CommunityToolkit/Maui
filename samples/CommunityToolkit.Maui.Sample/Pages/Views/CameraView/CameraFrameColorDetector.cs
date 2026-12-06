using System.Buffers;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

static class CameraFrameColorDetector
{
	public const double MinimumColorProportion = 0.01;

	const double hueTolerance = 10;

	static readonly (string ColorName, Color Color, double Hue)[] palette = CreatePalette();

	public static IReadOnlyList<(string ColorName, Color Color, double Proportion)> Detect(CameraFrame frame, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (frame.Format != CameraFrameFormat.Bgra8888)
		{
			throw new NotSupportedException("Color detection requires BGRA camera frames.");
		}

		var counts = new long[palette.Length];
		var pixelCount = (long)frame.Width * frame.Height;
		var height = frame.Height;
		var rowBytes = checked(frame.Width * 4);
		var pixels = ArrayPool<byte>.Shared.Rent(checked(rowBytes * height));
		try
		{
			// A borrowed frame cannot be captured by parallel workers, so copy into pooled storage.
			frame.CopyPixelsTo(pixels, CameraFrameFormat.Bgra8888);
			Parallel.For(0, height, new ParallelOptions { CancellationToken = token },
				() => new long[palette.Length],
				(y, _, localCounts) =>
				{
					token.ThrowIfCancellationRequested();
					var row = pixels.AsSpan(y * rowBytes, rowBytes);
					for (var offset = 0; offset < row.Length; offset += 4)
					{
						var r = row[offset + 2];
						var g = row[offset + 1];
						var b = row[offset];
						var maximum = Math.Max(r, Math.Max(g, b));
						var minimum = Math.Min(r, Math.Min(g, b));
						var range = maximum - minimum;
						if (maximum <= 38)
						{
							localCounts[^2] += 1;
							continue;
						}

						if (maximum >= 217 && range <= maximum * 0.2)
						{
							localCounts[^1] += 1;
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
								localCounts[index] += 1;
							}
						}
					}

					return localCounts;
				},
				localCounts =>
				{
					for (var index = 0; index < counts.Length; index++)
					{
						Interlocked.Add(ref counts[index], localCounts[index]);
					}
				});
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(pixels);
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

}