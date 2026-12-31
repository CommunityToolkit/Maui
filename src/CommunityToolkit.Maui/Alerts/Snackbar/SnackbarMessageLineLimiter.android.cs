using Android.Views;
using Android.Widget;
using AndroidX.Core.View;
using View = Android.Views.View;

namespace CommunityToolkit.Maui.Alerts;

// Lets the message of a snackbar use the free height: from the system bars and the display cutout at the top of the window down to the bottom
// margin that Material gives the snackbar, which keeps it above the system bars or its anchor. A TextView ends a text that is too long with an
// ellipsis only at its maximum number of lines, not at its maximum height, so the free height is applied as a number of lines.
sealed class SnackbarMessageLineLimiter : Java.Lang.Object, IOnApplyWindowInsetsListener
{
	readonly View snackbarView;
	readonly TextView messageView;

	int limitedToHeight;

	SnackbarMessageLineLimiter(View snackbarView, TextView messageView)
	{
		this.snackbarView = snackbarView;
		this.messageView = messageView;
	}

	public static void LimitToFreeHeight(View snackbarView, TextView messageView)
	{
		var limiter = new SnackbarMessageLineLimiter(snackbarView, messageView);
		messageView.SetMaxLines(int.MaxValue);

		// Android ignores a layout request that a view makes while its layout change is reported. The margins change after the first layout pass
		// too, for example when the device is rotated or the anchor moves.
		snackbarView.LayoutChange += (_, _) => limiter.UpdateMaximumLinesAfterLayout();

		// A status bar that appears or goes away changes the free height without a layout pass. Material listens on the snackbar itself.
		ViewCompat.SetOnApplyWindowInsetsListener(messageView, limiter);
	}

	public WindowInsetsCompat? OnApplyWindowInsets(View? view, WindowInsetsCompat? insets)
	{
		UpdateMaximumLinesAfterLayout();

		return insets;
	}

	static int GetFreeHeight(View snackbarView, View parentView, ViewGroup.MarginLayoutParams margins)
	{
		var topInset = ViewCompat.GetRootWindowInsets(snackbarView)?.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout())?.Top ?? 0;
		var parentLocation = new int[2];
		parentView.GetLocationInWindow(parentLocation);

		return parentView.Height - Math.Max(topInset - parentLocation[1], 0) - margins.TopMargin - margins.BottomMargin;
	}

	static int CountLinesWithin(Android.Text.Layout textLayout, int height)
	{
		var lineCount = 0;
		while (lineCount < textLayout.LineCount && textLayout.GetLineBottom(lineCount) <= height)
		{
			lineCount++;
		}

		return Math.Max(lineCount, 1);
	}

	void UpdateMaximumLinesAfterLayout() => snackbarView.Post(UpdateMaximumLines);

	void UpdateMaximumLines()
	{
		if (snackbarView.Parent is not View parentView
			|| snackbarView.LayoutParameters is not ViewGroup.MarginLayoutParams margins
			|| messageView.Layout is not Android.Text.Layout textLayout)
		{
			return;
		}

		var freeHeight = GetFreeHeight(snackbarView, parentView, margins);
		var hasMoreRoom = freeHeight > limitedToHeight;
		limitedToHeight = freeHeight;

		// The layout has only the lines up to the current limit: the next layout pass has them all, and is limited then
		if (hasMoreRoom && messageView.MaxLines != int.MaxValue)
		{
			messageView.SetMaxLines(int.MaxValue);
			return;
		}

		// Everything in the snackbar but the text: the paddings, and an action button that is too wide to stay next to the message
		var textHeight = messageView.Height - messageView.CompoundPaddingTop - messageView.CompoundPaddingBottom;
		var freeTextHeight = freeHeight - (snackbarView.Height - textHeight);

		if (textLayout.Height > freeTextHeight && CountLinesWithin(textLayout, freeTextHeight) is var maximumLines && maximumLines != messageView.MaxLines)
		{
			messageView.SetMaxLines(maximumLines);
		}
	}
}
