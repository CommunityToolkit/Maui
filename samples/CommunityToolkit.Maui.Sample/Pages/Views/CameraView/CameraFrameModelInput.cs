using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

static class CameraFrameModelInput
{
	public static void FillNormalizedRgb(CameraFrame frame, Span<float> pixels, int width, int height,
		out int sourceWidth, out int sourceHeight, CancellationToken token) =>
		FillNormalizedRgb(frame, pixels, width, height, false, out sourceWidth, out sourceHeight, token);

	public static void FillImageNetRgb(CameraFrame frame, Span<float> pixels, CancellationToken token) =>
		FillNormalizedRgb(frame, pixels, 224, 224, true, out _, out _, token);

	static void FillNormalizedRgb(CameraFrame frame, Span<float> pixels, int width, int height, bool useCenterCrop,
		out int sourceWidth, out int sourceHeight, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (frame.Format != CameraFrameFormat.Bgra8888)
		{
			throw new NotSupportedException("Model inference requires BGRA camera frames.");
		}

		var rotation = frame.RotationDegrees ?? 0;
		if (rotation is not (0 or 90 or 180 or 270))
		{
			throw new NotSupportedException("Expected a camera rotation of 0, 90, 180 or 270 degrees.");
		}

		sourceWidth = rotation is 90 or 270 ? frame.Height : frame.Width;
		sourceHeight = rotation is 90 or 270 ? frame.Width : frame.Height;
		var channelSize = checked(width * height);
		// ImageNet uses a 256-pixel short side and 224-pixel center crop; EfficientDet uses top-left placement and mean-color padding.
		var scale = useCenterCrop
			? Math.Max((double)width / sourceWidth, (double)height / sourceHeight) / 0.875
			: Math.Min((double)width / sourceWidth, (double)height / sourceHeight);
		var resizedWidth = Math.Max(1, useCenterCrop ? (int)Math.Round(sourceWidth * scale) : (int)(sourceWidth * scale));
		var resizedHeight = Math.Max(1, useCenterCrop ? (int)Math.Round(sourceHeight * scale) : (int)(sourceHeight * scale));
		var offsetX = useCenterCrop ? (resizedWidth - width) / 2 : 0;
		var offsetY = useCenterCrop ? (resizedHeight - height) / 2 : 0;
		if (!useCenterCrop)
		{
			pixels[..channelSize].Fill((124 / 255f - 0.485f) / 0.229f);
			pixels.Slice(channelSize, channelSize).Fill((116 / 255f - 0.456f) / 0.224f);
			pixels.Slice(2 * channelSize, channelSize).Fill((104 / 255f - 0.406f) / 0.225f);
		}

		for (var y = 0; y < (useCenterCrop ? height : resizedHeight); y++)
		{
			token.ThrowIfCancellationRequested();
			var sourceY = Math.Clamp((y + offsetY + 0.5) * sourceHeight / resizedHeight - 0.5, 0, sourceHeight - 1);
			var y0 = (int)sourceY;
			var y1 = Math.Min(y0 + 1, sourceHeight - 1);
			for (var x = 0; x < (useCenterCrop ? width : resizedWidth); x++)
			{
				var sourceX = Math.Clamp((x + offsetX + 0.5) * sourceWidth / resizedWidth - 0.5, 0, sourceWidth - 1);
				var x0 = (int)sourceX;
				var x1 = Math.Min(x0 + 1, sourceWidth - 1);
				var topLeft = GetPixelOffset(frame, rotation, x0, y0);
				var topRight = GetPixelOffset(frame, rotation, x1, y0);
				var bottomLeft = GetPixelOffset(frame, rotation, x0, y1);
				var bottomRight = GetPixelOffset(frame, rotation, x1, y1);
				var dx = (float)(sourceX - x0);
				var dy = (float)(sourceY - y0);
				var index = y * width + x;
				pixels[index] = (Interpolate(frame.Pixels, topLeft, topRight, bottomLeft, bottomRight, 2, dx, dy) - 0.485f) / 0.229f;
				pixels[channelSize + index] = (Interpolate(frame.Pixels, topLeft, topRight, bottomLeft, bottomRight, 1, dx, dy) - 0.456f) / 0.224f;
				pixels[2 * channelSize + index] = (Interpolate(frame.Pixels, topLeft, topRight, bottomLeft, bottomRight, 0, dx, dy) - 0.406f) / 0.225f;
			}
		}
	}

	static int GetPixelOffset(CameraFrame frame, int rotation, int x, int y)
	{
		var (sourceX, sourceY) = rotation switch
		{
			90 => (y, frame.Height - 1 - x),
			180 => (frame.Width - 1 - x, frame.Height - 1 - y),
			270 => (frame.Width - 1 - y, x),
			_ => (x, y)
		};
		return sourceY * frame.RowStride + sourceX * 4;
	}

	static float Interpolate(ReadOnlySpan<byte> pixels, int topLeft, int topRight, int bottomLeft, int bottomRight, int channel, float x, float y)
	{
		var top = pixels[topLeft + channel] * (1 - x) + pixels[topRight + channel] * x;
		var bottom = pixels[bottomLeft + channel] * (1 - x) + pixels[bottomRight + channel] * x;
		return (top * (1 - y) + bottom * y) / 255f;
	}
}