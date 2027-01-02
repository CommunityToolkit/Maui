using System.Diagnostics.CodeAnalysis;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View;
using AndroidRect = Android.Graphics.Rect;
using AndroidView = Android.Views.View;

namespace CommunityToolkit.Maui.Views;

// Measures where the layout has the field, not where it is drawn: a popup can slide, and an app can animate it in while the keyboard opens
sealed class PopupFocusedField(AndroidView popupView)
{
	// Android rounds the position and the size of each view to whole pixels, so a parent can end one pixel before its content
	const int roundingTolerance = 1;

	// Shared, because the field is checked in every frame in which the keyboard moves. Only the main thread uses them
	static readonly AndroidRect area = new();
	static readonly AndroidRect clipBounds = new();

	AndroidView? lastFocusedView;
	int lastAvailableHeight = int.MaxValue;
	int lastFieldBottom = int.MaxValue;
	int lastCursorBottom;

	static int GetBottomInWindow(AndroidView view) => GetTopInWindow(view) + view.Height;

	public bool IsInsideScrollingContent()
	{
		for (var parent = popupView.FindFocus()?.Parent; parent is AndroidView parentView && parentView != popupView; parent = parentView.Parent)
		{
			if (parentView is IScrollingView or AbsListView)
			{
				return true;
			}
		}

		return false;
	}

	public bool IsTextFieldFocused() => TryGetTextField(out _);

	public bool CanOnlyBeShownBySliding(int keyboardTop) => TryGetTextField(out var field)
		&& !IsWhollyVisible(field, keyboardTop)
		&& FindScrollContainerForCursor(field, keyboardTop) is null;

	// Returns false when nothing in the popup can scroll to the field that the keyboard cuts off.
	// Runs for every drawn frame, so it must stay cheap
	public bool TryKeepVisible(int keyboardTop, int availableHeight, bool wasPopupLaidOut, bool isKeyboardOpen, bool isKeyboardMoving)
	{
		var focusedView = popupView.FindFocus();

		var didPopupShrinkOrFocusMove = availableHeight < lastAvailableHeight || focusedView != lastFocusedView;
		var didFieldMoveDown = false;
		if (focusedView is not null && (didPopupShrinkOrFocusMove || wasPopupLaidOut))
		{
			var fieldBottom = GetBottomInWindow(focusedView) - GetTopInWindow(popupView);
			didFieldMoveDown = fieldBottom > lastFieldBottom;
			lastFieldBottom = fieldBottom;
		}

		lastFocusedView = focusedView;

		// Not while the keyboard moves, so that the field is checked once more, and scrolled to, when the keyboard is still
		if (!isKeyboardMoving)
		{
			lastAvailableHeight = availableHeight;
		}

		// A layout pass can also clip a field that stays in place, for example while the app collapses the section around it
		if (!isKeyboardOpen
			|| !(didPopupShrinkOrFocusMove || didFieldMoveDown)
			|| focusedView?.OnCheckIsTextEditor() is not true
			|| IsWhollyVisible(focusedView, keyboardTop))
		{
			return true;
		}

		if (FindScrollContainerForCursor(focusedView, keyboardTop) is not AndroidView scrollContainer)
		{
			return false;
		}

		// Scrolling to the field after every layout pass would undo the scrolling of the user
		if (didPopupShrinkOrFocusMove && !isKeyboardMoving)
		{
			ScrollToField(focusedView, scrollContainer);
		}

		return true;
	}

	public bool DidFocusOrCursorMove(int heightAboveKeyboard)
	{
		var focusedView = popupView.FindFocus();
		var cursorBottom = focusedView is not null && focusedView.Height > heightAboveKeyboard ? GetCursorBottom(focusedView) : 0;
		var didMove = focusedView != lastFocusedView || cursorBottom != lastCursorBottom;

		lastFocusedView = focusedView;
		lastCursorBottom = cursorBottom;
		return didMove;
	}

	public bool TryGetBottomToShow(int heightAboveKeyboard, out int bottomInWindow)
	{
		bottomInWindow = 0;
		if (!TryGetTextField(out var field))
		{
			return false;
		}

		bottomInWindow = field.Height <= heightAboveKeyboard
			? GetBottomInWindow(field)
			: GetTopInWindow(field) + GetCursorBottomToShow(field, heightAboveKeyboard);

		// Android still scrolls to a field that just got the focus, so a field below the end of its scroll view will not stay there
		for (var parent = field.Parent; parent is AndroidView parentView && parentView != popupView; parent = parentView.Parent)
		{
			if (CanScrollVertically(parentView))
			{
				bottomInWindow = Math.Min(bottomInWindow, GetBottomInWindow(parentView));
			}
		}

		return true;
	}

