using System.ComponentModel;
using System.Diagnostics;
using Android.Content;
using Android.Widget;
using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Platform;
using AColor = Android.Graphics.Color;
using ARect = Android.Graphics.Rect;
using AView = Android.Views.View;
using GravityFlags = Android.Views.GravityFlags;
using TypedValue = Android.Util.TypedValue;
using ViewGroup = Android.Views.ViewGroup;
using ViewTreeObserver = Android.Views.ViewTreeObserver;

namespace CommunityToolkit.Maui.Views;

sealed class PopoverPresenter : IPopoverPresenter, IDisposable
{
	const double elevation = 8;
	const double cornerRadius = 8;
	const double arrowLength = 13;
	const double arrowHalfBase = 13;

	// Keeps the popover off the edges of the window, as the native popovers of iOS and Windows do
	const double windowMargin = 8;

	static readonly PopoverArrow arrow = new(arrowLength, cornerRadius + arrowHalfBase);
	static readonly TimeSpan firstLayoutTimeout = TimeSpan.FromSeconds(2);

	PopoverPresentationRequest? request;
	AnchoredPopupWindow? popupWindow;
	PopoverChromeLayout? chrome;
	AView? anchorView;
	PopoverAnchorTracker? tracker;
	ViewTreeObserver? observer;
	PopoverWindowFrameListener? windowFrameListener;
	ViewTreeObserver? windowObserver;
	(int X, int Y, int Width, int Height)? requestedWindowRect;
	bool hasRepairedWindowPosition;
	Microsoft.Maui.Graphics.Size contentSize;
	bool isMeasureInvalidated = true;
	Microsoft.Maui.Graphics.Size lastMeasuredUsableSize;
	(double Width, Microsoft.Maui.Graphics.Size ContentSize)? narrowedMeasure;
	bool isLayoutUpdatePosted;
	bool hasReportedAnchorUnavailable;
	(int X, int Y) anchorLocationInWindowAtLastDraw;
	TaskCompletionSource? firstLayoutSource;

	internal PopupWindow? NativePopupWindow => popupWindow;

	internal PopoverChromeLayout? Chrome => chrome;

	internal PopoverLayout? CurrentLayout { get; private set; }

	internal AView? AnchorPlatformView => anchorView;

	public PopoverAnchorAvailability GetAnchorAvailability(View anchor)
	{
		using var visibleRect = new ARect();
		return GetAnchorAvailability(anchor, visibleRect);
	}

	public async Task ShowAsync(PopoverPresentationRequest request)
	{
		var mauiContext = request.Anchor.Handler?.MauiContext ?? throw new InvalidOperationException("The anchor has no handler.");

		var availability = GetAnchorAvailability(request.Anchor);
		if (availability is not PopoverAnchorAvailability.Available)
		{
			throw availability.CreateException();
		}

		var platformAnchor = (AView)request.Anchor.Handler.PlatformView!;
		var context = platformAnchor.Context ?? throw new InvalidOperationException("The anchor is not in a window.");

		this.request = request;
		anchorView = platformAnchor;

		try
		{
			var arrowLengthInPixels = (int)Math.Round(context.ToPixels(arrowLength));
			chrome = new PopoverChromeLayout(context, arrowLengthInPixels, (float)context.ToPixels(arrowHalfBase), (float)context.ToPixels(cornerRadius));
			chrome.AddView(request.Popover.ToPlatform(mauiContext), ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent);
			chrome.SetColor(GetBackgroundColor(request.Popover, context));
			chrome.Alpha = (float)request.Popover.Opacity;

			UpdateLayout(isShowing: false);
			if (CurrentLayout is null)
			{
				throw new InvalidOperationException("The popover could not be placed because the anchor is not in a window.");
			}

			var (x, y, width, height) = GetWindowRectInPixels(context, CurrentLayout.Value, chrome.ArrowLength);

			// No background drawable on the window, so that the chrome is the background view that carries the elevation and the arrow-shaped outline
			var anchoredPopupWindow = new AnchoredPopupWindow(chrome, width, height, request.Options.CanBeDismissedByTappingOutsideOfPopover)
			{
				Elevation = (float)context.ToPixels(elevation),
				OutsideTouchable = request.Options.CanBeDismissedByTappingOutsideOfPopover
			};

			anchoredPopupWindow.DismissEvent += OnPopupWindowDismissed;
			popupWindow = anchoredPopupWindow;

			requestedWindowRect = (x, y, width, height);
			anchoredPopupWindow.ShowAtLocation(platformAnchor, GravityFlags.Top | GravityFlags.Left, x, y);
			StartTracking();

			// ShowAtLocation only schedules the first layout pass of the window (ViewRootImpl.setView), so Opened must wait for it
			var layoutSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			firstLayoutSource = layoutSource;
			chrome.Post(() => layoutSource.TrySetResult());
			await WaitForFirstLayoutAsync(layoutSource.Task);
		}
		catch
		{
			StopTracking();
			ReleasePopupWindow(dismissWindow: true);
			throw;
		}
	}

