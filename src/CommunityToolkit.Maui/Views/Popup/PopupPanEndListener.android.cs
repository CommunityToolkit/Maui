using Android.Views;
using AndroidX.Core.View;
using AndroidView = Android.Views.View;

namespace CommunityToolkit.Maui.Views;

// Works around .NET MAUI measuring the bottom inset while the window still slides back:
// https://github.com/dotnet/maui/blob/5e4acac29f253a7e969c2bf0f6479eb110783be2/src/Core/src/Platform/Android/SafeAreaExtensions.cs#L151-L157
sealed class PopupPanEndListener(AndroidView decorView, AndroidView popupPageLayoutView) : Java.Lang.Object, ViewTreeObserver.IOnPreDrawListener
{
	readonly int[] decorViewLocation = new int[2];

	bool wasPanned;

	public void StartListening() => decorView.ViewTreeObserver?.AddOnPreDrawListener(this);

	public void StopListening() => decorView.ViewTreeObserver?.RemoveOnPreDrawListener(this);

	public bool OnPreDraw()
	{
		decorView.GetLocationInWindow(decorViewLocation);
		var isPanned = decorViewLocation[1] is not 0;

		if (wasPanned && !isPanned)
		{
			ViewCompat.RequestApplyInsets(popupPageLayoutView);
		}

		wasPanned = isPanned;
		return true;
	}
}