using CommunityToolkit.Maui.Core;
using Microsoft.ML.OnnxRuntime;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

sealed record ImageClassificationResult(string Label, float Probability);

sealed partial class ImageNetImageClassifier : IDisposable
{
	readonly InferenceSession session;
	readonly string[] labels;
	readonly float[] pixels = new float[3 * 224 * 224];

	public ImageNetImageClassifier(byte[] model, string labelText)
	{
		labels = labelText.TrimEnd('\r', '\n').Split('\n', StringSplitOptions.TrimEntries);
		if (labels.Any(string.IsNullOrWhiteSpace))
		{
			throw new InvalidDataException("Expected ImageNet labels with no blank entries in model output order.");
		}

		using var options = new SessionOptions { IntraOpNumThreads = 2 };
		session = new InferenceSession(model, options);
		try
		{
			if (session.InputNames.Count != 1 || session.OutputNames.Count != 1)
			{
				throw new InvalidDataException("Expected one image input and one classification output.");
			}

			var input = session.InputMetadata[session.InputNames[0]];
			var output = session.OutputMetadata[session.OutputNames[0]];
			if (input.ElementType != typeof(float) || !input.Dimensions.SequenceEqual([1, 3, 224, 224])
				|| output.ElementType != typeof(float) || !output.Dimensions.SequenceEqual([1, labels.Length]))
			{
				throw new InvalidDataException("Expected float32 RGB [1, 3, 224, 224] input and logits [1, label count] output.");
			}
		}
		catch
		{
			session.Dispose();
			throw;
		}
	}

	public void Dispose() => session.Dispose();

	// The scenario serializes callbacks and drains them before disposing the classifier.
	public ImageClassificationResult Classify(CameraFrame frame, CancellationToken token = default)
	{
		CameraFrameModelInput.FillImageNetRgb(frame, pixels, token);
		using var input = OrtValue.CreateTensorValueFromMemory(pixels, [1, 3, 224, 224]);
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

		return new ImageClassificationResult(labels[bestIndex], (float)(1d / exponentialSum));
	}
}