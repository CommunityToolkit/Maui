namespace CommunityToolkit.Maui.Core.Views;

sealed record RangeSliderTrackShapes
{
	public RangeSliderTrackShapes(double? trackThickness, double? selectedRangeThickness, double? trackCornerRadius, double? selectedRangeCornerRadius, double nativeTrackThickness, double? nativeSelectedRangeCornerRadius = null)
	{
		TrackThickness = trackThickness ?? nativeTrackThickness;
		SelectedRangeThickness = selectedRangeThickness ?? TrackThickness;
		TrackCornerRadius = GetCornerRadius(trackCornerRadius, TrackThickness);
		SelectedRangeCornerRadius = GetCornerRadius(selectedRangeCornerRadius ?? trackCornerRadius ?? nativeSelectedRangeCornerRadius, SelectedRangeThickness);
	}

	public double TrackThickness { get; }

	public double SelectedRangeThickness { get; }

	public double LargestThickness => Math.Max(TrackThickness, SelectedRangeThickness);

	public double TrackCornerRadius { get; }

	public double SelectedRangeCornerRadius { get; }

	public static RangeSliderTrackShapes Create(IRangeSlider rangeSlider, double nativeTrackThickness, double? nativeSelectedRangeCornerRadius = null) =>
		new(rangeSlider.TrackThickness, rangeSlider.SelectedRangeThickness, rangeSlider.TrackCornerRadius, rangeSlider.SelectedRangeCornerRadius, nativeTrackThickness, nativeSelectedRangeCornerRadius);

	// A larger radius draws pointed ends on Windows and breaks the shape on Apple platforms
	static double GetCornerRadius(double? cornerRadius, double thickness) => Math.Min(cornerRadius ?? double.PositiveInfinity, thickness / 2);
}