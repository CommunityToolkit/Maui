using CommunityToolkit.Maui.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

/// <summary>Tracks barcodes detected using shared frame analysis.</summary>
/// <param name="cameraProvider">The provider used to discover cameras.</param>
public partial class SharedBarcodeScanningViewModel(ICameraProvider cameraProvider) : BarcodeScanningViewModel(cameraProvider)
{
	/// <summary>Gets or sets the rotation of the latest analyzed frame and how many frames are analyzed per second.</summary>
	[ObservableProperty]
	public partial string? FrameInfo { get; set; }

	[RelayCommand]
	void OnFrameInfoChanged(string? frameInfo) => FrameInfo = frameInfo;
}