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
	/// The placement is a preference: when there is not enough space on that side inside the window, the <see cref="Popover"/> appears on another side.
	/// The default value is <see cref="PopoverPlacement.Default"/>.
	/// </remarks>
	public PopoverPlacement Placement { get; init; } = PopoverPlacement.Default;

	/// <summary>
	/// Gets a value indicating whether the user can dismiss the <see cref="Popover"/> by tapping outside of it, pressing Escape or, on Android, pressing the back button.
	/// </summary>
	/// <remarks>
	/// While it is <see langword="false"/>, the <see cref="Popover"/> stays open until the app calls <see cref="Popover.CloseAsync(CancellationToken)"/>,
	/// so its content must offer a way to close it. The default value is <see langword="true"/>.
	/// </remarks>
	public bool CanBeDismissedByTappingOutsideOfPopover { get; init; } = true;
}
