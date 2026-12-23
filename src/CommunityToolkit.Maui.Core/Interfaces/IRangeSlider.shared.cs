namespace CommunityToolkit.Maui.Core;

/// <summary>A slider with two thumbs, with which the user selects a range of numbers.</summary>
public interface IRangeSlider : IView
{
	/// <summary>Gets the lowest value the user can select.</summary>
	double Minimum { get; }

	/// <summary>Gets the highest value the user can select.</summary>
	double Maximum { get; }

	/// <summary>Gets the distance between two values that the user can select, counted from <see cref="Minimum"/>, or <see langword="null"/> for any value.</summary>
	double? StepSize { get; }

	/// <summary>Gets or sets the value of the lower thumb. The handler sets it when the user moves a thumb.</summary>
	double LowerValue { get; set; }

	/// <summary>Gets or sets the value of the upper thumb. The handler sets it when the user moves a thumb.</summary>
	double UpperValue { get; set; }

	/// <summary>Gets the color of the track outside the two thumbs, or <see langword="null"/> for the platform's color.</summary>
	Color? TrackColor { get; }

	/// <summary>Gets the color of the track between the two thumbs, or <see langword="null"/> for the platform's color.</summary>
	Color? SelectedTrackColor { get; }

	/// <summary>Gets the color of the lower thumb, or <see langword="null"/> for the platform's color.</summary>
	Color? LowerThumbColor { get; }

	/// <summary>Gets the color of the upper thumb, or <see langword="null"/> for the platform's color.</summary>
	Color? UpperThumbColor { get; }

	/// <summary>Gets the thickness of the track in device-independent units, or <see langword="null"/> for the platform's thickness.</summary>
	double? TrackThickness { get; }

	/// <summary>Gets the thickness of the track between the two thumbs in device-independent units, or <see langword="null"/> for the thickness of the rest of the track.</summary>
	double? SelectedTrackThickness { get; }

	/// <summary>Gets the radius of the corners at both ends of the track in device-independent units, or <see langword="null"/> for the platform's shape, which is fully round.</summary>
	double? TrackCornerRadius { get; }

	/// <summary>Gets the radius of the corners at both ends of the track between the two thumbs in device-independent units, or <see langword="null"/> for <see cref="TrackCornerRadius"/>, or the platform's shape when that is <see langword="null"/> too.</summary>
	double? SelectedTrackCornerRadius { get; }

	/// <summary>Gets what a screen reader calls the lower thumb, or <see langword="null"/> for "Range start".</summary>
	string? LowerThumbDescription { get; }

	/// <summary>Gets what a screen reader calls the upper thumb, or <see langword="null"/> for "Range end".</summary>
	string? UpperThumbDescription { get; }

	/// <summary>Reports that the user started to drag a thumb. The handler calls it once per drag, also for a tap.</summary>
	void DragStarted();

	/// <summary>Reports that the drag ended. The handler calls it once per drag.</summary>
	void DragCompleted();
}