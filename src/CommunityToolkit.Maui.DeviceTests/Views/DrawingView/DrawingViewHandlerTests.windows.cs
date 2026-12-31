using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using Microsoft.Graphics.Canvas;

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
			drawingView.HeightRequest = CanvasDevice.GetSharedDevice().GetLargestUsefulBitmapSize() + 1000;
			var page = new ContentPage { Content = new ScrollView { Content = new VerticalStackLayout { drawingView } } };

			await AttachAndRun(page, async _ =>
			{
				await drawingView.OnLoadedAsync();
				var handler = Assert.IsType<DrawingViewHandler>(drawingView.Handler);
				await AssertionExtensions.AssertEventually(() => handler.PlatformView.Content is VirtualGraphicsView, timeout: 5000, message: "The drawing view did not get its large size.");
				DrawingViewTestPlatform.Stroke(handler.PlatformView, (20, 20), (60, 60));
				references = [new(handler), new(handler.PlatformView), new(handler.PlatformView.Content), new(drawingView)];
			});

			return references;
		}
	}
}
