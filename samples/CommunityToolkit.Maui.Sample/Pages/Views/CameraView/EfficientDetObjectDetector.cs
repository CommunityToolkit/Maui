using System.Buffers.Binary;
using System.Globalization;
using Microsoft.ML.OnnxRuntime;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

sealed record ObjectDetectionResult(string Label, float Confidence, RectF Bounds);

// This sample uses decoded EfficientDet exports: RGB NCHW input and [1, N, 6] boxes/scores/COCO IDs output, including NMS.
sealed partial class EfficientDetObjectDetector : IDisposable
{
	readonly InferenceSession session;
	readonly Dictionary<int, string> labels = [];
	readonly int width;
	readonly int height;

	public EfficientDetObjectDetector(byte[] model, string labelText)
	{
		foreach (var line in labelText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			var parts = line.Split('\t', 2, StringSplitOptions.TrimEntries);
			if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[1])
				|| !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var categoryId)
				|| !labels.TryAdd(categoryId, parts[1]))
			{
				throw new InvalidDataException("Expected unique COCO category IDs followed by a tab and their labels.");
			}
		}

		using var options = new SessionOptions { IntraOpNumThreads = 2 };
		session = new InferenceSession(model, options);
		try
		{
			if (session.InputNames.Count != 1 || session.OutputNames.Count != 1)
			{
				throw new InvalidDataException("Expected one EfficientDet input and one decoded detections output.");
			}

			var input = session.InputMetadata[session.InputNames[0]];
			var output = session.OutputMetadata[session.OutputNames[0]];
			if (labels.Count == 0 || input.ElementType != typeof(float) || input.Dimensions.Length != 4
				|| input.Dimensions[0] != 1 || input.Dimensions[1] != 3 || input.Dimensions[2] <= 0 || input.Dimensions[3] <= 0
				|| output.ElementType != typeof(float) || output.Dimensions.Length != 3
				|| output.Dimensions[0] != 1 || output.Dimensions[2] != 6)
			{
				throw new InvalidDataException("Expected float32 RGB [1, 3, height, width] input and decoded [1, N, 6] detections.");
			}

			height = input.Dimensions[2];
			width = input.Dimensions[3];
		}
		catch
		{
			session.Dispose();
			throw;
		}
	}

	public double SourceImageAspectRatio { get; private set; } = 1;

	public void Dispose() => session.Dispose();

	// The page awaits each inference before capturing again or disposing the detector.
	public IReadOnlyList<ObjectDetectionResult> Detect(byte[] bitmap, CancellationToken token = default)
	{
		token.ThrowIfCancellationRequested();
		var pixels = GetInputPixels(bitmap, out var sourceWidth, out var sourceHeight, token);
		using var input = OrtValue.CreateTensorValueFromMemory(pixels, [1, 3, height, width]);
		using var options = new RunOptions();
		using var outputs = session.Run(options, new Dictionary<string, OrtValue> { [session.InputNames[0]] = input }, session.OutputNames);
		token.ThrowIfCancellationRequested();

		var detections = outputs[0].GetTensorDataAsSpan<float>();
		if (detections.Length % 6 != 0)
		{
			throw new InvalidDataException("Expected rows of [left, top, right, bottom, score, category ID].");
		}

		var scale = Math.Min((double)width / sourceWidth, (double)height / sourceHeight);
		var results = new List<ObjectDetectionResult>();
		for (var offset = 0; offset < detections.Length; offset += 6)
		{
			var row = detections.Slice(offset, 6);
			foreach (var value in row)
			{
				if (!float.IsFinite(value))
				{
					throw new InvalidDataException("The detector returned a non-finite value.");
				}
			}

			if (row[4] < 0 || row[4] > 1)
			{
				throw new InvalidDataException("The detector returned an invalid confidence score.");
			}

			if (row[4] < 0.35f)
			{
				continue;
			}

			var categoryId = (int)row[5];
			if (row[5] != categoryId || !labels.TryGetValue(categoryId, out var label))
			{
				throw new InvalidDataException("The detector returned an unknown COCO category ID.");
			}

			var left = (float)Math.Clamp(row[0] / scale / sourceWidth, 0, 1);
			var top = (float)Math.Clamp(row[1] / scale / sourceHeight, 0, 1);
			var right = (float)Math.Clamp(row[2] / scale / sourceWidth, 0, 1);
			var bottom = (float)Math.Clamp(row[3] / scale / sourceHeight, 0, 1);
			if (right > left && bottom > top)
			{
				results.Add(new(label, row[4], new RectF(left, top, right - left, bottom - top)));
			}
		}

		SourceImageAspectRatio = (double)sourceWidth / sourceHeight;
		return results;
	}

	static int GetChannelOffset(uint mask) => mask switch
	{
		0x000000FF => 0,
		0x0000FF00 => 1,
		0x00FF0000 => 2,
		0xFF000000 => 3,
		_ => throw new NotSupportedException("Expected byte-aligned 8-bit BMP color channels.")
	};

	static float Interpolate(byte[] bitmap, int topLeft, int topRight, int bottomLeft, int bottomRight, int channel, float x, float y)
	{
		var top = bitmap[topLeft + channel] * (1 - x) + bitmap[topRight + channel] * x;
		var bottom = bitmap[bottomLeft + channel] * (1 - x) + bitmap[bottomRight + channel] * x;
		return (top * (1 - y) + bottom * y) / 255f;
	}

	float[] GetInputPixels(byte[] bitmap, out int sourceWidth, out int sourceHeight, CancellationToken token)
	{
		var header = bitmap.AsSpan();
		if (header.Length < 54 || header[0] != 'B' || header[1] != 'M')
		{
			throw new InvalidDataException("Expected a BMP image.");
		}

		var pixelOffset = BinaryPrimitives.ReadInt32LittleEndian(header[10..]);
		var headerSize = BinaryPrimitives.ReadInt32LittleEndian(header[14..]);
		sourceWidth = BinaryPrimitives.ReadInt32LittleEndian(header[18..]);
		var signedHeight = BinaryPrimitives.ReadInt32LittleEndian(header[22..]);
		var compression = BinaryPrimitives.ReadInt32LittleEndian(header[30..]);
		if (headerSize < 40 || headerSize > bitmap.Length - 14 || pixelOffset < 14L + headerSize
			|| sourceWidth <= 0 || signedHeight is 0 or int.MinValue
			|| BinaryPrimitives.ReadUInt16LittleEndian(header[26..]) != 1)
		{
			throw new InvalidDataException("The BMP header is invalid.");
		}

		if (BinaryPrimitives.ReadUInt16LittleEndian(header[28..]) != 32 || compression is not (0 or 3))
		{
			throw new NotSupportedException("Only uncompressed 32-bit RGB or bitfield BMP images are supported.");
		}

		sourceHeight = Math.Abs(signedHeight);
		if (pixelOffset > bitmap.Length || (long)sourceWidth * sourceHeight > (bitmap.Length - pixelOffset) / 4)
		{
			throw new InvalidDataException("The BMP pixel buffer is incomplete.");
		}

		var red = 2;
		var green = 1;
		var blue = 0;
		if (compression == 3)
		{
			if (pixelOffset < 66)
			{
				throw new InvalidDataException("The BMP color masks are missing.");
			}

			// Bitfield masks, not the platform or alpha byte, distinguish RGBA, BGRA and ABGR.
			red = GetChannelOffset(BinaryPrimitives.ReadUInt32LittleEndian(header[54..]));
			green = GetChannelOffset(BinaryPrimitives.ReadUInt32LittleEndian(header[58..]));
			blue = GetChannelOffset(BinaryPrimitives.ReadUInt32LittleEndian(header[62..]));
			if (red == green || red == blue || green == blue)
			{
				throw new InvalidDataException("The BMP color masks overlap.");
			}
		}

		var channelSize = checked(width * height);
		var pixels = new float[checked(3 * channelSize)];
		// EfficientDet expects top-left alignment and mean-color padding, not a center crop.
		pixels.AsSpan(0, channelSize).Fill((124 / 255f - 0.485f) / 0.229f);
		pixels.AsSpan(channelSize, channelSize).Fill((116 / 255f - 0.456f) / 0.224f);
		pixels.AsSpan(2 * channelSize, channelSize).Fill((104 / 255f - 0.406f) / 0.225f);
		var scale = Math.Min((double)width / sourceWidth, (double)height / sourceHeight);
		var resizedWidth = Math.Max(1, (int)(sourceWidth * scale));
		var resizedHeight = Math.Max(1, (int)(sourceHeight * scale));
		var stride = checked(sourceWidth * 4);
		for (var y = 0; y < resizedHeight; y++)
		{
			token.ThrowIfCancellationRequested();
			var sourceY = Math.Clamp((y + 0.5) * sourceHeight / resizedHeight - 0.5, 0, sourceHeight - 1);
			var y0 = (int)sourceY;
			var y1 = Math.Min(y0 + 1, sourceHeight - 1);
			var topRow = pixelOffset + (signedHeight < 0 ? y0 : sourceHeight - 1 - y0) * stride;
			var bottomRow = pixelOffset + (signedHeight < 0 ? y1 : sourceHeight - 1 - y1) * stride;
			for (var x = 0; x < resizedWidth; x++)
			{
				var sourceX = Math.Clamp((x + 0.5) * sourceWidth / resizedWidth - 0.5, 0, sourceWidth - 1);
				var x0 = (int)sourceX * 4;
				var x1 = Math.Min((int)sourceX + 1, sourceWidth - 1) * 4;
				var dx = (float)(sourceX - (int)sourceX);
				var dy = (float)(sourceY - y0);
				var index = y * width + x;
				pixels[index] = (Interpolate(bitmap, topRow + x0, topRow + x1, bottomRow + x0, bottomRow + x1, red, dx, dy) - 0.485f) / 0.229f;
				pixels[channelSize + index] = (Interpolate(bitmap, topRow + x0, topRow + x1, bottomRow + x0, bottomRow + x1, green, dx, dy) - 0.456f) / 0.224f;
				pixels[2 * channelSize + index] = (Interpolate(bitmap, topRow + x0, topRow + x1, bottomRow + x0, bottomRow + x1, blue, dx, dy) - 0.406f) / 0.225f;
			}
		}

		return pixels;
	}
}
