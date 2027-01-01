using Android.App;
using Android.Views;
using AndroidX.Core.View;
using Microsoft.Maui.Platform;
using AndroidView = Android.Views.View;
using AndroidWindow = Android.Views.Window;

namespace CommunityToolkit.Maui.Views;

public partial class Popup
{
	/// <summary>
	/// Stores the native windows that resize for the keyboard while the popup is open, with the soft input mode to restore afterward.
	/// </summary>
	readonly List<(AndroidWindow Window, SoftInput PreviousSoftInputMode)> windowsResizingForKeyboard = [];

	partial void OnPlatformPopupOpened()
	{
		if (Handler?.PlatformView is not AndroidView platformView || platformView.Context?.GetActivity() is not Activity activity)
		{
			return;
		}

		// .NET MAUI applies no keyboard inset to any view, not even to one in the window of a dialog, while the window of the activity pans
		ResizeForKeyboard(activity.Window);

		// .NET MAUI shows the popup in the window of a dialog, which takes its soft input mode from the activity before the popup is opened.
		// Like Android does for SoftInput.AdjustUnspecified, it resizes only for content that can scroll: a popup that cannot get small enough hides its focused
		// entry behind the keyboard, unless its window pans
		if (ContainsScrollContainer(platformView))
		{
			ResizeForKeyboard(GetDialogWindow(activity, platformView));
		}
	}

	partial void OnPlatformPopupClosed()
	{
		foreach (var (window, previousSoftInputMode) in windowsResizingForKeyboard)
		{
			window.SetSoftInputMode(previousSoftInputMode);
		}

		windowsResizingForKeyboard.Clear();
	}

	static bool ContainsScrollContainer(AndroidView view)
	{
		// The AndroidX views behind ScrollView and CollectionView do not all set IsScrollContainer
		if (view.IsScrollContainer || view is IScrollingView)
		{
			return true;
		}

		if (view is ViewGroup viewGroup)
		{
			for (var i = 0; i < viewGroup.ChildCount; i++)
			{
				if (viewGroup.GetChildAt(i) is AndroidView child && ContainsScrollContainer(child))
				{
					return true;
				}
			}
		}

		return false;
	}

	static AndroidWindow? GetDialogWindow(Activity activity, AndroidView platformView)
	{
		var dialogWindows = activity.GetFragmentManager()?.Fragments.OfType<AndroidX.Fragment.App.DialogFragment>().Select(static dialogFragment => dialogFragment.Dialog?.Window);
		return dialogWindows?.FirstOrDefault(window => window?.DecorView.Equals(platformView.RootView) is true);
	}

	void ResizeForKeyboard(AndroidWindow? window)
	{
		if (window?.Attributes is not WindowManagerLayoutParams attributes || windowsResizingForKeyboard.Exists(resizingWindow => resizingWindow.Window.Equals(window)))
		{
			return;
		}

		windowsResizingForKeyboard.Add((window, attributes.SoftInputMode));
		window.SetSoftInputMode((attributes.SoftInputMode & ~SoftInput.MaskAdjust) | SoftInput.AdjustResize);
	}
}
