namespace CommunityToolkit.Maui.Views;

/// <summary>
/// Why a <see cref="Popover"/> closed.
/// </summary>
public enum PopoverCloseReason
{
	/// <summary>
	/// The reason is not known.
	/// </summary>
	Unknown = 0,

	/// <summary>
	/// The app called <see cref="Popover.CloseAsync(CancellationToken)"/> or <see cref="Popover{T}.CloseAsync(T, CancellationToken)"/>.
	/// </summary>
	ClosedByApp = 1,

	/// <summary>
	/// The user tapped outside of the <see cref="Popover"/>, pressed Escape or, on Android, pressed the back button.
	/// </summary>
	DismissedByUser = 2,

	/// <summary>
	/// The anchor was removed from the window.
	/// </summary>
	AnchorUnloaded = 3,

	/// <summary>
	/// The window of the anchor was destroyed.
	/// </summary>
	WindowDestroyed = 4
}
