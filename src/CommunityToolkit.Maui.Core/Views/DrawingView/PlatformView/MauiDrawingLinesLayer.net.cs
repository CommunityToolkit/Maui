namespace CommunityToolkit.Maui.Core.Views;

sealed partial class MauiDrawingLinesLayer
{
	IDisposable? image;

	static bool TryPrepareImage(MauiDrawingView drawingView, ICanvas canvas, RectF dirtyRect) => false;

	static void PaintImage(ICanvas canvas, RectF dirtyRect, bool clearsImage, Action<ICanvas> draw)
	{
	}

	static void DrawImage(ICanvas canvas)
	{
	}
}
