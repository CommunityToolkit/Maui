using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using WFlyoutPresenter = Microsoft.UI.Xaml.Controls.FlyoutPresenter;
using WFlyoutPlacementMode = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WRect = Windows.Foundation.Rect;
using WVisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	[Fact]
	public Task HidingTheFlyoutOutsideOfThePopoverCompletesWithDismissedByUser() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Act
		getPresenter().NativeFlyout?.Hide();
		var result = await WaitForStepAsync(showTask, "ShowAsync after the flyout was hidden");

		// Assert
		Assert.Equal(PopoverCloseReason.DismissedByUser, result.CloseReason);
		Assert.False(popover.IsOpen);
	});

	// Hide() raises Closing like Escape and a click outside do, so this covers the gate for all three
	[Fact]
	public Task AFlyoutThatCannotBeDismissedStaysOpenWhenHidden() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { CanBeDismissedByTappingOutsideOfPopover = false });
		var presenter = getPresenter();

		// Act
		presenter.NativeFlyout?.Hide();

		// Assert
		Assert.True(IsNativePopoverShown(presenter));
		Assert.True(popover.IsOpen);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		await AssertNativePopoverIsShownAsync(presenter, false);
	});

	[Fact]
	public Task LeadingAndTrailingAreNotMirroredTwice() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Leading });
		await WaitUntilTheFlyoutStopsMovingAsync(getPresenter());
		var requestedPlacementMode = getPresenter().RequestedPlacementMode;
		var side = GetSideOfAnchor(GetNativePopoverBoundsInWindow(getPresenter()), GetAnchorBoundsInWindow(anchor));

		// Assert
		Assert.Equal(WFlyoutPlacementMode.Left, requestedPlacementMode);
		Assert.Equal(PopoverSide.Right, side);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, anchorFlowDirection: FlowDirection.RightToLeft);

	[Fact]
	public Task OpenedIsRaisedAfterTheFlyoutOpened() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var isFlyoutOpenInOpened = false;
		popover.Opened += (_, _) => isFlyoutOpenInOpened = getPresenter().NativeFlyout?.IsOpen is true;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		Assert.True(isFlyoutOpenInOpened);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	// WinUI decides what happens to an open flyout when its window shrinks, and no documentation says what: this test records it and asserts only that a flyout that stays open stays inside the window
	[Fact]
	public Task WindowResizeWhileOpenKeepsTheFlyoutInsideTheWindow() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		var window = anchor.Window ?? throw new InvalidOperationException("The anchor has no window.");
		var windowBoundsBeforeResize = GetWindowBounds(anchor);
		await WaitUntilTheFlyoutStopsMovingAsync(getPresenter());

		// Act
		window.Width = windowBoundsBeforeResize.Width - 150;
		window.Height = windowBoundsBeforeResize.Height - 150;
		await AssertionExtensions.AssertEventually(
			() => !popover.IsOpen || GetWindowBounds(anchor).Width < windowBoundsBeforeResize.Width,
			nativeStateTimeout,
			message: "The window was not resized.");

		// Assert
		if (!popover.IsOpen)
		{
			var result = await WaitForStepAsync(showTask, "ShowAsync after the resize");
			Assert.NotEqual(PopoverCloseReason.AnchorUnavailable, result.CloseReason);
			throw new SkipException($"WinUI closed the flyout when the window was resized ({result.CloseReason}).");
		}

		await WaitUntilTheFlyoutStopsMovingAsync(getPresenter());
		var windowBounds = GetWindowBounds(anchor);
		var flyoutBounds = GetNativePopoverBoundsInWindow(getPresenter());
		Assert.True(IsInside(flyoutBounds, windowBounds),
			$"The flyout {flyoutBounds} is not inside the window {windowBounds}.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task WindowShrinkWithTheAnchorAtTheBottomRightKeepsThePopoverOpen() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out _, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		var window = anchor.Window ?? throw new InvalidOperationException("The anchor has no window.");
		var windowBoundsBeforeResize = GetWindowBounds(anchor);

		// Act
		window.Width = windowBoundsBeforeResize.Width - 300;
		window.Height = windowBoundsBeforeResize.Height - 300;
		await AssertionExtensions.AssertEventually(
			() => GetWindowBounds(anchor).Width < windowBoundsBeforeResize.Width && IsInside(GetAnchorBoundsInWindow(anchor), GetWindowBounds(anchor)),
			nativeStateTimeout,
			message: "The window was not resized and laid out.");

		// Assert
		if (!popover.IsOpen)
		{
			var dismissedResult = await WaitForStepAsync(showTask, "ShowAsync after the resize");
			Assert.NotEqual(PopoverCloseReason.AnchorUnavailable, dismissedResult.CloseReason);
			throw new SkipException($"WinUI closed the flyout when the window was resized ({dismissedResult.CloseReason}).");
		}

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
	}, horizontalOptions: LayoutOptions.End, verticalOptions: LayoutOptions.End);

	// Layout rounding and single-precision transforms put an edge that touches the window up to a fraction of a DIP outside it
	static bool IsInside(Rect bounds, Rect windowBounds) =>
		bounds.Left >= windowBounds.Left - 1 && bounds.Top >= windowBounds.Top - 1
		&& bounds.Right <= windowBounds.Right + 1 && bounds.Bottom <= windowBounds.Bottom + 1;

	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.NativeFlyout?.IsOpen is true;

	static Rect GetNativePopoverBoundsInWindow(PopoverPresenter presenter)
	{
		if (presenter.NativeFlyout?.Content is not WFrameworkElement content)
		{
			throw new InvalidOperationException("The flyout is not shown.");
		}

		// The FlyoutPresenter is the body of the flyout: its border and background surround the popover content
		var body = FindFlyoutPresenter(content) ?? content;
		return GetBoundsInWindow(body);
	}

	// The open transition slides the flyout in by 50 DIP, and TransformToVisual includes that offset
	static Task WaitUntilTheFlyoutStopsMovingAsync(PopoverPresenter presenter)
	{
		Rect? previousBounds = null;

		return AssertionExtensions.AssertEventually(
			() =>
			{
				var bounds = GetNativePopoverBoundsInWindow(presenter);
				var hasStopped = bounds == previousBounds;
				previousBounds = bounds;
				return hasStopped;
			},
			nativeStateTimeout,
			message: "The flyout did not stop moving.");
	}

	static Rect GetAnchorBoundsInWindow(View anchor) =>
		GetBoundsInWindow(anchor.Handler?.PlatformView as WFrameworkElement ?? throw new InvalidOperationException("The anchor has no platform view."));

	static Rect GetWindowBounds(View anchor)
	{
		var xamlRoot = (anchor.Handler?.PlatformView as WFrameworkElement)?.XamlRoot ?? throw new InvalidOperationException("The anchor is not in a window.");
		return new Rect(0, 0, xamlRoot.Size.Width, xamlRoot.Size.Height);
	}

	static WFlyoutPresenter? FindFlyoutPresenter(WFrameworkElement content)
	{
		for (var current = WVisualTreeHelper.GetParent(content); current is not null; current = WVisualTreeHelper.GetParent(current))
		{
			if (current is WFlyoutPresenter flyoutPresenter)
			{
				return flyoutPresenter;
			}
		}

		return null;
	}

	static Rect GetBoundsInWindow(WFrameworkElement element)
	{
		var rootElement = element.XamlRoot?.Content ?? throw new InvalidOperationException("The element is not in a window.");
		var bounds = element.TransformToVisual(rootElement).TransformBounds(new WRect(0, 0, element.ActualWidth, element.ActualHeight));

		return new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
	}

	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInWindowAsync(page, page, _ => scenario());
}
