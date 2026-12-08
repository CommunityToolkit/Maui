using System.Runtime.Versioning;
using Android.Graphics;

namespace CommunityToolkit.Maui.Core;

[SupportedOSPlatform("android31.0")]
public abstract partial class CameraPreviewEffect
{
	/// <summary>
	/// Creates the <c>RenderEffect</c> that the viewfinder draws the preview with, for example
	/// <c>RenderEffect.CreateColorFilterEffect(new ColorMatrixColorFilter(matrix))</c>. Returns <see langword="null"/> to show the preview unchanged.
	/// </summary>
	/// <returns>A new <c>RenderEffect</c>, or <see langword="null"/>. The toolkit gives it to the viewfinder and then disposes the returned .NET object
	/// (the viewfinder keeps the native effect), so return a new instance from each call.</returns>
	/// <remarks>
	/// <para>The toolkit calls it on the main thread when the viewfinder starts showing this effect, and again after each <see cref="InvalidatePreviewEffect"/> call.
	/// The viewfinder starts showing it when the preview starts, when the camera switches, when you set <see cref="Views.CameraView.PreviewEffect"/> while the preview runs,
	/// and when the camera session binds again (a video recording starts or stops, or the capture resolution or extension mode changes).
	/// Keep it fast: it runs on the UI thread.</para>
	/// <para>While the effect is set, the viewfinder draws through a <c>TextureView</c> (<c>PreviewView.ImplementationMode.Compatible</c>),
	/// because a <c>SurfaceView</c> isn't drawn through the view's <c>RenderEffect</c>.</para>
	/// <para>If it throws, the viewfinder shows the preview without an effect, and the view raises <see cref="Views.CameraView.ErrorOccurred"/>
	/// with a <see cref="CameraPreviewEffectException"/> for the first failure of the session. The next <see cref="InvalidatePreviewEffect"/> call tries again.</para>
	/// </remarks>
	protected abstract RenderEffect? CreateRenderEffect();

	internal RenderEffect? CreateRenderEffectForViewfinder() => CreateRenderEffect();
}
