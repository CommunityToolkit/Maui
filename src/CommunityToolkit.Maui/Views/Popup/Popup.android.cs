using Android.App;
using Android.Views;
using Microsoft.Maui.Platform;
using AndroidView = Android.Views.View;
using AndroidWindow = Android.Views.Window;

namespace CommunityToolkit.Maui.Views;

public partial class Popup
{
	readonly List<(AndroidWindow Window, SoftInput PreviousSoftInputMode)> windowsWithChangedSoftInputMode = [];

	Action? stopWatchingFocusedField;

	partial void OnPlatformPopupOpened()
	{
		if (Handler?.PlatformView is not AndroidView popupView)
		{
			// .NET MAUI raises NavigatedTo before it creates the native views when the popup is shown early, for example in OnAppearing of the first page
			Loaded -= OnLoaded;
			Loaded += OnLoaded;
			return;
		}

		if (stopWatchingFocusedField is not null
			|| popupView.Context?.GetActivity() is not Activity activity
			|| GetDialogWindow(activity, popupView) is not AndroidWindow dialogWindow
			|| Parent?.Parent is not PopupPage.PopupPageLayout popupPageLayout
			|| popupPageLayout.Handler?.PlatformView is not AndroidView popupPageLayoutView)
		{
			return;
		}

		// .NET MAUI 11.0.10 pads no view for the keyboard while the activity pans, not even in a dialog: https://github.com/dotnet/maui/pull/40272
		// Remove this when MauiPackageVersion is 11.0.20 or later (https://github.com/CommunityToolkit/Maui/issues/3514)
		if (activity.Window is AndroidWindow activityWindow && (activityWindow.Attributes?.SoftInputMode & SoftInput.MaskAdjust) is SoftInput.AdjustPan)
		{
			ChangeAdjustMode(activityWindow, SoftInput.AdjustResize);
		}

		ChangeAdjustMode(dialogWindow, SoftInput.AdjustResize);

		var focusedFieldListener = new PopupFocusedFieldListener(dialogWindow.DecorView, popupPageLayoutView, popupView, () => PanInsteadOfResizing(dialogWindow, popupPageLayout));
		focusedFieldListener.StartListening();
		stopWatchingFocusedField = focusedFieldListener.StopListening;
	}

	partial void OnPlatformPopupClosed()
	{
		Loaded -= OnLoaded;

		stopWatchingFocusedField?.Invoke();
		stopWatchingFocusedField = null;

		foreach (var (window, previousSoftInputMode) in windowsWithChangedSoftInputMode)
		{
			window.SetSoftInputMode(previousSoftInputMode);
		}

		windowsWithChangedSoftInputMode.Clear();

		(Parent?.Parent as PopupPage.PopupPageLayout)?.KeepClearOfKeyboard();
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

	void PanInsteadOfResizing(AndroidWindow dialogWindow, PopupPage.PopupPageLayout popupPageLayout)
	{
		// Together, because a popup that is padded for the keyboard while its window pans cuts the field off
		ChangeAdjustMode(dialogWindow, SoftInput.AdjustPan);
		popupPageLayout.IgnoreKeyboard();

		stopWatchingFocusedField?.Invoke();
	}

	void ChangeAdjustMode(AndroidWindow window, SoftInput adjustMode)
	{
		if (window.Attributes is not WindowManagerLayoutParams attributes)
		{
			return;
		}

		if (!windowsWithChangedSoftInputMode.Exists(changedWindow => changedWindow.Window.Equals(window)))
		{
			windowsWithChangedSoftInputMode.Add((window, attributes.SoftInputMode));
		}

		window.SetSoftInputMode((attributes.SoftInputMode & ~SoftInput.MaskAdjust) | adjustMode);

		// While the keyboard is open, Android 11 keeps the insets of the previous mode until they are requested
		window.DecorView.RequestApplyInsets();
	}
}
