using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls.Primitives;
using WControl = Microsoft.UI.Xaml.Controls.Control;
using WDependencyObject = Microsoft.UI.Xaml.DependencyObject;
using WEffectiveViewportChangedEventArgs = Microsoft.UI.Xaml.EffectiveViewportChangedEventArgs;
using WFlyout = Microsoft.UI.Xaml.Controls.Flyout;
using WFlyoutBase = Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase;
using WFlyoutPresenter = Microsoft.UI.Xaml.Controls.FlyoutPresenter;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WRect = Windows.Foundation.Rect;
using WRoutedEventArgs = Microsoft.UI.Xaml.RoutedEventArgs;
using WScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility;
using WScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode;
using WScrollViewer = Microsoft.UI.Xaml.Controls.ScrollViewer;
using WSetter = Microsoft.UI.Xaml.Setter;
using WSize = Windows.Foundation.Size;
using WStyle = Microsoft.UI.Xaml.Style;
using WThickness = Microsoft.UI.Xaml.Thickness;
using WUIElement = Microsoft.UI.Xaml.UIElement;
using WVisibility = Microsoft.UI.Xaml.Visibility;
using WVisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;
using WXamlRoot = Microsoft.UI.Xaml.XamlRoot;
using WXamlRootChangedEventArgs = Microsoft.UI.Xaml.XamlRootChangedEventArgs;

namespace CommunityToolkit.Maui.Views;

sealed class PopoverPresenter : IPopoverPresenter
{
	static readonly TimeSpan showTimeout = TimeSpan.FromSeconds(2);
	static readonly TimeSpan hideTimeout = TimeSpan.FromSeconds(2);

	// Layout rounding and single-precision transforms put an edge that touches the window up to a fraction of a DIP outside it
	const double layoutRoundingTolerance = 1;

	WFlyout? flyout;
	WFrameworkElement? anchorElement;
	WXamlRoot? anchorXamlRoot;
	WSize windowSizeWhenShown;
	TaskCompletionSource? flyoutClosedSource;
	TaskCompletionSource? openedOrClosedSource;
	bool isHiddenByApp;
	bool isAnchorUnloaded;
	bool isAnchorUnavailableReported;
	bool canBeDismissedByUser;
	Action<PopoverCloseReason>? handleNativePopoverClosed;
	Action? handleAnchorUnavailable;

	internal WFlyout? NativeFlyout => flyout;

	internal FlyoutPlacementMode? RequestedPlacementMode { get; private set; }

	public PopoverAnchorAvailability GetAnchorAvailability(View anchor)
	{
		if (anchor.Handler?.PlatformView is not WFrameworkElement element)
		{
			return PopoverAnchorAvailability.NotInWindow;
		}

		return GetAnchorAvailability(element);
	}

