using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class ObjectDetectionPage : BasePage<ObjectDetectionViewModel>
{
	CancellationTokenSource? pageCancellationTokenSource;
	Task pageRunTask = Task.CompletedTask;
	Exception? cameraError;
	CameraInfo? pendingCamera;

	public ObjectDetectionPage(ObjectDetectionViewModel viewModel) : base(viewModel)
	{
		InitializeComponent();
		CameraPicker.ItemDisplayBinding = BindingBase.Create(static (CameraInfo camera) => camera.Name);
	}

	async void OnLoaded(object? sender, EventArgs args)
	{
		if (pageCancellationTokenSource is not null)
		{
			return;
		}

		// Unloaded releases the source reference before the previous run finishes draining its callbacks.
		await pageRunTask;
		if (!IsLoaded || pageCancellationTokenSource is not null)
		{
			return;
		}

		pageRunTask = RunDetectionAsync(CancellationToken.None);
		await pageRunTask;
	}

	void OnUnloaded(object? sender, EventArgs args)
	{
		if (pageCancellationTokenSource is not null)
		{
			pageCancellationTokenSource.Cancel();
			pageCancellationTokenSource = null;
		}

		BindingContext.IsCameraPickerEnabled = false;
		if (Camera.Handler is not null)
		{
			Camera.StopCameraPreview();
		}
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
			pageCancellationTokenSource?.Cancel();
		});
	}

	void OnImageAreaSizeChanged(object? sender, EventArgs args) => RenderDetections();

	async Task RunDetectionAsync(CancellationToken token)
	{
		using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
		pageCancellationTokenSource = lifetime;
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
			pageCancellationTokenSource = null;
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