	static async Task WaitForFirstLayoutAsync(Task firstLayoutTask)
	{
		try
		{
			await firstLayoutTask.WaitAsync(firstLayoutTimeout);
		}
		catch (TimeoutException)
		{
			Trace.WriteLine($"The popover window was not laid out in {firstLayoutTimeout.TotalSeconds} s; continuing.");
		}
	}

	public Task HideAsync()
	{
		if (popupWindow is null)
		{
			return Task.CompletedTask;
		}

		StopTracking();
		try
		{
			popupWindow.DismissByApp();
		}
		finally
		{
			ReleasePopupWindow(dismissWindow: false);
		}

		return Task.CompletedTask;
	}

	public void Dispose()
	{
		StopTracking();
		ReleasePopupWindow(dismissWindow: true);
	}

	static PopoverAnchorAvailability GetAnchorAvailability(View anchor, ARect visibleRect)
	{
		if (anchor.Handler?.MauiContext is null || anchor.Handler.PlatformView is not AView anchorView || !anchorView.IsAttachedToWindow)
		{
			return PopoverAnchorAvailability.NotInWindow;
		}

		if (!anchorView.IsShown)
		{
			return PopoverAnchorAvailability.Hidden;
		}

		if (anchorView.Width is 0 || anchorView.Height is 0)
		{
			return PopoverAnchorAvailability.NotLaidOut;
		}

		// Clip-aware: false when a parent, a scroll container included, clips the whole anchor
		return anchorView.GetGlobalVisibleRect(visibleRect) ? PopoverAnchorAvailability.Available : PopoverAnchorAvailability.OutsideWindow;
	}

	void UpdateLayout(bool isShowing)
	{
		if (request is null || anchorView is null || chrome is null)
		{
			return;
		}

		if (isShowing && popupWindow?.IsShowing is not true)
		{
			return;
		}

		using var visibleRect = new ARect();
		var availability = GetAnchorAvailability(request.Anchor, visibleRect);
		if (availability is PopoverAnchorAvailability.NotInWindow)
		{
			// MAUI's Unloaded closes the popover
			return;
		}

		if (availability is not PopoverAnchorAvailability.Available)
		{
			if (!hasReportedAnchorUnavailable)
			{
				hasReportedAnchorUnavailable = true;
				request.HandleAnchorUnavailable();
			}

			return;
		}

		var context = anchorView.Context ?? throw new InvalidOperationException("The anchor is not in a window.");
		var rootView = anchorView.RootView ?? anchorView;

		// The keyboard's pan (MAUI's default WindowSoftInputModeAdjust.Pan) moves where the window's views are drawn, not the window frame that the
		// PopupWindow is placed in. GetGlobalVisibleRect leaves the pan out, and the root's location in its window is the pan
		var rootLocationInWindow = GetLocationInWindow(rootView);
		var usableBounds = GetUsableBounds(rootView, rootLocationInWindow, context);
		var anchorBounds = new Rect(
			context.FromPixels(visibleRect.Left + rootLocationInWindow.X),
			context.FromPixels(visibleRect.Top + rootLocationInWindow.Y),
			context.FromPixels(visibleRect.Width()),
			context.FromPixels(visibleRect.Height()));

		// Measuring on every layout pass would loop, because the layout pass of the anchor's window raises this method. The usable size does not depend on
		// the popover's own window, so measuring again when it changes, after a rotation or in split screen, can't loop: wrapped text measured at the old width would be cut.
		if (isMeasureInvalidated || usableBounds.Size != lastMeasuredUsableSize)
		{
			contentSize = ((IView)request.Popover).Measure(usableBounds.Width, usableBounds.Height);
			lastMeasuredUsableSize = usableBounds.Size;
			narrowedMeasure = null;
			isMeasureInvalidated = false;
		}

		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, request.Options.Placement, request.IsRightToLeft, arrow);
		layout = PopoverPlacementCalculator.CalculateLayoutAtTheNarrowedWidth(layout, anchorBounds, contentSize, usableBounds, arrow, width => MeasureAtNarrowedWidth(request.Popover, width, usableBounds.Height));
		CurrentLayout = layout;
		chrome.SetArrow(layout.Side, (int)Math.Round(context.ToPixels(layout.ArrowOffset)));

