using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls.Primitives;
using WControl = Microsoft.UI.Xaml.Controls.Control;
using WFlyout = Microsoft.UI.Xaml.Controls.Flyout;
using WFlyoutBase = Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase;
using WFlyoutPresenter = Microsoft.UI.Xaml.Controls.FlyoutPresenter;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WSetter = Microsoft.UI.Xaml.Setter;
using WStyle = Microsoft.UI.Xaml.Style;
using WThickness = Microsoft.UI.Xaml.Thickness;

namespace CommunityToolkit.Maui.Views;

sealed class PopoverPresenter : IPopoverPresenter
{
	WFlyout? flyout;
	TaskCompletionSource? flyoutClosedSource;
	bool isHiddenByApp;
	bool canBeDismissedByUser;
	Action<PopoverCloseReason>? handleNativePopoverClosed;

	internal WFlyout? NativeFlyout => flyout;

	public PopoverAnchorAvailability GetAnchorAvailability(View anchor) => PopoverAnchorAvailability.Available;

	public Task ShowAsync(PopoverPresentationRequest request)
	{
		var (popover, anchor, options, isRightToLeft, handleNativePopoverClosed, _) = request;

		var mauiContext = anchor.Handler?.MauiContext ?? throw new InvalidOperationException("The anchor has no handler.");
		if (anchor.Handler?.PlatformView is not WFrameworkElement anchorElement || anchorElement.XamlRoot is null)
		{
			throw new InvalidOperationException("The anchor is not in a window.");
		}

		var anchoredFlyout = new WFlyout
		{
			Content = popover.ToPlatform(mauiContext),
			FlyoutPresenterStyle = CreatePresenterStyle()
		};
		anchoredFlyout.Closing += OnFlyoutClosing;
		anchoredFlyout.Closed += OnFlyoutClosed;

		flyout = anchoredFlyout;
		flyoutClosedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		isHiddenByApp = false;
		canBeDismissedByUser = options.CanBeDismissedByTappingOutsideOfPopover;
		this.handleNativePopoverClosed = handleNativePopoverClosed;

		anchoredFlyout.ShowAt(anchorElement, new FlyoutShowOptions
		{
			Placement = GetPlacementMode(options.Placement, isRightToLeft)
		});

		return Task.CompletedTask;
	}

	public async Task HideAsync()
	{
		if (flyout is not WFlyout anchoredFlyout || flyoutClosedSource is not TaskCompletionSource closedSource)
		{
			return;
		}

		isHiddenByApp = true;
		anchoredFlyout.Hide();

		await closedSource.Task;
	}

	static WStyle CreatePresenterStyle()
	{
		// The default FlyoutPresenter limits its size and adds padding: the popover sizes to its content and has its own Padding
		var style = new WStyle(typeof(WFlyoutPresenter));
		style.Setters.Add(new WSetter(WFrameworkElement.MaxWidthProperty, double.PositiveInfinity));
		style.Setters.Add(new WSetter(WFrameworkElement.MaxHeightProperty, double.PositiveInfinity));
		style.Setters.Add(new WSetter(WControl.PaddingProperty, new WThickness(0)));

		return style;
	}

	static FlyoutPlacementMode GetPlacementMode(PopoverPlacement placement, bool isRightToLeft) => placement switch
	{
		PopoverPlacement.Top => FlyoutPlacementMode.Top,
		PopoverPlacement.Bottom => FlyoutPlacementMode.Bottom,
		PopoverPlacement.Leading => isRightToLeft ? FlyoutPlacementMode.Right : FlyoutPlacementMode.Left,
		PopoverPlacement.Trailing => isRightToLeft ? FlyoutPlacementMode.Left : FlyoutPlacementMode.Right,
		_ => FlyoutPlacementMode.Auto
	};

	void OnFlyoutClosing(WFlyoutBase sender, FlyoutBaseClosingEventArgs args)
	{
		if (!canBeDismissedByUser && !isHiddenByApp)
		{
			args.Cancel = true;
		}
	}

	void OnFlyoutClosed(object? sender, object e)
	{
		if (flyout is not WFlyout anchoredFlyout)
		{
			return;
		}

		anchoredFlyout.Closing -= OnFlyoutClosing;
		anchoredFlyout.Closed -= OnFlyoutClosed;
		anchoredFlyout.Content = null;

		var wasHiddenByApp = isHiddenByApp;
		var handleDismissal = handleNativePopoverClosed;

		flyout = null;
		handleNativePopoverClosed = null;
		flyoutClosedSource?.TrySetResult();
		flyoutClosedSource = null;

		if (!wasHiddenByApp)
		{
			handleDismissal?.Invoke(PopoverCloseReason.DismissedByUser);
		}
	}
}
