using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

/// <summary>Shows camera discovery, detected barcodes and errors for the live preview effect page.</summary>
/// <param name="cameraProvider">The provider used to discover cameras.</param>
public partial class LivePreviewEffectViewModel(ICameraProvider cameraProvider) : BarcodeScanningViewModel(cameraProvider)
{
}