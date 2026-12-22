using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Views;

interface IPopoverPresenter
{
	// Only what the platform knows: whether the anchor's platform view is attached, shown, laid out and at least partly inside its window
	PopoverAnchorAvailability GetAnchorAvailability(View anchor);

	// Completes once the native popover is visible. The token is honored only until the native presentation starts: once started, a native presentation finishes. Throws (after cleaning up) when the native popover can't be shown
	Task ShowAsync(PopoverPresentationRequest request);

	// Completes once the native popover is gone; succeeds when it is already gone; never calls HandleNativePopoverClosed afterwards
	Task HideAsync();
}

sealed record PopoverPresentationRequest(
	Popover Popover,
	View Anchor,
	PopoverOptions Options,
	bool IsRightToLeft,
	Action<PopoverCloseReason> HandleNativePopoverClosed,
	Action HandleAnchorUnavailable,
	CancellationToken Token);