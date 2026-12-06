namespace CommunityToolkit.Maui.Core;

/// <summary>Provides an app-defined effect for the live camera preview and captured still images.</summary>
/// <remarks>Implement the native preview callback for each target platform. Assign the scenario before starting preview.
/// Live effects are supported on iOS and Mac Catalyst with Metal, and on Android 12 or later with the default viewfinder.
/// On iOS 15, live effects pause while recording. Override <see cref="CameraEffectScenario.ApplyPhotoEffect"/> to change the captured photo.</remarks>
public abstract partial class LiveCameraEffectScenario : CameraEffectScenario
{
	internal event Action? PreviewEffectInvalidated;

	/// <inheritdoc/>
	public override Stream ApplyPhotoEffect(Stream photo) => photo;

	/// <summary>Notifies the viewfinder that the native preview effect should be refreshed.</summary>
	/// <remarks>Call on the UI thread after changing effect settings. Android recreates the effect on notification.
	/// Apple platforms apply current settings when rendering each frame.</remarks>
	protected void InvalidatePreviewEffect() => PreviewEffectInvalidated?.Invoke();
}
