using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.Pages.Views;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

public partial class ImageClassificationViewModel : BaseViewModel
{
	ImageClassifier? classifier;
	float[] pixels = [];

	[ObservableProperty]
	public partial List<CameraInfo> Cameras { get; set; } = [];

	[ObservableProperty]
	public partial bool IsCameraPickerEnabled { get; set; }

	[ObservableProperty]
	public partial string StatusText { get; set; } = "Starting camera...";

	[ObservableProperty]
	public partial bool HasPredictions { get; set; }

	[ObservableProperty]
	public partial string PredictionHeading { get; set; } = "Color scores";

	[ObservableProperty]
	public partial ColorPrediction? FirstPrediction { get; set; }

	[ObservableProperty]
	public partial ColorPrediction? SecondPrediction { get; set; }

	[ObservableProperty]
	public partial ColorPrediction? ThirdPrediction { get; set; }

	internal Size SourceImageSize { get; private set; }

	internal async Task LoadModelAsync(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		StatusText = "Loading clothing color model...";
		classifier = await Task.Run(async () =>
		{
			using var model = await FileSystem.OpenAppPackageFileAsync("clothing-color.onnx");
			using var labels = await FileSystem.OpenAppPackageFileAsync("clothing-color-labels.txt");
			return new ImageClassifier(model, labels);
		}, token);
		token.ThrowIfCancellationRequested();
		if (classifier.InputWidth != 224 || classifier.InputHeight != 224)
		{
			throw new InvalidDataException("The clothing color preprocessor requires a 224 x 224 model input.");
		}

		pixels = new float[3 * classifier.InputWidth * classifier.InputHeight];
	}

	internal FrameAnalysis AnalyzeFrame(CameraFrame frame, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		var model = classifier ?? throw new InvalidOperationException("The clothing color model has not been loaded.");
		var stopwatch = Stopwatch.StartNew();
		CameraFrameModelInput.FillClothingRgb(frame, pixels, out var sourceWidth, out var sourceHeight, token);
		var predictions = model.Classify(pixels, token)[..3]
			.Select(static result => new ColorPrediction(result.Label, result.Probability, GetClothingColor(result.Label)))
			.ToArray();
		stopwatch.Stop();
		return new FrameAnalysis(predictions, new Size(sourceWidth, sourceHeight), stopwatch.Elapsed);
	}

	internal void ApplyAnalysis(FrameAnalysis analysis)
	{
		SourceImageSize = analysis.SourceImageSize;
		PredictionHeading = analysis.Predictions[0].Probability < 0.25f ? "Uncertain color scores" : "Color scores";
		FirstPrediction = analysis.Predictions[0];
		SecondPrediction = analysis.Predictions[1];
		ThirdPrediction = analysis.Predictions[2];
		HasPredictions = true;
		StatusText = $"Clothing colors / {analysis.InferenceTime.TotalMilliseconds:F0} ms inference";
	}

	internal void ClearResults() => HasPredictions = false;

	// The page drains its frame callbacks before releasing the model and its input buffer.
	internal void UnloadModel()
	{
		classifier?.Dispose();
		classifier = null;
		pixels = [];
	}

	static Color GetClothingColor(string label) => label switch
	{
		"red" => Colors.Red,
		"orange" => Colors.Orange,
		"yellow" => Colors.Yellow,
		"green" => Colors.Green,
		"blue" => Colors.Blue,
		"violet" => Colors.Violet,
		"purple" => Colors.Purple,
		"white" => Colors.White,
		"gray" => Colors.Gray,
		"black" => Colors.Black,
		"pink" => Colors.Pink,
		"brown" => Colors.Brown,
		"olive" => Colors.Olive,
		_ => throw new InvalidDataException($"Unknown clothing color label '{label}'.")
	};

	public sealed record ColorPrediction(string Label, float Probability, Color Color)
	{
		public string Text => $"{Label}: {Probability:P0}";
	}

	internal sealed record FrameAnalysis(ColorPrediction[] Predictions, Size SourceImageSize, TimeSpan InferenceTime);
}