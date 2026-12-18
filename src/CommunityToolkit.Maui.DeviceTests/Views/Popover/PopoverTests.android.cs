using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using ABitmap = Android.Graphics.Bitmap;
using ACanvas = Android.Graphics.Canvas;
using AColor = Android.Graphics.Color;
using APopupWindow = Android.Widget.PopupWindow;
using AView = Android.Views.View;
using Keycode = Android.Views.Keycode;
using KeyEvent = Android.Views.KeyEvent;
using KeyEventActions = Android.Views.KeyEventActions;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	[Fact]
	public Task DismissingThePopupWindowCompletesWithDismissedByUser() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = popover.ShowAsync(anchor);
		await AssertNativePopoverIsShownAsync(getPresenter(), true);
		var presenter = getPresenter();

		// Act
		presenter.NativePopupWindow?.Dismiss();
		var result = await showTask.WaitAsync(TimeSpan.FromMilliseconds(nativeStateTimeout));

		// Assert
		Assert.Equal(PopoverCloseReason.DismissedByUser, result.CloseReason);
		Assert.False(popover.IsOpen);
	});

	[Fact]
	public Task APopoverThatCannotBeDismissedByTheUserStaysShown() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = popover.ShowAsync(anchor, new PopoverOptions { CanBeDismissedByTappingOutsideOfPopover = false });
		await AssertNativePopoverIsShownAsync(getPresenter(), true);
		var presenter = getPresenter();

		// Act
		presenter.NativePopupWindow?.Dismiss();

		// Assert
		Assert.True(IsNativePopoverShown(presenter));
		Assert.True(popover.IsOpen);

		// Act
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		var result = await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.Equal(PopoverCloseReason.ClosedByApp, result.CloseReason);
		await AssertNativePopoverIsShownAsync(presenter, false);
	});

	[Theory]
	[InlineData(PopoverPlacement.Bottom)]
	[InlineData(PopoverPlacement.Top)]
	[InlineData(PopoverPlacement.Leading)]
	[InlineData(PopoverPlacement.Trailing)]
	public Task TheArrowIsOnTheEdgeThatFacesTheAnchor(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var expectedSide = placement switch
		{
			PopoverPlacement.Top => PopoverSide.Top,
			PopoverPlacement.Leading => PopoverSide.Left,
			PopoverPlacement.Trailing => PopoverSide.Right,
			_ => PopoverSide.Bottom
		};
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });
		popover.BackgroundColor = Colors.Red;

		// Act
		await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
		var presenter = getPresenter();
		var chrome = GetChrome(presenter);
		var layout = GetLayout(presenter);
		var arrowLength = chrome.ArrowLength;
		var drawnArrowCenter = GetDrawnArrowCenter(chrome);
		var context = chrome.Context ?? throw new InvalidOperationException("The chrome has no context.");

		// Assert
		Assert.Equal(expectedSide, layout.Side);
		Assert.Equal(layout.Side, chrome.ArrowSide);
		Assert.Equal(expectedSide is PopoverSide.Right ? arrowLength : 0, chrome.PaddingLeft);
		Assert.Equal(expectedSide is PopoverSide.Bottom ? arrowLength : 0, chrome.PaddingTop);
		Assert.Equal(expectedSide is PopoverSide.Left ? arrowLength : 0, chrome.PaddingRight);
		Assert.Equal(expectedSide is PopoverSide.Top ? arrowLength : 0, chrome.PaddingBottom);
		Assert.InRange(chrome.Width - chrome.PaddingLeft - chrome.PaddingRight, context.ToPixels(layout.Bounds.Width) - 1, context.ToPixels(layout.Bounds.Width) + 1);
		Assert.InRange(chrome.Height - chrome.PaddingTop - chrome.PaddingBottom, context.ToPixels(layout.Bounds.Height) - 1, context.ToPixels(layout.Bounds.Height) + 1);
		Assert.NotNull(drawnArrowCenter);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
	});

	[Theory]
	[InlineData(PopoverPlacement.Bottom)]
	[InlineData(PopoverPlacement.Leading)]
	public Task TheArrowPointsAtTheAnchorCenter(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });
		popover.BackgroundColor = Colors.Red;

		// Act
		await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
		var presenter = getPresenter();
		var chrome = GetChrome(presenter);
		var anchorView = presenter.AnchorPlatformView ?? throw new InvalidOperationException("The popover has no anchor view.");
		var chromeLocation = GetLocationOnScreen(chrome);
		var anchorLocation = GetLocationOnScreen(anchorView);
		var drawnArrowCenter = GetDrawnArrowCenter(chrome) ?? throw new InvalidOperationException("The chrome drew no arrow.");

		// Assert
		if (chrome.ArrowSide is PopoverSide.Top or PopoverSide.Bottom)
		{
			Assert.InRange(chromeLocation[0] + drawnArrowCenter, anchorLocation[0] + (anchorView.Width / 2.0) - 2, anchorLocation[0] + (anchorView.Width / 2.0) + 2);
		}
		else
		{
			Assert.InRange(chromeLocation[1] + drawnArrowCenter, anchorLocation[1] + (anchorView.Height / 2.0) - 2, anchorLocation[1] + (anchorView.Height / 2.0) + 2);
		}

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
	});

	[Fact]
	public Task TheArrowUsesThePopoverBackgroundColor() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 200, HeightRequest = 100, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Red;

		// Act
		await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var chrome = GetChrome(getPresenter());
		using var bitmap = ABitmap.CreateBitmap(chrome.Width, chrome.Height, ABitmap.Config.Argb8888!) ?? throw new InvalidOperationException("The bitmap could not be created.");
		using var canvas = new ACanvas(bitmap);
		chrome.Draw(canvas);

		var insideTheArrow = bitmap.GetPixel(chrome.ArrowOffset, chrome.ArrowLength / 2);
		var besideTheArrow = bitmap.GetPixel(chrome.ArrowOffset + chrome.ArrowLength, 2);

		// Assert
		Assert.Equal(PopoverSide.Bottom, chrome.ArrowSide);
		Assert.Equal(Colors.Red.ToPlatform().ToArgb(), insideTheArrow);
		Assert.Equal(0, AColor.GetAlphaComponent(besideTheArrow));

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
	});

	[Fact]
	public Task BackButtonDismissesThePopoverWhenAllowed() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Act
		var wasBackHandled = PressBack(getPresenter());
		var result = await WaitForStepAsync(showTask, "ShowAsync after Back");

		// Assert
		Assert.True(wasBackHandled);
		Assert.Equal(PopoverCloseReason.DismissedByUser, result.CloseReason);
		Assert.False(popover.IsOpen);
	});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task EscapeDismissesThePopoverOnlyWhenAllowed(bool canBeDismissed) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(33), "Android's PopupWindow handles Escape like Back from Android 13 (API 33).");
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { CanBeDismissedByTappingOutsideOfPopover = canBeDismissed });
		var presenter = getPresenter();

		// Act
		PressKey(presenter, Keycode.Escape);

		// Assert
		if (canBeDismissed)
		{
			var result = await WaitForStepAsync(showTask, "ShowAsync after Escape");
			Assert.Equal(PopoverCloseReason.DismissedByUser, result.CloseReason);
			Assert.False(popover.IsOpen);
		}
		else
		{
			Assert.True(IsNativePopoverShown(presenter));
			Assert.True(popover.IsOpen);

			await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
			await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		}
	});

	[Fact]
	public Task BackButtonDoesNothingWhenNotAllowed() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { CanBeDismissedByTappingOutsideOfPopover = false });
		var presenter = getPresenter();

		// Act
		var wasBackHandled = PressBack(presenter);

		// Assert
		Assert.True(wasBackHandled);
		Assert.True(IsNativePopoverShown(presenter));
		Assert.True(popover.IsOpen);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task ThePopoverFollowsTheAnchorWhenItMoves() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });
		popover.BackgroundColor = Colors.Red;
		await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		var chrome = GetChrome(presenter);
		var xBeforeMoving = GetLocationOnScreen(chrome)[0];

		// Act
		anchor.Margin = new Thickness(120, 0, 0, 0);
		await AssertionExtensions.AssertEventually(() => GetLocationOnScreen(chrome)[0] != xBeforeMoving, nativeStateTimeout, message: "The popover did not move with the anchor.");

		// Assert
		var anchorView = presenter.AnchorPlatformView ?? throw new InvalidOperationException("The popover has no anchor view.");
		await AssertionExtensions.AssertEventually(
			() => GetDrawnArrowCenter(chrome) is double drawnArrowCenter && Math.Abs(GetLocationOnScreen(chrome)[0] + drawnArrowCenter - (GetLocationOnScreen(anchorView)[0] + (anchorView.Width / 2.0))) <= 2,
			nativeStateTimeout,
			message: "The arrow does not point at the center of the moved anchor.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
	}, verticalOptions: LayoutOptions.Start);

	[Fact]
	public Task ThePopoverMovesToAnotherSideWhenItsSideLosesRoom() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 100 });
		await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		var windowHeight = GetWindowBounds(anchor).Height;

		// Act
		anchor.Margin = new Thickness(0, windowHeight - 60, 0, 0);
		await AssertionExtensions.AssertEventually(() => presenter.CurrentLayout?.Side is PopoverSide.Top, nativeStateTimeout, message: "The popover did not move above the anchor.");

		// Assert
		var chrome = GetChrome(presenter);
		Assert.Equal(PopoverSide.Top, chrome.ArrowSide);
		Assert.Equal(chrome.ArrowLength, chrome.PaddingBottom);
		Assert.Equal(0, chrome.PaddingTop);
		await AssertionExtensions.AssertEventually(
			() => GetNativePopoverBoundsInWindow(presenter).Bottom <= GetAnchorBoundsInWindow(anchor).Top + 1,
			nativeStateTimeout,
			message: "The popover window did not move above the anchor.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
	}, verticalOptions: LayoutOptions.Start);

	[Fact]
	public Task TheShadowOutlineIncludesTheArrowFromApi30() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });
		await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var chrome = GetChrome(getPresenter());
		var background = chrome.Background ?? throw new InvalidOperationException("The chrome has no background.");
		using var outline = new Android.Graphics.Outline();
		using var outlineRect = new Android.Graphics.Rect();

		// Act
		// The view sets the bounds of the drawable at its first draw, one traversal after the first layout
		await AssertionExtensions.AssertEventually(
			() =>
			{
				background.GetOutline(outline);
				return !outline.IsEmpty;
			},
			nativeStateTimeout,
			message: "The chrome has no shadow outline.");
		var isRoundRect = outline.GetRect(outlineRect);

		// Assert
		// Before API 30 a path outline must be convex, so only the body casts a shadow
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			Assert.False(isRoundRect);
		}
		else
		{
			Assert.True(isRoundRect);
			Assert.Equal(chrome.ArrowLength, outlineRect.Top);
		}

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
	}, verticalOptions: LayoutOptions.Start);

	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.NativePopupWindow?.IsShowing is true;

	static object? GetNativePopover(PopoverPresenter presenter) => presenter.NativePopupWindow;

	static bool IsShown(object nativePopover) => nativePopover is APopupWindow { IsShowing: true };

	static Rect GetNativePopoverBoundsInWindow(PopoverPresenter presenter)
	{
		var chrome = GetChrome(presenter);
		var anchorView = presenter.AnchorPlatformView ?? throw new InvalidOperationException("The popover has no anchor view.");
		var context = chrome.Context ?? throw new InvalidOperationException("The chrome has no context.");
		var chromeLocation = GetLocationOnScreen(chrome);
		var rootLocation = GetLocationOnScreen(anchorView.RootView ?? anchorView);

		return new Rect(
			context.FromPixels(chromeLocation[0] - rootLocation[0] + chrome.PaddingLeft),
			context.FromPixels(chromeLocation[1] - rootLocation[1] + chrome.PaddingTop),
			context.FromPixels(chrome.Width - chrome.PaddingLeft - chrome.PaddingRight),
			context.FromPixels(chrome.Height - chrome.PaddingTop - chrome.PaddingBottom));
	}

	static Rect GetAnchorBoundsInWindow(View anchor)
	{
		var anchorView = GetPlatformView(anchor);
		var context = anchorView.Context ?? throw new InvalidOperationException("The anchor has no context.");
		var anchorLocation = GetLocationOnScreen(anchorView);
		var rootLocation = GetLocationOnScreen(anchorView.RootView ?? anchorView);

		return new Rect(
			context.FromPixels(anchorLocation[0] - rootLocation[0]),
			context.FromPixels(anchorLocation[1] - rootLocation[1]),
			context.FromPixels(anchorView.Width),
			context.FromPixels(anchorView.Height));
	}

	static Rect GetWindowBounds(View anchor)
	{
		var anchorView = GetPlatformView(anchor);
		var context = anchorView.Context ?? throw new InvalidOperationException("The anchor has no context.");
		var rootView = anchorView.RootView ?? anchorView;
		using var visibleFrame = new Android.Graphics.Rect();
		rootView.GetWindowVisibleDisplayFrame(visibleFrame);
		var rootLocation = GetLocationOnScreen(rootView);

		return new Rect(
			context.FromPixels(visibleFrame.Left - rootLocation[0]),
			context.FromPixels(visibleFrame.Top - rootLocation[1]),
			context.FromPixels(visibleFrame.Width()),
			context.FromPixels(visibleFrame.Height()));
	}

	static AView GetPlatformView(View view) => view.Handler?.PlatformView as AView ?? throw new InvalidOperationException("The view has no platform view.");

	static int[] GetLocationOnScreen(AView view)
	{
		var location = new int[2];
		view.GetLocationOnScreen(location);
		return location;
	}

	static PopoverChromeLayout GetChrome(PopoverPresenter presenter) => presenter.Chrome ?? throw new InvalidOperationException("The popover has no chrome.");

	static PopoverLayout GetLayout(PopoverPresenter presenter) => presenter.CurrentLayout ?? throw new InvalidOperationException("The popover has no layout.");

	static bool PressBack(PopoverPresenter presenter) => PressKey(presenter, Keycode.Back);

	static bool PressKey(PopoverPresenter presenter, Keycode keycode)
	{
		var rootView = presenter.NativePopupWindow?.ContentView?.RootView ?? throw new InvalidOperationException("The popover has no window.");
		rootView.DispatchKeyEvent(new KeyEvent(KeyEventActions.Down, keycode));
		return rootView.DispatchKeyEvent(new KeyEvent(KeyEventActions.Up, keycode));
	}

	// Reads the pixels the chrome really draws, so a wrong arrow path fails even when the values passed to the chrome are right
	static double? GetDrawnArrowCenter(PopoverChromeLayout chrome)
	{
		using var bitmap = ABitmap.CreateBitmap(chrome.Width, chrome.Height, ABitmap.Config.Argb8888!) ?? throw new InvalidOperationException("The bitmap could not be created.");
		using var canvas = new ACanvas(bitmap);
		chrome.Draw(canvas);

		var isArrowOnHorizontalEdge = chrome.ArrowSide is PopoverSide.Top or PopoverSide.Bottom;
		var lineLength = isArrowOnHorizontalEdge ? chrome.Width : chrome.Height;
		var halfwayThroughTheArrow = chrome.ArrowSide switch
		{
			PopoverSide.Bottom => chrome.PaddingTop / 2,
			PopoverSide.Top => chrome.Height - (chrome.PaddingBottom / 2),
			PopoverSide.Right => chrome.PaddingLeft / 2,
			_ => chrome.Width - (chrome.PaddingRight / 2)
		};

		var firstDrawnPixel = -1;
		var lastDrawnPixel = -1;
		for (var position = 0; position < lineLength; position++)
		{
			var pixel = isArrowOnHorizontalEdge ? bitmap.GetPixel(position, halfwayThroughTheArrow) : bitmap.GetPixel(halfwayThroughTheArrow, position);
			if (AColor.GetAlphaComponent(pixel) > 0)
			{
				firstDrawnPixel = firstDrawnPixel < 0 ? position : firstDrawnPixel;
				lastDrawnPixel = position;
			}
		}

		return firstDrawnPixel < 0 ? null : (firstDrawnPixel + lastDrawnPixel + 1) / 2.0;
	}

	// The ContentPage is attached to the activity the way a hosted Shell is, so the anchor has a platform view in a window
	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInWindowAsync(page, page, hostShell: true, _ => scenario());
}