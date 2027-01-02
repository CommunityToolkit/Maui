using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Maui.Graphics.Win2D;

namespace CommunityToolkit.Maui.Core.Views;

sealed partial class MauiDrawingLinesLayer
{
	CanvasRenderTarget? image;

	bool TryPrepareImage(MauiDrawingView drawingView, ICanvas canvas, RectF dirtyRect)
	{
		if (canvas is not W2DCanvas { Session: CanvasDrawingSession session })
		{
			return false;
		}

		var pixelWidth = session.ConvertDipsToPixels(dirtyRect.Width * session.Transform.M11, CanvasDpiRounding.Ceiling);
		var pixelHeight = session.ConvertDipsToPixels(dirtyRect.Height * session.Transform.M22, CanvasDpiRounding.Ceiling);
		if (!IsImageSizeSupported(pixelWidth, pixelHeight)
			// Win2D throws for an image with a longer side, even when it has few pixels in total
			|| Math.Max(pixelWidth, pixelHeight) > session.Device.GetBitmapSizeLimitInPixels())
		{
			return false;
		}

		// Win2D replaces a lost device, and an image can only be drawn with the device that made it
		if (image?.Device != session.Device || image.Dpi != session.Dpi || image.SizeInPixels.Width != pixelWidth || image.SizeInPixels.Height != pixelHeight)
		{
			Dispose();
			image = new CanvasRenderTarget(session.Device, session.ConvertPixelsToDips(pixelWidth), session.ConvertPixelsToDips(pixelHeight), session.Dpi);
		}

		return true;
	}

	void PaintImage(ICanvas canvas, RectF dirtyRect, bool clearsImage, Action<ICanvas> draw)
	{
		if (image is null || canvas is not W2DCanvas { Session: CanvasDrawingSession session })
		{
			return;
		}

		using var imageSession = image.CreateDrawingSession();
		if (clearsImage || paintedLines.Count is 0)
		{
			imageSession.Clear(Microsoft.UI.Colors.Transparent);
		}

		var imageCanvas = new W2DCanvas { Session = imageSession };
		imageCanvas.Scale(session.Transform.M11, session.Transform.M22);
		draw(imageCanvas);
	}

	void DrawImage(ICanvas canvas)
	{
		if (image is null || canvas is not W2DCanvas { Session: CanvasDrawingSession session })
		{
			return;
		}

		// The image already has the scale of the canvas
		var transform = session.Transform;
		session.Transform = Matrix3x2.Identity;
		session.DrawImage(image);
		session.Transform = transform;
	}
}