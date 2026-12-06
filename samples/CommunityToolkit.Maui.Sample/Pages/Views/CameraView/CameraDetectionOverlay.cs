namespace CommunityToolkit.Maui.Sample.Pages.Views;

static class CameraDetectionOverlay
{
	public static RectF GetPreviewBounds(RectF bounds, int rotation, bool isSourceMirrored, bool isPreviewMirrored)
	{
		if (isSourceMirrored)
		{
			bounds.X = 1 - bounds.Right;
		}

		bounds = rotation switch
		{
			0 => bounds,
			90 => new RectF(1 - bounds.Bottom, bounds.X, bounds.Height, bounds.Width),
			180 => new RectF(1 - bounds.Right, 1 - bounds.Bottom, bounds.Width, bounds.Height),
			270 => new RectF(bounds.Y, 1 - bounds.Right, bounds.Height, bounds.Width),
			_ => throw new NotSupportedException("Expected a preview rotation of 0, 90, 180 or 270 degrees.")
		};
		if (isPreviewMirrored)
		{
			bounds.X = 1 - bounds.Right;
		}

		return bounds;
	}
}