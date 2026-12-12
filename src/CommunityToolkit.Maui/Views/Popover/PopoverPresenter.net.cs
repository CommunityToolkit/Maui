namespace CommunityToolkit.Maui.Views;

sealed class PopoverPresenter : IPopoverPresenter
{
	public Task ShowAsync(Popover popover, View anchor, PopoverOptions options, Action handleDismissedByUser, CancellationToken token) =>
		throw new PlatformNotSupportedException($"{nameof(Popover)} is supported on Android, iOS, Mac Catalyst and Windows.");

	public Task HideAsync(CancellationToken token) => Task.CompletedTask;
}
