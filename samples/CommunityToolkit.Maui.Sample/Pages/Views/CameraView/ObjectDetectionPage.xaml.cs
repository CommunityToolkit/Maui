using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class ObjectDetectionPage : BasePage<ObjectDetectionViewModel>
{
	CancellationTokenSource? cancellationSource;
	Exception? cameraError;
	CameraInfo? pendingCamera;

	public ObjectDetectionPage(ObjectDetectionViewModel viewModel) : base(viewModel)
	{
		InitializeComponent();
		CameraPicker.ItemDisplayBinding = BindingBase.Create(static (CameraInfo camera) => camera.Name);
	}

	protected override void OnDisappearing()
	{
		BindingContext.IsCameraPickerEnabled = false;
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
		BindingContext.ClearResults();
		DetectionOverlay.Clear();
	}

	void OnCameraSelectedIndexChanged(object? sender, EventArgs args)
	{
		if (CameraPicker.SelectedItem is CameraInfo selectedCamera && !selectedCamera.Equals(Camera.SelectedCamera))
		{
			pendingCamera = selectedCamera;
			BindingContext.IsCameraPickerEnabled = false;
			BindingContext.ClearResults();
			DetectionOverlay.Clear();
			BindingContext.StatusText = "Switching camera...";
		}
	}

	void OnCameraErrorOccurred(object? sender, ErrorOccurredEventArgs args)
	{
		Dispatcher.Dispatch(() =>
		{
			cameraError = args.Exception;
			BindingContext.StatusText = $"Camera error: {args.Exception.Message}";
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
		var viewModel = BindingContext;
		CameraDetectionScenario? scenario = null;
		BindingContext.StatusText = "Starting camera...";
		try
		{
			var permission = await Permissions.RequestAsync<Permissions.Camera>();
			token.ThrowIfCancellationRequested();
			if (permission is not PermissionStatus.Granted)
			{
				throw new CameraException("Grant camera permission to detect objects from the camera.");
			}

			BindingContext.Cameras = (await Camera.GetAvailableCameras(token)).ToList();
			await BindingContext.LoadModelAsync(token);
			// Windows starts preview when the handler connects, before Loaded can configure analysis.
			Camera.StopCameraPreview();
			scenario = new CameraDetectionScenario(HandleFrame) { FrameFormat = CameraFrameFormat.Bgra8888 };
			Camera.Scenario = scenario;
			Camera.ErrorOccurred += OnCameraErrorOccurred;
			await Camera.StartCameraPreview(token);
			token.ThrowIfCancellationRequested();
			CameraPicker.SelectedItem = Camera.SelectedCamera;
			BindingContext.StatusText = "Waiting for camera frames...";
			await scenario.WaitForFirstFrameAsync(TimeSpan.FromSeconds(15), token);
			BindingContext.IsCameraPickerEnabled = true;

			do
			{
				if (pendingCamera is CameraInfo selectedCamera)
				{
					pendingCamera = null;
					// A stopped preview does not also start the asynchronous SelectedCamera mapper's restart.
					Camera.StopCameraPreview();
					await scenario.StopAsync(CancellationToken.None);
					token.ThrowIfCancellationRequested();
					scenario = new CameraDetectionScenario(HandleFrame) { FrameFormat = CameraFrameFormat.Bgra8888 };
					Camera.Scenario = scenario;
					Camera.SelectedCamera = selectedCamera;
					await Camera.StartCameraPreview(token);
					token.ThrowIfCancellationRequested();
					BindingContext.StatusText = "Waiting for camera frames...";
					await scenario.WaitForFirstFrameAsync(TimeSpan.FromSeconds(15), token);
					BindingContext.IsCameraPickerEnabled = true;
				}

				await Task.Delay(100, token);
			}
			while (!token.IsCancellationRequested);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			BindingContext.StatusText = cameraError is null ? "Stopped." : $"Camera error: {cameraError.Message}";
		}
		catch (TimeoutException)
		{
			BindingContext.StatusText = "Frame analysis attached, but no frames arrived within 15 seconds. Check the camera analysis warnings in the diagnostic output.";
		}
		catch (Exception exception)
		{
			BindingContext.StatusText = $"Detection failed: {exception.Message}";
		}
		finally
		{
			BindingContext.IsCameraPickerEnabled = false;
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
			BindingContext.UnloadModel();
			BindingContext.ClearResults();
			DetectionOverlay.Clear();
			cancellationSource = null;
		}

		void HandleFrame(CameraFrame frame)
		{
			var attachment = scenario?.GetAttachment();
			if (token.IsCancellationRequested || attachment is null)
			{
				return;
			}

			try
			{
				var analysis = viewModel.AnalyzeFrame(frame, token);
				Dispatcher.Dispatch(() =>
				{
					if (token.IsCancellationRequested || pendingCamera is not null
						|| !ReferenceEquals(attachment, scenario?.GetAttachment()))
					{
						return;
					}

					viewModel.ApplyAnalysis(analysis);
					RenderDetections();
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

		var isPreviewMirrored = !OperatingSystem.IsWindows() && Camera.SelectedCamera?.Position is CameraPosition.Front;
		var preview = CameraDetectionOverlay.GetPreviewRect(new Size(ImageArea.Width, ImageArea.Height), BindingContext.ImageAspectRatio);
		foreach (var detection in BindingContext.Detections)
		{
			var bounds = CameraDetectionOverlay.GetPreviewBounds(detection.Bounds, 0, false, isPreviewMirrored);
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
				preview.X + bounds.X * preview.Width, preview.Y + bounds.Y * preview.Height,
				bounds.Width * preview.Width, bounds.Height * preview.Height));
			DetectionOverlay.Add(box);
		}
	}

}