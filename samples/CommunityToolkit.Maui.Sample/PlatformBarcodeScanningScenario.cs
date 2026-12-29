using System.Windows.Input;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample;

/// <summary>
/// A <see cref="PlatformCameraScenario"/> implementation that provides barcode scanning.
/// </summary>
public partial class PlatformBarcodeScanningScenario : PlatformCameraScenario
{
	/// <summary>
	/// The Command that should be executed when a barcode is detected.
	/// </summary>
	[BindableProperty]
	public partial ICommand? Command { get; set; }
}