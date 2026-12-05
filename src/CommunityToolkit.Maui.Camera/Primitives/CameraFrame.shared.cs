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

	/// <summary>Gets the borrowed pixel bytes in row-major order.</summary>
	/// <remarks>Rows can include padding. The span ends at the last pixel of the final row.
	/// Use <see cref="GetRow"/> to read pixels without padding and copy them to retain them after the callback.</remarks>
	public ReadOnlySpan<byte> Pixels { get; }

	/// <summary>Gets the layout of the pixel bytes.</summary>
	public CameraFrameFormat Format { get; }

	/// <summary>Gets the byte distance between the start of consecutive rows.</summary>
	public int RowStride { get; }

	/// <summary>Gets the frame width in pixels.</summary>
	public int Width { get; }

	/// <summary>Gets the frame height in pixels.</summary>
	public int Height { get; }

	/// <summary>Gets the clockwise rotation to the target orientation in degrees, or <see langword="null"/> when the platform does not report it.</summary>
	public int? RotationDegrees { get; }

	/// <summary>Gets the monotonic time at which the toolkit received the frame, in <see cref="System.Diagnostics.Stopwatch"/> ticks.</summary>
	public long Timestamp { get; }

	/// <summary>Gets the pixel bytes of a row without any padding.</summary>
	/// <remarks>Custom converters can read each row and write directly into reusable destination storage.</remarks>
	/// <param name="row">The zero-based row index.</param>
	/// <returns>The borrowed pixel bytes for the row, valid during the frame callback.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is outside the frame.</exception>
	public ReadOnlySpan<byte> GetRow(int row)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Height);
		return Pixels.Slice(row * RowStride, Width * GetBytesPerPixel(Format));
	}

	/// <summary>Copies or converts the frame into tightly packed rows in the provided storage.</summary>
	/// <remarks>Gray8 to BGRA replicates luminance across the color channels and sets alpha to 255.</remarks>
	/// <param name="destination">Storage for at least <see cref="Width"/> × <see cref="Height"/> pixels in the destination format.
	/// Any bytes beyond the packed image are left untouched.</param>
	/// <param name="format">The destination format, either <see cref="CameraFrameFormat.Gray8"/> or <see cref="CameraFrameFormat.Bgra8888"/>.</param>
	/// <exception cref="ArgumentException">The destination overlaps the source.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The format is unsupported or the destination is too short.</exception>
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
