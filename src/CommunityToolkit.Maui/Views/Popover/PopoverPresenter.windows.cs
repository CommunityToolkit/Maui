using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls.Primitives;
using WApplication = Microsoft.UI.Xaml.Application;
using WControl = Microsoft.UI.Xaml.Controls.Control;
using WCornerRadius = Microsoft.UI.Xaml.CornerRadius;
using WDependencyObject = Microsoft.UI.Xaml.DependencyObject;
using WEffectiveViewportChangedEventArgs = Microsoft.UI.Xaml.EffectiveViewportChangedEventArgs;
using WFlowDirection = Microsoft.UI.Xaml.FlowDirection;
using WFlyout = Microsoft.UI.Xaml.Controls.Flyout;
using WFlyoutBase = Microsoft.UI.Xaml.Controls.Primitives.FlyoutBase;
using WFlyoutPresenter = Microsoft.UI.Xaml.Controls.FlyoutPresenter;
using WFocusManager = Microsoft.UI.Xaml.Input.FocusManager;
using WFocusManagerGotFocusEventArgs = Microsoft.UI.Xaml.Input.FocusManagerGotFocusEventArgs;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WPath = Microsoft.UI.Xaml.Shapes.Path;
using WPopup = Microsoft.UI.Xaml.Controls.Primitives.Popup;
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

	// Keeps the element that had focus in the flyout alive until focus moves on, so .NET MAUI's FocusManager.LostFocus handler never reads an element
	// that a full collection already released
	static readonly List<WDependencyObject> elementsWithQueuedLostFocus = [];
	static readonly List<PopoverPresenter> presentersOfShownFlyouts = [];
	static bool isSubscribedToFocusManagerGotFocus;

	// The smallest body of a WinUI flyout (FlyoutThemeMinWidth and FlyoutThemeMinHeight)
	const double defaultFlyoutCornerRadius = 8;
	const double minimumBodyWidth = 96;
	const double minimumBodyHeight = 40;

	WFlyout? flyout;
	ShownFlyout? shownFlyout;
	PopoverOutlineShape? drawnShape;
	Popover? shownPopover;
	WDependencyObject? lastFocusedElement;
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

	internal PopoverLayout? CurrentLayout { get; private set; }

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
		var (popover, anchor, options, _, handleNativePopoverClosed, handleAnchorUnavailable, _) = request;

		var mauiContext = anchor.Handler?.MauiContext ?? throw PopoverAnchorAvailability.NotInWindow.CreateException();
		if (anchor.Handler?.PlatformView is not WFrameworkElement anchorPlatformView || anchorPlatformView.XamlRoot is not WXamlRoot xamlRoot)
		{
			throw PopoverAnchorAvailability.NotInWindow.CreateException();
		}

		var anchoredFlyout = new WFlyout
		{
			Content = popover.ToPlatform(mauiContext),
			FlyoutPresenterStyle = CreatePresenterStyle(xamlRoot, popover.Opacity)
		};

		var openedOrClosedTaskSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		flyout = anchoredFlyout;
		shownPopover = popover;
		popover.PropertyChanged += OnPopoverPropertyChanged;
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

		// On the anchor, because WinUI registers a subscriber with the window that the element is in, and the content is not in a window yet
		anchorPlatformView.LayoutUpdated += OnLayoutUpdated;
		xamlRoot.Changed += OnXamlRootChanged;

		var placementMode = GetPlacementMode(options.Placement);
		RequestedPlacementMode = placementMode;

		TrackFocusedElement();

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

	static WStyle CreatePresenterStyle(WXamlRoot xamlRoot, double opacity)
	{
		// The size of the popover must not depend on the side that WinUI picks after measuring it, so every side has room for the arrow
		var arrowRoom = RoundToPixels(PopoverOutline.ArrowLength, xamlRoot.RasterizationScale);

		// The default FlyoutPresenter caps the popover's size and adds padding: the popover sizes to its content, up to the window, and has its own Padding
		var style = new WStyle(typeof(WFlyoutPresenter)) { BasedOn = PopoverOutline.CreatePresenterStyle() };
		style.Setters.Add(new WSetter(WFrameworkElement.MinWidthProperty, minimumBodyWidth + (2 * arrowRoom)));
		style.Setters.Add(new WSetter(WFrameworkElement.MinHeightProperty, minimumBodyHeight + (2 * arrowRoom)));
		style.Setters.Add(new WSetter(WFrameworkElement.MaxWidthProperty, xamlRoot.Size.Width));
		style.Setters.Add(new WSetter(WFrameworkElement.MaxHeightProperty, xamlRoot.Size.Height));
		style.Setters.Add(new WSetter(WControl.PaddingProperty, new WThickness(arrowRoom)));
		style.Setters.Add(new WSetter(WControl.CornerRadiusProperty, GetFlyoutCornerRadius()));

		// The presenter draws the theme background and border, so fading it fades the whole popover, not only the content
		style.Setters.Add(new WSetter(WUIElement.OpacityProperty, opacity));

		// A popup measures its content with an infinite width, and the default sideways scrolling passes that on, so text would never wrap
		style.Setters.Add(new WSetter(WScrollViewer.HorizontalScrollModeProperty, WScrollMode.Disabled));
		style.Setters.Add(new WSetter(WScrollViewer.HorizontalScrollBarVisibilityProperty, WScrollBarVisibility.Disabled));

		return style;
	}

	// WinUI rounds its flyouts with an implicit style, which a style of our own replaces
	static WCornerRadius GetFlyoutCornerRadius() =>
		WApplication.Current.Resources.TryGetValue("OverlayCornerRadius", out var resource) && resource is WCornerRadius cornerRadius
			? cornerRadius
			: new WCornerRadius(defaultFlyoutCornerRadius);

	static double RoundToPixels(double value, double rasterizationScale) => Math.Round(value * rasterizationScale) / rasterizationScale;

	// Not TransformToVisual: WinUI's opening animation slides the presenter, and the arrow would be drawn for a place the popover only passes through
	static Rect GetBodyBoundsInWindow(WPopup popup, WFlyoutPresenter presenter, bool isRightToLeft)
	{
		// In a right-to-left layout, WinUI sets the offset of the right edge
		var left = isRightToLeft ? popup.HorizontalOffset - presenter.ActualWidth : popup.HorizontalOffset;
		var arrowRoom = presenter.Padding;

		return new Rect(
			left + arrowRoom.Left,
			popup.VerticalOffset + arrowRoom.Top,
			Math.Max(0, presenter.ActualWidth - arrowRoom.Left - arrowRoom.Right),
			Math.Max(0, presenter.ActualHeight - arrowRoom.Top - arrowRoom.Bottom));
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

	void TrackFocusedElement()
	{
		if (!isSubscribedToFocusManagerGotFocus)
		{
			WFocusManager.GotFocus += OnFocusManagerGotFocus;
			isSubscribedToFocusManagerGotFocus = true;
		}

		lastFocusedElement = null;
		presentersOfShownFlyouts.Add(this);
	}

	void KeepLastFocusedElementUntilItsLostFocusIsRaised()
	{
		presentersOfShownFlyouts.Remove(this);

		if (lastFocusedElement is WDependencyObject element)
		{
			elementsWithQueuedLostFocus.Add(element);
			lastFocusedElement = null;
		}
	}

	// WinUI raises LostFocus and then GotFocus for each focus move, in the order of the moves, so every LostFocus of the elements kept so far has been raised
	static void OnFocusManagerGotFocus(object? sender, WFocusManagerGotFocusEventArgs e)
	{
		elementsWithQueuedLostFocus.Clear();

		if (presentersOfShownFlyouts.Count is 0)
		{
			return;
		}

		var newFocusedElement = e.NewFocusedElement;
		foreach (var presenter in presentersOfShownFlyouts)
		{
			presenter.lastFocusedElement = newFocusedElement;
		}
	}

	void OnPopoverPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == VisualElement.OpacityProperty.PropertyName)
		{
			UpdatePresenterOpacity();
		}
		else if (e.PropertyName == VisualElement.BackgroundColorProperty.PropertyName || e.PropertyName == VisualElement.BackgroundProperty.PropertyName)
		{
			UpdatePresenterBackground();
		}
	}

	void UpdatePresenterOpacity()
	{
		if (shownPopover is Popover popover && shownFlyout is ShownFlyout { Presenter: WFlyoutPresenter presenter })
		{
			presenter.Opacity = popover.Opacity;
		}
	}

	void UpdatePresenterBackground()
	{
		if (shownPopover is not Popover popover || shownFlyout is not ShownFlyout { Presenter: WFlyoutPresenter presenter })
		{
			return;
		}

		if (popover.GetSolidBackgroundColor() is Color color)
		{
			presenter.Background = color.ToPlatform();
		}
		else
		{
			// Back to the theme brush of WinUI's own style
			presenter.ClearValue(WControl.BackgroundProperty);
		}
	}

	bool TryFindShownFlyout(out ShownFlyout foundFlyout)
	{
		foundFlyout = default;

		if (flyout?.Content is not WUIElement content || anchorXamlRoot is not WXamlRoot xamlRoot)
		{
			return false;
		}

		foreach (var popup in WVisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot))
		{
			if (popup.Child is WFlyoutPresenter presenter && Equals(presenter.Content, content) && PopoverOutline.TryFind(presenter, out var outline))
			{
				foundFlyout = new ShownFlyout(popup, presenter, outline);
				return true;
			}
		}

		return false;
	}

	void UpdateOutline()
	{
		if (shownFlyout is not ShownFlyout shown || anchorElement is not WFrameworkElement { IsLoaded: true } anchor || anchorXamlRoot is not WXamlRoot xamlRoot)
		{
			return;
		}

		var (popup, presenter, outline) = shown;
		var bodyBounds = GetBodyBoundsInWindow(popup, presenter, anchor.FlowDirection is WFlowDirection.RightToLeft);
		if (bodyBounds.Width <= 0 || bodyBounds.Height <= 0)
		{
			return;
		}

		var anchorBounds = anchor.TransformToVisual(null).TransformBounds(new WRect(0, 0, anchor.ActualWidth, anchor.ActualHeight));
		var cornerRadius = presenter.CornerRadius.TopLeft;

		CurrentLayout = PopoverPlacementCalculator.TryCalculateLayoutOfPlacedPopover(
			bodyBounds,
			new Rect(anchorBounds.X, anchorBounds.Y, anchorBounds.Width, anchorBounds.Height),
			new Rect(0, 0, xamlRoot.Size.Width, xamlRoot.Size.Height),
			new PopoverArrow(PopoverOutline.ArrowLength, cornerRadius + PopoverOutline.ArrowHalfBase),
			out var layout) ? layout : null;

		var shape = new PopoverOutlineShape(
			presenter.Padding.Left,
			bodyBounds.Width,
			bodyBounds.Height,
			cornerRadius,
			RoundToPixels(presenter.BorderThickness.Left, xamlRoot.RasterizationScale),
			CurrentLayout?.Side,
			CurrentLayout?.ArrowOffset ?? 0);

		// Drawing starts another layout pass, which raises LayoutUpdated again
		if (shape == drawnShape)
		{
			return;
		}

		drawnShape = shape;
		PopoverOutline.Draw(outline, shape);
	}

	void ReleaseFlyout()
	{
		if (shownPopover is not null)
		{
			shownPopover.PropertyChanged -= OnPopoverPropertyChanged;
			shownPopover = null;
		}

		if (flyout is WFlyout releasedFlyout)
		{
			releasedFlyout.Opened -= OnFlyoutOpened;
			releasedFlyout.Closing -= OnFlyoutClosing;
			releasedFlyout.Closed -= OnFlyoutClosed;
			releasedFlyout.Content = null;
		}

		KeepLastFocusedElementUntilItsLostFocusIsRaised();

		if (anchorElement is WFrameworkElement releasedAnchor)
		{
			releasedAnchor.Unloaded -= OnAnchorElementUnloaded;
			releasedAnchor.EffectiveViewportChanged -= OnAnchorEffectiveViewportChanged;
			releasedAnchor.LayoutUpdated -= OnAnchorLayoutUpdatedAfterXamlRootChanged;
			releasedAnchor.LayoutUpdated -= OnLayoutUpdated;
		}

		if (anchorXamlRoot is WXamlRoot releasedXamlRoot)
		{
			releasedXamlRoot.Changed -= OnXamlRootChanged;
		}

		flyout = null;
		shownFlyout = null;
		drawnShape = null;
		CurrentLayout = null;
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

	void OnFlyoutOpened(object? sender, object e)
	{
		openedOrClosedSource?.TrySetResult();
	}

	// WinUI places the flyout in SizeChanged and raises LayoutUpdated after that and before it renders, so the first frame already has the arrow, and the arrow follows content that grows or shrinks
	void OnLayoutUpdated(object? sender, object e)
	{
		if (shownFlyout is null && TryFindShownFlyout(out var foundFlyout))
		{
			shownFlyout = foundFlyout;
			UpdatePresenterOpacity();
			UpdatePresenterBackground();
		}

		UpdateOutline();
	}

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

		// WinUI closes an open flyout whenever its window changes size (Popup::OnXamlRootChanged), without raising Closing, so the dismissal option can't keep it open
		if (sender.Size.Width != windowSizeWhenShown.Width || sender.Size.Height != windowSizeWhenShown.Height)
		{
			ReportAnchorUnavailable();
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

		if (GetAnchorAvailability(element) is not PopoverAnchorAvailability.Available)
		{
			ReportAnchorUnavailable();
		}
	}

	readonly record struct ShownFlyout(WPopup Popup, WFlyoutPresenter Presenter, WPath Outline);
}