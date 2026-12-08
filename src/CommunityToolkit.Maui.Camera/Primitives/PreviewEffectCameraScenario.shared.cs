namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Changes what the camera's live preview (the viewfinder) shows, for example a grayscale or color filter, while the camera runs.
/// Assign an instance to <see cref="Views.CameraView.Scenario"/> and implement the preview hook of each platform you target.
/// </summary>
/// <remarks>
/// <para>Android: override <c>CreatePreviewEffect</c> to return a <c>RenderEffect</c> (Android 12, API 31, or later; not with a viewfinder from <c>CameraViewHandler.PlatformViewFactory</c>).
/// iOS and Mac Catalyst: override <c>ApplyPreviewEffect</c> to transform each frame as a Core Image <c>CIImage</c> (needs Metal).
/// Windows doesn't support preview effects yet. Where the effect can't run, the preview runs without it and <see cref="Views.CameraView.ErrorOccurred"/>
/// reports a <see cref="CameraScenarioException"/>.</para>
/// <para>A view runs one <see cref="Views.CameraView.Scenario"/>, so a preview effect can't run together with barcode scanning or other frame analysis.</para>
/// <para>It changes only the preview: photos and videos are captured unchanged. To give photos the same look, also set <see cref="Views.CameraView.PhotoEffect"/>.
/// The view reads that property when each capture starts, so assign a new effect instance when your settings change.</para>
/// <para>After you change a setting, call <see cref="InvalidatePreviewEffect"/> on the main thread. The effect stays on while a video records,
/// except on iOS 15, where it pauses until the recording ends. On Android the viewfinder draws through a <c>TextureView</c> while the effect is attached.</para>
/// </remarks>
public abstract partial class PreviewEffectCameraScenario : CameraScenario
{
	internal event Action? PreviewEffectInvalidated;

	/// <summary>Tells the viewfinder that the effect's settings changed, so that it shows the new look.</summary>
	/// <remarks>Call it on the main thread. On Android the toolkit calls <c>CreatePreviewEffect</c> again; on iOS and Mac Catalyst it does nothing,
	/// because <c>ApplyPreviewEffect</c> runs for every frame. It does nothing while no preview session uses this scenario.</remarks>
	protected void InvalidatePreviewEffect() => PreviewEffectInvalidated?.Invoke();
}