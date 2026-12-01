using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// The platform files host the page in a Window and say whether the native popover is shown.
[Category(TestCategory.Popover)]
[Collection(TestCollections.DisableParallelization)]
public partial class PopoverTests : PopupWindowHostTestBase
{
	const int nativeStateTimeout = 5000;

	[Fact]
	public Task ShowAsyncShowsTheNativePopoverAndCloseAsyncHidesIt() => RunWithAnchorAsync(async (_, anchor) =>
	{
		var label = new Label { Text = "Popover content" };
		var popover = CreatePopover(out var getPresenter, label);
		var openedCount = 0;
		popover.Opened += (_, _) => openedCount++;

		var showTask = popover.ShowAsync(anchor);
		await AssertNativePopoverIsShownAsync(getPresenter(), true);

		Assert.Equal(1, openedCount);
		Assert.NotNull(label.Handler);

		var presenter = getPresenter();
		await popover.CloseAsync();
		var result = await showTask;

		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		await AssertNativePopoverIsShownAsync(presenter, false);
		Assert.Null(label.Handler);
		Assert.Null(popover.Parent);
	});

	[Fact]
	public Task ShowAsyncReturnsTheResultOfCloseAsync() => RunWithAnchorAsync(async (_, anchor) =>
	{
		var popover = new Popover<string> { Content = new Label { Text = "Popover content" } };

		var showTask = popover.ShowAsync(anchor, new PopoverOptions { Placement = PopoverPlacement.Top });
		await AssertionExtensions.AssertEventually(() => popover.IsOpen, nativeStateTimeout, message: "The popover did not open.");
		await popover.CloseAsync("Result");
		var result = await showTask;

		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		Assert.Equal("Result", result.Result);
	});

	[Fact]
	public Task UnloadingTheAnchorClosesThePopover() => RunWithAnchorAsync(async (page, anchor) =>
	{
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		var showTask = popover.ShowAsync(anchor);
		await AssertNativePopoverIsShownAsync(getPresenter(), true);
		var presenter = getPresenter();

		page.Content = new Label { Text = "Another view" };
		var result = await showTask.WaitAsync(TimeSpan.FromMilliseconds(nativeStateTimeout));

		Assert.Equal(PopoverCloseReason.AnchorUnloaded, result.CloseReason);
		await AssertNativePopoverIsShownAsync(presenter, false);
	});

	[Fact]
	public Task ThePopoverCanBeShownAgainAfterItClosed() => RunWithAnchorAsync(async (_, anchor) =>
	{
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		for (var showCount = 0; showCount < 2; showCount++)
		{
			var showTask = popover.ShowAsync(anchor);
			await AssertNativePopoverIsShownAsync(getPresenter(), true);
			await popover.CloseAsync();
			await showTask;
		}
	});

	static Popover CreatePopover(out Func<PopoverPresenter> getPresenter, View content)
	{
		PopoverPresenter? presenter = null;
		var popover = new Popover
		{
			Content = content,
			CreatePresenter = () => presenter = new PopoverPresenter()
		};

		getPresenter = () => presenter ?? throw new InvalidOperationException("The popover was never shown.");
		return popover;
	}

	static Task AssertNativePopoverIsShownAsync(PopoverPresenter presenter, bool isShown) =>
		AssertionExtensions.AssertEventually(() => IsNativePopoverShown(presenter) == isShown, nativeStateTimeout,
			message: isShown ? "The native popover is not shown." : "The native popover is still shown.");

	Task RunWithAnchorAsync(Func<ContentPage, Button, Task> scenario)
	{
		SetupBuilder();
		var anchor = new Button { Text = "Anchor", HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
		var page = new ContentPage { Content = new Grid { Children = { anchor } } };

		return RunInPageAsync(page, () => scenario(page, anchor));
	}
}