	public async Task ShowAsync(PopoverPresentationRequest request)
	{
		var (popover, anchor, options, _, handleNativePopoverClosed, handleAnchorUnavailable) = request;

		var mauiContext = anchor.Handler?.MauiContext ?? throw PopoverAnchorAvailability.NotInWindow.CreateException();
		if (anchor.Handler?.PlatformView is not WFrameworkElement anchorPlatformView || anchorPlatformView.XamlRoot is not WXamlRoot xamlRoot)
		{
			throw PopoverAnchorAvailability.NotInWindow.CreateException();
		}

		var anchoredFlyout = new WFlyout
		{
			Content = popover.ToPlatform(mauiContext),
			FlyoutPresenterStyle = CreatePresenterStyle(xamlRoot.Size)
		};

		var openedOrClosedTaskSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		flyout = anchoredFlyout;
		anchorElement = anchorPlatformView;
		anchorXamlRoot = xamlRoot;
		windowSizeWhenShown = xamlRoot.Size;
		flyoutClosedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
		openedOrClosedSource = openedOrClosedTaskSource;
		isHiddenByApp = false;
		isAnchorUnloaded = false;
		isAnchorUnavailableReported = false;
		canBeDismissedByUser = options.CanBeDismissedByTappingOutsideOfPopover;
		this.handleNativePopoverClosed = handleNativePopoverClosed;
		this.handleAnchorUnavailable = handleAnchorUnavailable;

		anchoredFlyout.Opened += OnFlyoutOpened;
		anchoredFlyout.Closing += OnFlyoutClosing;
		anchoredFlyout.Closed += OnFlyoutClosed;

		// Subscribed before ShowAt so it runs before the Unloaded handler that WinUI attaches in ShowAt: that handler calls Hide(), which the Closing gate must not cancel when dismissal is off
		anchorPlatformView.Unloaded += OnAnchorElementUnloaded;
		anchorPlatformView.EffectiveViewportChanged += OnAnchorEffectiveViewportChanged;
		xamlRoot.Changed += OnXamlRootChanged;

		var placementMode = GetPlacementMode(options.Placement);
		RequestedPlacementMode = placementMode;

		try
		{
			anchoredFlyout.ShowAt(anchorPlatformView, new FlyoutShowOptions { Placement = placementMode });
		}
		catch
		{
			ReleaseFlyout();
			throw;
		}

		try
		{
			await openedOrClosedTaskSource.Task.WaitAsync(showTimeout);
		}
		catch (TimeoutException)
		{
			if (anchoredFlyout.IsOpen)
			{
				return;
			}

			// WinUI silently does not open a flyout whose target is not in the live tree, and raises neither Opened nor Closed
			isHiddenByApp = true;
			try
			{
				anchoredFlyout.Hide();
			}
			finally
			{
				ReleaseFlyout();
			}

			throw PopoverAnchorAvailability.NotInWindow.CreateException();
		}
	}

	public async Task HideAsync()
	{
		if (flyout is not WFlyout anchoredFlyout || flyoutClosedSource is not TaskCompletionSource closedSource)
		{
			return;
		}

		if (!anchoredFlyout.IsOpen)
		{
			ReleaseFlyout();
			return;
		}

		isHiddenByApp = true;
		try
		{
			anchoredFlyout.Hide();
		}
		catch
		{
			ReleaseFlyout();
			throw;
		}

		try
		{
			await closedSource.Task.WaitAsync(hideTimeout);
		}
		catch (TimeoutException exception)
		{
			Trace.WriteLine($"The flyout did not report that it closed in {hideTimeout.TotalSeconds} s: {exception}");
			ReleaseFlyout();
		}
	}

	static PopoverAnchorAvailability GetAnchorAvailability(WFrameworkElement element)
	{
		if (element.XamlRoot is not WXamlRoot xamlRoot || xamlRoot.Content is not WUIElement rootElement || !element.IsLoaded)
		{
			// WinUI silently does not open a flyout whose target is not in the live tree
			return PopoverAnchorAvailability.NotInWindow;
		}

		if (IsCollapsedOrHasCollapsedAncestor(element))
		{
			return PopoverAnchorAvailability.Hidden;
		}

		if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
		{
			return PopoverAnchorAvailability.NotLaidOut;
		}

		var visibleBounds = element.TransformToVisual(rootElement).TransformBounds(new WRect(0, 0, element.ActualWidth, element.ActualHeight));
		var isInsideScrollViewers = TryGetBoundsInsideScrollViewerViewports(element, rootElement, visibleBounds, out visibleBounds);
		var isInsideWindow = TryIntersect(visibleBounds, new WRect(0, 0, xamlRoot.Size.Width, xamlRoot.Size.Height), out _);

		return isInsideScrollViewers && isInsideWindow ? PopoverAnchorAvailability.Available : PopoverAnchorAvailability.OutsideWindow;
	}

	static bool IsCollapsedOrHasCollapsedAncestor(WFrameworkElement element)
	{
		for (WDependencyObject? current = element; current is not null; current = WVisualTreeHelper.GetParent(current))
		{
			if (current is WUIElement { Visibility: WVisibility.Collapsed })
			{
				return true;
			}
		}

		return false;
	}

