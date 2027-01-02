using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using WRect = Windows.Foundation.Rect;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class DrawingViewHandlerTests
{
	[Fact]
	public async Task DrawingViewLargerThanABitmapInAScrollViewIsCollectedAfterItsPageLeft()
	{
		// Arrange
		SetupBuilder();

		// Act
		var dropped = await HostAndDropAsync();

		// Assert
		await DrawingViewTestPlatform.WaitUntilCollectedAsync(dropped);

		async Task<WeakReference[]> HostAndDropAsync()
		{
			WeakReference[] references = [];
			var drawingView = CreateDrawingView();
			drawingView.HeightRequest = CanvasDevice.GetSharedDevice().GetBitmapSizeLimitInPixels() + 1000;
			var page = new ContentPage { Content = new ScrollView { Content = new VerticalStackLayout { drawingView } } };

			await DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() => AttachAndRun(page, async _ =>
			{
				await drawingView.OnLoadedAsync();
				var handler = Assert.IsType<DrawingViewHandler>(drawingView.Handler);
				await AssertionExtensions.AssertEventually(() => handler.PlatformView.Content is VirtualGraphicsView, timeout: 5000, message: "The drawing view did not get its large size.");
				DrawingViewTestPlatform.Stroke(handler.PlatformView, (20, 20), (60, 60));
				references = [new(handler), new(handler.PlatformView), new(handler.PlatformView.Content), new(drawingView)];
			}));

			return references;
		}
	}

	[Fact]
	public Task DrawingViewLargerThanABitmapThatGrowsFurtherIsDrawnInItsNewSize()
	{
		// Arrange
		var drawCount = 0;
		var drawnHeight = 0f;
		var drawingView = CreateDrawingView();
		drawingView.DrawAction = (_, rect) =>
		{
			drawCount++;
			drawnHeight = rect.Height;
		};

		return RunInAScrollViewAsync(drawingView, async (_, _) =>
		{
			await DrawingViewTestPlatform.WaitForDrawsToSettleAsync(() => drawCount);
			var newHeight = drawingView.HeightRequest + 1000;

			// Act
			drawingView.HeightRequest = newHeight;

			// Assert
			// Only the height changes, because WinUI draws a narrow view again when its width changes
			await AssertionExtensions.AssertEventually(() => Math.Abs(drawnHeight - newHeight) <= 1, timeout: 5000, message: "The visible part was not drawn in the new size.");
		});
	}

	[Fact]
	public Task ScrollingToTheEndOfADrawingViewLargerThanABitmapDrawsItsBottom()
	{
		// Arrange
		var drawCount = 0;
		var requestedRegions = new List<WRect>();
		var drawingView = CreateDrawingView();
		drawingView.DrawAction = (_, _) => drawCount++;

		return RunInAScrollViewAsync(drawingView, async (scrollView, virtualControl) =>
		{
			virtualControl.RegionsInvalidated += OnRegionsInvalidated;
			try
			{
				// Win2D redraws only for the first subscriber, and that is the view
				virtualControl.Invalidate();
				await AssertionExtensions.AssertEventually(() => requestedRegions.Count > 0, timeout: 5000, message: "Win2D requested no region.");
				await DrawingViewTestPlatform.WaitForDrawsToSettleAsync(() => drawCount);
				Assert.False(requestedRegions.Exists(IsAtTheBottom), "The bottom was drawn before the scroll.");
				requestedRegions.Clear();
				drawCount = 0;

				// Act
				await scrollView.ScrollToAsync(0, drawingView.Height, false);

				// Assert
				await AssertionExtensions.AssertEventually(() => requestedRegions.Exists(IsAtTheBottom), timeout: 5000, message: "The bottom of the view was never requested.");
				await DrawingViewTestPlatform.WaitForDrawsToSettleAsync(() => drawCount);
				AotSafeAssert.Equal(requestedRegions.Count, drawCount);

				// Arrange
				requestedRegions.Clear();
				drawCount = 0;

				// Act
				// Two separate parts in one turn, so that one event asks for more than one region
				virtualControl.Invalidate(new WRect(0, drawingView.Height - 200, 50, 50));
				virtualControl.Invalidate(new WRect(0, drawingView.Height - 100, 50, 50));

				// Assert
				await AssertionExtensions.AssertEventually(() => requestedRegions.Count >= 2, timeout: 5000, message: "Win2D did not request both parts.");
				AotSafeAssert.Equal(requestedRegions.Count, drawCount);
			}
			finally
			{
				virtualControl.RegionsInvalidated -= OnRegionsInvalidated;
			}
		});

		void OnRegionsInvalidated(CanvasVirtualControl sender, CanvasRegionsInvalidatedEventArgs args) => requestedRegions.AddRange(args.InvalidatedRegions);

		bool IsAtTheBottom(WRect region) => region.Bottom >= drawingView.Height - 1;
	}

	async Task RunInAScrollViewAsync(DrawingView drawingView, Func<ScrollView, CanvasVirtualControl, Task> runTest)
	{
		SetupBuilder();
		drawingView.HeightRequest = CanvasDevice.GetSharedDevice().GetBitmapSizeLimitInPixels() + 1000;
		var scrollView = new ScrollView { Content = new VerticalStackLayout { drawingView } };

		await DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() => AttachAndRun(new ContentPage { Content = scrollView }, async _ =>
		{
			await drawingView.OnLoadedAsync();
			var platformView = Assert.IsType<DrawingViewHandler>(drawingView.Handler).PlatformView;
			await AssertionExtensions.AssertEventually(() => platformView.Content is VirtualGraphicsView { Content: CanvasVirtualControl }, timeout: 5000, message: "The drawing view did not get its large size.");
			await AssertionExtensions.AssertEventually(() => scrollView.ContentSize.Height >= drawingView.HeightRequest, timeout: 5000, message: "The ScrollView was not laid out.");
			await runTest(scrollView, Assert.IsType<CanvasVirtualControl>(((VirtualGraphicsView)platformView.Content).Content));
		}));
	}
}
