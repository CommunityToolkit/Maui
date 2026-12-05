using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class CameraViewWithColorDetectionPage : BasePage<CameraViewWithColorDetectionViewModel>
{
	readonly List<(HorizontalStackLayout Row, Border Swatch, Label Label)> colorRows = [];

	CancellationTokenSource? cancellationSource;
	Exception? cameraError;
	CameraInfo? pendingCamera;

	public CameraViewWithColorDetectionPage(CameraViewWithColorDetectionViewModel viewModel) : base(viewModel)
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

	void OnUnloaded(object? sender, EventArgs args) => cancellationSource?.Cancel();

	void OnCameraSelectedIndexChanged(object? sender, EventArgs args)
	{
		if (CameraPicker.SelectedItem is CameraInfo selectedCamera && !selectedCamera.Equals(Camera.SelectedCamera))
		{
			pendingCamera = selectedCamera;
			CameraPicker.IsEnabled = false;
			ColorResults.IsVisible = false;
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

	void RenderColors(IReadOnlyList<(string ColorName, Color Color, double Proportion)> colors)
	{
		while (colorRows.Count < colors.Count)
		{
			var swatch = new Border
			{
				WidthRequest = 16,
				HeightRequest = 16,
				VerticalOptions = LayoutOptions.Center,
				StrokeThickness = 1
			};
			swatch.SetDynamicResource(Border.StrokeProperty, "White");
			var label = new Label
			{
				TextColor = StatusLabel.TextColor,
				VerticalTextAlignment = TextAlignment.Center
			};
			var row = new HorizontalStackLayout { Spacing = 8, Children = { swatch, label } };
			colorRows.Add((row, swatch, label));
			ColorResults.Add(row);
		}

		for (var index = 0; index < colorRows.Count; index++)
		{
			var row = colorRows[index];
			row.Row.IsVisible = index < colors.Count;
			if (index < colors.Count)
			{
				var color = colors[index];
				row.Swatch.BackgroundColor = color.Color;
				row.Label.Text = $"{color.ColorName}: {color.Proportion:P0}";
			}
		}

		ColorResults.IsVisible = colors.Count > 0;
	}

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
		ColorResults.IsVisible = false;
		StatusLabel.Text = "Starting camera...";
		try
		{
			var permission = await Permissions.RequestAsync<Permissions.Camera>();
			token.ThrowIfCancellationRequested();
			if (permission is not PermissionStatus.Granted)
			{
				throw new CameraException("Grant camera permission to detect colors from the camera.");
			}

			// Loading the page does not mean the handler has finished discovering cameras.
			CameraPicker.ItemsSource = (await Camera.GetAvailableCameras(token)).ToList();
			token.ThrowIfCancellationRequested();

			Camera.ErrorOccurred += OnCameraErrorOccurred;
			await Camera.StartCameraPreview(token);
			token.ThrowIfCancellationRequested();
			CameraPicker.SelectedItem = Camera.SelectedCamera;

			do
			{
				if (pendingCamera is CameraInfo selectedCamera)
				{
					pendingCamera = null;
					// Stop first so the asynchronous SelectedCamera mapper does not also restart the preview.
					Camera.StopCameraPreview();
					Camera.SelectedCamera = selectedCamera;
					await Camera.StartCameraPreview(token);
					token.ThrowIfCancellationRequested();
				}

				using var captureTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
				captureTimeout.CancelAfter(TimeSpan.FromSeconds(15));
				using var image = await Camera.CaptureImage(Microsoft.Maui.Graphics.ImageFormat.Bmp, captureTimeout.Token);
				var stopwatch = Stopwatch.StartNew();
				var colors = await Task.Run(() => BitmapColorDetector.Detect(image, token), token);
				token.ThrowIfCancellationRequested();
				stopwatch.Stop();
				if (pendingCamera is not null)
				{
					continue;
				}

				RenderColors(colors);
				StatusLabel.Text = colors.Count == 0
					? $"No color detected.\n{stopwatch.Elapsed.TotalMilliseconds:F0} ms analysis"
					: $"{stopwatch.Elapsed.TotalMilliseconds:F0} ms analysis";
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
			StatusLabel.Text = $"Color detection failed: {exception.Message}";
		}
		finally
		{
			CameraPicker.IsEnabled = false;
			ColorResults.IsVisible = false;
			Camera.ErrorOccurred -= OnCameraErrorOccurred;
			if (Camera.Handler is not null)
			{
				Camera.StopCameraPreview();
			}

			cancellationSource = null;
		}
	}
}
