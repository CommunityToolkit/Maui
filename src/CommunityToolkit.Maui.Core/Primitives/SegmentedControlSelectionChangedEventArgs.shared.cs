namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Event args of the SegmentedControl's SelectionChanged event.
/// </summary>
/// <param name="previousSelectedIndex">The index of the segment that was selected before, or -1 when no segment was selected.</param>
/// <param name="selectedIndex">The index of the selected segment, or -1 when no segment is selected.</param>
public class SegmentedControlSelectionChangedEventArgs(int previousSelectedIndex, int selectedIndex) : EventArgs
{
	/// <summary>
	/// Gets the index of the segment that was selected before, or -1 when no segment was selected.
	/// </summary>
	public int PreviousSelectedIndex { get; } = previousSelectedIndex;

	/// <summary>
	/// Gets the index of the selected segment, or -1 when no segment is selected.
	/// </summary>
	public int SelectedIndex { get; } = selectedIndex;
}
