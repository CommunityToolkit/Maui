using Microsoft.ML.OnnxRuntime;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

sealed record ImageClassificationResult(string Label, float Probability);

/// <summary>Classifies prepared float32 RGB NCHW tensors using an ONNX model that returns class logits.</summary>
sealed partial class ImageClassifier : IDisposable
{
	readonly InferenceSession session;
	readonly string[] labels;

	/// <summary>Loads a model and one label per output class, leaving both streams open.</summary>
	/// <param name="modelStream">The model, read from the stream's current position.</param>
	/// <param name="labelStream">UTF-8 labels in model output order, read from the stream's current position.</param>
	public ImageClassifier(Stream modelStream, Stream labelStream)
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
		labels = reader.ReadToEnd().TrimEnd('\r', '\n').Split('\n', StringSplitOptions.TrimEntries);
		if (labels.Any(string.IsNullOrWhiteSpace))
		{
			throw new InvalidDataException("Expected non-empty labels in model output order.");
		}

		using var modelBuffer = new MemoryStream();
		modelStream.CopyTo(modelBuffer);
		using var options = new SessionOptions { IntraOpNumThreads = 2 };
		session = new InferenceSession(modelBuffer.ToArray(), options);
		try
		{
			if (session.InputNames.Count != 1 || session.OutputNames.Count != 1)
			{
				throw new InvalidDataException("Expected one image input and one classification output.");
			}

			var input = session.InputMetadata[session.InputNames[0]];
			var output = session.OutputMetadata[session.OutputNames[0]];
			if (input.ElementType != typeof(float) || input.Dimensions.Length != 4
				|| input.Dimensions[0] is not (-1 or 1) || input.Dimensions[1] != 3
				|| input.Dimensions[2] <= 0 || input.Dimensions[3] <= 0
				|| output.ElementType != typeof(float) || output.Dimensions.Length != 2
				|| output.Dimensions[0] is not (-1 or 1) || output.Dimensions[1] != labels.Length)
			{
				throw new InvalidDataException("Expected float32 RGB [batch, 3, height, width] input with fixed positive spatial dimensions and logits [batch, label count] output.");
			}

			InputHeight = input.Dimensions[2];
			InputWidth = input.Dimensions[3];
		}
		catch
		{
			session.Dispose();
			throw;
		}
	}

	/// <summary>Gets the model's required input width in pixels.</summary>
	public int InputWidth { get; }

	/// <summary>Gets the model's required input height in pixels.</summary>
	public int InputHeight { get; }

	public void Dispose() => session.Dispose();

	/// <summary>Classifies one image, returning softmax probabilities in descending order.</summary>
	/// <param name="pixels">Three contiguous RGB planes, preprocessed as the model requires. Must remain unchanged until this call returns.</param>
	/// <param name="token">Cancels inference.</param>
	/// <returns>One result per label.</returns>
	public ImageClassificationResult[] Classify(float[] pixels, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(pixels);
		token.ThrowIfCancellationRequested();
		if (pixels.Length != checked(3 * InputWidth * InputHeight))
		{
			throw new ArgumentException("The pixel buffer must contain exactly three planes matching the model's input dimensions.", nameof(pixels));
		}

		using var input = OrtValue.CreateTensorValueFromMemory(pixels, [1, 3, InputHeight, InputWidth]);
		using var options = new RunOptions();
		using var cancellation = token.Register(() => options.Terminate = true);
		using var outputs = session.Run(options, new Dictionary<string, OrtValue> { [session.InputNames[0]] = input }, session.OutputNames);
		token.ThrowIfCancellationRequested();

		var scores = outputs[0].GetTensorDataAsSpan<float>();
		if (scores.Length != labels.Length)
		{
			throw new InvalidDataException("The model output does not match the supplied labels.");
		}

		var bestIndex = 0;
		for (var index = 0; index < scores.Length; index++)
		{
			if (!float.IsFinite(scores[index]))
			{
				throw new InvalidDataException("The model returned a non-finite score.");
			}

			if (scores[index] > scores[bestIndex])
			{
				bestIndex = index;
			}
		}

		// Subtracting the maximum keeps softmax stable for large logits.
		var exponentialSum = 0d;
		foreach (var score in scores)
		{
			exponentialSum += Math.Exp((double)score - scores[bestIndex]);
		}

		var results = new ImageClassificationResult[labels.Length];
		for (var index = 0; index < scores.Length; index++)
		{
			results[index] = new ImageClassificationResult(labels[index], (float)(Math.Exp((double)scores[index] - scores[bestIndex]) / exponentialSum));
		}

		Array.Sort(results, static (left, right) => right.Probability.CompareTo(left.Probability));
		return results;
	}
}