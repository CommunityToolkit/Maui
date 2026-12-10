using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

static class CameraFrameModelInput
{
	public static void FillNormalizedRgb(CameraFrame frame, Span<float> pixels, int width, int height,
		out int sourceWidth, out int sourceHeight, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		(sourceWidth, sourceHeight) = GetUprightSize(frame);
		var rotation = (int)frame.Rotation;
		var channelSize = checked(width * height);
		var scale = Math.Min((double)width / sourceWidth, (double)height / sourceHeight);
		var resizedWidth = Math.Max(1, (int)(sourceWidth * scale));
		var resizedHeight = Math.Max(1, (int)(sourceHeight * scale));
		pixels[..channelSize].Fill((124 / 255f - 0.485f) / 0.229f);
		pixels.Slice(channelSize, channelSize).Fill((116 / 255f - 0.456f) / 0.224f);
		pixels.Slice(2 * channelSize, channelSize).Fill((104 / 255f - 0.406f) / 0.225f);

		for (var y = 0; y < resizedHeight; y++)
		{
			token.ThrowIfCancellationRequested();
			var sourceY = Math.Clamp((y + 0.5) * sourceHeight / resizedHeight - 0.5, 0, sourceHeight - 1);
			var y0 = (int)sourceY;
			var y1 = Math.Min(y0 + 1, sourceHeight - 1);
			for (var x = 0; x < resizedWidth; x++)
			{
				var sourceX = Math.Clamp((x + 0.5) * sourceWidth / resizedWidth - 0.5, 0, sourceWidth - 1);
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

	public static void FillClothingRgb(CameraFrame frame, Span<float> pixels,
		out int sourceWidth, out int sourceHeight, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		(sourceWidth, sourceHeight) = GetUprightSize(frame);
		var crop = GetClothingCropBounds(sourceWidth, sourceHeight);
		var contextSide = Math.Min(Math.Min(sourceWidth, sourceHeight), Math.Max((int)crop.Width * 2, (int)crop.Width + 20));
		var context = GetCenteredSquare(sourceWidth, sourceHeight, contextSide);

		// The model was trained on a 112-pixel garment crop pasted into 224-pixel context, not a resized photograph.
		FillAreaResizedRgb(frame, pixels, context, 224, 0, token);
		FillAreaResizedRgb(frame, pixels, crop, 112, 56, token);
	}

	public static Rect GetClothingCropBounds(int width, int height) =>
		GetCenteredSquare(width, height, Math.Max(1, Math.Min(width, height) / 4 * 2));

	static (int Width, int Height) GetUprightSize(CameraFrame frame)
	{
		if (frame.Format != CameraFrameFormat.Bgra8888)
		{
			throw new NotSupportedException("Model inference requires BGRA camera frames.");
		}

		return frame.Rotation is CameraFrameRotation.Clockwise90Degrees or CameraFrameRotation.Clockwise270Degrees
			? (frame.Height, frame.Width)
			: (frame.Width, frame.Height);
	}

	static Rect GetCenteredSquare(int width, int height, int side) =>
		new(width / 2 - side / 2, height / 2 - side / 2, side, side);

	static void FillAreaResizedRgb(CameraFrame frame, Span<float> pixels, Rect crop, int size, int offset, CancellationToken token)
	{
		const int channelSize = 224 * 224;
		var scale = crop.Width / size;
		for (var y = 0; y < size; y++)
		{
			token.ThrowIfCancellationRequested();
			var top = crop.Y + y * scale;
			var bottom = Math.Min(crop.Bottom, crop.Y + (y + 1) * scale);
			for (var x = 0; x < size; x++)
			{
				var left = crop.X + x * scale;
				var right = Math.Min(crop.Right, crop.X + (x + 1) * scale);
				var red = 0d;
				var green = 0d;
				var blue = 0d;
				for (var sourceY = (int)top; sourceY < Math.Ceiling(bottom); sourceY++)
				{
					var rowWeight = Math.Min(bottom, sourceY + 1) - Math.Max(top, sourceY);
					for (var sourceX = (int)left; sourceX < Math.Ceiling(right); sourceX++)
					{
						var weight = rowWeight * (Math.Min(right, sourceX + 1) - Math.Max(left, sourceX));
						var pixelOffset = GetPixelOffset(frame, (int)frame.Rotation, sourceX, sourceY);
						red += frame.Pixels[pixelOffset + 2] * weight;
						green += frame.Pixels[pixelOffset + 1] * weight;
						blue += frame.Pixels[pixelOffset] * weight;
					}
				}

				var area = (right - left) * (bottom - top) * 255;
				var index = (y + offset) * 224 + x + offset;
				pixels[index] = ((float)(red / area) - 0.485f) / 0.229f;
				pixels[channelSize + index] = ((float)(green / area) - 0.456f) / 0.224f;
				pixels[2 * channelSize + index] = ((float)(blue / area) - 0.406f) / 0.225f;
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