using System.Diagnostics.CodeAnalysis;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View;
using AndroidRect = Android.Graphics.Rect;
using AndroidView = Android.Views.View;

namespace CommunityToolkit.Maui.Views;

sealed class PopupFocusedField(AndroidView popupView)
{
	// Android rounds the position and the size of each view to whole pixels, so a parent can end one pixel before its content
	const int roundingTolerance = 1;

	// Shared, because the field is checked in every frame in which the keyboard moves. Only the main thread uses them
	static readonly AndroidRect area = new();
	static readonly int[] locationInWindow = new int[2];

	AndroidView? lastFocusedView;
	int lastAvailableHeight = int.MaxValue;
	int lastFieldBottom = int.MaxValue;
	int lastCursorBottom;

	public static int GetBottomInWindow(AndroidView view) => GetTopInWindow(view) + view.Height;

	public bool HasScrollingContent() => ContainsScrollingView(popupView);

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

	static bool ContainsScrollingView(AndroidView view)
	{
		if (view is IScrollingView or AbsListView)
		{
			return true;
		}

		if (view is ViewGroup viewGroup)
		{
			for (var index = 0; index < viewGroup.ChildCount; index++)
			{
				if (viewGroup.GetChildAt(index) is AndroidView child && ContainsScrollingView(child))
				{
					return true;
				}
			}
		}

		return false;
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
		view.GetLocationInWindow(locationInWindow);
		return locationInWindow[1];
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
		return view.Parent?.GetChildVisibleRect(view, area, null) is true && area.Height() >= view.Height - roundingTolerance;
	}

	bool TryGetTextField([NotNullWhen(true)] out AndroidView? field)
	{
		field = popupView.FindFocus();
		return field?.OnCheckIsTextEditor() is true;
	}
}
