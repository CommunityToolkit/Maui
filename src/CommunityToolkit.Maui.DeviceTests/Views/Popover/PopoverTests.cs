using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// The platform files host the page in a Window and say whether the native popover is shown.
[Category(TestCategory.Popover)]
[Collection(TestCollections.DisableParallelization)]
public partial class PopoverTests : PopupWindowHostTestBase
{
	const int nativeStateTimeout = 5000;
	const int scenarioTimeout = 30000;

	[Fact]
	public Task ShowAsyncShowsTheNativePopoverAndCloseAsyncHidesIt() => RunWithAnchorAsync(async (_, anchor) =>
	{
		var label = new Label { Text = "Popover content" };
		var popover = CreatePopover(out var getPresenter, label);
		var openedCount = 0;
		popover.Opened += (_, _) => openedCount++;

		var showTask = popover.ShowAsync(anchor);
		await AssertNativePopoverIsShownAsync(getPresenter(), true);

		await AssertionExtensions.AssertEventually(() => openedCount is 1, nativeStateTimeout, message: "Opened was not raised once.");
		Assert.NotNull(label.Handler);

		var presenter = getPresenter();
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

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
		await WaitForStepAsync(popover.CloseAsync("Result"), "CloseAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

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
		var result = await WaitForStepAsync(showTask, "ShowAsync after the anchor was unloaded");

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
			await WaitForStepAsync(popover.CloseAsync(), $"CloseAsync #{showCount + 1}");
			await WaitForStepAsync(showTask, $"ShowAsync #{showCount + 1} after CloseAsync");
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

	// A popover that never finishes opening or closing fails the test with the step, instead of hanging the whole test run
	static async Task WaitForStepAsync(Task step, string description, int timeout = nativeStateTimeout)
	{
		try
		{
			await step.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		}
		catch (TimeoutException exception)
		{
			throw new TimeoutException($"{description} did not complete in {timeout} ms.", exception);
		}
	}

	static async Task<T> WaitForStepAsync<T>(Task<T> step, string description, int timeout = nativeStateTimeout)
	{
		await WaitForStepAsync((Task)step, description, timeout);
		return await step;
	}

	Task RunWithAnchorAsync(Func<ContentPage, Button, Task> scenario)
	{
		SetupBuilder();
		var anchor = new Button { Text = "Anchor", HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
		var page = new ContentPage { Content = new Grid { Children = { anchor } } };

		return RunInPageAsync(page, () => WaitForStepAsync(scenario(page, anchor), "the test", scenarioTimeout));
	}
}
