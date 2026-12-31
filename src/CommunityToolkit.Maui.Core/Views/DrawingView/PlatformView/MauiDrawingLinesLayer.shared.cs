namespace CommunityToolkit.Maui.Core.Views;

// Drawing every finished line again for each new point made drawing slower with each line, and most of that time goes into painting the strokes.
// So once the finished lines have many points, they are painted once into an image of the view, and a redraw draws that image. The lines are
// mutable and don't tell when they change, so the layer compares them with what it painted.
sealed partial class MauiDrawingLinesLayer : IDisposable
{
	// Fewer points are painted fast enough that the image isn't worth its memory
	const int minimumPointCount = 1000;

	// A 4K screen (8.3 million pixels) fits. For a larger view, such as a big canvas in a ScrollView, the image would take too much memory.
	const float maximumPixelCount = 10_000_000;

	readonly List<PaintedLine> paintedLines = [];

	public bool HasImage => image is not null;

	public bool TryDraw(MauiDrawingView drawingView, ICanvas canvas, RectF dirtyRect, IReadOnlyList<MauiDrawingLine> lines, Action<ICanvas, MauiDrawingLine> drawLine)
	{
		if (lines.Sum(line => line.Points.Count) < minimumPointCount || !TryPrepareImage(drawingView, canvas, dirtyRect))
		{
			Dispose();
			return false;
		}

		var hasPaintedLinesOnly = paintedLines.Count <= lines.Count && paintedLines.Zip(lines).All(pair => pair.First.IsSameAs(pair.Second));
		if (!hasPaintedLinesOnly)
		{
			paintedLines.Clear();
		}

		if (paintedLines.Count < lines.Count)
		{
			PaintImage(canvas, dirtyRect, !hasPaintedLinesOnly, imageCanvas =>
			{
				foreach (var line in lines.Skip(paintedLines.Count).ToList())
				{
					drawLine(imageCanvas, line);
					paintedLines.Add(new PaintedLine(line));
				}
			});
		}

		DrawImage(canvas);
		return true;
	}

	public void Dispose()
	{
		paintedLines.Clear();
		image?.Dispose();
		image = null;
	}

	static bool IsImageSizeSupported(float pixelWidth, float pixelHeight) =>
		pixelWidth >= 1 && pixelHeight >= 1 && pixelWidth * pixelHeight <= maximumPixelCount;

	sealed class PaintedLine(MauiDrawingLine line)
	{
		readonly PointF[] points = [.. line.Points];
		readonly Color color = line.LineColor;
		readonly float width = line.LineWidth;
		readonly int granularity = line.Granularity;
		readonly bool isSmoothed = line.ShouldSmoothPathWhenDrawn;

		public bool IsSameAs(MauiDrawingLine line)
		{
			if (points.Length != line.Points.Count
				|| width != line.LineWidth
				|| granularity != line.Granularity
				|| isSmoothed != line.ShouldSmoothPathWhenDrawn
				|| !Equals(color, line.LineColor))
			{
				return false;
			}

			for (var i = 0; i < points.Length; i++)
			{
				if (points[i] != line.Points[i])
				{
					return false;
				}
			}

			return true;
		}
	}
}