		if (isShowing)
		{
			var (x, y, width, height) = GetWindowRectInPixels(context, layout, chrome.ArrowLength);
			if (requestedWindowRect != (x, y, width, height))
			{
				requestedWindowRect = (x, y, width, height);
				hasRepairedWindowPosition = false;
			}

			popupWindow?.Update(x, y, width, height);
		}
	}

	// Android 14 and 15 can store an outdated frame that the window manager sends right after the keyboard shows, which puts the app's idea of the
	// popover's position back at the old place, and PopupWindow.Update ignores a position that it already has. Android 16 drops such frames.
	// At most one forced update per requested position, so that a position that Android adjusts on purpose can't loop.
	void RepairWindowPositionAfterOutdatedFrame()
	{
		if (requestedWindowRect is null || popupWindow?.IsShowing is not true || chrome is null || !chrome.IsAttachedToWindow || anchorView is null)
		{
			return;
		}

		var requested = requestedWindowRect.Value;
		var parentWindowOrigin = GetWindowOriginOnScreen(anchorView.RootView ?? anchorView);
		var popoverWindowOrigin = GetWindowOriginOnScreen(chrome);
		if (popoverWindowOrigin == (parentWindowOrigin.X + requested.X, parentWindowOrigin.Y + requested.Y))
		{
			hasRepairedWindowPosition = false;
			return;
		}

		if (hasRepairedWindowPosition)
		{
			return;
		}

		hasRepairedWindowPosition = true;
		popupWindow.Update(requested.X, requested.Y, requested.Width, requested.Height, true);
	}

	// Both locations include the pan of the keyboard, so their difference is where the window frame starts on the screen
	static (int X, int Y) GetWindowOriginOnScreen(AView view)
	{
		var locationOnScreen = GetLocationOnScreen(view);
		var locationInWindow = GetLocationInWindow(view);
		return (locationOnScreen.X - locationInWindow.X, locationOnScreen.Y - locationInWindow.Y);
	}

	// Remembered by width, because this runs on every layout pass of the anchor's window and measuring there on every pass would loop
	Microsoft.Maui.Graphics.Size MeasureAtNarrowedWidth(Popover popover, double width, double height)
	{
		if (narrowedMeasure is (double cachedWidth, Microsoft.Maui.Graphics.Size cachedContentSize) && cachedWidth == width)
		{
			return cachedContentSize;
		}

		var narrowedContentSize = ((IView)popover).Measure(width, height);
		narrowedMeasure = (width, narrowedContentSize);
		return narrowedContentSize;
	}

	static (int X, int Y, int Width, int Height) GetWindowRectInPixels(Context context, PopoverLayout layout, int arrowLengthInPixels)
	{
		var x = (int)Math.Round(context.ToPixels(layout.Bounds.X));
		var y = (int)Math.Round(context.ToPixels(layout.Bounds.Y));
		var width = (int)Math.Round(context.ToPixels(layout.Bounds.Width));
		var height = (int)Math.Round(context.ToPixels(layout.Bounds.Height));

		return layout.Side switch
		{
			PopoverSide.Bottom => (x, y - arrowLengthInPixels, width, height + arrowLengthInPixels),
			PopoverSide.Top => (x, y, width, height + arrowLengthInPixels),
			PopoverSide.Right => (x - arrowLengthInPixels, y, width + arrowLengthInPixels, height),
			_ => (x, y, width + arrowLengthInPixels, height)
		};
	}

	void StartTracking()
	{
		if (anchorView is null || request is null)
		{
			return;
		}

		tracker = new PopoverAnchorTracker(() => UpdateLayout(isShowing: true), PostLayoutUpdateWhenTheAnchorMoved);
		observer = anchorView.ViewTreeObserver;
		observer?.AddOnGlobalLayoutListener(tracker);
		observer?.AddOnScrollChangedListener(tracker);
		observer?.AddOnDrawListener(tracker);
		anchorLocationInWindowAtLastDraw = GetLocationInWindow(anchorView);
		request.Popover.MeasureInvalidated += OnPopoverMeasureInvalidated;
		request.Popover.PropertyChanged += OnPopoverPropertyChanged;

		if (chrome is not null)
		{
			windowFrameListener = new PopoverWindowFrameListener(RepairWindowPositionAfterOutdatedFrame);
			windowObserver = chrome.ViewTreeObserver;
			windowObserver?.AddOnGlobalLayoutListener(windowFrameListener);
		}
	}

	void StopTracking()
	{
		if (tracker is not null)
		{
			var currentObserver = observer?.IsAlive is true ? observer : anchorView?.ViewTreeObserver;
			currentObserver?.RemoveOnGlobalLayoutListener(tracker);
			currentObserver?.RemoveOnScrollChangedListener(tracker);
			currentObserver?.RemoveOnDrawListener(tracker);
			tracker.Dispose();
			tracker = null;
		}

		observer = null;

		if (windowFrameListener is not null)
		{
			var currentWindowObserver = windowObserver?.IsAlive is true ? windowObserver : chrome?.ViewTreeObserver;
			currentWindowObserver?.RemoveOnGlobalLayoutListener(windowFrameListener);
			windowFrameListener.Dispose();
			windowFrameListener = null;
		}

		windowObserver = null;

		if (request is not null)
		{
			request.Popover.MeasureInvalidated -= OnPopoverMeasureInvalidated;
			request.Popover.PropertyChanged -= OnPopoverPropertyChanged;
		}
	}

	// The keyboard's pan and transform animations move the anchor in its window without a layout pass or a scroll. Posted, because a draw
	// listener may change no view and may not remove itself
	void PostLayoutUpdateWhenTheAnchorMoved()
	{
		if (anchorView is null)
		{
			return;
		}

		var anchorLocationInWindow = GetLocationInWindow(anchorView);
		if (anchorLocationInWindow == anchorLocationInWindowAtLastDraw)
		{
			return;
		}

		anchorLocationInWindowAtLastDraw = anchorLocationInWindow;
		PostLayoutUpdate();
	}

	void OnPopoverMeasureInvalidated(object? sender, EventArgs e)
	{
		isMeasureInvalidated = true;
		PostLayoutUpdate();
	}

	void OnPopoverPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == VisualElement.BackgroundColorProperty.PropertyName || e.PropertyName == VisualElement.BackgroundProperty.PropertyName)
		{
			UpdateChromeColor();
		}
		else if (e.PropertyName == VisualElement.OpacityProperty.PropertyName && request is not null && chrome is not null)
		{
			chrome.Alpha = (float)request.Popover.Opacity;
		}
	}

	void UpdateChromeColor()
	{
		if (request is null || chrome is null || anchorView?.Context is not Context context)
		{
			return;
		}

		chrome.SetColor(GetBackgroundColor(request.Popover, context));
	}

	void PostLayoutUpdate()
	{
		if (isLayoutUpdatePosted || chrome is null)
		{
			return;
		}

		// Many requests in a row become one update
		isLayoutUpdatePosted = true;
		chrome.Post(() =>
		{
			isLayoutUpdatePosted = false;
			UpdateLayout(isShowing: true);
		});
	}

	void OnPopupWindowDismissed(object? sender, EventArgs e)
	{
		if (sender is not AnchoredPopupWindow { IsDismissedByApp: false } || request is null)
		{
			return;
		}

		var handleNativePopoverClosed = request.HandleNativePopoverClosed;
		StopTracking();
		ReleasePopupWindow(dismissWindow: false);
		handleNativePopoverClosed(PopoverCloseReason.DismissedByUser);
	}

	void ReleasePopupWindow(bool dismissWindow)
	{
		firstLayoutSource?.TrySetResult();
		firstLayoutSource = null;

		var releasedWindow = popupWindow;
		popupWindow = null;

		if (releasedWindow is not null)
		{
			releasedWindow.DismissEvent -= OnPopupWindowDismissed;
			if (dismissWindow && releasedWindow.IsShowing)
			{
				releasedWindow.DismissByApp();
			}
		}

		chrome?.RemoveAllViews();
		chrome = null;
		anchorView = null;
		request = null;
		CurrentLayout = null;
		hasReportedAnchorUnavailable = false;
		isMeasureInvalidated = true;
		narrowedMeasure = null;
		isLayoutUpdatePosted = false;
		requestedWindowRect = null;
		hasRepairedWindowPosition = false;
	}

	// The visible display frame excludes the system bars and the keyboard. In the coordinates of the frame of the anchor's window, in device-independent units
	static Rect GetUsableBounds(AView rootView, (int X, int Y) rootLocationInWindow, Context context)
	{
		using var visibleFrame = new ARect();
		rootView.GetWindowVisibleDisplayFrame(visibleFrame);

		// Both locations include the keyboard's pan, so their difference is where the window frame starts on the screen
		var rootLocationOnScreen = GetLocationOnScreen(rootView);
		var windowLeft = rootLocationOnScreen.X - rootLocationInWindow.X;
		var windowTop = rootLocationOnScreen.Y - rootLocationInWindow.Y;

		var bounds = new Rect(
			context.FromPixels(visibleFrame.Left - windowLeft),
			context.FromPixels(visibleFrame.Top - windowTop),
			context.FromPixels(visibleFrame.Width()),
			context.FromPixels(visibleFrame.Height()));

		return bounds.Inflate(-windowMargin, -windowMargin);
	}

	static (int X, int Y) GetLocationInWindow(AView view)
	{
		var location = new int[2];
		view.GetLocationInWindow(location);
		return (location[0], location[1]);
	}

	static (int X, int Y) GetLocationOnScreen(AView view)
	{
		var location = new int[2];
		view.GetLocationOnScreen(location);
		return (location[0], location[1]);
	}

	static AColor GetBackgroundColor(Popover popover, Context context)
	{
		if (popover.GetSolidBackgroundColor() is Color solidColor)
		{
			return solidColor.ToPlatform();
		}

		return GetFloatingBackgroundColor(context);
	}

	static AColor GetFloatingBackgroundColor(Context context)
	{
		using var typedValue = new TypedValue();
		if (context.Theme?.ResolveAttribute(Android.Resource.Attribute.ColorBackgroundFloating, typedValue, true) is not true)
		{
			return AColor.White;
		}

		return typedValue.ResourceId is 0 ? new AColor(typedValue.Data) : new AColor(context.GetColor(typedValue.ResourceId));
	}

	// PopupWindow dismisses itself on an outside touch and on the back button. Overriding Dismiss is the only way to keep it open when the user may not dismiss it
	sealed class AnchoredPopupWindow(AView contentView, int width, int height, bool canBeDismissedByUser) : PopupWindow(contentView, width, height, true)
	{
		public bool IsDismissedByApp { get; private set; }

		public override void Dismiss()
		{
			if (canBeDismissedByUser || IsDismissedByApp)
			{
				base.Dismiss();
			}
		}

		public void DismissByApp()
		{
			IsDismissedByApp = true;
			Dismiss();
		}
	}
}