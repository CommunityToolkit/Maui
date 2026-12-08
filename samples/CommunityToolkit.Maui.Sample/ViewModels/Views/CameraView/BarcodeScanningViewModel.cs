using CommunityToolkit.Maui.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

/// <summary>Shares camera discovery and barcode result handling between the scanning pages.</summary>
/// <param name="cameraProvider">The provider used to discover cameras.</param>
public abstract partial class BarcodeScanningViewModel(ICameraProvider cameraProvider) : BaseViewModel
{
	/// <summary>Gets or sets the most recently detected barcode, or <see langword="null"/> before detection.</summary>
	[ObservableProperty]
	public partial string? DetectedCode { get; set; }

	/// <summary>Gets or sets why scanning stopped working, or <see langword="null"/> while it works.</summary>
	/// <remarks>It is a label and not an alert because a broken analyzer reports only once per session.</remarks>
	[ObservableProperty]
	public partial string? ErrorMessage { get; set; }

	internal void ShowError(Exception exception) => ErrorMessage = exception.Message;

	internal Task RefreshCameras(CancellationToken token) => cameraProvider.AvailableCameras is null
		? cameraProvider.RefreshAvailableCameras(token)
		: Task.CompletedTask;

	[RelayCommand]
	void OnCodeDetected(string? code)
	{
		if (string.IsNullOrWhiteSpace(code))
		{
			return;
		}

		DetectedCode = code;
	}
}