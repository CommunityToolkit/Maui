namespace CommunityToolkit.Maui.Core;

/// <summary>
/// A horizontal row of mutually exclusive segments, of which at most one is selected.
/// </summary>
public interface ISegmentedControl : IView
{
	/// <summary>
	/// Gets the text of each segment, in display order.
	/// </summary>
	IReadOnlyList<string> Segments { get; }

	/// <summary>
	/// Gets or sets the index of the selected segment in <see cref="Segments"/>, or -1 when no segment is selected.
	/// </summary>
	/// <remarks>
	/// The handler sets it when the user selects a segment.
	/// </remarks>
	int SelectedIndex { get; set; }

	/// <summary>
	/// Gets the color of the text of the segments that are not selected, or <see langword="null"/> for the platform's default color.
	/// </summary>
	Color? TextColor { get; }

	/// <summary>
	/// Gets the color of the text of the selected segment, or <see langword="null"/> for <see cref="TextColor"/> or the platform's default color.
	/// </summary>
	Color? SelectedTextColor { get; }

	/// <summary>
	/// Gets the color of the background of the selected segment, or <see langword="null"/> for the platform's default color.
	/// </summary>
	Color? SelectedSegmentColor { get; }
}