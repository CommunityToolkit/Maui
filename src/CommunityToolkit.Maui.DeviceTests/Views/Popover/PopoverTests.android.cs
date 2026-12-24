using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Platform;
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
using MotionEvent = Android.Views.MotionEvent;
using MotionEventActions = Android.Views.MotionEventActions;
using SoftInput = Android.Views.SoftInput;
using SystemClock = Android.OS.SystemClock;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	static void StartNativeDismissal(PopoverPresenter presenter) => TouchOutsideOfThePopover(presenter);

	[Fact]
	public Task TouchingOutsideOfThePopoverCompletesWithDismissedByUser() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = popover.ShowAsync(anchor);
		await AssertNativePopoverIsShownAsync(getPresenter(), true);
		var presenter = getPresenter();

		// Act
		TouchOutsideOfThePopover(presenter);
		var result = await showTask.WaitAsync(TimeSpan.FromMilliseconds(nativeStateTimeout));

		// Assert
		Assert.Equal(PopoverCloseReason.DismissedByUser, result.CloseReason);
		Assert.True(result.WasDismissedByTappingOutsideOfPopover);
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
		TouchOutsideOfThePopover(presenter);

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
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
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
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task AnAnchorThatFillsTheWindowGetsNoArrow() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		anchor.WidthRequest = -1;
		anchor.HeightRequest = -1;
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		var chrome = GetChrome(presenter);
		var context = chrome.Context ?? throw new InvalidOperationException("The chrome has no context.");
		var windowView = (anchor.Handler?.PlatformView as AView)?.RootView ?? throw new InvalidOperationException("The anchor is not in a window.");
		var chromeLocation = GetLocationOnScreen(chrome);
		var windowLocation = GetLocationOnScreen(windowView);

		// Assert
		Assert.False(GetLayout(presenter).HasArrow, "The popover has a layout with an arrow.");
		Assert.False(chrome.HasArrow, "The chrome shows an arrow.");
		Assert.Equal(0, chrome.PaddingLeft + chrome.PaddingTop + chrome.PaddingRight + chrome.PaddingBottom);
		Assert.True(context.FromPixels(chrome.Height) >= 49, $"The popover is {context.FromPixels(chrome.Height)} DIPs high, less than its 50 DIPs of content.");
		Assert.True(chromeLocation[0] >= windowLocation[0] && chromeLocation[1] >= windowLocation[1]
			&& chromeLocation[0] + chrome.Width <= windowLocation[0] + windowView.Width + 1
			&& chromeLocation[1] + chrome.Height <= windowLocation[1] + windowView.Height + 1,
			$"The popover at ({chromeLocation[0]}, {chromeLocation[1]}), {chrome.Width} x {chrome.Height} px is outside the window at ({windowLocation[0]}, {windowLocation[1]}), {windowView.Width} x {windowView.Height} px.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, horizontalOptions: LayoutOptions.Fill, verticalOptions: LayoutOptions.Fill);

	[Theory]
	[InlineData(PopoverPlacement.Bottom)]
	[InlineData(PopoverPlacement.Leading)]
	public Task TheArrowPointsAtTheAnchorCenter(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });
		popover.BackgroundColor = Colors.Red;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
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
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task TheArrowUsesThePopoverBackgroundColor() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 200, HeightRequest = 100, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Red;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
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
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task TheArrowFollowsABackgroundColorChangeWhileOpen() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 200, HeightRequest = 100, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Red;
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var chrome = GetChrome(getPresenter());

		// Act
		popover.BackgroundColor = Colors.Blue;

		// Assert
		await AssertionExtensions.AssertEventually(() => ReadColorInsideTheArrow(chrome) == Colors.Blue.ToPlatform().ToArgb(), nativeStateTimeout, message: "The arrow did not take the new background color.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task TheBodyAndTheArrowOfATranslucentPopoverHaveTheSameColor() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 200, HeightRequest = 100, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Red.WithAlpha(0.5f);

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var chrome = GetChrome(getPresenter());

		// Assert
		Assert.Equal(PopoverSide.Bottom, chrome.ArrowSide);
		AssertBodyAndArrowHaveTheSameColor(chrome);

		// Act
		popover.BackgroundColor = Colors.Blue.WithAlpha(0.5f);

		// Assert
		await AssertionExtensions.AssertEventually(() => IsBodyColorEqualToArrowColor(chrome) && AColor.GetBlueComponent(ReadColorInsideTheArrow(chrome)) is 255, nativeStateTimeout, message: "The body and the arrow did not take the same new background color.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	static void AssertBodyAndArrowHaveTheSameColor(PopoverChromeLayout chrome)
	{
		var (insideTheArrow, insideTheBody) = ReadColorInsideTheArrowAndTheBody(chrome);

		Assert.InRange(AColor.GetAlphaComponent(insideTheBody), AColor.GetAlphaComponent(insideTheArrow) - 2, AColor.GetAlphaComponent(insideTheArrow) + 2);
		Assert.Equal(AColor.GetRedComponent(insideTheArrow), AColor.GetRedComponent(insideTheBody));
		Assert.Equal(AColor.GetGreenComponent(insideTheArrow), AColor.GetGreenComponent(insideTheBody));
		Assert.Equal(AColor.GetBlueComponent(insideTheArrow), AColor.GetBlueComponent(insideTheBody));
	}

	static bool IsBodyColorEqualToArrowColor(PopoverChromeLayout chrome)
	{
		var (insideTheArrow, insideTheBody) = ReadColorInsideTheArrowAndTheBody(chrome);

		return Math.Abs(AColor.GetAlphaComponent(insideTheBody) - AColor.GetAlphaComponent(insideTheArrow)) <= 2
			&& AColor.GetRedComponent(insideTheArrow) == AColor.GetRedComponent(insideTheBody)
			&& AColor.GetGreenComponent(insideTheArrow) == AColor.GetGreenComponent(insideTheBody)
			&& AColor.GetBlueComponent(insideTheArrow) == AColor.GetBlueComponent(insideTheBody);
	}

	static (int InsideTheArrow, int InsideTheBody) ReadColorInsideTheArrowAndTheBody(PopoverChromeLayout chrome)
	{
		using var bitmap = ABitmap.CreateBitmap(chrome.Width, chrome.Height, ABitmap.Config.Argb8888!) ?? throw new InvalidOperationException("The bitmap could not be created.");
		using var canvas = new ACanvas(bitmap);
		chrome.Draw(canvas);

		return (bitmap.GetPixel(chrome.ArrowOffset, chrome.ArrowLength / 2), bitmap.GetPixel(chrome.Width / 2, chrome.ArrowLength + (chrome.Height - chrome.ArrowLength) / 2));
	}

	[Fact]
	public Task TheArrowOfANarrowPopoverIsNotCutOff() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 16, HeightRequest = 40, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Red;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var chrome = GetChrome(getPresenter());
		var widthHalfwayUpTheArrow = CountRedPixelsHalfwayUpTheArrow(chrome);

		// Assert
		Assert.Equal(PopoverSide.Bottom, chrome.ArrowSide);
		Assert.InRange(widthHalfwayUpTheArrow, (chrome.Width / 2) - 4, (chrome.Width / 2) + 4);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	// A triangle is half as wide as its base there; a base that is wider than the popover leaves more, because only its sides are cut off
	static int CountRedPixelsHalfwayUpTheArrow(PopoverChromeLayout chrome)
	{
		using var bitmap = ABitmap.CreateBitmap(chrome.Width, chrome.Height, ABitmap.Config.Argb8888!) ?? throw new InvalidOperationException("The bitmap could not be created.");
		using var canvas = new ACanvas(bitmap);
		chrome.Draw(canvas);

		return Enumerable.Range(0, chrome.Width).Count(x => AColor.GetRedComponent(bitmap.GetPixel(x, chrome.ArrowLength / 2)) > 127);
	}

	static int ReadColorInsideTheArrow(PopoverChromeLayout chrome)
	{
		using var bitmap = ABitmap.CreateBitmap(chrome.Width, chrome.Height, ABitmap.Config.Argb8888!) ?? throw new InvalidOperationException("The bitmap could not be created.");
		using var canvas = new ACanvas(bitmap);
		chrome.Draw(canvas);

		return bitmap.GetPixel(chrome.ArrowOffset, chrome.ArrowLength / 2);
	}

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
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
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
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, verticalOptions: LayoutOptions.Start);

	[Theory]
	[InlineData(PopoverPlacement.Default)]
	[InlineData(PopoverPlacement.Bottom)]
	public Task WrappingContentThatOnlyFitsBesideTheAnchorOpensThereAtItsFullHeight(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var windowBounds = GetWindowBounds(anchor);
		// Too tall for the room above and below the anchor, but complete in the room beside it
		var contentArea = 0.55 * windowBounds.Width * windowBounds.Height;
		var popover = CreatePopover(out var getPresenter, new WrappingAreaView(contentArea));

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
		var presenter = getPresenter();
		var layout = presenter.CurrentLayout ?? throw new InvalidOperationException("The presenter has no layout.");
		var expectedHeight = contentArea / layout.Bounds.Width;

		// Assert
		Assert.Equal(PopoverSide.Right, layout.Side);
		Assert.InRange(layout.Bounds.Height, expectedHeight - 1, expectedHeight + 1);
		await AssertionExtensions.AssertEventually(
			() => Math.Abs(GetNativePopoverBoundsInWindow(presenter).Height - layout.Bounds.Height) <= 1,
			nativeStateTimeout,
			message: "The popover window is not as tall as the wrapped content needs.");
		Assert.Equal(PopoverSide.Right, GetSideOfAnchor(GetNativePopoverBoundsInWindow(presenter), GetAnchorBoundsInWindow(anchor)));

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, horizontalOptions: LayoutOptions.Start);

	[Fact]
	public Task ThePopoverWindowReturnsToWhereThePresenterPlacedIt() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });
		popover.BackgroundColor = Colors.Red;
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		var chrome = GetChrome(presenter);
		var anchorView = GetPlatformView(anchor);
		var popupWindow = presenter.NativePopupWindow ?? throw new InvalidOperationException("The popover has no window.");
		var (placedX, placedY) = GetRequestedWindowLocation(chrome);
		var locationOnScreen = GetLocationOnScreen(chrome);

		// Act
		// The outdated frame of Android 14 and 15 can't be sent on demand; moving the window without the presenter leaves the same mismatch
		popupWindow.Update(placedX, placedY + 50, popupWindow.Width, popupWindow.Height);

		// Assert
		Assert.True(
			await AssertHelpers.Wait(() => GetRequestedWindowLocation(chrome) == (placedX, placedY) && GetLocationOnScreen(chrome).SequenceEqual(locationOnScreen), nativeStateTimeout),
			$"The popover's window did not return to where the presenter placed it. {DescribeThePopoverAndTheAnchorOnScreen(chrome, anchorView)}");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, verticalOptions: LayoutOptions.Start);

	[Fact]
	public Task ThePopoverMovesToAnotherSideWhenItsSideLosesRoom() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 100 });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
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
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, verticalOptions: LayoutOptions.Start);

	[Fact]
	public Task TheShadowOutlineIncludesTheArrowFromApi30() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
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
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, verticalOptions: LayoutOptions.Start);

	[Fact]
	public Task ThePopoverPointsAtTheAnchorWhileTheKeyboardPansThePage() => RunWithAnchorBesideABottomEntryAsync(async (entry, anchor) =>
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		Skip.If(OperatingSystem.IsAndroidVersionAtLeast(34), "From Android 14 (API 34) the soft keyboard hides when the popover takes the focus, so the page doesn't stay panned. ThePopoverFollowsTheAnchorWhenItsWindowContentIsShifted covers the placement in a shifted window on every API level.");
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });
		popover.BackgroundColor = Colors.Red;
		var anchorView = GetPlatformView(anchor);
		var rootView = anchorView.RootView ?? anchorView;
		var previousSoftInputMode = MakeTheRunnerWindowPanAboveTheKeyboard();

		try
		{
			var frame = await VisibleFrame.RecordWithoutKeyboardAsync(anchorView);
			Assert.True(await entry.ShowKeyboardAsync(), "ShowKeyboardAsync returned false.");
			Assert.True(await frame.WaitUntilTheKeyboardShowsSteadilyAsync(SoftKeyboardHelpers.Timeout), $"The soft keyboard did not show steadily: {frame}.");
			await AssertionExtensions.AssertEventually(() => GetLocationInWindow(rootView)[1] < 0, nativeStateTimeout, message: "The page did not pan above the keyboard.");

			// Act
			var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Top });
			var chrome = GetChrome(getPresenter());

			// Assert
			Assert.True(
				await AssertHelpers.Wait(() => DoesTheArrowTouchTheAnchorOnScreen(chrome, anchorView), nativeStateTimeout),
				$"The arrow does not touch the anchor where the panned page draws it. {DescribeThePopoverAndTheAnchorOnScreen(chrome, anchorView)}");
			Assert.True(GetLocationInWindow(rootView)[1] < 0, "The page stopped panning when the popover took the window focus, so the placement during a pan was not tested.");
			Assert.True(GetLocationOnScreen(chrome)[1] + chrome.Height <= GetVisibleFrameBottom(anchorView) + 1, "The keyboard covers the popover.");

			await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
			await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		}
		finally
		{
			try
			{
				await CloseWhenOpenAsync(popover);
				await SoftKeyboardHelpers.HideAsync();

				// The activity's window pans back in a 250 ms animation, and the next test's page starts in that window
				await AssertHelpers.Wait(() => GetLocationInWindow(rootView)[1] is 0, nativeStateTimeout);
			}
			finally
			{
				RestoreTheRunnerWindowSoftInputMode(previousSoftInputMode);
			}
		}
	});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task ThePopoverFollowsTheAnchorWhenItsWindowContentIsShifted(bool isShiftedBeforeShowing) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });
		popover.BackgroundColor = Colors.Red;
		var anchorView = GetPlatformView(anchor);
		var rootView = anchorView.RootView ?? anchorView;
		var context = anchorView.Context ?? throw new InvalidOperationException("The anchor has no context.");

		// Like the keyboard's pan, translating the root moves where the window's views are drawn but not the window, with no layout pass or
		// scroll, and it needs no soft keyboard, so this also runs where none can show
		var shift = -(int)context.ToPixels(100);

		try
		{
			if (isShiftedBeforeShowing)
			{
				rootView.TranslationY = shift;
			}

			// Act
			var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
			var chrome = GetChrome(getPresenter());
			if (!isShiftedBeforeShowing)
			{
				rootView.TranslationY = shift;
			}

			// Assert
			Assert.Equal(shift, GetLocationInWindow(rootView)[1]);
			Assert.True(
				await AssertHelpers.Wait(() => DoesTheArrowTouchTheAnchorOnScreen(chrome, anchorView), nativeStateTimeout),
				$"The arrow does not touch the anchor where its shifted window content draws it. {DescribeThePopoverAndTheAnchorOnScreen(chrome, anchorView)}");

			await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
			await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		}
		finally
		{
			rootView.TranslationY = 0;
		}
	});

	[Fact]
	public Task ThePopoverMovesAboveTheKeyboardThatItsEntryShows() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		SoftKeyboardHelpers.SkipWhenTheSoftKeyboardCannotShow();
		var entry = new Entry { Placeholder = "New name", WidthRequest = 200 };
		var popover = CreatePopover(out var getPresenter, entry);
		var anchorView = GetPlatformView(anchor);
		var previousSoftInputMode = MakeTheRunnerWindowPanAboveTheKeyboard();

		try
		{
			var frame = await VisibleFrame.RecordWithoutKeyboardAsync(anchorView);
			var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Top });
			var chrome = GetChrome(getPresenter());
			var popoverBottomBeforeTheKeyboard = GetLocationOnScreen(chrome)[1] + chrome.Height;

			// Act
			await AssertionExtensions.AssertEventually(() => chrome.HasWindowFocus, nativeStateTimeout, message: "The popover's window never got the window focus, so its Entry can't get the soft keyboard.");
			Assert.True(await SoftKeyboardHelpers.TryShowAsync(entry), $"ShowKeyboardAsync kept returning false for {SoftKeyboardHelpers.Timeout} ms although the popover's window has the focus.");
			Assert.True(
				await frame.WaitUntilTheKeyboardShowsSteadilyAsync(SoftKeyboardHelpers.Timeout),
				$"The anchor's window does not report the soft keyboard of the popover's Entry ({frame}); the popover's window insets {(SoftKeyboardHelpers.InsetsShowKeyboard(chrome) ? "show" : "do not show")} it.");

			// Assert
			Assert.True(popoverBottomBeforeTheKeyboard > GetVisibleFrameBottom(anchorView), "The keyboard does not reach where the popover was, so this test proves nothing.");
			Assert.True(
				await AssertHelpers.Wait(() => GetLocationOnScreen(chrome)[1] + chrome.Height <= GetVisibleFrameBottom(anchorView) + 1 && GetLocationInWindow(chrome)[1] == 0, nativeStateTimeout),
				$"The keyboard still covers the popover, or the popover's content is still panned inside its window. {DescribeThePopoverAndTheAnchorOnScreen(chrome, anchorView)} The visible frame ends {GetVisibleFrameBottom(anchorView)} px from the screen's top, the popover's content is panned {GetLocationInWindow(chrome)[1]} px inside its window, and the window was last asked to be {GetRequestedWindowLocation(chrome).Y.ToString(System.Globalization.CultureInfo.InvariantCulture)} px from the anchor window's top.");

			await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
			await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		}
		finally
		{
			try
			{
				await CloseWhenOpenAsync(popover);
				await SoftKeyboardHelpers.HideAsync();
			}
			finally
			{
				RestoreTheRunnerWindowSoftInputMode(previousSoftInputMode);
			}
		}
	}, verticalOptions: LayoutOptions.End);

	[Theory]
	[InlineData(PopoverPlacement.Bottom)]
	[InlineData(PopoverPlacement.Top)]
	public Task ThePopoverPointsAtAnAnchorInTheDialogWindowOfAModalPage(PopoverPlacement placement)
	{
		SetupBuilder();
		var anchor = new Button { Text = "Anchor", WidthRequest = 60, HeightRequest = 40, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
		var modalPage = new ContentPage { Padding = 0, Content = new Grid { Children = { anchor } } };

		// The page is the Window's page, so the anchor has a Window as on a pushed modal page; the dialog below is the window that the page shows in
		return RunInWindowAsync(modalPage, modalPage, hostShell: false, async _ =>
		{
			// Arrange
			var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });
			var activity = SoftKeyboardHelpers.RunnerActivity;
			var density = activity.Resources?.DisplayMetrics?.Density ?? throw new InvalidOperationException("The display metrics are not available.");
			var modalView = modalPage.ToPlatform(MauiContext);
			using var dialog = new Android.App.Dialog(activity);

			try
			{
				// MAUI shows a modal page in a dialog window of its own; this one is smaller than the screen and offset from the top, so the anchor's window origin is not the screen's
				dialog.RequestWindowFeature((int)Android.Views.WindowFeatures.NoTitle);
				dialog.SetContentView(modalView, new Android.Views.ViewGroup.LayoutParams((int)(320 * density), (int)(360 * density)));
				var dialogWindow = dialog.Window ?? throw new InvalidOperationException("The dialog has no window.");
				dialogWindow.SetGravity(Android.Views.GravityFlags.Top | Android.Views.GravityFlags.CenterHorizontal);
				var attributes = dialogWindow.Attributes ?? throw new InvalidOperationException("The dialog window has no attributes.");
				attributes.Y = (int)(120 * density);
				dialogWindow.Attributes = attributes;
				dialog.Show();

				var anchorView = GetPlatformView(anchor);
				await AssertionExtensions.AssertEventually(
					() => anchorView.IsAttachedToWindow && anchorView.Width > 0 && anchorView.Height > 0,
					nativeStateTimeout,
					message: "The anchor in the dialog was never laid out.");
				Assert.NotSame(activity.Window?.DecorView, anchorView.RootView);
				var dialogRoot = anchorView.RootView ?? throw new InvalidOperationException("The anchor has no root view.");
				Assert.True(GetLocationOnScreen(dialogRoot)[1] - GetLocationInWindow(dialogRoot)[1] > 0, "The dialog window is at the screen's origin, so this test can't tell its window from the activity's window.");

				// Act
				var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
				var presenter = getPresenter();
				var chrome = GetChrome(presenter);

				// Assert
				await AssertNativePopoverIsShownAsync(presenter, true);
				Assert.Equal(anchorView.WindowToken, chrome.ApplicationWindowToken);
				Assert.True(
					await AssertHelpers.Wait(() => DoesTheArrowTouchTheAnchorOnScreen(chrome, anchorView), nativeStateTimeout),
					$"The arrow does not touch the anchor in the dialog window. {DescribeThePopoverAndTheAnchorOnScreen(chrome, anchorView)}");
				Assert.Equal(placement is PopoverPlacement.Bottom ? PopoverSide.Bottom : PopoverSide.Top, chrome.ArrowSide);

				await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
				await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
			}
			finally
			{
				try
				{
					await CloseWhenOpenAsync(popover);
				}
				finally
				{
					// Dismiss throws when the dialog's window is already gone, which would hide the exception that ended the test
					if (dialog.Window?.DecorView.IsAttachedToWindow is true)
					{
						dialog.Dismiss();
					}

					modalPage.DisconnectHandlers();
				}
			}
		});
	}

	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.NativePopupWindow?.IsShowing is true;

	static bool IsNativeViewEnabled(Button button) => button.Handler?.PlatformView is AView nativeView
		? nativeView.Enabled
		: throw new InvalidOperationException("The button has no native view to check.");

	static object? GetNativePopover(PopoverPresenter presenter) => presenter.NativePopupWindow;

	// PopupWindow decides on the down event, which Android sends to the popover's own window with coordinates outside of it
	static void TouchOutsideOfThePopover(PopoverPresenter presenter)
	{
		var rootView = presenter.NativePopupWindow?.ContentView?.RootView ?? throw new InvalidOperationException("The popover has no window.");
		var touchTime = SystemClock.UptimeMillis();
		using var touch = MotionEvent.Obtain(touchTime, touchTime, MotionEventActions.Down, rootView.Width + 1, rootView.Height + 1, 0) ?? throw new InvalidOperationException("MotionEvent.Obtain returned null.");
		rootView.DispatchTouchEvent(touch);
	}

	static double GetNativePopoverOpacity(PopoverPresenter presenter) => GetChrome(presenter).Alpha;

	static double GetContentOpacity(Popover popover) => ((popover.Handler?.ContainerView ?? popover.Handler?.PlatformView) as AView)?.Alpha ?? throw new InvalidOperationException("The popover has no native view.");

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

	static int[] GetLocationInWindow(AView view)
	{
		var location = new int[2];
		view.GetLocationInWindow(location);
		return location;
	}

	static int GetVisibleFrameBottom(AView view)
	{
		using var visibleFrame = new Android.Graphics.Rect();
		view.GetWindowVisibleDisplayFrame(visibleFrame);
		return visibleFrame.Bottom;
	}

	static (int X, int Y) GetRequestedWindowLocation(PopoverChromeLayout chrome)
	{
		var layoutParameters = chrome.RootView?.LayoutParameters as Android.Views.WindowManagerLayoutParams ?? throw new InvalidOperationException("The popover's window has no window layout parameters.");
		return (layoutParameters.X, layoutParameters.Y);
	}

	// On screen, because locations relative to the root include the keyboard's pan on both sides and would cancel it
	static bool DoesTheArrowTouchTheAnchorOnScreen(PopoverChromeLayout chrome, AView anchorView)
	{
		if (GetDrawnArrowCenter(chrome) is not double drawnArrowCenter)
		{
			return false;
		}

		var chromeLocation = GetLocationOnScreen(chrome);
		var anchorLocation = GetLocationOnScreen(anchorView);
		var (arrowTip, anchorEdge, arrowCenter, anchorCenter) = chrome.ArrowSide switch
		{
			PopoverSide.Top => (chromeLocation[1] + chrome.Height, anchorLocation[1], chromeLocation[0] + drawnArrowCenter, anchorLocation[0] + (anchorView.Width / 2.0)),
			PopoverSide.Bottom => (chromeLocation[1], anchorLocation[1] + anchorView.Height, chromeLocation[0] + drawnArrowCenter, anchorLocation[0] + (anchorView.Width / 2.0)),
			PopoverSide.Left => (chromeLocation[0] + chrome.Width, anchorLocation[0], chromeLocation[1] + drawnArrowCenter, anchorLocation[1] + (anchorView.Height / 2.0)),
			_ => (chromeLocation[0], anchorLocation[0] + anchorView.Width, chromeLocation[1] + drawnArrowCenter, anchorLocation[1] + (anchorView.Height / 2.0))
		};

		return Math.Abs(arrowTip - anchorEdge) <= 2 && Math.Abs(arrowCenter - anchorCenter) <= 2;
	}

	static string DescribeThePopoverAndTheAnchorOnScreen(PopoverChromeLayout chrome, AView anchorView)
	{
		var chromeLocation = GetLocationOnScreen(chrome);
		var anchorLocation = GetLocationOnScreen(anchorView);
		var pageLocationInWindow = GetLocationInWindow(anchorView.RootView ?? anchorView);
		var arrowDescription = GetDrawnArrowCenter(chrome) is double drawnArrowCenter
			? FormattableString.Invariant($"its arrow on the {chrome.ArrowSide} edge, centered {drawnArrowCenter} px from the window's left or top")
			: "no drawn arrow";

		return FormattableString.Invariant($"On screen, the popover window is at ({chromeLocation[0]}, {chromeLocation[1]}), {chrome.Width} x {chrome.Height} px, with {arrowDescription}. The anchor is at ({anchorLocation[0]}, {anchorLocation[1]}), {anchorView.Width} x {anchorView.Height} px. The page is drawn {pageLocationInWindow[1]} px from its window's top.");
	}

	// A failed assertion leaves the popover open, and the keyboard can only be hidden from the activity's window once the popover is gone
	static async Task CloseWhenOpenAsync(Popover popover)
	{
		if (popover.IsOpen)
		{
			await WaitForStepAsync(popover.TryCloseAsync(), "TryCloseAsync in the cleanup");
		}
	}

	// Apps get MAUI's default WindowSoftInputModeAdjust.Pan from their Window's handler, which the test host's Window doesn't have
	static SoftInput MakeTheRunnerWindowPanAboveTheKeyboard()
	{
		var window = SoftKeyboardHelpers.RunnerActivity.Window ?? throw new InvalidOperationException("The runner's window is not available.");
		var previousSoftInputMode = window.Attributes?.SoftInputMode ?? throw new InvalidOperationException("The runner's window has no attributes.");
		window.SetSoftInputMode((previousSoftInputMode & ~SoftInput.MaskAdjust) | SoftInput.AdjustPan);
		return previousSoftInputMode;
	}

	static void RestoreTheRunnerWindowSoftInputMode(SoftInput softInputMode) =>
		(SoftKeyboardHelpers.RunnerActivity.Window ?? throw new InvalidOperationException("The runner's window is not available.")).SetSoftInputMode(softInputMode);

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

	Task RunWithAnchorBesideABottomEntryAsync(Func<Entry, Button, Task> scenario)
	{
		SetupBuilder();
		var entry = new Entry { Text = "Message", WidthRequest = 200, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.End };
		// Off the window edge, because the placement points the arrow at the part of the anchor inside the popover's 8 dp window margin
		var anchor = new Button { Text = "+", WidthRequest = 60, HeightRequest = 40, Margin = new Thickness(0, 0, 16, 0), HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End };
		var page = new ContentPage { Padding = 0, Content = new Grid { Children = { entry, anchor } } };

		return RunInPageAsync(page, () => WaitForStepAsync(scenario(entry, anchor), "the test", scenarioTimeout));
	}

	// The Window of the test host has no handler, so .NET MAUI never raises Loaded for a view added to the page.
	// In an app, .NET MAUI subscribes to this native attach when the view gets its handler, and raises Loaded from it.
	static void RunWhenThePlatformViewIsAttached(View view, Action handleAttached)
	{
		view.HandlerChanged += OnHandlerChanged;

		void OnHandlerChanged(object? sender, EventArgs e)
		{
			view.HandlerChanged -= OnHandlerChanged;
			RunWhenAttachedToTheWindow((AView)(view.Handler?.PlatformView ?? throw new InvalidOperationException("The view has no platform view.")), handleAttached);
		}
	}

	static void RunWhenAttachedToTheWindow(AView platformView, Action handleAttached)
	{
		platformView.ViewAttachedToWindow += OnViewAttachedToWindow;

		void OnViewAttachedToWindow(object? sender, AView.ViewAttachedToWindowEventArgs e)
		{
			platformView.ViewAttachedToWindow -= OnViewAttachedToWindow;
			handleAttached();
		}
	}

	// The ContentPage is attached to the activity the way a hosted Shell is, so the anchor has a platform view in a window
	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInWindowAsync(page, page, hostShell: true, _ => scenario());
}