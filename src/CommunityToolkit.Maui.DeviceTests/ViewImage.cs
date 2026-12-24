namespace CommunityToolkit.Maui.DeviceTests;

// The ARGB pixels of a rendered view. Areas and columns are fractions of the view, heights and centers are device-independent units.
sealed class ViewImage(int width, int height, int[] pixels, double viewHeight)
{
	static readonly RectF wholeView = new(0, 0, 1, 1);

	bool IsEmpty => width is 0;

	public bool Contains(Color color) => Contains(color, wholeView);

	public bool Contains(Color color, RectF area) => GetPixels(area).Any(pixel => IsColor(pixel, color));

	public bool ShowsOnly(Color color, RectF area) => !IsEmpty && GetPixels(area).All(pixel => IsColor(pixel, color));

	// Without a color, everything that differs from the column's top pixel, which is beside the control's drawing
	public double GetColumnHeight(double horizontalFraction, Color? color = null)
	{
		if (IsEmpty)
		{
			return 0;
		}

		var column = GetColumn(horizontalFraction);
		var count = Enumerable.Range(0, height).Count(y => color is null
			? !IsSamePixel(pixels[y * width + column], pixels[column])
			: IsColor(pixels[y * width + column], color));

		return ToUnits(count);
	}

	// The height of the leftmost column that has the color
	public double GetEndHeight(Color color)
	{
		for (var x = 0; x < width; x++)
		{
			var count = Enumerable.Range(0, height).Count(y => IsColor(pixels[y * width + x], color));
			if (count > 0)
			{
				return ToUnits(count);
			}
		}

		return 0;
	}

	public double GetVerticalCenter(Color color)
	{
		var rows = pixels.Index().Where(pixel => IsColor(pixel.Item, color)).Select(pixel => pixel.Index / width).ToList();

		return rows.Count is 0 ? double.NaN : ToUnits(rows.Average());
	}

	public bool HasSameMiddlePixel(ViewImage other, double horizontalFraction) =>
		!IsEmpty && !other.IsEmpty && IsSamePixel(GetMiddlePixel(horizontalFraction), other.GetMiddlePixel(horizontalFraction));

	public bool HasSameColor(double horizontalFraction, double otherHorizontalFraction) =>
		!IsEmpty && IsSamePixel(GetMiddlePixel(horizontalFraction), GetMiddlePixel(otherHorizontalFraction));

	public bool HasSamePixels(ViewImage other) =>
		!IsEmpty && other.HasSize(width, height) && other.HasPixels(pixels);

	// The same tolerance as the other pixel assertions
	static bool IsSamePixel(int first, int second) =>
		Enumerable.Range(0, 4).All(component => Math.Abs(((first >> (component * 8)) & 0xFF) - ((second >> (component * 8)) & 0xFF)) <= 1);

	static bool IsColor(int pixel, Color color)
	{
		color.ToRgba(out var red, out var green, out var blue, out var alpha);

		return IsSamePixel(pixel, (alpha << 24) | (red << 16) | (green << 8) | blue);
	}

	bool HasSize(int otherWidth, int otherHeight) => (width, height) == (otherWidth, otherHeight);

	bool HasPixels(int[] otherPixels) => pixels.Zip(otherPixels).All(static pair => IsSamePixel(pair.First, pair.Second));

	int GetColumn(double horizontalFraction) => (int)Math.Round(horizontalFraction * (width - 1));

	int GetMiddlePixel(double horizontalFraction) => pixels[height / 2 * width + GetColumn(horizontalFraction)];

	double ToUnits(double pixelCount) => pixelCount * viewHeight / height;

	IEnumerable<int> GetPixels(RectF area)
	{
		var right = Math.Min(width, (int)Math.Ceiling(area.Right * width));
		var bottom = Math.Min(height, (int)Math.Ceiling(area.Bottom * height));

		for (var y = Math.Max(0, (int)(area.Top * height)); y < bottom; y++)
		{
			for (var x = Math.Max(0, (int)(area.Left * width)); x < right; x++)
			{
				yield return pixels[y * width + x];
			}
		}
	}
}