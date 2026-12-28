namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Why a popover closed.
/// </summary>
public enum PopoverCloseReason
{
	/// <summary>
	/// The reason is not known.
	/// </summary>
	Unknown = 0,

	/// <summary>
	/// The app called <c>CloseAsync</c> or <c>TryCloseAsync</c>.
	/// </summary>
	ClosedByApp = 1,

	/// <summary>
	/// The user tapped or clicked outside of the popover, pressed the back button on Android, or pressed Escape on Windows or on Android 13 and later.
	/// </summary>
	DismissedByUser = 2,

	/// <summary>
	/// The anchor was removed from its window, for example because the app navigated away from its page.
	/// </summary>
	AnchorUnloaded = 3,

	/// <summary>
	/// The window of the anchor was destroyed.
	/// </summary>
	WindowDestroyed = 4,

	/// <summary>
	/// The anchor is still in its window, but the popover can no longer point at it: the anchor or one of its parents was hidden, its size became zero, or it was scrolled or moved entirely out of the window. On Windows, also when the window changes size, because WinUI closes an open flyout then.
	/// </summary>
	AnchorUnavailable = 5
}