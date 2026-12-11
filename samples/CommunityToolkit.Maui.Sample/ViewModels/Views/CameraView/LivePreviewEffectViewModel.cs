using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

/// <summary>Shows camera discovery, detected barcodes and errors for the live preview effect page.</summary>
/// <param name="cameraProvider">The provider used to discover cameras.</param>
/// <param name="popupService">Shows the popup that celebrates a scanned barcode.</param>
public partial class LivePreviewEffectViewModel(ICameraProvider cameraProvider, IPopupService popupService) : BarcodeScanningViewModel(cameraProvider, popupService)
{
}