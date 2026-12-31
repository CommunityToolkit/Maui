using CoreGraphics;
using Microsoft.Maui.Graphics.Platform;

namespace CommunityToolkit.Maui.Core.Views;

sealed partial class MauiDrawingLinesLayer
{
	LinesImage? image;

	bool TryPrepareImage(MauiDrawingView drawingView, ICanvas canvas, RectF dirtyRect)
	{
		if (canvas is not PlatformCanvas { Context: CGContext context })
		{
			return false;
		}

		// dirtyRect can be a part of the view, so the image takes the size of the view
		var (scaleX, scaleY) = GetScale(context);
		var width = (int)Math.Ceiling(drawingView.Bounds.Width * scaleX);
		var height = (int)Math.Ceiling(drawingView.Bounds.Height * scaleY);
		if (!IsImageSizeSupported(width, height))
		{
			return false;
		}

		if (image?.Width != width || image.Height != height)
		{
			Dispose();
			image = new LinesImage(width, height);
		}

		return true;
	}

	static (double X, double Y) GetScale(CGContext context)
	{
		var transform = context.GetCTM();
		return (Math.Abs(transform.A), Math.Abs(transform.D));
	}

	void PaintImage(ICanvas canvas, RectF dirtyRect, bool clearsImage, Action<ICanvas> draw)
	{
		if (image is null || canvas is not PlatformCanvas { Context: CGContext context })
		{
			return;
		}

		var (scaleX, scaleY) = GetScale(context);
		image.Paint(scaleX, scaleY, clearsImage, draw);
	}

	void DrawImage(ICanvas canvas)
	{
		if (image is null || canvas is not PlatformCanvas { Context: CGContext context })
		{
			return;
		}

		// The image is painted upside down, because its context starts at the bottom, and a UIKit context draws an image upside down again
		var (scaleX, scaleY) = GetScale(context);
		context.DrawImage(new CGRect(0, 0, image.Width / scaleX, image.Height / scaleY), image.Pixels);
	}

	// A bitmap and not a CGLayer, which can record the strokes and paint them again each time it is drawn
	sealed partial class LinesImage : IDisposable
	{
		readonly CGBitmapContext context;

		CGImage? pixels;

		public LinesImage(int width, int height)
		{
			(Width, Height) = (width, height);

			using var colorSpace = CGColorSpace.CreateDeviceRGB();
			context = new CGBitmapContext(null, width, height, 8, 4 * width, colorSpace, CGBitmapFlags.ByteOrder32Little | CGBitmapFlags.PremultipliedFirst);
		}

		public int Width { get; }

		public int Height { get; }

		public CGImage? Pixels => pixels ??= context.ToImage();

		public void Paint(double scaleX, double scaleY, bool clearsImage, Action<ICanvas> draw)
		{
			ReleasePixels();

			if (clearsImage)
			{
				context.ClearRect(new CGRect(0, 0, Width, Height));
			}

			context.SaveState();
			context.ScaleCTM((nfloat)scaleX, (nfloat)scaleY);
			draw(new PlatformCanvas(CGColorSpace.CreateDeviceRGB) { Context = context });
			context.RestoreState();
		}

		public void Dispose()
		{
			ReleasePixels();
			context.Dispose();
		}

		void ReleasePixels()
		{
			pixels?.Dispose();
			pixels = null;
		}
	}
}
