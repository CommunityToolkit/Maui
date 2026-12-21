using Android.Views;

namespace CommunityToolkit.Maui.Views;

sealed class PopoverWindowFrameListener(Action repairWindowPosition) : Java.Lang.Object, ViewTreeObserver.IOnGlobalLayoutListener
{
	public void OnGlobalLayout() => repairWindowPosition();
}
