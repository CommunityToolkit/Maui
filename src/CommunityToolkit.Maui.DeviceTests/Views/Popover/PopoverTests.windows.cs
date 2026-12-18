using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	[Fact]
	public Task HidingTheFlyoutOutsideOfThePopoverCompletesWithDismissedByUser() => RunWithAnchorAsync(async (_, anchor) =>
	{
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		var showTask = popover.ShowAsync(anchor);
		await AssertNativePopoverIsShownAsync(getPresenter(), true);

		getPresenter().NativeFlyout?.Hide();
		var result = await showTask.WaitAsync(TimeSpan.FromMilliseconds(nativeStateTimeout));

		Assert.Equal(PopoverCloseReason.DismissedByUser, result.CloseReason);
		Assert.False(popover.IsOpen);
	});

	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.NativeFlyout?.IsOpen is true;

	static Rect GetNativePopoverBoundsInWindow(PopoverPresenter presenter) => throw new NotImplementedException();

	static Rect GetAnchorBoundsInWindow(View anchor) => throw new NotImplementedException();

	static Rect GetWindowBounds(View anchor) => throw new NotImplementedException();

	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInWindowAsync(page, page, _ => scenario());
}
