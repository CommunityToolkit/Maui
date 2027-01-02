using System.Diagnostics.CodeAnalysis;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View;
using CommunityToolkit.Maui.Extensions;
using Google.Android.Material.Shape;
using Google.Android.Material.Snackbar;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Platform;
using Object = Java.Lang.Object;
using View = Android.Views.View;

namespace CommunityToolkit.Maui.Alerts;

public partial class Snackbar
{
	// The part of the free height of the window that a snackbar too tall for the room above its anchor needs there to stay above the anchor
	const double minimumRoomAboveAnchor = 1.0 / 3;

	TaskCompletionSource<bool>? dismissedTCS;

	static Google.Android.Material.Snackbar.Snackbar? PlatformSnackbar { get; set; }

	/// <summary>
	/// Dispose Snackbar
	/// </summary>
	protected virtual void Dispose(bool isDisposing)
	{
		if (isDisposed)
		{
			return;
		}

		if (isDisposing)
		{
			PlatformSnackbar?.Dispose();
		}

		isDisposed = true;
	}

	// Material adds the window insets that the snackbar receives to its margins, which keeps it above the system bars. Before Android 11, a view
	// that consumes the insets also hides them from the views after it in the same parent, as the root view of .NET MAUI does, so the snackbar
	// gets them here: when it is attached, and again after every layout pass, because a rotation changes them.
	static void KeepAboveTheSystemBarsBeforeAndroid11(View snackbarView)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			return;
		}

		snackbarView.ViewAttachedToWindow += static (_, e) => DispatchWindowInsets(e.AttachedView);

		// Android ignores a layout request that a view makes while its layout change is reported
		snackbarView.LayoutChange += static (sender, _) =>
		{
			if (sender is View view)
			{
				view.Post(() => DispatchWindowInsets(view));
			}
		};
	}

	static void DispatchWindowInsets(View snackbarView)
	{
		if (snackbarView.Parent is not View parentView
			|| parentView.RootView is not View rootView
			|| ViewCompat.GetRootWindowInsets(snackbarView) is not WindowInsetsCompat rootInsets)
		{
			return;
		}

		// Where the parent already ends above a system bar, for example in a window that fits the system windows, no inset is left. A window that
		// is panned for the keyboard moves the root view with the parent, and the pan is no free space: it goes away when the keyboard closes.
		var parentLocation = new int[2];
		parentView.GetLocationInWindow(parentLocation);
		var rootLocation = new int[2];
		rootView.GetLocationInWindow(rootLocation);
		var left = Math.Max(parentLocation[0] - rootLocation[0], 0);
		var top = Math.Max(parentLocation[1] - rootLocation[1], 0);
		var right = Math.Max(rootView.Width - left - parentView.Width, 0);
		var bottom = Math.Max(rootView.Height - top - parentView.Height, 0);

		ViewCompat.DispatchApplyWindowInsets(snackbarView, rootInsets.Inset(left, top, right, bottom));
	}

	// Material places an anchored snackbar above its anchor only. An anchor that fills the page, or is at its top, leaves no room there
	static bool HasRoomAbove(View anchorView, View snackbarView, View parentView)
	{
		if (!anchorView.IsLaidOut
			|| parentView.RootView is not View rootView
			|| snackbarView.LayoutParameters is not ViewGroup.MarginLayoutParams margins)
		{
			return true;
		}

		var insets = ViewCompat.GetRootWindowInsets(rootView)?.GetInsets(WindowInsetsCompat.Type.SystemBars() | WindowInsetsCompat.Type.DisplayCutout() | WindowInsetsCompat.Type.Ime());
		var topInset = insets?.Top ?? 0;
		var freeHeight = rootView.Height - topInset - (insets?.Bottom ?? 0);

		// The location in the window includes its pan for the keyboard, so an anchor that is panned off the screen has no room above it
		var anchorLocation = new int[2];
		anchorView.GetLocationInWindow(anchorLocation);
		var freeHeightAbove = anchorLocation[1] - topInset;

		snackbarView.Measure(
			View.MeasureSpec.MakeMeasureSpec(Math.Max(parentView.Width - margins.LeftMargin - margins.RightMargin, 0), MeasureSpecMode.Exactly),
			View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));

		return freeHeightAbove >= snackbarView.MeasuredHeight + margins.TopMargin + margins.BottomMargin
			|| freeHeightAbove >= minimumRoomAboveAnchor * freeHeight;
	}

	// Material reads 0, -1 and -2 as its LENGTH_LONG, LENGTH_SHORT and LENGTH_INDEFINITE constants and only a positive duration as a
	// number of milliseconds: a Duration below 1 ms is shown for 1 ms, so that the snackbar goes away at once, as on the other platforms
	static int GetMaterialDuration(TimeSpan duration) => (int)Math.Max(duration.TotalMilliseconds, 1);

	bool TryGetPageActiveModalPage([NotNullWhen(true)] out View? modalPage)
	{
		var window = (Anchor as VisualElement)?.Window ?? Application.Current?.Windows.FirstOrDefault();
		if (window?.Page is Page mainPage
			&& mainPage.Navigation.ModalStack.Count > 0
			&& mainPage.Navigation.ModalStack.Last().Handler?.PlatformView is View platformModalPage)
		{
			modalPage = platformModalPage;
			return true;
		}

		modalPage = null;
		return false;
	}

	View GetParentView()
	{
		if (TryGetPageActiveModalPage(out var modalPage))
		{
			return modalPage;
		}

		// The current activity can be the one of another window than the anchor's
		var anchorWindowContent = (Anchor?.Handler?.PlatformView as View)?.RootView?.FindViewById(Android.Resource.Id.Content);

		return anchorWindowContent ?? Platform.CurrentActivity?.Window?.DecorView.FindViewById(Android.Resource.Id.Content) ?? throw new NotSupportedException("Unable to retrieve Snackbar parent");
	}

	async Task DismissPlatform(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		if (PlatformSnackbar is null)
		{
			dismissedTCS = null;
			return;
		}

		if (!PlatformSnackbar.IsPeerDisposed())
		{
			PlatformSnackbar.Dismiss();
		}

		if (dismissedTCS is not null)
		{
			await dismissedTCS.Task.WaitAsync(token);
		}
	}

	/// <summary>
	/// Show Snackbar
	/// </summary>
	async Task ShowPlatform(CancellationToken token)
	{
		await DismissPlatform(token);
		token.ThrowIfCancellationRequested();

		var parentView = GetParentView();
		PlatformSnackbar = Google.Android.Material.Snackbar.Snackbar.Make(parentView, Text, GetMaterialDuration(Duration));
		var snackbarView = PlatformSnackbar.View;

		if (Anchor is not Page)
		{
			PlatformSnackbar.SetAnchorView(Anchor?.Handler?.PlatformView as View);

			// Material places an anchored snackbar above its anchor when it shows it, and places it again after a layout pass only when its
			// anchor layout listener is enabled. Without the listener the snackbar keeps the bottom margin computed when it was shown: after a
			// rotation to landscape that margin can be taller than the parent, and the snackbar is laid out above the screen with no height
			PlatformSnackbar.AnchorViewLayoutListenerEnabled = true;
		}

		var fontManager = Application.Current?.Handler?.MauiContext?.Services.GetRequiredService<IFontManager>() ?? throw new InvalidOperationException($"{nameof(IFontManager)} Required");
		KeepAboveTheSystemBarsBeforeAndroid11(snackbarView);

		// Material lifts a snackbar that can be swiped away above the area of the system gestures. Only the snackbar of a modal page can be
		// swiped away, because its parent is a CoordinatorLayout, so it would sit higher than the snackbar of any other page
		PlatformSnackbar.SetGestureInsetBottomIgnored(true);

		SetContainerForView(snackbarView);
		SetMessageForView(snackbarView, fontManager);
		SetActionForSnackbar(PlatformSnackbar, fontManager);

		if (PlatformSnackbar.AnchorView is View anchorView && !HasRoomAbove(anchorView, snackbarView, parentView))
		{
			PlatformSnackbar.SetAnchorView(null);
		}

		if (PlatformSnackbar.AnchorView is null)
		{
			SnackbarKeyboardAvoider.KeepAboveTheKeyboard(snackbarView);
		}

		PlatformSnackbar.Show();
	}

	void SetContainerForView(in View snackbarView)
	{
		var density = snackbarView.Context?.Resources?.DisplayMetrics?.Density ?? 1;
		var topLeft = (float)(VisualOptions.CornerRadius.TopLeft * density);
		var topRight = (float)(VisualOptions.CornerRadius.TopRight * density);
		var bottomRight = (float)(VisualOptions.CornerRadius.BottomRight * density);
		var bottomLeft = (float)(VisualOptions.CornerRadius.BottomLeft * density);

		switch (snackbarView.Background)
		{
			// The background that Material builds for a snackbar under a Material Components theme
			case GradientDrawable gradientDrawable:
				gradientDrawable.SetColor(VisualOptions.BackgroundColor.ToPlatform().ToArgb());

				// GradientDrawable takes an x and a y radius per corner, in the order top left, top right, bottom right, bottom left
				gradientDrawable.SetCornerRadii([topLeft, topLeft, topRight, topRight, bottomRight, bottomRight, bottomLeft, bottomLeft]);

				snackbarView.SetBackground(gradientDrawable);
				break;

			// The background that Material builds under a Material 3 theme. Its snackbar style colors it with a backgroundTint, which
			// replaces the fill color, so the color is applied as the tint (as Material's Snackbar.setBackgroundTint does)
			case MaterialShapeDrawable materialShapeDrawable:
				materialShapeDrawable.ShapeAppearanceModel = materialShapeDrawable.ShapeAppearanceModel.ToBuilder()
					.SetTopLeftCornerSize(topLeft)
					.SetTopRightCornerSize(topRight)
					.SetBottomRightCornerSize(bottomRight)
					.SetBottomLeftCornerSize(bottomLeft)
					.Build();

				snackbarView.BackgroundTintList = ColorStateList.ValueOf(VisualOptions.BackgroundColor.ToPlatform());
				break;
		}
	}

	void SetMessageForView(in View snackbarView, IFontManager fontManager)
	{
		var snackTextView = snackbarView.FindViewById<TextView>(Resource.Id.snackbar_text) ?? throw new InvalidOperationException("Unable to find Snackbar text view");
		SnackbarMessageLineLimiter.LimitToFreeHeight(snackbarView, snackTextView);

		snackTextView.SetTextColor(VisualOptions.TextColor.ToPlatform());

		// Material's style makes the message translucent, which blends the text color with the background color
		snackTextView.Alpha = 1;

		if (VisualOptions.Font.Size > 0)
		{
			snackTextView.SetTextSize(ComplexUnitType.Dip, (float)VisualOptions.Font.Size);
		}

		snackTextView.SetTypeface(fontManager.GetTypeface(VisualOptions.Font), TypefaceStyle.Normal);

		snackTextView.LetterSpacing = (float)VisualOptions.CharacterSpacing;
	}

	[MemberNotNull(nameof(dismissedTCS))]
	void SetActionForSnackbar(in Google.Android.Material.Snackbar.Snackbar platformSnackbar, IFontManager fontManager)
	{
		var snackActionButtonView = platformSnackbar.View.FindViewById<TextView>(Resource.Id.snackbar_action) ?? throw new InvalidOperationException("Unable to find Snackbar action button");

		platformSnackbar.SetActionTextColor(VisualOptions.ActionButtonTextColor.ToPlatform());
		if (VisualOptions.ActionButtonFont.Size > 0)
		{
			snackActionButtonView.SetTextSize(ComplexUnitType.Dip, (float)VisualOptions.ActionButtonFont.Size);
		}

		snackActionButtonView.SetTypeface(fontManager.GetTypeface(VisualOptions.ActionButtonFont), TypefaceStyle.Normal);

		platformSnackbar.SetAction(ActionButtonText, _ => Action?.Invoke());

		platformSnackbar.AddCallback(new SnackbarCallback(this, dismissedTCS = new()));
	}

	sealed class SnackbarCallback(in Snackbar snackbar, in TaskCompletionSource<bool> dismissedTcs) : BaseTransientBottomBar.BaseCallback
	{
		readonly Snackbar snackbar = snackbar;
		readonly TaskCompletionSource<bool> dismissedTCS = dismissedTcs;

		public override void OnShown(Object? transientBottomBar)
		{
			base.OnShown(transientBottomBar);
			snackbar.OnShown();
		}

		public override void OnDismissed(Object? transientBottomBar, int e)
		{
			base.OnDismissed(transientBottomBar, e);

			// Material reports a snackbar that is dismissed again while it animates out (for example by the next snackbar, as
			// DISMISS_EVENT_CONSECUTIVE after DISMISS_EVENT_MANUAL) once per dismissal: raise Dismissed only for the first one
			if (dismissedTCS.TrySetResult(true))
			{
				snackbar.OnDismissed();
			}
		}
	}
}