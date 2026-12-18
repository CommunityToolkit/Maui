namespace CommunityToolkit.Maui.Views;

sealed class PopoverPresenter : IPopoverPresenter
{
	public PopoverAnchorAvailability GetAnchorAvailability(View anchor) => PopoverAnchorAvailability.Available;

	public Task ShowAsync(PopoverPresentationRequest request) =>
		throw new PlatformNotSupportedException($"{nameof(Popover)} is supported on Android, iOS, Mac Catalyst and Windows.");

	public Task HideAsync() => Task.CompletedTask;
}
