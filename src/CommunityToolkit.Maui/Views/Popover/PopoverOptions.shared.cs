using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// Options that describe how a <see cref="Popover"/> is shown next to its anchor.
/// </summary>
public sealed record PopoverOptions
{
	/// <summary>
	/// Gets the side of the anchor on which the <see cref="Popover"/> prefers to appear.
	/// </summary>
	/// <remarks>
	/// It is a preference: when that side has no room, the popover uses another side, and when no side has room, it shrinks to fit. Android, iOS and Mac Catalyst then use the first side beside the anchor where wrapped text still shows completely, or else the side where most of the popover fits. Windows uses the preferred side, or the opposite one when that has more room.
	/// While the popover is open, Android places it again by the same rules when its room changes, so it can move to another side. iOS keeps it on the side it opened on and shrinks it to the room left there, as UIKit's own popovers do. Windows keeps it where it opened when the anchor moves, and closes it with <see cref="PopoverCloseReason.AnchorUnavailable"/> when the window changes size.
	/// Use a ScrollView for content that can be larger than the window.
	/// The default value is <see cref="PopoverPlacement.Default"/>.
	/// </remarks>
	public PopoverPlacement Placement { get; init; } = PopoverPlacement.Default;

	/// <summary>
	/// Gets a value indicating whether the user can dismiss the <see cref="Popover"/> by tapping or clicking outside of it, by pressing the back button on Android, or by pressing Escape on Windows or on Android 13 and later.
	/// </summary>
	/// <remarks>
	/// While it is <see langword="false"/>, none of these close the popover, as with Popup's CanBeDismissedByTappingOutsideOfPopup, so its content must offer a way to close it.
	/// The default value is <see langword="true"/>.
	/// </remarks>
	public bool CanBeDismissedByTappingOutsideOfPopover { get; init; } = true;
}