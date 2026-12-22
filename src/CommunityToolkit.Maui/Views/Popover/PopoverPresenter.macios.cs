using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Maui.Core;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Platform;
using UIKit;

namespace CommunityToolkit.Maui.Views;

sealed class PopoverPresenter : IPopoverPresenter
{
	// UIKit never calls the completion of a transition that it drops, for example a dismissal requested while the presentation is still animating
	static readonly TimeSpan transitionTimeout = TimeSpan.FromSeconds(2);

	// UIKit draws the arrow, and Apple documents no size for it. The device tests measure it
	static readonly PopoverArrow arrow = new(13, 0);

	// UIKit centres a popover that may not point in any direction on its source view
	const UIPopoverArrowDirection noArrowDirection = 0;

	// UIKit resizes an animated popover for a change smaller than this, which is only measurement noise
	const double minimumPreferredContentSizeChange = 0.5;

	PopoverViewController? viewController;

	// UIKit holds the delegate of a presentation controller weakly
	PopoverPresentationDelegate? presentationDelegate;

	WeakReference<Popover>? popoverReference;
	WeakReference<View>? anchorReference;
	Action? handleAnchorUnavailable;
	readonly List<IDisposable> contentOffsetObservers = [];
	readonly List<VisualElement> elementsAroundTheAnchor = [];
	bool isPreferredContentSizeUpdatePending;
	bool didReportAnchorUnavailable;
	bool isAnchorCheckPending;
	Size lastMeasuredUsableSize;
	Rect lastAnchorBounds;

	internal UIViewController? ViewController => viewController;

	internal UIPopoverPresentationController? PresentationController => viewController?.PopoverPresentationController;

	internal PopoverLayout? CurrentLayout { get; private set; }

	public PopoverAnchorAvailability GetAnchorAvailability(View anchor)
	{
		if (anchor.Handler?.PlatformView is not UIView anchorView || anchorView.Window is not UIWindow platformWindow)
		{
			return PopoverAnchorAvailability.NotInWindow;
		}

		for (UIView? view = anchorView; view is not null; view = view.Superview)
		{
			if (view.Hidden)
			{
				return PopoverAnchorAvailability.Hidden;
			}
		}

		if (anchorView.Bounds.Width <= 0 || anchorView.Bounds.Height <= 0)
		{
			return PopoverAnchorAvailability.NotLaidOut;
		}

		var visibleAnchor = GetVisibleAnchorRect(anchorView, platformWindow);
		return visibleAnchor.Width <= 0 || visibleAnchor.Height <= 0 ? PopoverAnchorAvailability.OutsideWindow : PopoverAnchorAvailability.Available;
	}

	public async Task ShowAsync(PopoverPresentationRequest request)
	{
		var (popover, anchor, options, isRightToLeft, handleNativePopoverClosed, handleAnchorUnavailable, token) = request;

		var mauiContext = anchor.Handler?.MauiContext ?? throw new InvalidOperationException("The anchor has no handler.");
		if (anchor.Handler?.PlatformView is not UIView anchorView || anchorView.Window is not UIWindow platformWindow)
		{
			throw new InvalidOperationException("The anchor is not in a window.");
		}

		await WaitForRunningTransitionAsync(anchorView, platformWindow, token);
		token.ThrowIfCancellationRequested();

		// The anchor's page can leave during the transition, for example a modal page that is popped right after it was pushed
		var availability = GetAnchorAvailability(anchor);
		if (availability is not PopoverAnchorAvailability.Available)
		{
			throw availability.CreateException();
		}

		var presentingViewController = GetTopmostViewController(platformWindow);
		var contentView = popover.ToPlatform(mauiContext);

		var backgroundColor = popover.GetSolidBackgroundColor()?.ToPlatform();
		var popoverViewController = new PopoverViewController(popover, contentView, backgroundColor)
		{
			ModalPresentationStyle = UIModalPresentationStyle.Popover,
			ModalInPresentation = !options.CanBeDismissedByTappingOutsideOfPopover
		};

		var popoverDelegate = new PopoverPresentationDelegate(
			options.CanBeDismissedByTappingOutsideOfPopover,
			() =>
			{
				ReleaseViewController();
				handleNativePopoverClosed(PopoverCloseReason.DismissedByUser);
			},
			ScheduleAnchorCheck);

		var presentationController = popoverViewController.PopoverPresentationController ?? throw new InvalidOperationException("UIKit created no popover presentation controller.");

		var usableBounds = GetUsableBounds(platformWindow, presentationController);
		var contentSize = ((IView)popover).Measure(usableBounds.Width, usableBounds.Height);
		lastMeasuredUsableSize = usableBounds.Size;
		var usableBoundsAboveTheKeyboard = GetUsableBoundsAboveTheKeyboard(platformWindow, presentationController);
		var anchorBounds = GetVisibleAnchorRect(anchorView, platformWindow);
		lastAnchorBounds = anchorBounds;

		// UIKit keeps the popover out of the area a docked keyboard covers and gives that area back when the keyboard hides, so the keyboard decides only the side
		Size MeasureAtWidth(double width) => ((IView)popover).Measure(width, usableBounds.Height);
		var layoutAboveTheKeyboard = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBoundsAboveTheKeyboard, options.Placement, isRightToLeft, arrow, MeasureAtWidth);
		var layout = layoutAboveTheKeyboard.HasArrow
			? PopoverPlacementCalculator.CalculateLayoutOnSide(layoutAboveTheKeyboard.Side, anchorBounds, contentSize, usableBounds, arrow, MeasureAtWidth)
			: layoutAboveTheKeyboard;

