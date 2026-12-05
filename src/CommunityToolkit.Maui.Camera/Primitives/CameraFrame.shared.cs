namespace CommunityToolkit.Maui.Core;

/// <summary>A borrowed camera frame, valid for the duration of the frame processing callback.</summary>
public readonly ref struct CameraFrame
{
	internal CameraFrame(ReadOnlySpan<byte> pixels, int width, int height, int? rotationDegrees, long timestamp, CameraFrameFormat format, int rowStride)
	{
		Pixels = pixels;
		Width = width;
		Height = height;
		RotationDegrees = rotationDegrees;
		Timestamp = timestamp;
		Format = format;
		RowStride = rowStride;
	}

	/// <summary>Gets the pixels in row-major order. Rows may include padding.</summary>
	/// <remarks>Use <see cref="GetRow"/> to read only pixel bytes. Copy the pixels to retain them after the callback.</remarks>
	public ReadOnlySpan<byte> Pixels { get; }

	/// <summary>Gets the layout of the pixel bytes.</summary>
	public CameraFrameFormat Format { get; }

	/// <summary>Gets the byte distance between the start of consecutive rows.</summary>
	public int RowStride { get; }

	/// <summary>Gets the frame width in pixels.</summary>
	public int Width { get; }

	/// <summary>Gets the frame height in pixels.</summary>
	public int Height { get; }

	/// <summary>Gets the clockwise rotation to the target orientation in degrees, when provided by the platform.</summary>
	public int? RotationDegrees { get; }

	/// <summary>Gets the monotonic time at which the toolkit received the frame, in <see cref="System.Diagnostics.Stopwatch"/> ticks.</summary>
	public long Timestamp { get; }

	/// <summary>Gets the pixel bytes of a row without any padding.</summary>
	/// <remarks>Custom converters can read each row and write directly into reusable destination storage.</remarks>
	/// <param name="row">The zero-based row index.</param>
	/// <returns>The borrowed pixel bytes for the row.</returns>
	public ReadOnlySpan<byte> GetRow(int row)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Height);
		return Pixels.Slice(row * RowStride, Width * GetBytesPerPixel(Format));
	}

	/// <summary>Copies or converts the frame into tightly packed rows in the provided storage.</summary>
	/// <remarks>Gray8 to BGRA replicates luminance across the color channels and sets alpha to 255.</remarks>
	/// <param name="destination">The destination span, which must not overlap the source.</param>
	/// <param name="format">The destination pixel format.</param>
	public void CopyPixelsTo(Span<byte> destination, CameraFrameFormat format)
	{
		var destinationRowBytes = checked(Width * GetBytesPerPixel(format));
		destination = destination[..checked(destinationRowBytes * Height)];
		if (Pixels.Overlaps(destination))
		{
			throw new ArgumentException("Source and destination pixels must not overlap.", nameof(destination));
		}

		if (format == Format && RowStride == destinationRowBytes)
		{
			Pixels.CopyTo(destination);
			return;
		}

		for (var row = 0; row < Height; row++)
		{
			var source = GetRow(row);
			var target = destination.Slice(row * destinationRowBytes, destinationRowBytes);
			if (format == Format)
			{
				source.CopyTo(target);
			}
			else if (format is CameraFrameFormat.Gray8)
			{
				for (var x = 0; x < Width; x++)
				{
					var offset = x * 4;
					target[x] = (byte)((29 * source[offset] + 150 * source[offset + 1] + 77 * source[offset + 2]) >> 8);
				}
			}
			else
			{
				for (var x = 0; x < Width; x++)
				{
					var offset = x * 4;
					target[offset] = source[x];
					target[offset + 1] = source[x];
					target[offset + 2] = source[x];
					target[offset + 3] = 255;
				}
			}
		}
	}

	internal static int GetBytesPerPixel(CameraFrameFormat format) => format switch
	{
		CameraFrameFormat.Gray8 => 1,
		CameraFrameFormat.Bgra8888 => 4,
		_ => throw new ArgumentOutOfRangeException(nameof(format))
	};
}
