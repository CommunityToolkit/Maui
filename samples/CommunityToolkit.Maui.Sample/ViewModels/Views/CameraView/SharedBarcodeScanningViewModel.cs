using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

/// <summary>Tracks barcodes detected using shared frame analysis.</summary>
/// <param name="cameraProvider">The provider used to discover cameras.</param>
public partial class SharedBarcodeScanningViewModel(ICameraProvider cameraProvider) : BarcodeScanningViewModel(cameraProvider)
{
	
}