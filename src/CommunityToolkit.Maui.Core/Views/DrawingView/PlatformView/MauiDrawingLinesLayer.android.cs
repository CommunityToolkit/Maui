using Microsoft.Maui.Graphics.Platform;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using AColor = Android.Graphics.Color;

namespace CommunityToolkit.Maui.Core.Views;

sealed partial class MauiDrawingLinesLayer
{
	ABitmap? image;

	static ACanvas? GetPlatformCanvas(ICanvas canvas) => ((canvas as ScalingCanvas)?.ParentCanvas as PlatformCanvas)?.Canvas;

	bool TryPrepareImage(MauiDrawingView drawingView, ICanvas canvas, RectF dirtyRect)
	{
		var (width, height) = (drawingView.Width, drawingView.Height);
		if (GetPlatformCanvas(canvas) is not ACanvas platformCanvas
			|| dirtyRect.IsEmpty
			|| !IsImageSizeSupported(width, height)
			// Android 8.1 and older draws nothing for a bitmap that is larger than the largest texture of the GPU
			|| width > platformCanvas.MaximumBitmapWidth
			|| height > platformCanvas.MaximumBitmapHeight)
		{
			return false;
		}

		if (image?.Width != width || image.Height != height)
		{
			Dispose();
			image = ABitmap.CreateBitmap(width, height, ABitmap.Config.Argb8888 ?? throw new InvalidOperationException("The bitmap format is missing."));
		}

		return image is not null;
	}

	void PaintImage(ICanvas canvas, RectF dirtyRect, bool clearsImage, Action<ICanvas> draw)
	{
		if (image is null)
		{
			return;
		}

		if (clearsImage)
		{
			image.EraseColor(AColor.Transparent);
		}

		using var platformCanvas = new ACanvas(image);
		var imageCanvas = new PlatformCanvas() { Canvas = platformCanvas };
		var scalingCanvas = new ScalingCanvas(imageCanvas);

		// The scale and the density that PlatformGraphicsView draws with
		imageCanvas.DisplayScale = canvas.DisplayScale;
		scalingCanvas.Scale(image.Width / dirtyRect.Width, image.Height / dirtyRect.Height);
		draw(scalingCanvas);
	}

	void DrawImage(ICanvas canvas)
	{
		if (image is not null)
		{
			GetPlatformCanvas(canvas)?.DrawBitmap(image, 0, 0, null);
		}
	}
}
