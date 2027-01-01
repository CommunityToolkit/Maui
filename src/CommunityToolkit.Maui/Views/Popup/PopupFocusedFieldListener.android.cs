using Android.Views;
using AndroidX.Core.View;
using AndroidRect = Android.Graphics.Rect;
using AndroidView = Android.Views.View;

namespace CommunityToolkit.Maui.Views;

// PreDraw comes after the layout pass and before the drawing, so the frame that would show a cut-off field can be skipped.
// Android raises it for every frame, so it must stay cheap
sealed class PopupFocusedFieldListener(AndroidView decorView, AndroidView popupPageLayoutView, AndroidView popupView, Action panToFocusedField) : Java.Lang.Object, ViewTreeObserver.IOnGlobalLayoutListener, ViewTreeObserver.IOnPreDrawListener
{
	// Android rounds the position and the size of each view to whole pixels, so a parent can end one pixel before its content
	const int roundingTolerance = 1;

	AndroidView? lastFocusedView;
	int lastAvailableHeight = int.MaxValue;
	int lastFieldBottom = int.MaxValue;
	bool wasLaidOutSinceLastCheck;

	// Android replaces the ViewTreeObserver when it attaches the window, so it is never stored
	public void StartListening()
	{
		decorView.ViewTreeObserver?.AddOnGlobalLayoutListener(this);
		decorView.ViewTreeObserver?.AddOnPreDrawListener(this);
	}

	public void StopListening()
	{
		decorView.ViewTreeObserver?.RemoveOnGlobalLayoutListener(this);
		decorView.ViewTreeObserver?.RemoveOnPreDrawListener(this);
	}

	// Content that grows can cut the field off while neither the height of the popup nor the focus changes
	public void OnGlobalLayout() => wasLaidOutSinceLastCheck = true;

	public bool OnPreDraw()
	{
		// The sizes are not final yet: Android raises PreDraw again after the next layout pass
		if (popupPageLayoutView.IsLayoutRequested)
		{
			return true;
		}

		var availableHeight = popupPageLayoutView.Height - popupPageLayoutView.PaddingTop - popupPageLayoutView.PaddingBottom;
		var focusedView = popupView.FindFocus();

		var didPopupShrinkOrFocusMove = availableHeight < lastAvailableHeight || focusedView != lastFocusedView;
		var didFieldMoveDown = false;
		if (focusedView is not null && (didPopupShrinkOrFocusMove || wasLaidOutSinceLastCheck))
		{
			var fieldBottom = GetBottomInPopup(focusedView);
			didFieldMoveDown = fieldBottom > lastFieldBottom;
			lastFieldBottom = fieldBottom;
		}

		// A layout pass can also clip a field that stays in place, for example while the app collapses the section around it
		var mustFieldBeChecked = didPopupShrinkOrFocusMove || didFieldMoveDown;
		lastAvailableHeight = availableHeight;
		lastFocusedView = focusedView;
		wasLaidOutSinceLastCheck = false;

		if (!mustFieldBeChecked
			|| focusedView is null
			|| !focusedView.OnCheckIsTextEditor()
			|| !IsKeyboardVisible()
			|| IsWhollyVisible(focusedView))
		{
			return true;
		}

		if (FindScrollContainerForCursor(focusedView) is AndroidView scrollContainer)
		{
			// Scrolling to the field after every layout pass would undo the scrolling of the user
			if (didPopupShrinkOrFocusMove)
			{
				ScrollToField(focusedView, scrollContainer);
			}

			return true;
		}

		panToFocusedField();
		return false;
	}

	static AndroidView? FindScrollContainerForCursor(AndroidView field)
	{
		using var lineOfCursor = new AndroidRect();
		field.GetFocusedRect(lineOfCursor);

		for (var parent = field.Parent; parent is AndroidView parentView; parent = parentView.Parent)
		{
			if (CanScrollVertically(parentView) && parentView.Height >= lineOfCursor.Height() && IsWhollyVisible(parentView))
			{
				return parentView;
			}
		}

		return null;
	}

	static void ScrollToField(AndroidView field, AndroidView scrollContainer)
	{
		using var areaToShow = new AndroidRect();
		if (field.Height <= scrollContainer.Height)
		{
			field.GetDrawingRect(areaToShow);
		}
		else
		{
			field.GetFocusedRect(areaToShow);
		}

		// Not immediate: NestedScrollView already scrolls to the field after it gets smaller, and would add the rest of that scroll to an immediate one
		field.RequestRectangleOnScreen(areaToShow, false);
	}

	static int GetTopInWindow(AndroidView view)
	{
		var location = new int[2];
		view.GetLocationInWindow(location);
		return location[1];
	}

	static bool CanScrollVertically(AndroidView view) => view.CanScrollVertically(1) || view.CanScrollVertically(-1);

	static bool IsWhollyVisible(AndroidView view)
	{
		// Not GetLocalVisibleRect: with Material 3, a TextInputEditText answers it for the taller TextInputLayout around it
		using var visibleArea = new AndroidRect(0, 0, view.Width, view.Height);
		return view.Parent?.GetChildVisibleRect(view, visibleArea, null) is true && visibleArea.Height() >= view.Height - roundingTolerance;
	}

	int GetBottomInPopup(AndroidView field) => GetTopInWindow(field) - GetTopInWindow(popupView) + field.Height;

	bool IsKeyboardVisible() => ViewCompat.GetRootWindowInsets(popupView)?.IsVisible(WindowInsetsCompat.Type.Ime()) is true;
}
