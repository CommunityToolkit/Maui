namespace CommunityToolkit.Maui.Views;

interface IPopoverPresenter
{
	// handleDismissedByUser runs once when the user dismisses the native popover, never after HideAsync
	Task ShowAsync(Popover popover, View anchor, PopoverOptions options, Action handleDismissedByUser, CancellationToken token);

	Task HideAsync(CancellationToken token);
}
