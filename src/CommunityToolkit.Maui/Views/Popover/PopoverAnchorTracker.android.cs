using Android.Views;

namespace CommunityToolkit.Maui.Views;

// Raised on every layout pass, scroll and draw of the anchor's window, so the callbacks must stay cheap
sealed class PopoverAnchorTracker(Action updateLayout, Action postLayoutUpdateWhenTheAnchorMoved) : Java.Lang.Object, ViewTreeObserver.IOnGlobalLayoutListener, ViewTreeObserver.IOnScrollChangedListener, ViewTreeObserver.IOnDrawListener
{
	public void OnGlobalLayout() => updateLayout();

	public void OnScrollChanged() => updateLayout();

	public void OnDraw() => postLayoutUpdateWhenTheAnchorMoved();
}