		CurrentLayout = layout;
		popoverViewController.PreferredContentSize = new CGSize(layout.Bounds.Width, layout.Bounds.Height);

		// SourceRect stays unset: since iOS 13.2 UIKit then follows the frame of the source view
		presentationController.SourceView = anchorView;
		presentationController.PermittedArrowDirections = !layout.HasArrow
			? noArrowDirection
			: options.Placement is PopoverPlacement.Default ? UIPopoverArrowDirection.Any : GetArrowDirection(layout.Side);

		// UIKit itself knows where the keyboard is: between these two sides it opens below, or above when the keyboard covers the room below
		var isSideAboveAllowedToo = layout.HasArrow && options.Placement is not PopoverPlacement.Default && layout.Side is PopoverSide.Bottom && CanAnUnreportedKeyboardBeShown(platformWindow);
		if (isSideAboveAllowedToo)
		{
			presentationController.PermittedArrowDirections |= GetArrowDirection(PopoverSide.Top);
		}

		presentationController.Delegate = popoverDelegate;

		if (backgroundColor is not null)
		{
			presentationController.BackgroundColor = backgroundColor;
		}

		viewController = popoverViewController;
		presentationDelegate = popoverDelegate;
		popoverReference = new WeakReference<Popover>(popover);
		anchorReference = new WeakReference<View>(anchor);
		this.handleAnchorUnavailable = handleAnchorUnavailable;
		didReportAnchorUnavailable = false;

		// Tracking starts before the animation so a size change during it is not missed
		popover.MeasureInvalidated += OnPopoverMeasureInvalidated;
		popover.PropertyChanged += OnPopoverPropertyChanged;
		ObserveScrollingOfAnchor(anchorView);
		ObserveLayoutOfAnchor(anchor);

		try
		{
			await WaitForTransitionAsync(completion => presentingViewController.PresentViewController(popoverViewController, true, completion), "presentation");
			ApplyOpacity(popoverViewController.PresentationController, popover.Opacity);

			if (isSideAboveAllowedToo)
			{
				UpdatePreferredContentSize();
			}
		}
		catch
		{
			ReleaseViewController();
			throw;
		}

