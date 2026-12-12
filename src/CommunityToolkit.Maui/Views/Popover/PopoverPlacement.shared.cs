namespace CommunityToolkit.Maui.Views;

/// <summary>
/// The side of its anchor on which a <see cref="Popover"/> appears.
/// </summary>
public enum PopoverPlacement
{
	/// <summary>
	/// The platform chooses the side: below the anchor when there is space on Android, and the native choice on iOS, Mac Catalyst and Windows.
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
	/// Before the anchor in the reading direction: left of the anchor in a left-to-right layout and right of it in a right-to-left layout.
	/// </summary>
	Leading = 3,

	/// <summary>
	/// After the anchor in the reading direction: right of the anchor in a left-to-right layout and left of it in a right-to-left layout.
	/// </summary>
	Trailing = 4
}
