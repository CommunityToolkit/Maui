using CommunityToolkit.Maui.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

/// <summary>Shares camera discovery and barcode result handling between the scanning pages.</summary>
/// <param name="cameraProvider">The provider used to discover cameras.</param>
/// <param name="popupService">The service that shows the scan result popup.</param>
public abstract partial class BarcodeScanningViewModel(ICameraProvider cameraProvider, IPopupService popupService) : BaseViewModel
{
	static readonly TimeSpan ignoreRepeatedCodeDuration = TimeSpan.FromSeconds(2);

	string? lastClosedCode;
	DateTimeOffset ignoreLastClosedCodeUntil;
	bool isPopupOpen;

	/// <summary>Gets or sets the most recently detected barcode, or <see langword="null"/> before detection.</summary>
	[ObservableProperty]
	[NotifyPropertyChangedFor(nameof(LastScannedText))]
	public partial string? DetectedCode { get; set; }

	/// <summary>Gets a quiet hint above the camera: what to do first, then the last scanned code.</summary>
	public string LastScannedText => DetectedCode is null ? "Point the camera at a QR code or barcode" : $"Last scanned: {DetectedCode}";

	/// <summary>Gets or sets why scanning stopped working, or <see langword="null"/> while it works.</summary>
	/// <remarks>It is a label and not an alert because a broken analyzer reports only once per session.</remarks>
	[ObservableProperty]
	public partial string? ErrorMessage { get; set; }

	internal void ShowError(Exception exception) => ErrorMessage = exception.Message;

	internal Task RefreshCameras(CancellationToken token) => cameraProvider.AvailableCameras is null
		? cameraProvider.RefreshAvailableCameras(token)
		: Task.CompletedTask;

	[RelayCommand]
	async Task OnCodeDetectedAsync(string? code)
	{
		if (string.IsNullOrWhiteSpace(code))
		{
			return;
		}

		// Scenarios report from camera threads, and popups and bindable properties need the main thread
		if (!MainThread.IsMainThread)
		{
			await MainThread.InvokeOnMainThreadAsync(() => OnCodeDetectedAsync(code));
			return;
		}

		if (isPopupOpen || IsRepeatOfRecentlyClosedCode(code))
		{
			return;
		}

		isPopupOpen = true;

		try
		{
			DetectedCode = code;
			PerformHapticFeedback();

			var shellParameters = new Dictionary<string, object> { [nameof(BarcodeResultPopupViewModel.Code)] = code };
			await popupService.ShowPopupAsync<BarcodeResultPopupViewModel>(Shell.Current, PopupOptions.Empty, shellParameters);
		}
		finally
		{
			isPopupOpen = false;
			lastClosedCode = code;
			ignoreLastClosedCodeUntil = DateTimeOffset.UtcNow + ignoreRepeatedCodeDuration;
		}
	}

	bool IsRepeatOfRecentlyClosedCode(string code) => code == lastClosedCode && DateTimeOffset.UtcNow < ignoreLastClosedCodeUntil;

	static void PerformHapticFeedback()
	{
		try
		{
			HapticFeedback.Default.Perform(HapticFeedbackType.Click);
		}
		catch (FeatureNotSupportedException)
		{
			// Not every device has a haptic engine
		}
	}
}