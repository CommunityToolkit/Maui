namespace CommunityToolkit.Maui.Animations;

sealed partial class FlipProjection
{
	FlipProjection()
	{
	}

	public static FlipProjection StartTracking(VisualElement view)
	{
		var flipProjection = new FlipProjection();
		flipProjection.StartTrackingPlatformProjection(view);
		return flipProjection;
	}

	public void StopTrackingAndRemoveIfStale(VisualElement view) => StopTrackingAndRemoveStalePlatformProjection(view);

	// WinUI stores PlaneProjection rotations as float, so a double read back from it differs from the view's double
	internal static bool IsWhatMauiWritesFor(VisualElement view, double projectionRotationX, double projectionRotationY, double projectionRotationZ)
	{
		var isViewTurned = view.RotationX != 0 || view.RotationY != 0;

		return isViewTurned
			&& (float)projectionRotationX == (float)-view.RotationX
			&& (float)projectionRotationY == (float)-view.RotationY
			&& (float)projectionRotationZ == (float)-view.Rotation;
	}

	partial void StartTrackingPlatformProjection(VisualElement view);

	partial void StopTrackingAndRemoveStalePlatformProjection(VisualElement view);
}
