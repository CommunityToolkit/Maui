using Android.Views;
using AndroidX.Core.View;
using View = Android.Views.View;

namespace CommunityToolkit.Maui.Alerts;

// Keeps a snackbar without an anchor above the soft keyboard. Material does this only when the window is resized for the keyboard: by default,
// .NET MAUI pans the window instead, and then the insets that Material reads do not include the keyboard.
sealed class SnackbarKeyboardAvoider
{
	readonly View snackbarView;
	readonly int leftMargin;
	readonly int topMargin;
	readonly int rightMargin;
	readonly int bottomMargin;

	readonly int[] parentLocation = new int[2];

	int keyboardMargin;

	SnackbarKeyboardAvoider(View snackbarView, ViewGroup.MarginLayoutParams margins)
	{
		this.snackbarView = snackbarView;
		leftMargin = margins.LeftMargin;
		topMargin = margins.TopMargin;
		rightMargin = margins.RightMargin;
		bottomMargin = margins.BottomMargin;
	}

	// Call it before the snackbar is shown: Material adds the window insets to the margins after that
	public static void KeepAboveTheKeyboard(View snackbarView)
	{
		if (snackbarView.LayoutParameters is not ViewGroup.MarginLayoutParams margins)
		{
			return;
		}

		var avoider = new SnackbarKeyboardAvoider(snackbarView, margins);
		ViewTreeObserver? viewTreeObserver = null;

		// Android changes the pan of the window after the layout pass, while it draws, and moves it frame by frame: only PreDraw is raised for each of them
		snackbarView.ViewAttachedToWindow += (_, _) =>
		{
			viewTreeObserver = snackbarView.ViewTreeObserver;
			viewTreeObserver?.PreDraw += avoider.OnPreDraw;
		};
		snackbarView.ViewDetachedFromWindow += (_, _) =>
		{
			if (viewTreeObserver?.IsAlive is true)
			{
				viewTreeObserver.PreDraw -= avoider.OnPreDraw;
			}
		};
	}

	void OnPreDraw(object? sender, ViewTreeObserver.PreDrawEventArgs e)
	{
		UpdateMargins();

		// Draw this frame also when the margins changed: the layout pass that they ask for draws the next one
		e.Handled = true;
	}

	void UpdateMargins()
	{
		if (snackbarView.Parent is not View parentView
			|| parentView.RootView is not View rootView
			|| snackbarView.LayoutParameters is not ViewGroup.MarginLayoutParams margins)
		{
			return;
		}

		var keyboardHeight = ViewCompat.GetRootWindowInsets(rootView)?.GetInsets(WindowInsetsCompat.Type.Ime())?.Bottom ?? 0;
		if (keyboardHeight == 0 && keyboardMargin == 0)
		{
			return;
		}

		// The location includes the pan of the window
		parentView.GetLocationInWindow(parentLocation);
		var coveredHeight = keyboardHeight - (rootView.Height - parentLocation[1] - parentView.Height);

		// The insets that Material has already added, which include the keyboard when the window is resized for it
		var insetMargin = margins.BottomMargin - bottomMargin - keyboardMargin;
		var newKeyboardMargin = keyboardHeight > 0 ? Math.Max(coveredHeight - insetMargin, 0) : 0;

		if (newKeyboardMargin == keyboardMargin)
		{
			return;
		}

		// Material takes margins that are set on the snackbar as the new base, and adds the insets to them again
		keyboardMargin = newKeyboardMargin;
		margins.SetMargins(leftMargin, topMargin, rightMargin, bottomMargin + keyboardMargin);
		snackbarView.LayoutParameters = margins;
	}
}
