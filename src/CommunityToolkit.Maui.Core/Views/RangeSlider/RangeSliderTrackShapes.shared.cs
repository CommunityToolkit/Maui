namespace CommunityToolkit.Maui.Core.Views;

sealed record RangeSliderTrackShapes
{
	public RangeSliderTrackShapes(double? trackThickness, double? selectedTrackThickness, double? trackCornerRadius, double? selectedTrackCornerRadius, double nativeTrackThickness, double? nativeSelectedTrackCornerRadius = null)
	{
		TrackThickness = trackThickness ?? nativeTrackThickness;
		SelectedTrackThickness = selectedTrackThickness ?? TrackThickness;
		TrackCornerRadius = GetCornerRadius(trackCornerRadius, TrackThickness);
		SelectedTrackCornerRadius = GetCornerRadius(selectedTrackCornerRadius ?? trackCornerRadius ?? nativeSelectedTrackCornerRadius, SelectedTrackThickness);
	}

	public double TrackThickness { get; }

	public double SelectedTrackThickness { get; }

	public double LargestThickness => Math.Max(TrackThickness, SelectedTrackThickness);

	public double TrackCornerRadius { get; }

	public double SelectedTrackCornerRadius { get; }

	// A larger radius draws pointed ends on Windows and breaks the shape on Apple platforms
	static double GetCornerRadius(double? cornerRadius, double thickness) => Math.Min(cornerRadius ?? double.PositiveInfinity, thickness / 2);
}