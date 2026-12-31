using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Maui.Platform;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI.Input.Inking;
using Point = Windows.Foundation.Point;
using Rect = Windows.Foundation.Rect;
using Size = Microsoft.Maui.Graphics.Size;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
///     Drawing view service
/// </summary>
public static partial class DrawingViewService
{
	const int bytesPerPixel = 4;

	static readonly CanvasStrokeStyle roundStartEndCapCanvasStrokeStyle = new()
	{
		StartCap = CanvasCapStyle.Round,
		EndCap = CanvasCapStyle.Round,
	};

	/// <summary>
	/// Get image stream from lines
	/// </summary>
	/// <param name="options">The options controlling how the resulting image is generated.</param>
	/// <param name="token"><see cref="CancellationToken"/></param>
	/// <returns>Image stream</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is null.</exception>
	public static ValueTask<Stream> GetPlatformImageStream(ImageLineOptions options, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		token.ThrowIfCancellationRequested();

		return GetImageStream(GetDrawing(options.Lines, options.Background, options.CanvasSize), options.DesiredSize, token);
	}

	/// <summary>
	/// Get image stream from points
	/// </summary>
	/// <param name="options">The options controlling how the resulting image is generated.</param>
	/// <param name="token"><see cref="CancellationToken"/></param>
	/// <returns>Image stream</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is null.</exception>
	public static ValueTask<Stream> GetPlatformImageStream(ImagePointOptions options, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		token.ThrowIfCancellationRequested();

		return GetImageStream(GetDrawing(options.Points, options.LineWidth, options.StrokeColor, options.Background, options.CanvasSize), options.DesiredSize, token);
	}

	static async ValueTask<Stream> GetImageStream(Drawing? drawing, Size desiredSize, CancellationToken token)
	{
		if (drawing is null)
		{
			return Stream.Null;
		}

		var device = CanvasDevice.GetSharedDevice();
		var imageSize = GetImageSize(drawing.Size, desiredSize);

		// Win2D rejects an image that doesn't fit into an array, or that has no finite size, with an ArgumentException
		var isImageArrayAllocatable = imageSize.Width * imageSize.Height * bytesPerPixel <= Array.MaxLength;
		if (isImageArrayAllocatable && (IsLargerThanABitmap(device, drawing.Size) || IsLargerThanABitmap(device, imageSize)))
		{
			return await GetTiledImageStream(device, drawing, imageSize, token);
		}

		using var canvas = new CanvasRenderTarget(device, (float)drawing.Size.Width, (float)drawing.Size.Height, 96);
		using (var session = canvas.CreateDrawingSession())
		{
			drawing.Draw(session);
		}

		using var image = GetResizedImage(canvas, imageSize);
		var fileStream = new InMemoryRandomAccessStream();
		await image.SaveAsync(fileStream, CanvasBitmapFileFormat.Png).AsTask(token);

		var stream = fileStream.AsStream();
		stream.Position = 0;

		return stream;
	}

