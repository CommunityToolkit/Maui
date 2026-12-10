using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.Pages.Views;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

public partial class ObjectDetectionViewModel : BaseViewModel
{
	ObjectDetector? detector;

	[ObservableProperty]
	public partial List<CameraInfo> Cameras { get; set; } = [];

	[ObservableProperty]
	public partial bool IsCameraPickerEnabled { get; set; }

	[ObservableProperty]
	public partial string StatusText { get; set; } = "Starting camera...";

	internal IReadOnlyList<ObjectDetectionResult> Detections { get; private set; } = [];

	internal double ImageAspectRatio { get; private set; } = 1;

	internal async Task LoadModelAsync(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		StatusText = "On-device ONNX inference...";
		detector = await Task.Run(async () =>
		{
			using var model = await FileSystem.OpenAppPackageFileAsync("efficientdet-d0.onnx");
			using var labels = await FileSystem.OpenAppPackageFileAsync("coco-labels.txt");
			return new ObjectDetector(model, labels);
		}, token);
		token.ThrowIfCancellationRequested();
	}

	internal FrameAnalysis AnalyzeFrame(CameraFrame frame, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		var model = detector ?? throw new InvalidOperationException("The object detection model has not been loaded.");
		var stopwatch = Stopwatch.StartNew();
		var detections = model.Detect(frame, token);
		var aspectRatio = model.SourceImageAspectRatio;
		stopwatch.Stop();
		return new FrameAnalysis(detections, aspectRatio, stopwatch.Elapsed);
	}

	internal void ApplyAnalysis(FrameAnalysis analysis)
	{
		Detections = analysis.Detections;
		ImageAspectRatio = analysis.ImageAspectRatio;
		StatusText = $"{Detections.Count} objects / {analysis.InferenceTime.TotalMilliseconds:F0} ms inference";
	}

	internal void ClearResults() => Detections = [];

	// The page drains its frame callbacks before releasing the detector.
	internal void UnloadModel()
	{
		detector?.Dispose();
		detector = null;
	}

	internal sealed record FrameAnalysis(IReadOnlyList<ObjectDetectionResult> Detections, double ImageAspectRatio, TimeSpan InferenceTime);
}