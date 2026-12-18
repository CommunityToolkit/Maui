namespace CommunityToolkit.Maui.Core;

/// <summary>
/// The side of its anchor on which a popover prefers to appear.
/// </summary>
public enum PopoverPlacement
{
	/// <summary>
	/// Below the anchor when it fits on Android; any side that fits on iOS and Mac Catalyst, where UIKit chooses; WinUI's automatic placement on Windows.
	/// </summary>
	Default = 0,

	/// <summary>
	/// Above the anchor.
	/// </summary>
	Top = 1,

	/// <summary>
	/// Below the anchor.
	/// </summary>
	Bottom = 2,

	/// <summary>
	/// Before the anchor in the reading direction: left of the anchor in a left-to-right layout, right of it in a right-to-left layout.
	/// </summary>
	Leading = 3,

	/// <summary>
	/// After the anchor in the reading direction: right of the anchor in a left-to-right layout, left of it in a right-to-left layout.
	/// </summary>
	Trailing = 4
}
