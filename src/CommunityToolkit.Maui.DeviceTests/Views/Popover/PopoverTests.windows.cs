using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using WColor = Windows.UI.Color;
using WControl = Microsoft.UI.Xaml.Controls.Control;
using WDependencyProperty = Microsoft.UI.Xaml.DependencyProperty;
using WFlyout = Microsoft.UI.Xaml.Controls.Flyout;
using WFlyoutPlacementMode = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode;
using WFlyoutPresenter = Microsoft.UI.Xaml.Controls.FlyoutPresenter;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WLineSegment = Microsoft.UI.Xaml.Media.LineSegment;
using WPanel = Microsoft.UI.Xaml.Controls.Panel;
using WPath = Microsoft.UI.Xaml.Shapes.Path;
using WPathGeometry = Microsoft.UI.Xaml.Media.PathGeometry;
using WRect = Windows.Foundation.Rect;
using WRenderTargetBitmap = Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
using WVisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	static void StartNativeDismissal(PopoverPresenter presenter) =>
		(presenter.NativeFlyout ?? throw new InvalidOperationException("The native popover is not shown.")).Hide();

	[Fact]
	public Task HidingTheFlyoutOutsideOfThePopoverCompletesWithDismissedByUser() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Act
		getPresenter().NativeFlyout?.Hide();
		var result = await WaitForStepAsync(showTask, "ShowAsync after the flyout was hidden");

		// Assert
		Assert.Equal(PopoverCloseReason.DismissedByUser, result.CloseReason);
		Assert.False(popover.IsOpen);
	});

	// Hide() raises Closing like Escape and a click outside do, so this covers the gate for all three
	[Fact]
	public Task AFlyoutThatCannotBeDismissedStaysOpenWhenHidden() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { CanBeDismissedByTappingOutsideOfPopover = false });
		var presenter = getPresenter();

		// Act
		presenter.NativeFlyout?.Hide();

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

	[Fact]
	public Task LeadingAndTrailingAreNotMirroredTwice() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Leading });
		await GetLaidOutPopoverBoundsInWindowAsync(getPresenter());
		var requestedPlacementMode = getPresenter().RequestedPlacementMode;
		var side = GetSideOfAnchor(GetNativePopoverBoundsInWindow(getPresenter()), GetAnchorBoundsInWindow(anchor));

		// Assert
		AotSafeAssert.Equal(WFlyoutPlacementMode.Left, requestedPlacementMode);
		Assert.Equal(PopoverSide.Right, side);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, anchorFlowDirection: FlowDirection.RightToLeft);

	[Fact]
	public Task OpenedIsRaisedAfterTheFlyoutOpened() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var isFlyoutPresenterLoadedInOpened = false;
		// IsOpen is already true right after ShowAt, but WinUI raises its own Opened only once the FlyoutPresenter is loaded
		popover.Opened += (_, _) => isFlyoutPresenterLoadedInOpened = getPresenter().NativeFlyout?.Content is WFrameworkElement content && FindFlyoutPresenter(content)?.IsLoaded is true;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		Assert.True(isFlyoutPresenterLoadedInOpened);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Theory]
	[InlineData(PopoverPlacement.Top)]
	[InlineData(PopoverPlacement.Bottom)]
	[InlineData(PopoverPlacement.Leading)]
	[InlineData(PopoverPlacement.Trailing)]
	public Task TheArrowIsOnTheEdgeThatFacesTheAnchor(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });

		// Act
		var tip = await GetDrawnArrowTipAfterLayoutAsync(getPresenter());
		var bodyBounds = GetNativePopoverBoundsInWindow(getPresenter());

		// Assert
		AssertTheArrowPointsAtTheAnchor(tip, bodyBounds, GetAnchorBoundsInWindow(anchor));

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	// Reads the pixels of the screen: the calculated outline can be right while the arrow is cut off, and a picture of the control alone leaves the arrow out
	[Theory]
	[InlineData(PopoverPlacement.Top)]
	[InlineData(PopoverPlacement.Bottom)]
	[InlineData(PopoverPlacement.Leading)]
	[InlineData(PopoverPlacement.Trailing)]
	public Task TheArrowShowsOnTheScreenInTheColorOfThePopover(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Red;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
		var tip = await GetDrawnArrowTipAfterLayoutAsync(getPresenter());
		var bodyBounds = GetNativePopoverBoundsInWindow(getPresenter());
		var baseOfTheArrow = new Point(Math.Clamp(tip.X, bodyBounds.Left, bodyBounds.Right), Math.Clamp(tip.Y, bodyBounds.Top, bodyBounds.Bottom));
		var middleOfTheArrow = new Point((tip.X + baseOfTheArrow.X) / 2, (tip.Y + baseOfTheArrow.Y) / 2);
		var isArrowRed = await AssertHelpers.Wait(() => IsRedOnTheScreen(anchor, middleOfTheArrow), nativeStateTimeout);

		// Assert
		Assert.True(isArrowRed, $"The screen shows no arrow at {middleOfTheArrow}. The popover is at {bodyBounds}. Another window may cover it.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task TheCornersOfThePopoverAreRoundedOnTheScreen() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Red;

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		await GetDrawnArrowTipAfterLayoutAsync(getPresenter());
		var bodyBounds = GetNativePopoverBoundsInWindow(getPresenter());
		var isBodyRed = await AssertHelpers.Wait(() => IsRedOnTheScreen(anchor, bodyBounds.Center), nativeStateTimeout);
		var cornerRadius = GetFlyoutPresenter(getPresenter()).CornerRadius;

		// Each point is the first pixel inside the border, which has another color
		var squareCorners = new[]
		{
			(Name: "top left", Point: new Point(bodyBounds.Left + 1, bodyBounds.Top + 1)),
			(Name: "top right", Point: new Point(bodyBounds.Right - 2, bodyBounds.Top + 1)),
			(Name: "bottom right", Point: new Point(bodyBounds.Right - 2, bodyBounds.Bottom - 2)),
			(Name: "bottom left", Point: new Point(bodyBounds.Left + 1, bodyBounds.Bottom - 2))
		}.Where(corner => IsRedOnTheScreen(anchor, corner.Point)).Select(corner => corner.Name).ToList();

		// Assert
		Assert.True(isBodyRed, $"The screen shows no popover at {bodyBounds}. Another window may cover it.");
		Assert.True(squareCorners.Count is 0, $"These corners of the popover are square: {string.Join(", ", squareCorners)}.");
		AotSafeAssert.Equal(GetCornerRadiusOfWinUIFlyouts(), cornerRadius);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	static Microsoft.UI.Xaml.CornerRadius GetCornerRadiusOfWinUIFlyouts() => (Microsoft.UI.Xaml.CornerRadius)Microsoft.UI.Xaml.Application.Current.Resources["OverlayCornerRadius"];

	static bool IsRedOnTheScreen(View viewInTheWindow, Point pointInTheWindow)
	{
		var xamlRoot = (viewInTheWindow.Handler?.PlatformView as WFrameworkElement)?.XamlRoot ?? throw new InvalidOperationException("The view is not in a window.");
		var windowHandle = Microsoft.UI.Win32Interop.GetWindowFromWindowId(xamlRoot.ContentIslandEnvironment.AppWindowId);
		var pixel = new ScreenPoint { X = (int)Math.Round(pointInTheWindow.X * xamlRoot.RasterizationScale), Y = (int)Math.Round(pointInTheWindow.Y * xamlRoot.RasterizationScale) };
		Assert.True(ClientToScreen(windowHandle, ref pixel), "The position of the window is unknown.");

		var screen = GetDC(0);
		try
		{
			var color = GetPixel(screen, pixel.X, pixel.Y);
			var (red, green, blue) = (color & 0xFF, (color >> 8) & 0xFF, (color >> 16) & 0xFF);
			return red > 200 && green < 60 && blue < 60;
		}
		finally
		{
			ReleaseDC(0, screen);
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	struct ScreenPoint
	{
		public int X;
		public int Y;
	}

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool ClientToScreen(nint window, ref ScreenPoint point);

	[DllImport("user32.dll")]
	static extern nint GetDC(nint window);

	[DllImport("user32.dll")]
	static extern int ReleaseDC(nint window, nint deviceContext);

	[DllImport("gdi32.dll")]
	static extern uint GetPixel(nint deviceContext, int x, int y);

	[Theory]
	[InlineData(PopoverPlacement.Bottom)]
	[InlineData(PopoverPlacement.Leading)]
	public Task TheArrowPointsAtTheAnchorCenter(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const double tolerance = 1;
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });

		// Act
		var tip = await GetDrawnArrowTipAfterLayoutAsync(getPresenter());
		var anchorBounds = GetAnchorBoundsInWindow(anchor);

		// Assert
		var (tipAlongTheEdge, anchorCenter) = placement is PopoverPlacement.Bottom ? (tip.X, anchorBounds.Center.X) : (tip.Y, anchorBounds.Center.Y);
		Assert.InRange(tipAlongTheEdge, anchorCenter - tolerance, anchorCenter + tolerance);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task TheArrowFollowsTheSideWinUIFallsBackTo() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Top });

		// Act
		var tip = await GetDrawnArrowTipAfterLayoutAsync(getPresenter());
		var bodyBounds = GetNativePopoverBoundsInWindow(getPresenter());

		// Assert
		Assert.Equal(PopoverSide.Bottom, GetSideOfAnchor(bodyBounds, GetAnchorBoundsInWindow(anchor)));
		Assert.True(tip.Y < bodyBounds.Top, $"The tip {tip} is not above the body {bodyBounds}.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, verticalOptions: LayoutOptions.Start);

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task TheArrowStaysOffTheCornerWithTheAnchorAtAWindowEdge(bool isAnchorAtTheLeftEdge) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 200, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });

		// Act
		var tip = await GetDrawnArrowTipAfterLayoutAsync(getPresenter());
		var bodyBounds = GetNativePopoverBoundsInWindow(getPresenter());
		var distanceToTheNearestCorner = Math.Min(tip.X - bodyBounds.Left, bodyBounds.Right - tip.X);
		var minimumDistanceToACorner = GetFlyoutPresenter(getPresenter()).CornerRadius.TopLeft + PopoverOutline.ArrowHalfBase;

		// Assert
		AssertTheArrowPointsAtTheAnchor(tip, bodyBounds, GetAnchorBoundsInWindow(anchor));
		Assert.True(distanceToTheNearestCorner >= minimumDistanceToACorner - 1, $"The tip is {distanceToTheNearestCorner} from a corner and needs {minimumDistanceToACorner}.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, horizontalOptions: isAnchorAtTheLeftEdge ? LayoutOptions.Start : LayoutOptions.End);

	[Theory]
	[InlineData(PopoverPlacement.Leading)]
	[InlineData(PopoverPlacement.Bottom)]
	public Task TheArrowPointsAtTheAnchorInARightToLeftLayout(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });

		// Act
		var tip = await GetDrawnArrowTipAfterLayoutAsync(getPresenter());
		var bodyBounds = GetNativePopoverBoundsInWindow(getPresenter());

		// Assert
		AssertTheArrowPointsAtTheAnchor(tip, bodyBounds, GetAnchorBoundsInWindow(anchor));

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, horizontalOptions: LayoutOptions.Start, pageFlowDirection: FlowDirection.RightToLeft, anchorFlowDirection: FlowDirection.RightToLeft);

	[Fact]
	public Task TheBodyAndTheArrowHaveThePopoverColorAndFollowChanges() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var translucentBlue = Colors.Blue.WithAlpha(0.5f);
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Red;
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		await GetDrawnArrowTipAfterLayoutAsync(presenter);

		// Act
		var redFill = GetOutlineFillColor(presenter);

		// Assert
		AssertColorEquals(redFill, Colors.Red);
		Assert.True(IsContentBackgroundTransparent(presenter), "The content paints its own background on top of the presenter's.");

		// Act
		popover.Background = new SolidColorBrush(translucentBlue);

		// Assert
		await AssertionExtensions.AssertEventually(() => GetOutlineFillColor(presenter).B > 0 && GetOutlineFillColor(presenter).R == 0, nativeStateTimeout, message: "The fill did not change to blue.");
		AssertColorEquals(GetOutlineFillColor(presenter), translucentBlue);
		Assert.True(IsContentBackgroundTransparent(presenter), "The content paints its own background on top of the presenter's.");

		// Act
		popover.Background = null;
		popover.BackgroundColor = null;

		// Assert
		await AssertionExtensions.AssertEventually(
			() => Equals(GetFlyoutPresenter(presenter).ReadLocalValue(WControl.BackgroundProperty), WDependencyProperty.UnsetValue),
			nativeStateTimeout,
			message: "The presenter kept a local background after the popover's background was cleared.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task TheBodyAndTheArrowOfATranslucentPopoverHaveTheSameColor() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const byte tolerance = 2;
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Blue.WithAlpha(0.5f);
		popover.Padding = 12;
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		await GetDrawnArrowTipAfterLayoutAsync(presenter);
		var flyoutPresenter = GetFlyoutPresenter(presenter);
		var arrowRoom = flyoutPresenter.Padding.Top;
		var arrowOffset = presenter.CurrentLayout?.ArrowOffset ?? throw new InvalidOperationException("The popover has no arrow.");

		// Act
		var arrowPixel = await ReadRenderedColorAsync(flyoutPresenter, arrowRoom + arrowOffset, 0.7 * arrowRoom);
		var bodyPixel = await ReadRenderedColorAsync(flyoutPresenter, arrowRoom + 12, arrowRoom + 4);

		// Assert
		for (var channel = 0; channel < arrowPixel.Length; channel++)
		{
			Assert.True(Math.Abs(arrowPixel[channel] - bodyPixel[channel]) <= tolerance, $"The arrow is {string.Join(',', arrowPixel)} and the body {string.Join(',', bodyPixel)}.");
		}

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Fact]
	public Task ContentThatShrinksWhileOpenShrinksThePopover() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var label = new Label { Text = string.Join('\n', Enumerable.Repeat("A line of text", 10)) };
		var popover = CreatePopover(out var getPresenter, label);
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		var presenter = getPresenter();
		var heightBeforeShrinking = (await GetLaidOutPopoverBoundsInWindowAsync(presenter)).Height;

		// Act
		label.Text = "One line";

		// Assert
		await AssertionExtensions.AssertEventually(
			() => GetNativePopoverBoundsInWindow(presenter).Height < heightBeforeShrinking - 1,
			nativeStateTimeout,
			message: $"The popover did not shrink from {heightBeforeShrinking} DIPs.");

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
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();

		// Act
		await GetLaidOutPopoverBoundsInWindowAsync(presenter);
		var tip = GetDrawnArrowTipInWindow(presenter);

		// Assert
		Assert.NotNull(GetOutline(presenter).Data);
		Assert.True(presenter.CurrentLayout is null, "The popover has a layout with an arrow.");
		Assert.True(tip is null, $"The outline has a tip at {tip}.");

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, horizontalOptions: LayoutOptions.Fill, verticalOptions: LayoutOptions.Fill);

	// .NET MAUI puts a transparent brush on the content so that it receives touches, which paints nothing
	static bool IsContentBackgroundTransparent(PopoverPresenter presenter) =>
		presenter.NativeFlyout?.Content is not WPanel { Background: WSolidColorBrush brush } || brush.Color.A is 0;

	// Each test opens a window of the system's default size, and AppWindow.Resize sets the outer size, so the XamlRoot is smaller by the window frame
	const double windowFrameTolerance = 60;

	static async Task<Rect> ResizeWindowAsync(View anchor, double width, double height)
	{
		var window = anchor.Window ?? throw new InvalidOperationException("The anchor has no window.");
		window.Width = width;
		window.Height = height;

		Rect? previousWindowBounds = null;
		await AssertionExtensions.AssertEventually(() =>
		{
			var windowBounds = GetWindowBounds(anchor);
			var isResizedAndStill = windowBounds.Width <= width && windowBounds.Width >= width - windowFrameTolerance
				&& windowBounds.Height <= height && windowBounds.Height >= height - windowFrameTolerance
				&& windowBounds == previousWindowBounds
				&& IsInside(GetAnchorBoundsInWindow(anchor), windowBounds);
			previousWindowBounds = windowBounds;
			return isResizedAndStill;
		}, nativeStateTimeout, interval: 100, message: $"The window was not resized to {width} x {height} DIPs and laid out.");

		return GetWindowBounds(anchor);
	}

	// WinUI closes an open flyout whenever its window changes size, without raising Closing, so dismissal off can't keep it open
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task ResizingTheWindowClosesThePopoverWithAnchorUnavailable(bool canBeDismissedByTappingOutsideOfPopover) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		await ResizeWindowAsync(anchor, 800, 600);
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom, CanBeDismissedByTappingOutsideOfPopover = canBeDismissedByTappingOutsideOfPopover });
		var presenter = getPresenter();

		// Act
		await ResizeWindowAsync(anchor, 600, 500);
		var result = await WaitForStepAsync(showTask, "ShowAsync after the window was resized");

		// Assert
		Assert.Equal(PopoverCloseReason.AnchorUnavailable, result.CloseReason);
		Assert.Equal(PopoverAnchorAvailability.Available, presenter.GetAnchorAvailability(anchor));
		Assert.False(popover.IsOpen);
		await AssertNativePopoverIsShownAsync(presenter, false);
	}, horizontalOptions: LayoutOptions.Start, verticalOptions: LayoutOptions.Start);

	[Fact]
	public Task LongTextWrapsInsideTheWindow() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const double tolerance = 1;
		var oneLineLabel = new Label { Text = "One line" };
		var longLabel = new Label { Text = string.Join(' ', Enumerable.Repeat("This popover explains a setting in a few short sentences.", 8)) };
		var popover = CreatePopover(out var getPresenter, new VerticalStackLayout { Children = { oneLineLabel, longLabel } });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Act
		var bodyBounds = await GetLaidOutPopoverBoundsInWindowAsync(getPresenter());
		var windowBounds = GetWindowBounds(anchor);
		var oneLineHeight = ((WFrameworkElement)oneLineLabel.Handler!.PlatformView!).ActualHeight;
		var longLabelHeight = ((WFrameworkElement)longLabel.Handler!.PlatformView!).ActualHeight;
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.True(oneLineHeight > 0 && longLabelHeight > 1.5 * oneLineHeight, $"The long text is {longLabelHeight} DIPs high and one line is {oneLineHeight} DIPs, so it did not wrap.");
		Assert.True(windowBounds.Inflate(tolerance, tolerance).Contains(bodyBounds), $"The popover {bodyBounds} is not inside the window {windowBounds}.");
	});

	// Layout rounding and single-precision transforms put an edge that touches the window up to a fraction of a DIP outside it
	static bool IsInside(Rect bounds, Rect windowBounds) =>
		bounds.Left >= windowBounds.Left - 1 && bounds.Top >= windowBounds.Top - 1
		&& bounds.Right <= windowBounds.Right + 1 && bounds.Bottom <= windowBounds.Bottom + 1;

	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.NativeFlyout?.IsOpen is true;

	static bool IsNativeViewEnabled(Button button) => button.Handler?.PlatformView is WControl nativeControl
		? nativeControl.IsEnabled
		: throw new InvalidOperationException("The button has no native control to check.");

	static object? GetNativePopover(PopoverPresenter presenter) => presenter.NativeFlyout;

	static double GetNativePopoverOpacity(PopoverPresenter presenter) =>
		(presenter.NativeFlyout?.Content is WFrameworkElement content ? FindFlyoutPresenter(content) : null)?.Opacity ?? throw new InvalidOperationException("The flyout has no presenter.");

	static double GetContentOpacity(Popover popover) => ((popover.Handler?.ContainerView ?? popover.Handler?.PlatformView) as WFrameworkElement)?.Opacity ?? throw new InvalidOperationException("The popover has no native view.");

	static bool IsShown(object nativePopover) => nativePopover is WFlyout { IsOpen: true };

	static WFlyoutPresenter GetFlyoutPresenter(PopoverPresenter presenter) =>
		(presenter.NativeFlyout?.Content is WFrameworkElement content ? FindFlyoutPresenter(content) : null) ?? throw new InvalidOperationException("The flyout is not shown.");

	static WPath GetOutline(PopoverPresenter presenter) =>
		PopoverOutline.TryFind(GetFlyoutPresenter(presenter), out var outline) ? outline : throw new InvalidOperationException("The flyout has no outline.");

	static Rect GetNativePopoverBoundsInWindow(PopoverPresenter presenter)
	{
		var flyoutPresenter = GetFlyoutPresenter(presenter);
		var bounds = GetBoundsInWindow(flyoutPresenter);

		// The padding of the FlyoutPresenter is the room for the arrow, which surrounds the body
		var arrowRoom = flyoutPresenter.Padding;
		return new Rect(bounds.X + arrowRoom.Left, bounds.Y + arrowRoom.Top, bounds.Width - arrowRoom.Left - arrowRoom.Right, bounds.Height - arrowRoom.Top - arrowRoom.Bottom);
	}

	// Reads what is drawn, not what the presenter calculated: the tip is the only point of the outline outside the body
	static Point? GetDrawnArrowTipInWindow(PopoverPresenter presenter)
	{
		var outline = GetOutline(presenter);
		var bodyBounds = GetNativePopoverBoundsInWindow(presenter).Inflate(1, 1);
		var transform = outline.TransformToVisual(outline.XamlRoot.Content);

		if (outline.Data is not WPathGeometry geometry)
		{
			return null;
		}

		foreach (var segment in geometry.Figures[0].Segments)
		{
			if (segment is WLineSegment line)
			{
				var point = transform.TransformPoint(line.Point);
				if (!bodyBounds.Contains(new Point(point.X, point.Y)))
				{
					return new Point(point.X, point.Y);
				}
			}
		}

		return null;
	}

	static async Task<Point> GetDrawnArrowTipAfterLayoutAsync(PopoverPresenter presenter)
	{
		await GetLaidOutPopoverBoundsInWindowAsync(presenter);
		await AssertionExtensions.AssertEventually(() => GetDrawnArrowTipInWindow(presenter) is not null, nativeStateTimeout, message: "The arrow was not drawn.");

		return GetDrawnArrowTipInWindow(presenter) ?? throw new InvalidOperationException("The arrow was not drawn.");
	}

	// The tip lies between the body and the anchor and, along the edge, over the anchor
	static void AssertTheArrowPointsAtTheAnchor(Point tip, Rect bodyBounds, Rect anchorBounds)
	{
		const double tolerance = 1;
		var side = GetSideOfAnchor(bodyBounds, anchorBounds);

		var isBetweenBodyAndAnchor = side switch
		{
			PopoverSide.Bottom => tip.Y >= anchorBounds.Bottom - tolerance && tip.Y <= bodyBounds.Top + tolerance,
			PopoverSide.Top => tip.Y <= anchorBounds.Top + tolerance && tip.Y >= bodyBounds.Bottom - tolerance,
			PopoverSide.Left => tip.X <= anchorBounds.Left + tolerance && tip.X >= bodyBounds.Right - tolerance,
			_ => tip.X >= anchorBounds.Right - tolerance && tip.X <= bodyBounds.Left + tolerance
		};

		var isOverTheAnchor = side is PopoverSide.Top or PopoverSide.Bottom
			? tip.X >= anchorBounds.Left - tolerance && tip.X <= anchorBounds.Right + tolerance
			: tip.Y >= anchorBounds.Top - tolerance && tip.Y <= anchorBounds.Bottom + tolerance;

		Assert.True(isBetweenBodyAndAnchor, $"The tip {tip} is not between the body {bodyBounds} and the anchor {anchorBounds}.");
		Assert.True(isOverTheAnchor, $"The tip {tip} is not over the anchor {anchorBounds}.");
	}

	// MAUI may truncate where this rounds, so each channel may differ by one
	static void AssertColorEquals(WColor actual, Color expected)
	{
		Assert.InRange((int)actual.A, ToByte(expected.Alpha) - 1, ToByte(expected.Alpha) + 1);
		Assert.InRange((int)actual.R, ToByte(expected.Red) - 1, ToByte(expected.Red) + 1);
		Assert.InRange((int)actual.G, ToByte(expected.Green) - 1, ToByte(expected.Green) + 1);
		Assert.InRange((int)actual.B, ToByte(expected.Blue) - 1, ToByte(expected.Blue) + 1);

		static int ToByte(float channel) => (int)Math.Round(channel * 255);
	}

	static WColor GetOutlineFillColor(PopoverPresenter presenter) =>
		GetOutline(presenter).Fill is WSolidColorBrush brush ? brush.Color : throw new InvalidOperationException("The outline has no solid fill.");

	// Coordinates are DIPs from the top left corner of the FlyoutPresenter. The bytes are blue, green, red and alpha, premultiplied
	static async Task<byte[]> ReadRenderedColorAsync(WFlyoutPresenter flyoutPresenter, double x, double y)
	{
		var bitmap = new WRenderTargetBitmap();
		await bitmap.RenderAsync(flyoutPresenter);
		var pixels = (await bitmap.GetPixelsAsync()).ToArray();

		var column = (int)(x * bitmap.PixelWidth / flyoutPresenter.ActualWidth);
		var row = (int)(y * bitmap.PixelHeight / flyoutPresenter.ActualHeight);
		var start = ((row * bitmap.PixelWidth) + column) * 4;
		return pixels[start..(start + 4)];
	}

	static Rect GetAnchorBoundsInWindow(View anchor) =>
		GetBoundsInWindow(anchor.Handler?.PlatformView as WFrameworkElement ?? throw new InvalidOperationException("The anchor has no platform view."));

	static Rect GetWindowBounds(View anchor)
	{
		var xamlRoot = (anchor.Handler?.PlatformView as WFrameworkElement)?.XamlRoot ?? throw new InvalidOperationException("The anchor is not in a window.");
		return new Rect(0, 0, xamlRoot.Size.Width, xamlRoot.Size.Height);
	}

	static WFlyoutPresenter? FindFlyoutPresenter(WFrameworkElement content)
	{
		for (var current = WVisualTreeHelper.GetParent(content); current is not null; current = WVisualTreeHelper.GetParent(current))
		{
			if (current is WFlyoutPresenter flyoutPresenter)
			{
				return flyoutPresenter;
			}
		}

		return null;
	}

	static Rect GetBoundsInWindow(WFrameworkElement element)
	{
		var rootElement = element.XamlRoot?.Content ?? throw new InvalidOperationException("The element is not in a window.");
		var bounds = element.TransformToVisual(rootElement).TransformBounds(new WRect(0, 0, element.ActualWidth, element.ActualHeight));

		return new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
	}

	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInWindowAsync(page, page, _ => scenario());
}