using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using CoreGraphics;
using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	const double arrowLength = 13;

	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.ViewController?.PresentingViewController is not null;

	static object? GetNativePopover(PopoverPresenter presenter) => presenter.ViewController;

	static bool IsShown(object nativePopover) => nativePopover is UIViewController { PresentingViewController: not null };

	static Rect GetNativePopoverBoundsInWindow(PopoverPresenter presenter)
	{
		var view = presenter.ViewController?.View ?? throw new InvalidOperationException("The native popover is not shown.");
		var anchorWindow = presenter.PresentationController?.SourceView?.Window ?? throw new InvalidOperationException("The anchor is not in a window.");

		// Since iOS 13 the view of a popover includes its arrow, and its safe area is the body
		var bounds = view.ConvertRectToView(view.SafeAreaLayoutGuide.LayoutFrame, null);

		// Mac Catalyst shows a popover in an NSPopover, which has its own window (WWDC20 session 10143)
		if (view.Window is UIWindow popoverWindow && !ReferenceEquals(popoverWindow, anchorWindow))
		{
			bounds = popoverWindow.ConvertRectToWindow(bounds, anchorWindow);
		}

		return new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
	}

	static Rect GetAnchorBoundsInWindow(View anchor)
	{
		var anchorView = anchor.Handler?.PlatformView as UIView ?? throw new InvalidOperationException("The anchor has no native view.");
		var bounds = anchorView.ConvertRectToView(anchorView.Bounds, null);
		return new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
	}

	static Rect GetWindowBounds(View anchor)
	{
		var window = (anchor.Handler?.PlatformView as UIView)?.Window ?? throw new InvalidOperationException("The anchor is not in a window.");
		return new Rect(window.Bounds.X, window.Bounds.Y, window.Bounds.Width, window.Bounds.Height);
	}

	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInMauiWindowAsync(page, isPagePresentedModally: false, page, _ => scenario());

	[Fact]
	public Task SourceRectIsLeftUnset() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		Assert.True(getPresenter().PresentationController?.SourceRect.IsNull() ?? false);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Theory]
	[InlineData(PopoverPlacement.Top)]
	[InlineData(PopoverPlacement.Bottom)]
	[InlineData(PopoverPlacement.Leading)]
	[InlineData(PopoverPlacement.Trailing)]
	[InlineData(PopoverPlacement.Default)]
	public Task OnlyTheArrowOfTheCalculatedSideIsPermitted(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });

		// Assert
		var presenter = getPresenter();
		var permittedArrowDirections = presenter.PresentationController?.PermittedArrowDirections;
		var side = presenter.CurrentLayout?.Side ?? throw new InvalidOperationException("The presenter has no layout.");
		var expectedArrowDirections = placement is PopoverPlacement.Default ? UIPopoverArrowDirection.Any : side switch
		{
			PopoverSide.Top => UIPopoverArrowDirection.Down,
			PopoverSide.Bottom => UIPopoverArrowDirection.Up,
			PopoverSide.Left => UIPopoverArrowDirection.Right,
			_ => UIPopoverArrowDirection.Left
		};
		Assert.Equal(expectedArrowDirections, permittedArrowDirections);
		if (placement is not PopoverPlacement.Default)
		{
			Assert.Equal(expectedArrowDirections, presenter.PresentationController?.ArrowDirection);
		}

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task PreferredContentSizeMatchesTheCalculatedLayout() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 120, HeightRequest = 70 });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		var presenter = getPresenter();
		var layout = presenter.CurrentLayout ?? throw new InvalidOperationException("The presenter has no layout.");
		var preferredContentSize = presenter.ViewController?.PreferredContentSize ?? throw new InvalidOperationException("The native popover is not shown.");
		Assert.Equal(layout.Bounds.Width, preferredContentSize.Width, 0.5);
		Assert.Equal(layout.Bounds.Height, preferredContentSize.Height, 0.5);

		var nativeBounds = GetNativePopoverBoundsInWindow(presenter);
		Assert.Equal(layout.Bounds.Width, nativeBounds.Width, tolerance: 1.0);
		Assert.Equal(layout.Bounds.Height, nativeBounds.Height, tolerance: 1.0);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task TheArrowUsesThePopoverBackgroundColor() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		popover.BackgroundColor = Colors.Red;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		var backgroundColor = getPresenter().PresentationController?.BackgroundColor ?? throw new InvalidOperationException("The presentation controller has no background color.");
		Assert.Equal(Colors.Red, backgroundColor.ToColor());

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task APopoverThatCannotBeDismissedSetsModalInPresentation(bool canBeDismissed) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { CanBeDismissedByTappingOutsideOfPopover = canBeDismissed });

		// Assert
		var presenter = getPresenter();
		Assert.Equal(!canBeDismissed, presenter.ViewController?.ModalInPresentation);
		Assert.Equal(canBeDismissed, presenter.PresentationController?.Delegate?.ShouldDismiss(presenter.PresentationController));

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Theory]
	[InlineData(PopoverPlacement.Top)]
	[InlineData(PopoverPlacement.Bottom)]
	public Task MeasureTheArrowLength(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });

		// Assert
		var popoverBounds = GetNativePopoverBoundsInWindow(getPresenter());
		var anchorBounds = GetAnchorBoundsInWindow(anchor);
		var distance = placement is PopoverPlacement.Bottom ? popoverBounds.Top - anchorBounds.Bottom : anchorBounds.Top - popoverBounds.Bottom;
		Assert.Equal(arrowLength, distance, tolerance: 2.0);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});
}