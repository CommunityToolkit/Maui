using System.Globalization;
using CommunityToolkit.Maui.Core;
using Microsoft.ML.OnnxRuntime;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

sealed record ObjectDetectionResult(string Label, float Confidence, RectF Bounds);

// This sample uses decoded EfficientDet exports: RGB NCHW input and [1, N, 6] boxes/scores/COCO IDs output, including NMS.
sealed partial class ObjectDetector : IDisposable
{
	readonly InferenceSession session;
	readonly Dictionary<int, string> labels = [];
	readonly int width;
	readonly int height;
	readonly float[] pixels;

	/// <summary>Loads a decoded EfficientDet model and its labels, leaving both streams open.</summary>
	/// <param name="modelStream">The model, read from the stream's current position.</param>
	/// <param name="labelStream">UTF-8 lines containing a COCO category ID, a tab, and its label.</param>
	public ObjectDetector(Stream modelStream, Stream labelStream)
	{
		ArgumentNullException.ThrowIfNull(modelStream);
		ArgumentNullException.ThrowIfNull(labelStream);
		if (!modelStream.CanRead)
		{
			throw new ArgumentException("The model stream must be readable.", nameof(modelStream));
		}

		if (!labelStream.CanRead)
		{
			throw new ArgumentException("The label stream must be readable.", nameof(labelStream));
		}

		using var reader = new StreamReader(labelStream, leaveOpen: true);
		var labelText = reader.ReadToEnd();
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

		using var modelBuffer = new MemoryStream();
		modelStream.CopyTo(modelBuffer);
		using var options = new SessionOptions { IntraOpNumThreads = 2 };
		session = new InferenceSession(modelBuffer.ToArray(), options);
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
			pixels = new float[checked(3 * width * height)];
		}
		catch
		{
			session.Dispose();
			throw;
		}
	}

	public double SourceImageAspectRatio { get; private set; } = 1;

	public void Dispose() => session.Dispose();

	// The toolkit serializes callbacks; the sample drains them before disposing the detector.
	public IReadOnlyList<ObjectDetectionResult> Detect(CameraFrame frame, CancellationToken token = default)
	{
		token.ThrowIfCancellationRequested();
		CameraFrameModelInput.FillNormalizedRgb(frame, pixels, width, height, out var sourceWidth, out var sourceHeight, token);
		using var input = OrtValue.CreateTensorValueFromMemory(pixels, [1, 3, height, width]);
		using var options = new RunOptions();
		using var cancellation = token.Register(() => options.Terminate = true);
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
}