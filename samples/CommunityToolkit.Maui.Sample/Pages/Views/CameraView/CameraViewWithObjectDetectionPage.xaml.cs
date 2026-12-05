using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class CameraViewWithObjectDetectionPage : BasePage<CameraViewWithObjectDetectionViewModel>
{
	CancellationTokenSource? cancellationSource;
	Exception? cameraError;
	CameraInfo? pendingCamera;
	IReadOnlyList<ObjectDetectionResult> detections = [];
	double imageAspectRatio = 1;

	public CameraViewWithObjectDetectionPage(CameraViewWithObjectDetectionViewModel viewModel) : base(viewModel)
	{
		InitializeComponent();
		CameraPicker.ItemDisplayBinding = BindingBase.Create(static (CameraInfo camera) => camera.Name);
	}

	protected override void OnDisappearing()
	{
		CameraPicker.IsEnabled = false;
		cancellationSource?.Cancel();
		if (Camera.Handler is not null)
		{
			Camera.StopCameraPreview();
		}
		base.OnDisappearing();
	}

	async void OnLoaded(object? sender, EventArgs args) =>
		await RunDetectionAsync(CancellationToken.None);

	void OnUnloaded(object? sender, EventArgs args)
	{
		cancellationSource?.Cancel();
		detections = [];
		DetectionOverlay.Clear();
	}

	void OnCameraSelectedIndexChanged(object? sender, EventArgs args)
	{
		if (CameraPicker.SelectedItem is CameraInfo selectedCamera && !selectedCamera.Equals(Camera.SelectedCamera))
		{
			pendingCamera = selectedCamera;
			CameraPicker.IsEnabled = false;
			detections = [];
			DetectionOverlay.Clear();
			StatusLabel.Text = "Switching camera...";
		}
	}

	void OnCameraErrorOccurred(object? sender, ErrorOccurredEventArgs args)
	{
		Dispatcher.Dispatch(() =>
		{
			cameraError = args.Exception;
			StatusLabel.Text = $"Camera error: {args.Exception.Message}";
			cancellationSource?.Cancel();
		});
	}

	void OnImageAreaSizeChanged(object? sender, EventArgs args) => RenderDetections();

	async Task RunDetectionAsync(CancellationToken token)
	{
		if (cancellationSource is not null)
		{
			return;
		}

		using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
		cancellationSource = lifetime;
		token = lifetime.Token;
		cameraError = null;
		pendingCamera = null;
		StatusLabel.Text = "Starting camera...";
		try
		{
			var permission = await Permissions.RequestAsync<Permissions.Camera>();
			token.ThrowIfCancellationRequested();
			if (permission is not PermissionStatus.Granted)
			{
				throw new CameraException("Grant camera permission to detect objects from the camera.");
			}

			CameraPicker.ItemsSource = (await Camera.GetAvailableCameras(token)).ToList();
			StatusLabel.Text = "On-device ONNX inference...";
			using var detector = await Task.Run(async () =>
			{
				using var model = await FileSystem.OpenAppPackageFileAsync("efficientdet-d0.onnx");
				using var modelBuffer = new MemoryStream();
				await model.CopyToAsync(modelBuffer, token);
				using var labels = await FileSystem.OpenAppPackageFileAsync("coco-labels.txt");
				using var reader = new StreamReader(labels);
				var labelText = await reader.ReadToEndAsync(token);
				return new EfficientDetObjectDetector(modelBuffer.ToArray(), labelText);
			}, token);
			Camera.ErrorOccurred += OnCameraErrorOccurred;
			await Camera.StartCameraPreview(token);
			token.ThrowIfCancellationRequested();
			CameraPicker.SelectedItem = Camera.SelectedCamera;

			do
			{
				if (pendingCamera is CameraInfo selectedCamera)
				{
					pendingCamera = null;
					// A stopped preview does not also start the asynchronous SelectedCamera mapper's restart.
					Camera.StopCameraPreview();
					Camera.SelectedCamera = selectedCamera;
					await Camera.StartCameraPreview(token);
					token.ThrowIfCancellationRequested();
				}

				using var captureTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
				captureTimeout.CancelAfter(TimeSpan.FromSeconds(15));
				using var image = await Camera.CaptureImage(captureTimeout.Token, Microsoft.Maui.Graphics.ImageFormat.Bmp);
				var stopwatch = Stopwatch.StartNew();
				var frameDetections = await Task.Run(async () =>
				{
					using var buffer = new MemoryStream();
					await image.CopyToAsync(buffer, token);
					return detector.Detect(buffer.ToArray(), token);
				}, token);
				token.ThrowIfCancellationRequested();
				if (pendingCamera is not null)
				{
					continue;
				}

				detections = frameDetections;
				imageAspectRatio = detector.SourceImageAspectRatio;
				RenderDetections();
				StatusLabel.Text = $"{detections.Count} objects / {stopwatch.Elapsed.TotalMilliseconds:F0} ms inference";
				CameraPicker.IsEnabled = true;
				await Task.Delay(100, token);
			}
			while (!token.IsCancellationRequested);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			StatusLabel.Text = cameraError is null ? "Stopped." : $"Camera error: {cameraError.Message}";
		}
		catch (Exception exception)
		{
			StatusLabel.Text = $"Detection failed: {exception.Message}";
		}
		finally
		{
			CameraPicker.IsEnabled = false;
			Camera.ErrorOccurred -= OnCameraErrorOccurred;
			if (Camera.Handler is not null)
			{
				Camera.StopCameraPreview();
			}

			cancellationSource = null;
		}
	}

	void RenderDetections()
	{
		DetectionOverlay.Clear();
		if (ImageArea.Width <= 0 || ImageArea.Height <= 0)
		{
			return;
		}

		// Apple previews crop to fill; Android and Windows previews fit inside the available area.
		var width = OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst()
			? Math.Max(ImageArea.Width, ImageArea.Height * imageAspectRatio)
			: Math.Min(ImageArea.Width, ImageArea.Height * imageAspectRatio);
		var height = width / imageAspectRatio;
		var left = (ImageArea.Width - width) / 2;
		var top = (ImageArea.Height - height) / 2;
		// CameraX mirrors the front preview, but not the analysis pixels.
		var isMirrored = OperatingSystem.IsAndroid() && Camera.SelectedCamera?.Position is CameraPosition.Front;
		foreach (var detection in detections)
		{
			var label = new Label
			{
				Text = $"{detection.Label} {detection.Confidence:P0}",
				FontSize = 12,
				VerticalOptions = LayoutOptions.Start
			};
			label.SetDynamicResource(Label.BackgroundColorProperty, "Yellow100Accent");
			label.SetDynamicResource(Label.TextColorProperty, "Black");
			var box = new Border { StrokeThickness = 2, Content = label, InputTransparent = true };
			box.SetDynamicResource(Border.StrokeProperty, "DetectionStroke");
			AbsoluteLayout.SetLayoutBounds(box, new Rect(
				left + (isMirrored ? 1 - detection.Bounds.Right : detection.Bounds.X) * width, top + detection.Bounds.Y * height,
				detection.Bounds.Width * width, detection.Bounds.Height * height));
			DetectionOverlay.Add(box);
		}
	}
}
