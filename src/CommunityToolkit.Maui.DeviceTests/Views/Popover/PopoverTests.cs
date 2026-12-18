using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// The platform files host the page in a Window, say whether the native popover is shown and measure it.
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

		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		await AssertNativePopoverIsShownAsync(getPresenter(), true);

		Assert.Equal(1, openedCount);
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

		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Top });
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

	static Task<Task<IPopoverResult>> ShowAndWaitUntilOpenedAsync(Popover popover, View anchor, PopoverOptions? options = null) =>
		ShowAndWaitUntilOpenedAsync(popover, () => popover.ShowAsync(anchor, options));

	static Task<Task<IPopoverResult<T>>> ShowAndWaitUntilOpenedAsync<T>(Popover<T> popover, View anchor, PopoverOptions? options = null) =>
		ShowAndWaitUntilOpenedAsync(popover, () => popover.ShowAsync(anchor, options));

	// Opened is subscribed before ShowAsync, so a popover that opens at once is not missed
	static async Task<Task<TShowResult>> ShowAndWaitUntilOpenedAsync<TShowResult>(Popover popover, Func<Task<TShowResult>> showAsync)
	{
		var openedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		popover.Opened += OnOpened;

		try
		{
			var showTask = showAsync();
			var firstCompletedTask = await Task.WhenAny(openedSource.Task, showTask).WaitAsync(TimeSpan.FromMilliseconds(nativeStateTimeout));
			if (firstCompletedTask == showTask)
			{
				await showTask;
			}

			return showTask;
		}
		catch (TimeoutException exception)
		{
			throw new TimeoutException($"The popover was not opened in {nativeStateTimeout} ms.", exception);
		}
		finally
		{
			popover.Opened -= OnOpened;
		}

		void OnOpened(object? sender, EventArgs e) => openedSource.TrySetResult();
	}

	// The side is measured by geometry, so it is the same on every platform, also where the native popover draws no arrow
	static PopoverSide GetSideOfAnchor(Rect popoverBounds, Rect anchorBounds)
	{
		const double tolerance = 1;

		if (popoverBounds.Bottom <= anchorBounds.Top + tolerance)
		{
			return PopoverSide.Top;
		}

		if (popoverBounds.Top >= anchorBounds.Bottom - tolerance)
		{
			return PopoverSide.Bottom;
		}

		if (popoverBounds.Right <= anchorBounds.Left + tolerance)
		{
			return PopoverSide.Left;
		}

		if (popoverBounds.Left >= anchorBounds.Right - tolerance)
		{
			return PopoverSide.Right;
		}

		throw new InvalidOperationException($"The popover {popoverBounds} is not on a side of the anchor {anchorBounds}.");
	}

	Task RunWithAnchorAsync(
		Func<ContentPage, Button, Task> scenario,
		LayoutOptions? horizontalOptions = null,
		LayoutOptions? verticalOptions = null,
		FlowDirection pageFlowDirection = FlowDirection.MatchParent,
		FlowDirection anchorFlowDirection = FlowDirection.MatchParent)
	{
		SetupBuilder();
		var anchor = new Button
		{
			Text = "Anchor",
			WidthRequest = 60,
			HeightRequest = 40,
			FlowDirection = anchorFlowDirection,
			HorizontalOptions = horizontalOptions ?? LayoutOptions.Center,
			VerticalOptions = verticalOptions ?? LayoutOptions.Center
		};
		var page = new ContentPage { FlowDirection = pageFlowDirection, Padding = 0, Content = new Grid { Children = { anchor } } };

		return RunInPageAsync(page, () => WaitForStepAsync(scenario(page, anchor), "the test", scenarioTimeout));
	}

	Task RunWithAnchorInScrollViewAsync(Func<ContentPage, ScrollView, Button, Task> scenario, double anchorY)
	{
		SetupBuilder();
		var anchor = new Button { Text = "Anchor", WidthRequest = 60, HeightRequest = 40, HorizontalOptions = LayoutOptions.Center };
		var spacer = new BoxView { HeightRequest = anchorY, Color = Colors.Transparent };
		var scrollView = new ScrollView { Content = new VerticalStackLayout { Children = { spacer, anchor } } };
		var page = new ContentPage { Padding = 0, Content = scrollView };

		return RunInPageAsync(page, () => WaitForStepAsync(scenario(page, scrollView, anchor), "the test", scenarioTimeout));
	}
}
