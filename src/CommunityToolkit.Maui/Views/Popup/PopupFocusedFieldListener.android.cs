using Android.Views;
using AndroidX.Core.View;
using AndroidRect = Android.Graphics.Rect;
using AndroidView = Android.Views.View;

namespace CommunityToolkit.Maui.Views;

// PreDraw comes after the layout pass and before the drawing, so the frame that would show a cut-off field can be skipped.
// Android raises it for every frame, so it must stay cheap
sealed class PopupFocusedFieldListener(AndroidView decorView, AndroidView popupPageLayoutView, AndroidView popupView, Action panToFocusedField) : Java.Lang.Object, ViewTreeObserver.IOnPreDrawListener
{
	// Android rounds the position and the size of each view to whole pixels, so a parent can end one pixel before its content
	const int roundingTolerance = 1;

	AndroidView? lastFocusedView;
	int lastAvailableHeight = int.MaxValue;

	// Android replaces the ViewTreeObserver when it attaches the window, so it is never stored
	public void StartListening() => decorView.ViewTreeObserver?.AddOnPreDrawListener(this);

	public void StopListening() => decorView.ViewTreeObserver?.RemoveOnPreDrawListener(this);

	public bool OnPreDraw()
	{
		// The sizes are not final yet: Android raises PreDraw again after the next layout pass
		if (popupPageLayoutView.IsLayoutRequested)
		{
			return true;
		}

		var availableHeight = popupPageLayoutView.Height - popupPageLayoutView.PaddingTop - popupPageLayoutView.PaddingBottom;
		var focusedView = popupView.FindFocus();

		// Scrolling to the field after every layout pass would undo the scrolling of the user
		var mustFieldBeChecked = availableHeight < lastAvailableHeight || focusedView != lastFocusedView;
		lastAvailableHeight = availableHeight;
		lastFocusedView = focusedView;

		if (!mustFieldBeChecked
			|| focusedView is null
			|| !focusedView.OnCheckIsTextEditor()
			|| !IsKeyboardVisible()
			|| IsWhollyVisible(focusedView)
			|| TryScrollToField(focusedView))
		{
			return true;
		}

		panToFocusedField();
		return false;
	}

	static bool TryScrollToField(AndroidView field)
	{
		using var lineOfCursor = new AndroidRect();
		field.GetFocusedRect(lineOfCursor);

		for (var parent = field.Parent; parent is AndroidView parentView; parent = parentView.Parent)
		{
			if (CanScrollVertically(parentView) && parentView.Height >= lineOfCursor.Height() && IsWhollyVisible(parentView))
			{
				using var areaToShow = new AndroidRect(lineOfCursor);
				if (field.Height <= parentView.Height)
				{
					field.GetDrawingRect(areaToShow);
				}

				// Not immediate: NestedScrollView already scrolls to the field after it gets smaller, and would add the rest of that scroll to an immediate one
				field.RequestRectangleOnScreen(areaToShow, false);
				return true;
			}
		}

		return false;
	}

	static bool CanScrollVertically(AndroidView view) => view.CanScrollVertically(1) || view.CanScrollVertically(-1);

	static bool IsWhollyVisible(AndroidView view)
	{
		using var visibleArea = new AndroidRect();
		return view.GetLocalVisibleRect(visibleArea) && visibleArea.Height() >= view.Height - roundingTolerance;
	}

	bool IsKeyboardVisible() => ViewCompat.GetRootWindowInsets(popupView)?.IsVisible(WindowInsetsCompat.Type.Ime()) is true;
}