	static AndroidView? FindScrollContainerForCursor(AndroidView field, int keyboardTop)
	{
		field.GetFocusedRect(area);
		var heightOfCursorLine = area.Height();

		for (var parent = field.Parent; parent is AndroidView parentView; parent = parentView.Parent)
		{
			if (CanScrollVertically(parentView) && parentView.Height >= heightOfCursorLine && IsWhollyVisible(parentView, keyboardTop))
			{
				return parentView;
			}
		}

		return null;
	}

	static void ScrollToField(AndroidView field, AndroidView scrollContainer)
	{
		if (field.Height <= scrollContainer.Height)
		{
			field.GetDrawingRect(area);
		}
		else
		{
			field.GetFocusedRect(area);
		}

		// Not immediate: NestedScrollView already scrolls to the field after it gets smaller, and would add the rest of that scroll to an immediate one
		field.RequestRectangleOnScreen(area, false);
	}

	static int GetTopInWindow(AndroidView view)
	{
		// Not GetLocationInWindow, which applies the translation and the scale of every view around it. The drawing rectangle starts at the
		// view's own scroll position, which OffsetDescendantRectToMyCoords subtracts again
		view.GetDrawingRect(area);
		(view.RootView as ViewGroup)?.OffsetDescendantRectToMyCoords(view, area);
		return area.Top;
	}

	static int GetCursorBottom(AndroidView field)
	{
		field.GetFocusedRect(area);
		return area.Bottom;
	}

	// A view without a cursor line, such as a WebView, answers with all of itself: showing its bottom would push its top off the screen
	static int GetCursorBottomToShow(AndroidView field, int heightAboveKeyboard)
	{
		field.GetFocusedRect(area);
		return area.Height() > heightAboveKeyboard ? 0 : Math.Clamp(area.Bottom - field.ScrollY, 0, field.Height);
	}

	static bool CanScrollVertically(AndroidView view) => view.CanScrollVertically(1) || view.CanScrollVertically(-1);

	static bool IsWhollyVisible(AndroidView view, int keyboardTop)
	{
		// The window keeps its size while the keyboard is open, so for Android a view behind the keyboard is visible
		if (GetBottomInWindow(view) > keyboardTop + roundingTolerance)
		{
			return false;
		}

		// Not GetLocalVisibleRect: with Material 3, a TextInputEditText answers it for the taller TextInputLayout around it
		area.Set(0, 0, view.Width, view.Height);
		var child = view;
		while (child.Parent is ViewGroup parent)
		{
			area.Offset(child.Left - parent.ScrollX, child.Top - parent.ScrollY);
			if (!TryClipAreaTo(parent))
			{
				return false;
			}

			child = parent;
		}

		return area.Height() >= view.Height - roundingTolerance;
	}

	// The steps of Android's GetChildVisibleRect, which also applies the translation and the scale of every view:
	// https://github.com/aosp-mirror/platform_frameworks_base/blob/android-16.0.0_r1/core/java/android/view/ViewGroup.java#L6387
	static bool TryClipAreaTo(ViewGroup view)
	{
		var isClippedToItsSize = view.Parent is not ViewGroup parent || parent.ClipChildren;
		if (isClippedToItsSize && !area.Intersect(0, 0, view.Width, view.Height))
		{
			return false;
		}

		// ClipToPadding is on by default, and Android ignores it for a view without padding
		if (view.ClipToPadding
			&& (view.PaddingLeft | view.PaddingTop | view.PaddingRight | view.PaddingBottom) is not 0
			&& !area.Intersect(view.PaddingLeft, view.PaddingTop, view.Width - view.PaddingRight, view.Height - view.PaddingBottom))
		{
			return false;
		}

		return !view.GetClipBounds(clipBounds) || area.Intersect(clipBounds);
	}

	bool TryGetTextField([NotNullWhen(true)] out AndroidView? field)
	{
		field = popupView.FindFocus();
		return field?.OnCheckIsTextEditor() is true;
	}
}