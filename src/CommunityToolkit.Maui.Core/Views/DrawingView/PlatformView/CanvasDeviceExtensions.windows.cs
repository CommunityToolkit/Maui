using Microsoft.Graphics.Canvas;

namespace CommunityToolkit.Maui.Core.Views;

static class CanvasDeviceExtensions
{
	// The largest texture of Direct3D. A device that renders in software reports 8,388,608 pixels, but a bitmap of such a size takes too much memory.
	const int largestTextureSize = 16_384;

	public static int GetLargestUsefulBitmapSize(this CanvasDevice device) => Math.Min(device.MaximumBitmapSizeInPixels, largestTextureSize);
}
