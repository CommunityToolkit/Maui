namespace CommunityToolkit.Maui.Core;

/// <summary>
/// One preview frame from the camera: its pixels, size, pixel layout, rotation and capture time.
/// <see cref="FrameAnalysisCameraScenario.AnalyzeFrame"/> receives one for each analyzed frame.
/// </summary>
/// <remarks>
/// <para>The pixels are borrowed from the camera, which is why this is a <c>ref struct</c>: it can't be stored in a field, captured in a lambda or
/// used after an <c>await</c>. It is valid only during the <see cref="FrameAnalysisCameraScenario.AnalyzeFrame"/> call.
/// Copy what you need to keep with <see cref="CopyPixelsTo"/> or <see cref="GetRow"/>.</para>
/// <para>The toolkit doesn't rotate or mirror the pixels. <see cref="Rotation"/> says how to turn them upright.
/// On Android, iOS and Mac Catalyst a front camera's preview is mirrored, like a mirror; its frames never are.</para>
/// <para>To unit-test an analyzer, create a frame with the constructor and pass it to <see cref="FrameAnalysisCameraScenario.AnalyzeFrame"/>.</para>
/// </remarks>
public readonly ref struct CameraFrame
{
	readonly CameraFrameRotation rotation;

	/// <summary>Creates a frame over pixels you provide, for example to unit-test a <see cref="FrameAnalysisCameraScenario"/>.</summary>
	/// <param name="pixels">The pixel bytes, row after row from the top. Each row starts <paramref name="rowStride"/> bytes after the previous one.
	/// The last row needs no padding, so the minimum length is (<paramref name="height"/> - 1) × <paramref name="rowStride"/> + <paramref name="width"/> × bytes per pixel.
	/// A longer span, such as a pooled buffer, is fine: the frame uses only that many bytes from its start.</param>
	/// <param name="width">The width in pixels. Must be greater than 0.</param>
	/// <param name="height">The height in pixels. Must be greater than 0.</param>
	/// <param name="format">How each pixel is stored: <see cref="CameraFrameFormat.Gray8"/> (1 byte) or <see cref="CameraFrameFormat.Bgra8888"/> (4 bytes).</param>
	/// <param name="rowStride">The number of bytes from the start of one row to the start of the next: at least <paramref name="width"/> × bytes per pixel.
	/// Cameras often add padding at the end of each row.</param>
	/// <remarks>Set <see cref="Rotation"/> and <see cref="Timestamp"/> with an object initializer:
	/// <c>new CameraFrame(pixels, 640, 480, CameraFrameFormat.Gray8, 640) { Rotation = CameraFrameRotation.Clockwise90Degrees }</c>.</remarks>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is not greater than 0;
	/// <paramref name="format"/> is not <see cref="CameraFrameFormat.Gray8"/> or <see cref="CameraFrameFormat.Bgra8888"/>;
	/// <paramref name="rowStride"/> is less than <paramref name="width"/> × bytes per pixel; or <paramref name="pixels"/> is shorter than the minimum length.</exception>
	public CameraFrame(ReadOnlySpan<byte> pixels, int width, int height, CameraFrameFormat format, int rowStride)
	{
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(width, 0);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(height, 0);

		var rowBytes = (long)width * GetBytesPerPixel(format);
		ArgumentOutOfRangeException.ThrowIfLessThan((long)rowStride, rowBytes, nameof(rowStride));

		var minimumLength = (height - 1L) * rowStride + rowBytes;
		if (pixels.Length < minimumLength)
		{
			throw new ArgumentOutOfRangeException(nameof(pixels), pixels.Length, $"The pixels must have at least {minimumLength} bytes for this width, height, format and row stride.");
		}

		Pixels = pixels[..(int)minimumLength];
		Width = width;
		Height = height;
		Format = format;
		RowStride = rowStride;
	}

	/// <summary>Gets the frame's pixel bytes, row after row from the top, as the camera delivered them.</summary>
	/// <remarks>Each row starts <see cref="RowStride"/> bytes after the previous one and can end with padding bytes that are not pixels,
	/// so <c>Pixels.ToArray()</c> keeps the padding. The span ends at the last pixel of the final row. Read one row without padding with <see cref="GetRow"/>, or copy all rows without it with
	/// <see cref="CopyPixelsTo"/>. The bytes are borrowed and valid only during the <see cref="FrameAnalysisCameraScenario.AnalyzeFrame"/> call.</remarks>
	public ReadOnlySpan<byte> Pixels { get; }

	/// <summary>Gets how each pixel is stored in <see cref="Pixels"/>.</summary>
	/// <remarks>A frame has the <see cref="FrameAnalysisCameraScenario.FrameFormat"/> that the scenario had when its current session started,
	/// so it can differ from the property's current value after a change in the middle of a session. Read this property, not
	/// <see cref="FrameAnalysisCameraScenario.FrameFormat"/>, before you read <see cref="Pixels"/>.</remarks>
	public CameraFrameFormat Format { get; }

	/// <summary>Gets the number of bytes from the start of one row of <see cref="Pixels"/> to the start of the next.</summary>
	/// <remarks>It is at least <see cref="Width"/> × bytes per pixel (1 for <see cref="CameraFrameFormat.Gray8"/>, 4 for <see cref="CameraFrameFormat.Bgra8888"/>).
	/// Any bytes beyond that in a row are padding.</remarks>
	public int RowStride { get; }

	/// <summary>Gets the frame's width in pixels, as stored in <see cref="Pixels"/> (before <see cref="Rotation"/> is applied).</summary>
	public int Width { get; }

	/// <summary>Gets the frame's height in pixels, as stored in <see cref="Pixels"/> (before <see cref="Rotation"/> is applied).</summary>
	public int Height { get; }

	/// <summary>
	/// Gets how far to rotate the frame clockwise to see the scene upright, the way the user holds the device.
	/// Cast it to <see cref="int"/> to get the angle in degrees: 0, 90, 180 or 270.
	/// </summary>
	/// <remarks>
	/// <para>The toolkit doesn't rotate the pixels, because rotating every frame costs time. Most analysis libraries take the rotation as a parameter
	/// instead, such as ML Kit's <c>InputImage</c>. Barcode and QR code decoders usually don't need it.</para>
	/// <para>On Android, iOS and Mac Catalyst it follows the device's orientation, like photos do. On Windows the toolkit doesn't follow
	/// device rotation yet and reports <see cref="CameraFrameRotation.None"/>, which matches its preview: it shows frames as the camera delivers them.</para>
	/// <para>A frame you create has <see cref="CameraFrameRotation.None"/> unless you set it.</para>
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">The value set is not one of the named <see cref="CameraFrameRotation"/> values.</exception>
	public CameraFrameRotation Rotation
	{
		get => rotation;
		init => rotation = Enum.IsDefined(value)
			? value
			: throw new ArgumentOutOfRangeException(nameof(value), value, "The rotation must be one of the named CameraFrameRotation values.");
	}

	/// <summary>
	/// Gets when the camera captured the frame, on a steady clock. Subtract two frames' timestamps to get the time between them.
	/// </summary>
	/// <remarks>
	/// <para>Use it within one preview session, for example to measure the frame rate or how fast a tracked object moves. Within a session it never decreases.
	/// It is not the time of day, and values from different sessions or devices can't be compared: each platform counts from its own starting point,
	/// usually when the device started.</para>
	/// <para>The source is the sensor timestamp on Android, the frame's presentation time on iOS and Mac Catalyst, and the frame's system-relative time
	/// on Windows. When a camera doesn't report a capture time, the toolkit uses the time it received each frame, for the whole session.</para>
	/// <para>A frame you create has <see cref="TimeSpan.Zero"/> unless you set it.</para>
	/// </remarks>
	public TimeSpan Timestamp { get; init; }

	/// <summary>Gets one row of pixels without padding.</summary>
	/// <param name="row">The zero-based row index, counted from the top. Must be less than <see cref="Height"/>.</param>
	/// <returns><see cref="Width"/> × bytes-per-pixel bytes, borrowed like <see cref="Pixels"/>.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> is negative, or not less than <see cref="Height"/>.</exception>
	public ReadOnlySpan<byte> GetRow(int row)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Height);
		return Pixels.Slice(row * RowStride, Width * GetBytesPerPixel(Format));
	}

	/// <summary>Copies the pixels into your buffer without row padding, converting them to another layout if you ask for one.</summary>
	/// <param name="destination">At least <see cref="Width"/> × <see cref="Height"/> × bytes per pixel of <paramref name="format"/>.
	/// Bytes beyond that are left unchanged. It must not overlap <see cref="Pixels"/>.</param>
	/// <param name="format">The layout to write. Converting <see cref="CameraFrameFormat.Bgra8888"/> to <see cref="CameraFrameFormat.Gray8"/>
	/// computes each pixel's brightness. Converting <see cref="CameraFrameFormat.Gray8"/> to <see cref="CameraFrameFormat.Bgra8888"/> writes opaque gray pixels.</param>
	/// <remarks>It doesn't allocate. Use it to keep a frame after <see cref="FrameAnalysisCameraScenario.AnalyzeFrame"/> returns,
	/// or to give packed pixels to a decoder.</remarks>
	/// <exception cref="ArgumentException"><paramref name="destination"/> overlaps <see cref="Pixels"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not <see cref="CameraFrameFormat.Gray8"/> or
	/// <see cref="CameraFrameFormat.Bgra8888"/>, or <paramref name="destination"/> is too short.</exception>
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

	internal static CameraFrameRotation ToFrameRotation(int degrees)
	{
		var normalized = ((degrees % 360) + 360) % 360;
		return normalized switch
		{
			< 45 or >= 315 => CameraFrameRotation.None,
			< 135 => CameraFrameRotation.Clockwise90Degrees,
			< 225 => CameraFrameRotation.Clockwise180Degrees,
			_ => CameraFrameRotation.Clockwise270Degrees
		};
	}

	internal static CameraFrameRotation GetFrameRotation(int horizonLevelAngle, int connectionAngle) =>
		ToFrameRotation(horizonLevelAngle - connectionAngle);

	internal static TimeSpan ConvertNanosecondsToTimestamp(long nanoseconds) =>
		TimeSpan.FromTicks(nanoseconds / TimeSpan.NanosecondsPerTick);

	// Int128 keeps the product from overflowing for any realistic uptime
	internal static TimeSpan ConvertMediaTimeToTimestamp(long value, int timescale) =>
		TimeSpan.FromTicks((long)((Int128)value * TimeSpan.TicksPerSecond / timescale));
}