	// Win2D has no bitmap that is large enough, so the image is drawn tile by tile, already in its final size
	static async ValueTask<Stream> GetTiledImageStream(CanvasDevice device, Drawing drawing, Size imageSize, CancellationToken token)
	{
		const int maximumTileSize = 4096;

		var tileSize = Math.Min(device.GetLargestUsefulBitmapSize(), maximumTileSize);
		var width = (int)Math.Round(imageSize.Width);
		var height = (int)Math.Round(imageSize.Height);
		var scale = Matrix3x2.CreateScale((float)(width / drawing.Size.Width), (float)(height / drawing.Size.Height));
		var pixels = new byte[(long)width * height * bytesPerPixel];

		for (var top = 0; top < height; top += tileSize)
		{
			for (var left = 0; left < width; left += tileSize)
			{
				token.ThrowIfCancellationRequested();

				var tileWidth = Math.Min(tileSize, width - left);
				var tileHeight = Math.Min(tileSize, height - top);
				using var tile = new CanvasRenderTarget(device, tileWidth, tileHeight, 96);
				using (var session = tile.CreateDrawingSession())
				{
					session.Transform = scale * Matrix3x2.CreateTranslation(-left, -top);
					drawing.Draw(session);
				}

				var tilePixels = tile.GetPixelBytes();
				var tileStride = tileWidth * bytesPerPixel;
				for (var row = 0; row < tileHeight; row++)
				{
					Array.Copy(tilePixels, row * tileStride, pixels, (((long)top + row) * width + left) * bytesPerPixel, tileStride);
				}
			}
		}

		var fileStream = new InMemoryRandomAccessStream();
		var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, fileStream).AsTask(token);
		encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)width, (uint)height, 96, 96, pixels);
		await encoder.FlushAsync().AsTask(token);

		var stream = fileStream.AsStream();
		stream.Position = 0;

		return stream;
	}

	static bool IsLargerThanABitmap(CanvasDevice device, Size size) =>
		Math.Max(size.Width, size.Height) > device.GetLargestUsefulBitmapSize();

	static Size GetImageSize(Size drawingSize, Size desiredSize)
	{
		var resizeFactor = Math.Min(desiredSize.Width / drawingSize.Width, desiredSize.Height / drawingSize.Height);
		return new Size(Math.Max(resizeFactor * drawingSize.Width, 1), Math.Max(resizeFactor * drawingSize.Height, 1));
	}

	static CanvasRenderTarget GetResizedImage(CanvasRenderTarget sourceImage, Size size)
	{
		var resizedImage = new CanvasRenderTarget(sourceImage.Device, (float)size.Width, (float)size.Height, 96);
		using var session = resizedImage.CreateDrawingSession();
		session.DrawImage(sourceImage, new Rect(0, 0, size.Width, size.Height));

		return resizedImage;
	}

	static Drawing? GetDrawing(ICollection<PointF> points,
		float lineWidth,
		Color lineColor,
		Paint? background,
		Size? canvasSize)
	{
		if (!TryGetDrawingArea(points, lineWidth, canvasSize, out var size, out var offset))
		{
			return null;
		}

		return new Drawing(size, session =>
		{
			FillBackground(session, background, size);
			DrawStrokes(session, points, lineColor, lineWidth, offset);
		});
	}

	static void FillBackground(CanvasDrawingSession session, Paint? background, Size size)
	{
		var brush = GetCanvasBrush(session, background, new Windows.Foundation.Size(size.Width, size.Height));
		session.FillRectangle(new Rect(0, 0, size.Width, size.Height), brush);
	}

	static void DrawStrokes(CanvasDrawingSession session,
		IEnumerable<PointF> points,
		Color lineColor,
		float lineWidth,
		Size offset)
	{
		var strokePoints = points.Select(p => new Point(p.X - offset.Width, p.Y - offset.Height)).ToList();
		if (strokePoints.Count is 0)
		{
			// InkStrokeBuilder.CreateStroke needs points
			return;
		}

		if (strokePoints.Count is 1)
		{
			// DrawInk only draws segments between two points, so a single point (a tap) is filled as a dot of the line width, as MauiDrawingView draws it
			session.FillCircle(new Vector2((float)strokePoints[0].X, (float)strokePoints[0].Y), lineWidth / 2, lineColor.ToWindowsColor());
			return;
		}

		var strokeBuilder = new InkStrokeBuilder();
		var inkDrawingAttributes = new InkDrawingAttributes
		{
			Color = lineColor.ToWindowsColor(),
			Size = new Windows.Foundation.Size(lineWidth, lineWidth)
		};
		strokeBuilder.SetDefaultDrawingAttributes(inkDrawingAttributes);
		var strokes = new[]
		{
			strokeBuilder.CreateStroke(strokePoints)
		};
		session.DrawInk(strokes);
	}

	static bool TryGetDrawingArea(ICollection<PointF> points, float maxLineWidth, Size? canvasSize, out Size size, out Size offset)
	{
		const int minSize = 1;

		size = Size.Zero;
		offset = Size.Zero;

		if (points.Count is 0)
		{
			return false;
		}

		var minPointX = points.Min(p => p.X) - maxLineWidth;
		var minPointY = points.Min(p => p.Y) - maxLineWidth;
		var drawingWidth = (float?)canvasSize?.Width ?? points.Max(p => p.X) - minPointX + maxLineWidth;
		var drawingHeight = (float?)canvasSize?.Height ?? points.Max(p => p.Y) - minPointY + maxLineWidth;
		if (drawingWidth < minSize || drawingHeight < minSize)
		{
			return false;
		}

		// Whole pixels, as Win2D rounds the size of a bitmap
		size = new Size(Math.Round(drawingWidth, MidpointRounding.AwayFromZero), Math.Round(drawingHeight, MidpointRounding.AwayFromZero));
		if (canvasSize is null)
		{
			offset = new Size(minPointX, minPointY);
		}

		return true;
	}

	static Drawing? GetDrawing(IList<IDrawingLine> lines, Paint? background, Size? canvasSize)
	{
		var points = lines.SelectMany(x => x.Points).ToList();
		if (points.Count is 0)
		{
			return null;
		}

		var maxLineWidth = lines.Select(x => x.LineWidth).Max();
		if (!TryGetDrawingArea(points, maxLineWidth, canvasSize, out var size, out var offset))
		{
			return null;
		}

		return new Drawing(size, session =>
		{
			FillBackground(session, background, size);
			foreach (var line in lines)
			{
				DrawStrokes(session, line.Points, line.LineColor, line.LineWidth, offset);
			}
		});
	}

	static void DrawInk(this CanvasDrawingSession session, IEnumerable<InkStroke> strokes)
	{
		foreach (var stroke in strokes)
		{
			var inkPoints = stroke.GetInkPoints();
			for (var index = 0; index < inkPoints.Count - 1; index++)
			{
				var currentPoint = inkPoints[index].Position;
				var nextPoint = inkPoints[index + 1].Position;
				session.DrawLine(
					new Vector2((float)currentPoint.X, (float)currentPoint.Y),
					new Vector2((float)nextPoint.X, (float)nextPoint.Y),
					stroke.DrawingAttributes.Color, (float)stroke.DrawingAttributes.Size.Width,
					roundStartEndCapCanvasStrokeStyle);
			}
		}
	}

	static ICanvasBrush GetCanvasBrush(ICanvasResourceCreator canvasResourceCreator, Paint? brush, Windows.Foundation.Size size)
	{
		switch (brush)
		{
			case SolidPaint solidColorBrush:
				return new CanvasSolidColorBrush(canvasResourceCreator, (solidColorBrush.Color ?? DrawingViewDefaults.BackgroundColor).ToWindowsColor());
			// A gradient without stops only comes from GradientPaint.SetGradientStops (the GradientStops setter replaces an empty array with two white
			// stops): it is filled with the default background, as on Android, iOS and Mac Catalyst.
			case GradientPaint { GradientStops.Length: 0 }:
				return new CanvasSolidColorBrush(canvasResourceCreator, DrawingViewDefaults.BackgroundColor.ToWindowsColor());
			case LinearGradientPaint linearGradientBrush:
				{
					var gradientStops = new CanvasGradientStop[linearGradientBrush.GradientStops.Length];
					for (var index = 0; index < linearGradientBrush.GradientStops.Length; index++)
					{
						var gradientStop = linearGradientBrush.GradientStops[index];
						gradientStops[index] = new CanvasGradientStop(gradientStop.Offset, gradientStop.Color.ToWindowsColor());
					}

					return new CanvasLinearGradientBrush(canvasResourceCreator, gradientStops)
					{
						StartPoint = new Vector2((float)(linearGradientBrush.StartPoint.X * size.Width), (float)(linearGradientBrush.StartPoint.Y * size.Height)),
						EndPoint = new Vector2((float)(linearGradientBrush.EndPoint.X * size.Width), (float)(linearGradientBrush.EndPoint.Y * size.Height))
					};
				}
			case RadialGradientPaint radialGradientBrush:
				{
					var gradientStops = new CanvasGradientStop[radialGradientBrush.GradientStops.Length];
					for (var index = 0; index < radialGradientBrush.GradientStops.Length; index++)
					{
						var gradientStop = radialGradientBrush.GradientStops[index];
						gradientStops[index] = new CanvasGradientStop(gradientStop.Offset, gradientStop.Color.ToWindowsColor());
					}

					// As in MAUI's canvas, a circle whose radius is relative to the larger side of the image; a radius of 0 spans the diagonal of the image,
					// as on Android, iOS and Mac Catalyst
					var radius = radialGradientBrush.Radius * Math.Max(size.Width, size.Height);
					if (radius is not > 0)
					{
						radius = Math.Sqrt((size.Width * size.Width) + (size.Height * size.Height));
					}

					return new CanvasRadialGradientBrush(canvasResourceCreator, gradientStops)
					{
						Center = new Vector2((float)(radialGradientBrush.Center.X * size.Width), (float)(radialGradientBrush.Center.Y * size.Height)),
						RadiusX = (float)radius,
						RadiusY = (float)radius
					};
				}
			default:
				return new CanvasSolidColorBrush(canvasResourceCreator, DrawingViewDefaults.BackgroundColor.ToWindowsColor());
		}
	}

	sealed record Drawing(Size Size, Action<CanvasDrawingSession> Draw);
}