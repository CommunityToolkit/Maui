using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class CameraViewWithImageClassificationPage : BasePage<CameraViewWithImageClassificationViewModel>
{
	CancellationTokenSource? cancellationSource;
	Exception? cameraError;
	CameraInfo? pendingCamera;

	public CameraViewWithImageClassificationPage(CameraViewWithImageClassificationViewModel viewModel) : base(viewModel)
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
		await RunClassificationAsync(CancellationToken.None);

	void OnUnloaded(object? sender, EventArgs args)
	{
		cancellationSource?.Cancel();
		PredictionLabel.IsVisible = false;
	}

	void OnCameraSelectedIndexChanged(object? sender, EventArgs args)
	{
		if (CameraPicker.SelectedItem is CameraInfo selectedCamera && !selectedCamera.Equals(Camera.SelectedCamera))
		{
			pendingCamera = selectedCamera;
			CameraPicker.IsEnabled = false;
			PredictionLabel.IsVisible = false;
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

	async Task RunClassificationAsync(CancellationToken token)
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
		ImageNetImageClassifier? classifier = null;
		PredictionLabel.IsVisible = false;
		StatusLabel.Text = "Starting camera...";
		try
		{
			var permission = await Permissions.RequestAsync<Permissions.Camera>();
			token.ThrowIfCancellationRequested();
			if (permission is not PermissionStatus.Granted)
			{
				throw new CameraException("Grant camera permission to classify images from the camera.");
			}

			CameraPicker.ItemsSource = (await Camera.GetAvailableCameras(token)).ToList();
			StatusLabel.Text = "Loading SqueezeNet 1.1...";
			classifier = await Task.Run(async () =>
			{
				using var model = await FileSystem.OpenAppPackageFileAsync("squeezenet1.1.onnx");
				using var modelBuffer = new MemoryStream();
				await model.CopyToAsync(modelBuffer, token);
				using var labels = await FileSystem.OpenAppPackageFileAsync("imagenet-labels.txt");
				using var reader = new StreamReader(labels);
				var labelText = await reader.ReadToEndAsync(token);
				return new ImageNetImageClassifier(modelBuffer.ToArray(), labelText);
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
					// A stopped preview avoids the asynchronous SelectedCamera mapper's restart.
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
			StatusLabel.Text = $"Classification failed: {exception.Message}";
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
			classifier?.Dispose();
			PredictionLabel.IsVisible = false;
			cancellationSource = null;
		}

		void HandleFrame(CameraFrame frame)
		{
			var attachment = scenario?.GetAttachment();
			if (token.IsCancellationRequested || attachment is null || classifier is null)
			{
				return;
			}

			try
			{
				var stopwatch = Stopwatch.StartNew();
				var prediction = classifier.Classify(frame, token);
				stopwatch.Stop();
				Dispatcher.Dispatch(() =>
				{
					if (token.IsCancellationRequested || pendingCamera is not null
						|| !ReferenceEquals(attachment, scenario?.GetAttachment()))
					{
						return;
					}

					PredictionLabel.Text = $"{prediction.Label}\n{prediction.Probability:P1}";
					PredictionLabel.IsVisible = true;
					StatusLabel.Text = $"SqueezeNet 1.1 / {stopwatch.Elapsed.TotalMilliseconds:F0} ms inference";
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
}