using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

/// <summary>Demonstrates a live grayscale preview and photos that match it.</summary>
public partial class LivePreviewEffectPage : BasePage<LivePreviewEffectViewModel>
{
#if ANDROID || IOS || MACCATALYST
	readonly GrayscalePreviewEffect? grayscaleEffect;
#endif

	/// <summary>Initializes the live preview effect page.</summary>
	/// <param name="viewModel">The view model that shows detected barcodes and camera errors.</param>
	public LivePreviewEffectPage(LivePreviewEffectViewModel viewModel) : base(viewModel)
	{
		InitializeComponent();
		Camera.Scenario = CreateBarcodeScenario();

#if ANDROID || IOS || MACCATALYST
		if (OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsAndroidVersionAtLeast(31))
		{
			grayscaleEffect = new GrayscalePreviewEffect();
			Camera.PreviewEffect = grayscaleEffect;
			return;
		}
#endif

		UnsupportedLabel.IsVisible = true;
		GrayscaleIntensity.IsEnabled = false;
	}

	void OnCameraErrorOccurred(object? sender, ErrorOccurredEventArgs e) => BindingContext.ShowError(e.Exception);

	void OnGrayscaleIntensityValueChanged(object? sender, ValueChangedEventArgs e)
	{
		var intensity = (float)e.NewValue;
		// The view reads PhotoEffect when each capture starts, so a new instance carries the new setting
		Camera.PhotoEffect = new GrayscalePhotoEffect { Intensity = intensity };
#if ANDROID || IOS || MACCATALYST
		if (grayscaleEffect is not null && (OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsAndroidVersionAtLeast(31)))
		{
			grayscaleEffect.Intensity = intensity;
		}
#endif
	}

	// A scenario change applies at the next preview start
	async void OnScanBarcodesToggled(object? sender, ToggledEventArgs e)
	{
		try
		{
			Camera.Scenario = e.Value ? CreateBarcodeScenario() : null;
			Camera.StopCameraPreview();
			await Camera.StartCameraPreview(CancellationToken.None);
		}
		catch (Exception exception)
		{
			BindingContext.ShowError(exception);
		}
	}

	SharedBarcodeScanningScenario CreateBarcodeScenario() => new() { Command = BindingContext.CodeDetectedCommand };

	async void OnCaptureClicked(object? sender, EventArgs e)
	{
		try
		{
			await Camera.CaptureImage(CancellationToken.None);
		}
		catch (Exception exception)
		{
			BindingContext.ShowError(exception);
		}
	}

	void OnMediaCaptured(object? sender, MediaCapturedEventArgs e)
	{
		using var captured = new MemoryStream();
		e.Media.CopyTo(captured);
		var bytes = captured.ToArray();
		Dispatcher.Dispatch(() => Thumbnail.Source = ImageSource.FromStream(() => new MemoryStream(bytes)));
	}

	/// <inheritdoc/>
	protected override async void OnAppearing()
	{
		base.OnAppearing();
		Camera.ErrorOccurred += OnCameraErrorOccurred;
		Camera.MediaCaptured += OnMediaCaptured;

		try
		{
			if (OperatingSystem.IsAndroid() && await Permissions.RequestAsync<Permissions.Camera>() is not PermissionStatus.Granted)
			{
				await DisplayAlertAsync("Camera permission required", "Grant camera access to see the preview.", "OK");
				return;
			}

			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
			await BindingContext.RefreshCameras(timeout.Token);
		}
		catch (OperationCanceledException)
		{
			// The camera refresh timed out or was canceled.
		}
		catch (Exception exception)
		{
			System.Diagnostics.Trace.TraceError($"Unable to initialize the camera: {exception}");
		}
	}

	/// <inheritdoc/>
	protected override void OnDisappearing()
	{
		Camera.ErrorOccurred -= OnCameraErrorOccurred;
		Camera.MediaCaptured -= OnMediaCaptured;
		base.OnDisappearing();
	}
}