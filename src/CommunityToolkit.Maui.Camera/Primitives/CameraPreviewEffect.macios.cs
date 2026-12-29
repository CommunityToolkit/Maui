using CoreImage;

namespace CommunityToolkit.Maui.Core;

public abstract partial class CameraPreviewEffect
{
	/// <summary>
	/// Transforms one camera frame before the viewfinder shows it, for example with a <c>CIColorMatrix</c> filter.
	/// </summary>
	/// <param name="frame">The frame, turned and mirrored the way the viewfinder shows it. It is borrowed: use it only during this call, and don't dispose it.</param>
	/// <returns>The image to show; <paramref name="frame"/> itself or <see langword="null"/> shows the frame unchanged. The toolkit crops the result to the
	/// frame's extent, scales it the way <see cref="Views.CameraView.PreviewAspect"/> scales the preview, and disposes a returned image other than <paramref name="frame"/>.</returns>
	/// <remarks>
	/// <para>The toolkit calls it on the main thread for each frame the viewfinder draws, up to 30 times a second. Build a Core Image filter chain here.
	/// Don't render it or wait for anything: Core Image renders the result on the GPU after this method returns.</para>
	/// <para>If it throws, the viewfinder shows the preview without the effect and the view raises <see cref="Views.CameraView.ErrorOccurred"/> with a
	/// <see cref="CameraPreviewEffectException"/> for the first failure of the session. The toolkit calls it again after the next
	/// <see cref="InvalidatePreviewEffect"/> call, preview start or <see cref="Views.CameraView.PreviewEffect"/> change.</para>
	/// <para>The method is public so that unit tests can call it with a <c>CIImage</c> they create.</para>
	/// </remarks>
	public abstract CIImage? ApplyPreviewEffect(CIImage frame);
}