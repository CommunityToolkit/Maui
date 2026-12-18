using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using WFlyout = Microsoft.UI.Xaml.Controls.Flyout;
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

		// Act
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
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
		await GetLaidOutPopoverBoundsInWindowAsync(getPresenter());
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
		var isFlyoutPresenterLoadedInOpened = false;
		// IsOpen is already true right after ShowAt, but WinUI raises its own Opened only once the FlyoutPresenter is loaded
		popover.Opened += (_, _) => isFlyoutPresenterLoadedInOpened = getPresenter().NativeFlyout?.Content is WFrameworkElement content && FindFlyoutPresenter(content)?.IsLoaded is true;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		Assert.True(isFlyoutPresenterLoadedInOpened);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	// Each test opens a window of the system's default size, and AppWindow.Resize sets the outer size, so the XamlRoot is smaller by the window frame
	const double windowFrameTolerance = 60;

	static async Task<Rect> ResizeWindowAsync(View anchor, double width, double height)
	{
		var window = anchor.Window ?? throw new InvalidOperationException("The anchor has no window.");
		window.Width = width;
		window.Height = height;

		Rect? previousWindowBounds = null;
		await AssertionExtensions.AssertEventually(() =>
		{
			var windowBounds = GetWindowBounds(anchor);
			var isResizedAndStill = windowBounds.Width <= width && windowBounds.Width >= width - windowFrameTolerance
				&& windowBounds.Height <= height && windowBounds.Height >= height - windowFrameTolerance
				&& windowBounds == previousWindowBounds
				&& IsInside(GetAnchorBoundsInWindow(anchor), windowBounds);
			previousWindowBounds = windowBounds;
			return isResizedAndStill;
		}, nativeStateTimeout, interval: 100, message: $"The window was not resized to {width} x {height} DIPs and laid out.");

		return GetWindowBounds(anchor);
	}

	// With dismissal off, a popover left outside a shrunk window would take every click and ignore Escape until the window grew again
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task WindowShrinkThatLeavesThePopoverOutsideTheWindowClosesItWithAnchorUnavailable(bool canBeDismissedByTappingOutsideOfPopover) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		await ResizeWindowAsync(anchor, 800, 600);
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Top, CanBeDismissedByTappingOutsideOfPopover = canBeDismissedByTappingOutsideOfPopover });
		var presenter = getPresenter();
		var popoverBoundsBeforeResize = await GetLaidOutPopoverBoundsInWindowAsync(presenter);

		// Act
		var windowBoundsAfterResize = await ResizeWindowAsync(anchor, 500, 400);
		var result = await WaitForStepAsync(showTask, "ShowAsync after the window shrank");

		// Assert
		Assert.False(IsInside(popoverBoundsBeforeResize, windowBoundsAfterResize), $"The popover {popoverBoundsBeforeResize} still fits in the window {windowBoundsAfterResize}, so the window did not shrink past it.");
		Assert.Equal(PopoverAnchorAvailability.Available, presenter.GetAnchorAvailability(anchor));
		Assert.Equal(PopoverCloseReason.AnchorUnavailable, result.CloseReason);
		Assert.False(popover.IsOpen);
		await AssertNativePopoverIsShownAsync(presenter, false);
	}, horizontalOptions: LayoutOptions.End, verticalOptions: LayoutOptions.End);

	[Fact]
	public Task WindowShrinkThatKeepsThePopoverInsideTheWindowKeepsItOpenBesideTheAnchor() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		await ResizeWindowAsync(anchor, 800, 600);
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom, CanBeDismissedByTappingOutsideOfPopover = false });
		var presenter = getPresenter();
		await GetLaidOutPopoverBoundsInWindowAsync(presenter);

		// Act
		var windowBoundsAfterResize = await ResizeWindowAsync(anchor, 500, 400);
		var popoverBoundsAfterResize = await GetLaidOutPopoverBoundsInWindowAsync(presenter);

		// Assert
		Assert.True(popover.IsOpen);
		Assert.True(IsNativePopoverShown(presenter));
		Assert.True(IsInside(popoverBoundsAfterResize, windowBoundsAfterResize), $"The popover {popoverBoundsAfterResize} is not inside the window {windowBoundsAfterResize}.");
		Assert.Equal(PopoverSide.Bottom, GetSideOfAnchor(popoverBoundsAfterResize, GetAnchorBoundsInWindow(anchor)));

		// Act
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
	}, horizontalOptions: LayoutOptions.Start, verticalOptions: LayoutOptions.Start);

	[Fact]
	public Task LongTextWrapsInsideTheWindow() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const double tolerance = 1;
		var oneLineLabel = new Label { Text = "One line" };
		var longLabel = new Label { Text = string.Join(' ', Enumerable.Repeat("This popover explains a setting in a few short sentences.", 8)) };
		var popover = CreatePopover(out var getPresenter, new VerticalStackLayout { Children = { oneLineLabel, longLabel } });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Act
		var bodyBounds = await GetLaidOutPopoverBoundsInWindowAsync(getPresenter());
		var windowBounds = GetWindowBounds(anchor);
		var oneLineHeight = oneLineLabel.Height;
		var longLabelHeight = longLabel.Height;
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.True(oneLineHeight > 0 && longLabelHeight > 1.5 * oneLineHeight, $"The long text is {longLabelHeight} DIPs high and one line is {oneLineHeight} DIPs, so it did not wrap.");
		Assert.True(windowBounds.Inflate(tolerance, tolerance).Contains(bodyBounds), $"The popover {bodyBounds} is not inside the window {windowBounds}.");
	});

	// Layout rounding and single-precision transforms put an edge that touches the window up to a fraction of a DIP outside it
	static bool IsInside(Rect bounds, Rect windowBounds) =>
		bounds.Left >= windowBounds.Left - 1 && bounds.Top >= windowBounds.Top - 1
		&& bounds.Right <= windowBounds.Right + 1 && bounds.Bottom <= windowBounds.Bottom + 1;

	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.NativeFlyout?.IsOpen is true;

	static object? GetNativePopover(PopoverPresenter presenter) => presenter.NativeFlyout;

	static bool IsShown(object nativePopover) => nativePopover is WFlyout { IsOpen: true };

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