		if (ReferenceEquals(viewController, popoverViewController) && popoverViewController.PresentingViewController is null)
		{
			ReleaseViewController();
			throw new InvalidOperationException("UIKit did not present the popover.");
		}
	}

	public async Task HideAsync()
	{
		if (viewController is not PopoverViewController popoverViewController)
		{
			return;
		}

		StopTracking();

		// A dismissal that the app starts does not call DidDismiss on the delegate, so handleNativePopoverClosed is not called
		if (popoverViewController.PresentingViewController is not null)
		{
			await WaitForTransitionAsync(completion => popoverViewController.DismissViewController(true, completion), "dismissal");
		}

		if (popoverViewController.PresentingViewController is not null)
		{
			popoverViewController.DismissViewController(false, null);
		}

		ReleaseViewController();
	}

	static UIViewController GetTopmostViewController(UIWindow platformWindow)
	{
		var topmostViewController = platformWindow.RootViewController ?? throw new InvalidOperationException("The window of the anchor has no root view controller.");
		while (topmostViewController.PresentedViewController is UIViewController presentedViewController && !presentedViewController.IsBeingDismissed)
		{
			topmostViewController = presentedViewController;
		}

		return topmostViewController;
	}

	// UIKit drops a presentation that starts while another presentation or dismissal animates ("Attempt to present ... while a presentation is in progress"),
	// and on Mac Catalyst a popover shown during an animated PushAsync opens while the page still slides in. .NET MAUI's alerts wait the same way (dotnet/maui#41192)
	static async Task WaitForRunningTransitionAsync(UIView anchorView, UIWindow platformWindow, CancellationToken token)
	{
		// The wrapper retains the coordinator; its last release must come from the main thread, not the finalizer thread (dotnet/macios#27420)
		using var coordinator = GetRunningTransitionCoordinator(anchorView, platformWindow);
		if (coordinator is null)
		{
			return;
		}

		var transitionEndedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		// UIKit can refuse to queue the animation and still call the completion when the transition ends (Apple's animate(alongsideTransition:completion:));
		// what is left of the transition is then at most its duration
		var timeout = coordinator.AnimateAlongsideTransition(static _ => { }, _ => transitionEndedSource.TrySetResult())
			? transitionTimeout
			: TimeSpan.FromSeconds(Math.Min(coordinator.TransitionDuration, transitionTimeout.TotalSeconds));

		await WaitForTransitionEndAsync(transitionEndedSource.Task, timeout, "page transition", token);
	}

	// The anchor's own page transition first: UIKit also checks the ancestors of its view controller, up to the navigation controller and, on Mac Catalyst,
	// .NET MAUI's WindowViewController around the page. The topmost view controller covers a presentation that isn't one of those ancestors
	static IUIViewControllerTransitionCoordinator? GetRunningTransitionCoordinator(UIView anchorView, UIWindow platformWindow) =>
		GetViewControllerOf(anchorView)?.GetTransitionCoordinator() ?? GetTopmostViewController(platformWindow).GetTransitionCoordinator();

	static UIViewController? GetViewControllerOf(UIView view)
	{
		for (UIResponder? responder = view; responder is not null; responder = responder.NextResponder)
		{
			if (responder is UIViewController viewController)
			{
				return viewController;
			}
		}

		return null;
	}

	static async Task WaitForTransitionAsync(Action<Action> startTransition, string transitionName)
	{
		var transitionCompletedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		startTransition(() => transitionCompletedSource.TrySetResult());
		await WaitForTransitionEndAsync(transitionCompletedSource.Task, transitionTimeout, transitionName, CancellationToken.None);
	}

	static async Task WaitForTransitionEndAsync(Task transitionEndedTask, TimeSpan timeout, string transitionName, CancellationToken token)
	{
		try
		{
			await transitionEndedTask.WaitAsync(timeout, token);
		}
		catch (TimeoutException)
		{
			Trace.WriteLine($"UIKit did not report the end of the {transitionName} in {timeout.TotalSeconds} s.");
		}
	}

	// The arrow points from the popover to the anchor, so it is on the side of the popover that faces the anchor
	static UIPopoverArrowDirection GetArrowDirection(PopoverSide side) => side switch
	{
		PopoverSide.Top => UIPopoverArrowDirection.Down,
		PopoverSide.Bottom => UIPopoverArrowDirection.Up,
		PopoverSide.Left => UIPopoverArrowDirection.Right,
		_ => UIPopoverArrowDirection.Left
	};

	static PopoverSide? GetSide(UIPopoverArrowDirection arrowDirection) => arrowDirection switch
	{
		UIPopoverArrowDirection.Up => PopoverSide.Bottom,
		UIPopoverArrowDirection.Down => PopoverSide.Top,
		UIPopoverArrowDirection.Left => PopoverSide.Right,
		UIPopoverArrowDirection.Right => PopoverSide.Left,
		_ => null
	};

	static Rect GetUsableBounds(UIWindow platformWindow, UIPopoverPresentationController presentationController)
	{
		var safeArea = platformWindow.SafeAreaLayoutGuide.LayoutFrame;
		var margins = presentationController.PopoverLayoutMargins;
		return new Rect(safeArea.X + margins.Left, safeArea.Y + margins.Top, Math.Max(0, safeArea.Width - margins.Left - margins.Right), Math.Max(0, safeArea.Height - margins.Top - margins.Bottom));
	}

	// A docked software keyboard is in another window, so the safe area of the window still includes the part that it covers
	static Rect GetUsableBoundsAboveTheKeyboard(UIWindow platformWindow, UIPopoverPresentationController presentationController)
	{
		var usableBounds = GetUsableBounds(platformWindow, presentationController);
		if (platformWindow.RootViewController?.View is not UIView rootView)
		{
			return usableBounds;
		}

		// UIKit creates the guide on first use and gives it a frame only in a layout pass
		var keyboardLayoutGuide = rootView.KeyboardLayoutGuide;
		rootView.SetNeedsLayout();
		rootView.LayoutIfNeeded();
		var keyboardFrame = rootView.ConvertRectToView(keyboardLayoutGuide.LayoutFrame, null);
		return PopoverPlacementCalculator.CalculateUsableBoundsAboveTheKeyboard(
			usableBounds,
			new Rect(keyboardFrame.X, keyboardFrame.Y, keyboardFrame.Width, keyboardFrame.Height),
			rootView.SafeAreaInsets.Bottom,
			presentationController.PopoverLayoutMargins.Bottom);
	}

	// On iOS 17 and 18 a keyboard layout guide that is created while the keyboard is up reports no keyboard until the keyboard changes, and the first popover
	// of a window creates it. A keyboard needs a first responder
	static bool CanAnUnreportedKeyboardBeShown(UIWindow platformWindow) =>
		!OperatingSystem.IsMacCatalyst()
		&& platformWindow.RootViewController?.View is UIView rootView
		&& rootView.KeyboardLayoutGuide.LayoutFrame.Height <= rootView.SafeAreaInsets.Bottom + 1
		&& ContainsFirstResponder(platformWindow);

	static bool ContainsFirstResponder(UIView view) => view.IsFirstResponder || view.Subviews.Any(ContainsFirstResponder);

	// UIScrollView clips its content, so clipping is how an anchor scrolled out of view shows up here
	static Rect GetVisibleAnchorRect(UIView anchorView, UIWindow platformWindow)
	{
		var visibleRect = anchorView.ConvertRectToView(anchorView.Bounds, null);

		for (var superview = anchorView.Superview; superview is not null; superview = superview.Superview)
		{
			if (superview.ClipsToBounds)
			{
				visibleRect = CGRect.Intersect(visibleRect, superview.ConvertRectToView(superview.Bounds, null));
			}
		}

		visibleRect = CGRect.Intersect(visibleRect, platformWindow.Bounds);
		return visibleRect.IsNull() || visibleRect.Width <= 0 || visibleRect.Height <= 0 ? Rect.Zero : new Rect(visibleRect.X, visibleRect.Y, visibleRect.Width, visibleRect.Height);
	}

	void ObserveScrollingOfAnchor(UIView anchorView)
	{
		// Users can't scroll beneath a presented popover, so this catches programmatic scrolls, for example a chat list that scrolls itself
		for (var superview = anchorView.Superview; superview is not null; superview = superview.Superview)
		{
			if (superview is UIScrollView scrollView)
			{
				contentOffsetObservers.Add(scrollView.AddObserver("contentOffset", NSKeyValueObservingOptions.New, _ => ReportAnchorIfUnavailable()));
			}
		}
	}

	// UIKit doesn't report an anchor that a layout pass moves, so the frames of the anchor and of the elements around it are watched.
	// Key-value observing of their layers crashed the iOS 16.4 simulator
	void ObserveLayoutOfAnchor(View anchor)
	{
		for (Element? element = anchor; element is not null; element = element.Parent)
		{
			if (element is VisualElement visualElement)
			{
				visualElement.PropertyChanged += OnFrameOfElementAroundTheAnchorChanged;
				elementsAroundTheAnchor.Add(visualElement);
			}
		}
	}

	void OnFrameOfElementAroundTheAnchorChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(VisualElement.X) or nameof(VisualElement.Y) or nameof(VisualElement.Width) or nameof(VisualElement.Height))
		{
			ScheduleAnchorCheck();
		}
	}

	// UIKit calls WillRepositionPopover in the middle of a layout pass, so the anchor is checked on the next main-loop turn
	void ScheduleAnchorCheck()
	{
		if (isAnchorCheckPending || popoverReference?.TryGetTarget(out var popover) is not true)
		{
			return;
		}

		isAnchorCheckPending = true;
		popover.Dispatcher.Dispatch(() =>
		{
			isAnchorCheckPending = false;
			ReportAnchorIfUnavailable();

			// A rotation, a resized window or an anchor that moved changes the room, and content measured for the old room, wrapped text for example, would be cut
			ApplyPreferredContentSize(onlyIfTheRoomChanged: true);
		});
	}

	void ReportAnchorIfUnavailable()
	{
		if (didReportAnchorUnavailable || anchorReference?.TryGetTarget(out var anchor) is not true)
		{
			return;
		}

		var availability = GetAnchorAvailability(anchor);
		if (availability is PopoverAnchorAvailability.Available or PopoverAnchorAvailability.NotInWindow)
		{
			return;
		}

		didReportAnchorUnavailable = true;
		handleAnchorUnavailable?.Invoke();
	}

	void OnPopoverMeasureInvalidated(object? sender, EventArgs e)
	{
		if (isPreferredContentSizeUpdatePending || sender is not Popover popover)
		{
			return;
		}

		isPreferredContentSizeUpdatePending = true;
		popover.Dispatcher.Dispatch(UpdatePreferredContentSize);
	}

	void OnPopoverPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == VisualElement.OpacityProperty.PropertyName)
		{
			if (sender is Popover fadedPopover && viewController is not null)
			{
				ApplyOpacity(viewController.PresentationController, fadedPopover.Opacity);
			}

			return;
		}

		if (e.PropertyName != VisualElement.BackgroundColorProperty.PropertyName && e.PropertyName != VisualElement.BackgroundProperty.PropertyName)
		{
			return;
		}

		if (sender is not Popover popover || viewController is not PopoverViewController popoverViewController || popoverViewController.PopoverPresentationController is not UIPopoverPresentationController presentationController)
		{
			return;
		}

		var color = popover.GetSolidBackgroundColor()?.ToPlatform();
		presentationController.BackgroundColor = color;
		popoverViewController.SetBackgroundColor(color);
	}

	// On iOS the container view holds the chrome, material and arrow that UIKit draws (AppKit draws them on Mac Catalyst), which the content's own alpha does not reach
	static void ApplyOpacity(UIPresentationController? presentationController, double opacity)
	{
		if (presentationController?.ContainerView is UIView containerView)
		{
			containerView.Alpha = (nfloat)opacity;
		}
	}

	void UpdatePreferredContentSize()
	{
		isPreferredContentSizeUpdatePending = false;
		ApplyPreferredContentSize(onlyIfTheRoomChanged: false);
	}

	void ApplyPreferredContentSize(bool onlyIfTheRoomChanged)
	{
		if (viewController is not PopoverViewController popoverViewController
			|| popoverViewController.PopoverPresentationController is not UIPopoverPresentationController presentationController
			|| popoverReference?.TryGetTarget(out var popover) is not true
			|| anchorReference?.TryGetTarget(out var anchor) is not true
			|| anchor.Handler?.PlatformView is not UIView anchorView
			|| anchorView.Window is not UIWindow platformWindow
			|| CurrentLayout is not PopoverLayout currentLayout)
		{
			return;
		}

		// UIKit keeps an open popover on the side it opened on, even with UIPopoverArrowDirection.Any and room on another side, so it shrinks to the room left on that side
		var side = GetSide(presentationController.ArrowDirection) ?? currentLayout.Side;
		var usableBounds = GetUsableBounds(platformWindow, presentationController);
		var anchorBounds = GetVisibleAnchorRect(anchorView, platformWindow);
		if (onlyIfTheRoomChanged && usableBounds.Size == lastMeasuredUsableSize && anchorBounds == lastAnchorBounds)
		{
			return;
		}

		lastMeasuredUsableSize = usableBounds.Size;
		lastAnchorBounds = anchorBounds;
		var contentSize = ((IView)popover).Measure(usableBounds.Width, usableBounds.Height);
		var layout = currentLayout.HasArrow
			? PopoverPlacementCalculator.CalculateLayoutOnSide(side, anchorBounds, contentSize, usableBounds, arrow, width => ((IView)popover).Measure(width, usableBounds.Height))
			: PopoverPlacementCalculator.CalculateLayoutOverTheAnchor(anchorBounds, contentSize, usableBounds, currentLayout.Side);
		CurrentLayout = layout;

		var currentSize = popoverViewController.PreferredContentSize;
		if (Math.Abs(currentSize.Width - layout.Bounds.Width) > minimumPreferredContentSizeChange || Math.Abs(currentSize.Height - layout.Bounds.Height) > minimumPreferredContentSizeChange)
		{
			popoverViewController.PreferredContentSize = new CGSize(layout.Bounds.Width, layout.Bounds.Height);
		}
	}

	void StopTracking()
	{
		if (popoverReference?.TryGetTarget(out var popover) is true)
		{
			popover.MeasureInvalidated -= OnPopoverMeasureInvalidated;
			popover.PropertyChanged -= OnPopoverPropertyChanged;
		}

		foreach (var observer in contentOffsetObservers)
		{
			observer.Dispose();
		}

		contentOffsetObservers.Clear();

		foreach (var element in elementsAroundTheAnchor)
		{
			element.PropertyChanged -= OnFrameOfElementAroundTheAnchorChanged;
		}

		elementsAroundTheAnchor.Clear();
	}

	void ReleaseViewController()
	{
		StopTracking();

		viewController?.RemoveContent();
		viewController = null;
		presentationDelegate = null;
		popoverReference = null;
		anchorReference = null;
		handleAnchorUnavailable = null;
		CurrentLayout = null;
		isPreferredContentSizeUpdatePending = false;
		isAnchorCheckPending = false;
	}

	sealed class PopoverViewController(Popover popover, UIView contentView, UIColor? initialBackgroundColor) : UIViewController
	{
		// A weak reference, so the native view controller does not keep the popover, its content and its anchor alive
		readonly WeakReference<Popover> popoverReference = new(popover);

		UIView? content = contentView;
		UIColor? backgroundColor = initialBackgroundColor;

		public override void ViewDidLoad()
		{
			base.ViewDidLoad();

			// With Liquid Glass (iOS 26 and later), UIKit ignores the BackgroundColor of the presentation controller (Apple Feedback FB20714325). This view spans the arrow, so its color colors the arrow too
			if (backgroundColor is not null && View is UIView rootView)
			{
				rootView.BackgroundColor = backgroundColor;
			}

			if (content is UIView view)
			{
				View?.AddSubview(view);
			}
		}

		public override void ViewWillAppear(bool animated)
		{
			base.ViewWillAppear(animated);

			// Before the first frame, so that a popover with Opacity 0 never flashes
			if (popoverReference.TryGetTarget(out var popover))
			{
				ApplyOpacity(PresentationController, popover.Opacity);
			}
		}

		public override void ViewDidLayoutSubviews()
		{
			base.ViewDidLayoutSubviews();

			if (View is not UIView rootView || !popoverReference.TryGetTarget(out var popover))
			{
				return;
			}

			var contentFrame = rootView.SafeAreaLayoutGuide.LayoutFrame;
			((IView)popover).Measure(contentFrame.Width, contentFrame.Height);
			((IView)popover).Arrange(new Rect(contentFrame.X, contentFrame.Y, contentFrame.Width, contentFrame.Height));
		}

		public void SetBackgroundColor(UIColor? color)
		{
			backgroundColor = color;
			if (IsViewLoaded && View is UIView rootView)
			{
				rootView.BackgroundColor = color;
			}
		}

		public void RemoveContent()
		{
			content?.RemoveFromSuperview();
			content = null;
		}
	}

	sealed class PopoverPresentationDelegate(bool canBeDismissedByUser, Action handleDismissedByUser, Action scheduleAnchorCheck) : UIPopoverPresentationControllerDelegate
	{
		// Without this, a compact width (iPhone) presents the popover as a full-screen sheet
		public override UIModalPresentationStyle GetAdaptivePresentationStyle(UIPresentationController forPresentationController) => UIModalPresentationStyle.None;

		public override UIModalPresentationStyle GetAdaptivePresentationStyle(UIPresentationController controller, UITraitCollection traitCollection) => UIModalPresentationStyle.None;

		public override bool ShouldDismiss(UIPresentationController presentationController) => canBeDismissedByUser;

		// UIKit calls DidDismiss only when the user dismisses the popover
		public override void DidDismiss(UIPresentationController presentationController) => handleDismissedByUser();

		// UIKit calls this for interface changes that need a new popover size, such as the keyboard
		public override void WillRepositionPopover(UIPopoverPresentationController popoverPresentationController, ref CGRect targetRect, ref UIView inView) => scheduleAnchorCheck();
	}
}