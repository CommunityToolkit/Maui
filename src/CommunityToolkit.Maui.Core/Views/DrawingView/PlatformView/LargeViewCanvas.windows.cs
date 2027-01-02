using Microsoft.Maui.Graphics.Win2D;
using WSize = Windows.Foundation.Size;

namespace CommunityToolkit.Maui.Core.Views;

// .NET MAUI uses CanvasSize for the bitmap of shadows and blurs, which must not be larger than the largest bitmap of the device, and for the bounds of
// each clip, which must reach the end of the view
sealed partial class LargeViewCanvas : W2DCanvas
{
	public WSize ViewSize { get; set; }

	public override void ClipPath(PathF path, WindingMode windingMode = WindingMode.NonZero) => ClipWithinView(() => base.ClipPath(path, windingMode));

	public override void ClipRectangle(float x, float y, float width, float height) => ClipWithinView(() => base.ClipRectangle(x, y, width, height));

	public override void SubtractFromClip(float x, float y, float width, float height) => ClipWithinView(() => base.SubtractFromClip(x, y, width, height));

	void ClipWithinView(Action clip)
	{
		var bitmapSize = CanvasSize;
		CanvasSize = ViewSize;
		try
		{
			clip();
		}
		finally
		{
			CanvasSize = bitmapSize;
		}
	}
}
