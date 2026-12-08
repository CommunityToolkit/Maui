using CoreImage;

namespace CommunityToolkit.Maui.Core;

public abstract partial class PreviewEffectCameraScenario
{
	/// <summary>Transforms one preview frame before the viewfinder shows it, for example with a <c>CIColorMatrix</c> filter.</summary>
	/// <param name="frame">The frame, turned and mirrored the way the viewfinder shows it. It is borrowed: use it only during this call and don't dispose it.</param>
	/// <returns>The image to show, <paramref name="frame"/> itself, or <see langword="null"/> to show the frame unchanged. The toolkit crops the result to the frame's extent,
	/// scales it to fill the viewfinder, and disposes a returned image other than <paramref name="frame"/>.</returns>
	/// <remarks>Called on the main thread for each frame the viewfinder draws, up to 30 times a second, so build a filter chain here and don't render.
	/// Not called before <see cref="CameraScenario.OnAttached"/> returns, or during or after <see cref="CameraScenario.OnDetached"/>. If it throws, the effect stops for the rest
	/// of the session, the viewfinder shows the preview unchanged, and <see cref="Views.CameraView.ErrorOccurred"/> reports a <see cref="CameraScenarioException"/>.</remarks>
	public abstract CIImage? ApplyPreviewEffect(CIImage frame);
}
