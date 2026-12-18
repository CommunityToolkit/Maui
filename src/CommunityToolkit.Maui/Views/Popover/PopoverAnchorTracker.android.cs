using Android.Views;

namespace CommunityToolkit.Maui.Views;

// Raised on every layout pass and scroll of the anchor's window, so the callback must stay cheap
sealed class PopoverAnchorTracker(Action updateLayout) : Java.Lang.Object, ViewTreeObserver.IOnGlobalLayoutListener, ViewTreeObserver.IOnScrollChangedListener
{
	public void OnGlobalLayout() => updateLayout();

	public void OnScrollChanged() => updateLayout();
}
