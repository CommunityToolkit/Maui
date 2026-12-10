using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class ImageClassificationPage : BasePage<ImageClassificationViewModel>
{
	CancellationTokenSource? pageCancellationTokenSource;
	Task pageRunTask = Task.CompletedTask;
	Exception? cameraError;
	CameraInfo? pendingCamera;

	public ImageClassificationPage(ImageClassificationViewModel viewModel) : base(viewModel)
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

		pageRunTask = RunClassificationAsync(CancellationToken.None);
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
		GarmentGuideOverlay.IsVisible = false;
	}

	void OnCameraSelectedIndexChanged(object? sender, EventArgs args)
	{
		if (CameraPicker.SelectedItem is CameraInfo selectedCamera && !selectedCamera.Equals(Camera.SelectedCamera))
		{
			pendingCamera = selectedCamera;
			BindingContext.IsCameraPickerEnabled = false;
			BindingContext.ClearResults();
			GarmentGuideOverlay.IsVisible = false;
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

	async Task RunClassificationAsync(CancellationToken token)
	{
		using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
		pageCancellationTokenSource = lifetime;
		token = lifetime.Token;
		cameraError = null;
		pendingCamera = null;
		var viewModel = BindingContext;
		CameraDetectionScenario? scenario = null;
		BindingContext.ClearResults();
		GarmentGuideOverlay.IsVisible = false;
		BindingContext.StatusText = "Starting camera...";
		try
		{
			var permission = await Permissions.RequestAsync<Permissions.Camera>();
			token.ThrowIfCancellationRequested();
			if (permission is not PermissionStatus.Granted)
			{
				throw new CameraException("Grant camera permission to recognize clothing colors from the camera.");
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
					// A stopped preview avoids the asynchronous SelectedCamera mapper's restart.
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
			BindingContext.StatusText = $"Classification failed: {exception.Message}";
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
			GarmentGuideOverlay.IsVisible = false;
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
					RenderGarmentGuide();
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

	void OnImageAreaSizeChanged(object? sender, EventArgs args)
	{
		if (GarmentGuideOverlay.IsVisible)
		{
			RenderGarmentGuide();
		}
	}

	void RenderGarmentGuide()
	{
		var sourceImageSize = BindingContext.SourceImageSize;
		if (ImageArea.Width <= 0 || ImageArea.Height <= 0 || sourceImageSize.Width <= 0 || sourceImageSize.Height <= 0)
		{
			return;
		}

		var crop = CameraFrameModelInput.GetClothingCropBounds((int)sourceImageSize.Width, (int)sourceImageSize.Height);
		var bounds = new RectF((float)(crop.X / sourceImageSize.Width), (float)(crop.Y / sourceImageSize.Height),
			(float)(crop.Width / sourceImageSize.Width), (float)(crop.Height / sourceImageSize.Height));
		var isMirrored = !OperatingSystem.IsWindows() && Camera.SelectedCamera?.Position is CameraPosition.Front;
		bounds = CameraDetectionOverlay.GetPreviewBounds(bounds, 0, false, isMirrored);
		var preview = CameraDetectionOverlay.GetPreviewRect(new Size(ImageArea.Width, ImageArea.Height), sourceImageSize.Width / sourceImageSize.Height);
		var target = new Rect(preview.X + bounds.X * preview.Width, preview.Y + bounds.Y * preview.Height,
			bounds.Width * preview.Width, bounds.Height * preview.Height);
		var left = Math.Clamp(target.Left, 0, ImageArea.Width);
		var top = Math.Clamp(target.Top, 0, ImageArea.Height);
		var right = Math.Clamp(target.Right, left, ImageArea.Width);
		var bottom = Math.Clamp(target.Bottom, top, ImageArea.Height);
		AbsoluteLayout.SetLayoutBounds(TopShade, new Rect(0, 0, ImageArea.Width, top));
		AbsoluteLayout.SetLayoutBounds(BottomShade, new Rect(0, bottom, ImageArea.Width, ImageArea.Height - bottom));
		AbsoluteLayout.SetLayoutBounds(LeftShade, new Rect(0, top, left, bottom - top));
		AbsoluteLayout.SetLayoutBounds(RightShade, new Rect(right, top, ImageArea.Width - right, bottom - top));
		AbsoluteLayout.SetLayoutBounds(GarmentGuide, target);
		GarmentGuideOverlay.IsVisible = true;
	}
}