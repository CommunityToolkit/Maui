using CommunityToolkit.Maui.Core;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CommunityToolkit.Maui.Sample.ViewModels.Views;

/// <summary>Shows camera discovery and errors for the live preview effect page.</summary>
/// <param name="cameraProvider">The provider used to discover cameras.</param>
public partial class LivePreviewEffectViewModel(ICameraProvider cameraProvider) : BaseViewModel
{
	/// <summary>Gets or sets why the effect or the camera stopped working, or <see langword="null"/> while it works.</summary>
	[ObservableProperty]
	public partial string? ErrorMessage { get; set; }

	internal void ShowError(Exception exception) => ErrorMessage = exception.Message;

	internal Task RefreshCameras(CancellationToken token) => cameraProvider.AvailableCameras is null
		? cameraProvider.RefreshAvailableCameras(token)
		: Task.CompletedTask;
}
