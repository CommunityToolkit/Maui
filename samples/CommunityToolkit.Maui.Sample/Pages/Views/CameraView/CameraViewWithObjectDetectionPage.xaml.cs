using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;
#if IOS || MACCATALYST
using AVFoundation;
using UIKit;
#endif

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

#if IOS || MACCATALYST
	static int GetRotationDegrees(AVCaptureConnection connection)
	{
		if (OperatingSystem.IsIOSVersionAtLeast(17) || OperatingSystem.IsMacCatalystVersionAtLeast(17))
		{
			return (int)Math.Round(connection.VideoRotationAngle);
		}

		// iOS 15 and 16 only expose the legacy orientation API.
#pragma warning disable CA1422, CS0618
		return connection.VideoOrientation switch
		{
			AVCaptureVideoOrientation.Portrait => 90,
			AVCaptureVideoOrientation.PortraitUpsideDown => 270,
			AVCaptureVideoOrientation.LandscapeLeft => 180,
			_ => 0
		};
#pragma warning restore CA1422, CS0618
	}
#endif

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
		CameraDetectionScenario? scenario = null;
		EfficientDetObjectDetector? detector = null;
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
			detector = await Task.Run(async () =>
			{
				using var model = await FileSystem.OpenAppPackageFileAsync("efficientdet-d0.onnx");
				using var modelBuffer = new MemoryStream();
				await model.CopyToAsync(modelBuffer, token);
				using var labels = await FileSystem.OpenAppPackageFileAsync("coco-labels.txt");
				using var reader = new StreamReader(labels);
				var labelText = await reader.ReadToEndAsync(token);
				return new EfficientDetObjectDetector(modelBuffer.ToArray(), labelText);
			}, token);
			token.ThrowIfCancellationRequested();
			// Windows starts preview when the handler connects, before Loaded can configure analysis.
			Camera.StopCameraPreview();
			scenario = new CameraDetectionScenario(HandleFrame) { PreferredFormat = CameraFrameFormat.Bgra8888 };
			Camera.Scenario = scenario;
			Camera.ErrorOccurred += OnCameraErrorOccurred;
			await Camera.StartCameraPreview(token);
			token.ThrowIfCancellationRequested();
			CameraPicker.SelectedItem = Camera.SelectedCamera;
			StatusLabel.Text = "Waiting for camera frames...";
			await scenario.WaitForFirstFrameAsync(TimeSpan.FromSeconds(15), token);
			CameraPicker.IsEnabled = true;

			do
			{
				if (pendingCamera is CameraInfo selectedCamera)
				{
					pendingCamera = null;
					// A stopped preview does not also start the asynchronous SelectedCamera mapper's restart.
					Camera.StopCameraPreview();
					await scenario.StopAsync(CancellationToken.None);
					token.ThrowIfCancellationRequested();
					scenario = new CameraDetectionScenario(HandleFrame) { PreferredFormat = CameraFrameFormat.Bgra8888 };
					Camera.Scenario = scenario;
					Camera.SelectedCamera = selectedCamera;
					await Camera.StartCameraPreview(token);
					token.ThrowIfCancellationRequested();
					StatusLabel.Text = "Waiting for camera frames...";
					await scenario.WaitForFirstFrameAsync(TimeSpan.FromSeconds(15), token);
					CameraPicker.IsEnabled = true;
				}

				await Task.Delay(100, token);
			}
			while (!token.IsCancellationRequested);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			StatusLabel.Text = cameraError is null ? "Stopped." : $"Camera error: {cameraError.Message}";
		}
		catch (TimeoutException)
		{
			StatusLabel.Text = "Frame analysis attached, but no frames arrived within 15 seconds. Check the camera analysis warnings in the diagnostic output.";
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

			if (scenario is not null)
			{
				await scenario.StopAsync(CancellationToken.None);
			}
			Camera.Scenario = null;
			detector?.Dispose();
			detections = [];
			DetectionOverlay.Clear();
			cancellationSource = null;
		}

		void HandleFrame(CameraFrame frame)
		{
			var attachment = scenario?.GetAttachment();
			if (token.IsCancellationRequested || attachment is null || detector is null)
			{
				return;
			}

			try
			{
				var stopwatch = Stopwatch.StartNew();
				var frameDetections = detector.Detect(frame, token);
				var aspectRatio = detector.SourceImageAspectRatio;
				stopwatch.Stop();
				Dispatcher.Dispatch(() =>
				{
					if (token.IsCancellationRequested || pendingCamera is not null
						|| !ReferenceEquals(attachment, scenario?.GetAttachment()))
					{
						return;
					}

					detections = frameDetections;
					imageAspectRatio = aspectRatio;
					RenderDetections();
					StatusLabel.Text = $"{detections.Count} objects / {stopwatch.Elapsed.TotalMilliseconds:F0} ms inference";
				});
			}
			catch (OperationCanceledException) when (token.IsCancellationRequested)
			{
			}
			catch (Exception exception)
			{
				Dispatcher.Dispatch(() =>
				{
					if (!token.IsCancellationRequested && ReferenceEquals(attachment, scenario?.GetAttachment()))
					{
						cameraError = exception;
						lifetime.Cancel();
					}
				});
			}
		}
	}

	void RenderDetections()
	{
		DetectionOverlay.Clear();
		if (ImageArea.Width <= 0 || ImageArea.Height <= 0)
		{
			return;
		}

		var rotation = 0;
		var isSourceMirrored = false;
		var isPreviewMirrored = OperatingSystem.IsAndroid() && Camera.SelectedCamera?.Position is CameraPosition.Front;
#if IOS || MACCATALYST
		if (Camera.Handler?.PlatformView is not UIView { Layer: AVCaptureVideoPreviewLayer previewLayer }
			|| previewLayer.Connection is not AVCaptureConnection previewConnection
			|| previewLayer.Session?.Outputs.OfType<AVCaptureVideoDataOutput>().FirstOrDefault()?.Connections.FirstOrDefault() is not AVCaptureConnection analysisConnection)
		{
			return;
		}

		// Apple frames report no rotation. Read both native connections instead of assuming the sensor matches the preview.
		rotation = (GetRotationDegrees(previewConnection) - GetRotationDegrees(analysisConnection) + 360) % 360;
		isSourceMirrored = analysisConnection.VideoMirrored;
		isPreviewMirrored = previewConnection.VideoMirrored;
#endif
		var previewAspectRatio = rotation is 90 or 270 ? 1 / imageAspectRatio : imageAspectRatio;
		// Apple previews crop to fill; Android and Windows previews fit inside the available area.
		var width = OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst()
			? Math.Max(ImageArea.Width, ImageArea.Height * previewAspectRatio)
			: Math.Min(ImageArea.Width, ImageArea.Height * previewAspectRatio);
		var height = width / previewAspectRatio;
		var left = (ImageArea.Width - width) / 2;
		var top = (ImageArea.Height - height) / 2;
		foreach (var detection in detections)
		{
			var bounds = CameraDetectionOverlay.GetPreviewBounds(detection.Bounds, rotation, isSourceMirrored, isPreviewMirrored);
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
				left + bounds.X * width, top + bounds.Y * height,
				bounds.Width * width, bounds.Height * height));
			DetectionOverlay.Add(box);
		}
	}

}