	static bool TryGetBoundsInsideScrollViewerViewports(WFrameworkElement element, WUIElement rootElement, WRect bounds, out WRect visibleBounds)
	{
		visibleBounds = bounds;

		for (var current = WVisualTreeHelper.GetParent(element); current is not null; current = WVisualTreeHelper.GetParent(current))
		{
			if (current is not WScrollViewer scrollViewer)
			{
				continue;
			}

			var viewportBounds = scrollViewer.TransformToVisual(rootElement).TransformBounds(new WRect(0, 0, scrollViewer.ViewportWidth, scrollViewer.ViewportHeight));
			if (!TryIntersect(visibleBounds, viewportBounds, out visibleBounds))
			{
				return false;
			}
		}

		return true;
	}

	static bool TryIntersect(WRect first, WRect second, out WRect intersection)
	{
		var left = Math.Max(first.X, second.X);
		var top = Math.Max(first.Y, second.Y);
		var right = Math.Min(first.X + first.Width, second.X + second.Width);
		var bottom = Math.Min(first.Y + first.Height, second.Y + second.Height);

		intersection = new WRect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
		return right > left && bottom > top;
	}

	static WStyle CreatePresenterStyle(WSize windowSize)
	{
		// The default FlyoutPresenter caps the popover's size and adds padding: the popover sizes to its content, up to the window, and has its own Padding
		var style = new WStyle(typeof(WFlyoutPresenter));
		style.Setters.Add(new WSetter(WFrameworkElement.MaxWidthProperty, windowSize.Width));
		style.Setters.Add(new WSetter(WFrameworkElement.MaxHeightProperty, windowSize.Height));
		style.Setters.Add(new WSetter(WControl.PaddingProperty, new WThickness(0)));

		// A popup measures its content with an infinite width, and the default sideways scrolling passes that on, so text would never wrap
		style.Setters.Add(new WSetter(WScrollViewer.HorizontalScrollModeProperty, WScrollMode.Disabled));
		style.Setters.Add(new WSetter(WScrollViewer.HorizontalScrollBarVisibilityProperty, WScrollBarVisibility.Disabled));

		return style;
	}

	// No right-to-left swap: WinUI mirrors Left and Right from the FlowDirection of the anchor, so swapping here would mirror twice
	static FlyoutPlacementMode GetPlacementMode(PopoverPlacement placement) => placement switch
	{
		PopoverPlacement.Top => FlyoutPlacementMode.Top,
		PopoverPlacement.Bottom => FlyoutPlacementMode.Bottom,
		PopoverPlacement.Leading => FlyoutPlacementMode.Left,
		PopoverPlacement.Trailing => FlyoutPlacementMode.Right,
		_ => FlyoutPlacementMode.Auto
	};

	void ReleaseFlyout()
	{
		if (flyout is WFlyout releasedFlyout)
		{
			releasedFlyout.Opened -= OnFlyoutOpened;
			releasedFlyout.Closing -= OnFlyoutClosing;
			releasedFlyout.Closed -= OnFlyoutClosed;
			releasedFlyout.Content = null;
		}

		if (anchorElement is WFrameworkElement releasedAnchor)
		{
			releasedAnchor.Unloaded -= OnAnchorElementUnloaded;
			releasedAnchor.EffectiveViewportChanged -= OnAnchorEffectiveViewportChanged;
			releasedAnchor.LayoutUpdated -= OnAnchorLayoutUpdatedAfterXamlRootChanged;
		}

		if (anchorXamlRoot is WXamlRoot releasedXamlRoot)
		{
			releasedXamlRoot.Changed -= OnXamlRootChanged;
		}

		flyout = null;
		anchorElement = null;
		anchorXamlRoot = null;
		handleAnchorUnavailable = null;
		handleNativePopoverClosed = null;
		flyoutClosedSource = null;
		openedOrClosedSource = null;
	}

	void ReportAnchorUnavailable()
	{
		if (isAnchorUnavailableReported || handleAnchorUnavailable is not Action handleUnavailable)
		{
			return;
		}

		isAnchorUnavailableReported = true;
		handleUnavailable();
	}

