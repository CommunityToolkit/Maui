using Android.App;
using Android.Views;
using Microsoft.Maui.Platform;
using AndroidView = Android.Views.View;
using AndroidWindow = Android.Views.Window;

namespace CommunityToolkit.Maui.Views;

public partial class Popup
{
	(AndroidWindow Window, SoftInput PreviousSoftInputMode)? dialogWindowWithChangedSoftInputMode;
	Action? stopFollowingKeyboard;

	partial void OnPlatformPopupOpened()
	{
		// A destroyed activity does not close its popups, so the same Popup can be shown again while it still follows the keyboard in its old window
		OnPlatformPopupClosed();

		if (Handler?.PlatformView is not AndroidView popupView)
		{
			// .NET MAUI raises NavigatedTo before it creates the native views when the popup is shown early, for example in OnAppearing of the first page
			Loaded += OnLoaded;
			return;
		}

		if (popupView.Context?.GetActivity() is not Activity activity
			|| GetDialogWindow(activity, popupView) is not AndroidWindow dialogWindow
			|| Parent?.Parent is not PopupPage.PopupPageLayout popupPageLayout
			|| popupPageLayout.Handler?.PlatformView is not AndroidView popupPageLayoutView)
		{
			return;
		}

		// AdjustPan would move the whole window with its dimmed background, and below Android 11 AdjustNothing hides the height of the keyboard
		ResizeForKeyboard(dialogWindow);

		var keyboardFollower = new PopupKeyboardFollower(dialogWindow.DecorView, popupPageLayout, popupPageLayoutView, popupView, () => activity.IsInMultiWindowMode);
		keyboardFollower.StartListening();
		stopFollowingKeyboard = keyboardFollower.StopListening;
	}

	partial void OnPlatformPopupClosed()
	{
		Loaded -= OnLoaded;

		stopFollowingKeyboard?.Invoke();
		stopFollowingKeyboard = null;

		dialogWindowWithChangedSoftInputMode?.Window.SetSoftInputMode(dialogWindowWithChangedSoftInputMode.Value.PreviousSoftInputMode);
		dialogWindowWithChangedSoftInputMode = null;
	}

	// Not GetCurrentWindow: it returns the topmost dialog, which may not host this popup, and changes its status bar flags
	static AndroidWindow? GetDialogWindow(Activity activity, AndroidView popupView)
	{
		var dialogWindows = activity.GetFragmentManager()?.Fragments.OfType<AndroidX.Fragment.App.DialogFragment>().Select(static dialogFragment => dialogFragment.Dialog?.Window);
		return dialogWindows?.FirstOrDefault(window => window?.DecorView.Equals(popupView.RootView) is true);
	}

	void OnLoaded(object? sender, EventArgs e)
	{
		Loaded -= OnLoaded;
		OnPlatformPopupOpened();
	}

	void ResizeForKeyboard(AndroidWindow dialogWindow)
	{
		if (dialogWindow.Attributes is not WindowManagerLayoutParams attributes)
		{
			return;
		}

		dialogWindowWithChangedSoftInputMode = (dialogWindow, attributes.SoftInputMode);
		dialogWindow.SetSoftInputMode((attributes.SoftInputMode & ~SoftInput.MaskAdjust) | SoftInput.AdjustResize);
	}
}