using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	[Fact]
	public Task DismissingThePopupWindowCompletesWithDismissedByUser() => RunWithAnchorAsync(async (_, anchor) =>
	{
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		var showTask = popover.ShowAsync(anchor);
		await AssertNativePopoverIsShownAsync(getPresenter(), true);
		var presenter = getPresenter();

		presenter.NativePopupWindow?.Dismiss();
		var result = await showTask.WaitAsync(TimeSpan.FromMilliseconds(nativeStateTimeout));

		Assert.Equal(PopoverCloseReason.DismissedByUser, result.CloseReason);
		Assert.False(popover.IsOpen);
	});

	[Fact]
	public Task APopoverThatCannotBeDismissedByTheUserStaysShown() => RunWithAnchorAsync(async (_, anchor) =>
	{
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		var showTask = popover.ShowAsync(anchor, new PopoverOptions { CanBeDismissedByTappingOutsideOfPopover = false });
		await AssertNativePopoverIsShownAsync(getPresenter(), true);
		var presenter = getPresenter();

		presenter.NativePopupWindow?.Dismiss();

		Assert.True(IsNativePopoverShown(presenter));
		Assert.True(popover.IsOpen);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		await AssertNativePopoverIsShownAsync(presenter, false);
	});

	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.NativePopupWindow?.IsShowing is true;

	static Rect GetNativePopoverBoundsInWindow(PopoverPresenter presenter) => throw new NotImplementedException();

	static Rect GetAnchorBoundsInWindow(View anchor) => throw new NotImplementedException();

	static Rect GetWindowBounds(View anchor) => throw new NotImplementedException();

	// The ContentPage is attached to the activity the way a hosted Shell is, so the anchor has a platform view in a window
	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInWindowAsync(page, page, hostShell: true, _ => scenario());
}
