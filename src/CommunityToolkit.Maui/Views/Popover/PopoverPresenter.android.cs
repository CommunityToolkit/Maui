using Android.Content;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Widget;
using Microsoft.Maui.Platform;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;

namespace CommunityToolkit.Maui.Views;

sealed class PopoverPresenter : IPopoverPresenter
{
	const double elevation = 8;
	const double cornerRadius = 8;

	// Keeps the popover off the edges of the window, as the native popovers of iOS and Windows do
	const double windowMargin = 8;

	AnchoredPopupWindow? popupWindow;

	internal PopupWindow? NativePopupWindow => popupWindow;

	internal PopoverPlacement ActualPlacement { get; private set; }

	public Task ShowAsync(Popover popover, View anchor, PopoverOptions options, Action handleDismissedByUser, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		var mauiContext = anchor.Handler?.MauiContext ?? throw new InvalidOperationException("The anchor has no handler.");
		if (anchor.Handler?.PlatformView is not AView anchorView || anchorView.Context is not Context context || !anchorView.IsAttachedToWindow)
		{
			throw new InvalidOperationException("The anchor is not in a window.");
		}

		var windowBounds = GetWindowBounds(anchorView, context);
		var anchorBounds = GetAnchorBounds(anchorView, context);

		var contentView = popover.ToPlatform(mauiContext);
		var contentSize = ((IView)popover).Measure(windowBounds.Width, windowBounds.Height);
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, windowBounds, options.Placement, IsRightToLeft(anchor));

		var anchoredPopupWindow = new AnchoredPopupWindow(contentView, (int)context.ToPixels(layout.Bounds.Width), (int)context.ToPixels(layout.Bounds.Height), options.CanBeDismissedByTappingOutsideOfPopover)
		{
			Elevation = context.ToPixels(elevation),
			OutsideTouchable = options.CanBeDismissedByTappingOutsideOfPopover
		};
		anchoredPopupWindow.SetBackgroundDrawable(CreateBackground(popover, context));
		anchoredPopupWindow.DismissEvent += (_, _) =>
		{
			if (anchoredPopupWindow.IsDismissedByApp)
			{
				return;
			}

			ReleasePopupWindow();
			handleDismissedByUser();
		};

		popupWindow = anchoredPopupWindow;
		ActualPlacement = layout.Placement;

		anchoredPopupWindow.ShowAtLocation(anchorView, Android.Views.GravityFlags.Top | Android.Views.GravityFlags.Left, (int)context.ToPixels(layout.Bounds.X), (int)context.ToPixels(layout.Bounds.Y));

		return Task.CompletedTask;
	}

	public Task HideAsync(CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		popupWindow?.DismissByApp();
		ReleasePopupWindow();

		return Task.CompletedTask;
	}

	// The visible display frame excludes the system bars and the keyboard. Both rectangles are in the coordinates of the window of the anchor, in device-independent units
	static Rect GetWindowBounds(AView anchorView, Context context)
	{
		var rootView = anchorView.RootView ?? anchorView;
		using var visibleFrame = new Android.Graphics.Rect();
		rootView.GetWindowVisibleDisplayFrame(visibleFrame);

		var rootLocationOnScreen = new int[2];
		rootView.GetLocationOnScreen(rootLocationOnScreen);

		var bounds = new Rect(
			context.FromPixels(visibleFrame.Left - rootLocationOnScreen[0]),
			context.FromPixels(visibleFrame.Top - rootLocationOnScreen[1]),
			context.FromPixels(visibleFrame.Width()),
			context.FromPixels(visibleFrame.Height()));

		return bounds.Inflate(-windowMargin, -windowMargin);
	}

	static Rect GetAnchorBounds(AView anchorView, Context context)
	{
		var anchorLocationInWindow = new int[2];
		anchorView.GetLocationInWindow(anchorLocationInWindow);

		return new Rect(
			context.FromPixels(anchorLocationInWindow[0]),
			context.FromPixels(anchorLocationInWindow[1]),
			context.FromPixels(anchorView.Width),
			context.FromPixels(anchorView.Height));
	}

	static GradientDrawable CreateBackground(Popover popover, Context context)
	{
		var background = new GradientDrawable();
		background.SetCornerRadius(context.ToPixels(cornerRadius));
		background.SetColor(popover.BackgroundColor?.ToPlatform() ?? GetFloatingBackgroundColor(context));

		return background;
	}

	static AColor GetFloatingBackgroundColor(Context context)
	{
		using var typedValue = new TypedValue();
		if (context.Theme?.ResolveAttribute(Android.Resource.Attribute.ColorBackgroundFloating, typedValue, true) is not true)
		{
			return AColor.White;
		}

		return typedValue.ResourceId is 0 ? new AColor(typedValue.Data) : new AColor(context.GetColor(typedValue.ResourceId));
	}

	static bool IsRightToLeft(IView anchor) => anchor.FlowDirection is FlowDirection.RightToLeft;

	void ReleasePopupWindow()
	{
		popupWindow?.ContentView?.RemoveFromParent();
		popupWindow = null;
	}

	// PopupWindow dismisses itself on an outside touch and on the back button. Overriding Dismiss is the only way to keep it open when the user may not dismiss it
	sealed class AnchoredPopupWindow(AView contentView, int width, int height, bool canBeDismissedByUser) : PopupWindow(contentView, width, height, true)
	{
		public bool IsDismissedByApp { get; private set; }

		public override void Dismiss()
		{
			if (canBeDismissedByUser || IsDismissedByApp)
			{
				base.Dismiss();
			}
		}

		public void DismissByApp()
		{
			IsDismissedByApp = true;
			Dismiss();
		}
	}
}
