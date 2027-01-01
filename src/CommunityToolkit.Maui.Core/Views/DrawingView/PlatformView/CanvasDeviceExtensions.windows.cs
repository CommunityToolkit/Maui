using Microsoft.Graphics.Canvas;

namespace CommunityToolkit.Maui.Core.Views;

static class CanvasDeviceExtensions
{
	// Direct3D has no larger texture. A device that renders in software reports millions of pixels, but a bitmap that large takes too much memory,
	// and with the limit of a GPU a large view behaves the same on every machine.
	const int largestDirect3DTextureSize = 16_384;

	public static int GetBitmapSizeLimitInPixels(this CanvasDevice device) => Math.Min(device.MaximumBitmapSizeInPixels, largestDirect3DTextureSize);
}