	void OnFlyoutOpened(object? sender, object e) => openedOrClosedSource?.TrySetResult();

	void OnFlyoutClosing(WFlyoutBase sender, FlyoutBaseClosingEventArgs args)
	{
		// Escape, a click outside and Hide() all raise Closing, so one flag gates every way to close
		if (!canBeDismissedByUser && !isHiddenByApp && !isAnchorUnloaded)
		{
			args.Cancel = true;
		}
	}

	void OnFlyoutClosed(object? sender, object e)
	{
		if (flyout is null)
		{
			return;
		}

		var wasHiddenByApp = isHiddenByApp;
		var closeReason = isAnchorUnloaded || anchorElement?.IsLoaded is not true
			? PopoverCloseReason.AnchorUnloaded
			: PopoverCloseReason.DismissedByUser;
		var handleClosed = handleNativePopoverClosed;
		var closedSource = flyoutClosedSource;
		var openedOrClosedTaskSource = openedOrClosedSource;

		ReleaseFlyout();

		closedSource?.TrySetResult();
		openedOrClosedTaskSource?.TrySetResult();

		if (!wasHiddenByApp)
		{
			handleClosed?.Invoke(closeReason);
		}
	}

	void OnAnchorElementUnloaded(object sender, WRoutedEventArgs e) => isAnchorUnloaded = true;

	void OnAnchorEffectiveViewportChanged(WFrameworkElement sender, WEffectiveViewportChangedEventArgs args)
	{
		// The layout-based check must agree, so a viewport that is still being computed cannot close the popover
		if (!TryIntersect(args.EffectiveViewport, new WRect(0, 0, sender.ActualWidth, sender.ActualHeight), out _)
			&& GetAnchorAvailability(sender) is not PopoverAnchorAvailability.Available)
		{
			ReportAnchorUnavailable();
		}
	}

	void OnXamlRootChanged(WXamlRoot sender, WXamlRootChangedEventArgs args)
	{
		if (anchorElement is not WFrameworkElement element)
		{
			return;
		}

		// Changed is raised before the layout pass that the resize starts, so the anchor's bounds are still the old ones here
		element.LayoutUpdated -= OnAnchorLayoutUpdatedAfterXamlRootChanged;
		element.LayoutUpdated += OnAnchorLayoutUpdatedAfterXamlRootChanged;
	}

	void OnAnchorLayoutUpdatedAfterXamlRootChanged(object? sender, object e)
	{
		if (anchorElement is not WFrameworkElement element)
		{
			return;
		}

		element.LayoutUpdated -= OnAnchorLayoutUpdatedAfterXamlRootChanged;

		if (GetAnchorAvailability(element) is not PopoverAnchorAvailability.Available || HasWindowShrunkPastTheFlyout())
		{
			ReportAnchorUnavailable();
		}
	}

	// WinUI places a flyout only when it opens and arranges it at the same offsets afterwards, so a window that shrinks can leave it out of sight, still open and taking every click
	bool HasWindowShrunkPastTheFlyout()
	{
		if (anchorXamlRoot is not WXamlRoot xamlRoot
			|| xamlRoot.Content is not WUIElement rootElement
			|| flyout?.Content is not WFrameworkElement content
			|| FindFlyoutPresenter(content) is not WFlyoutPresenter flyoutPresenter)
		{
			return false;
		}

		var windowSize = xamlRoot.Size;
		if (windowSize.Width >= windowSizeWhenShown.Width && windowSize.Height >= windowSizeWhenShown.Height)
		{
			return false;
		}

		var flyoutBounds = flyoutPresenter.TransformToVisual(rootElement).TransformBounds(new WRect(0, 0, flyoutPresenter.ActualWidth, flyoutPresenter.ActualHeight));

		return flyoutBounds.Left < -layoutRoundingTolerance
			|| flyoutBounds.Top < -layoutRoundingTolerance
			|| flyoutBounds.Right > windowSize.Width + layoutRoundingTolerance
			|| flyoutBounds.Bottom > windowSize.Height + layoutRoundingTolerance;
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
}
