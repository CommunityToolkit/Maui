using CoreImage;

namespace CommunityToolkit.Maui.Core;

public abstract partial class LiveCameraEffectScenario
{
	/// <summary>Transforms a live preview frame before rendering.</summary>
	/// <param name="frame">The borrowed camera image. Keep it open and use it only for this callback.</param>
	/// <returns>An image to render, or null to show the original frame. Ownership of a replacement passes to the toolkit.</returns>
	/// <remarks>Called on the preview rendering thread. The toolkit crops the result to the source frame extent before scaling it for the viewfinder.</remarks>
	protected internal abstract CIImage? ApplyPreviewEffect(CIImage frame);
}
