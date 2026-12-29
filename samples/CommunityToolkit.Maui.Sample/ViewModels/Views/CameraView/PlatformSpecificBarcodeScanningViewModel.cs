using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

/// <summary>Tracks barcodes detected using platform-native camera processing.</summary>
/// <param name="cameraProvider">The provider used to discover cameras.</param>
/// <param name="popupService">The service that shows the scan result popup.</param>
public partial class PlatformSpecificBarcodeScanningViewModel(ICameraProvider cameraProvider, IPopupService popupService) : BarcodeScanningViewModel(cameraProvider, popupService)
{

}