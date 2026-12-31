using CommunityToolkit.Maui.Core.Views;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.Maui.Graphics.Win2D;

namespace CommunityToolkit.Maui.DeviceTests;

// Win2D has no bitmap that is larger than the MaximumBitmapSizeInPixels of its device
public partial class MauiDrawingViewTests
{
	static int LargestBitmapSize => CanvasDevice.GetSharedDevice().GetLargestUsefulBitmapSize();

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ViewLargerThanABitmapIsDrawn(bool isWide) => WithoutUnhandledExceptions(() =>
	{
		// Arrange
		var drawnSizes = new List<SizeF>();
		var (width, height) = isWide ? (LargestBitmapSize + 1000, 100) : (100, LargestBitmapSize + 1000);

		// Act
		return WithViewAsync(async view =>
		{
			await AssertionExtensions.AssertEventually(() => drawnSizes.Count > 0, timeout: 5000, message: "The view was never drawn.");

			// Assert
			Assert.All(drawnSizes, size => Assert.Equal(new SizeF(width, height), size));
		}, view => view.DrawAction = (_, rect) => drawnSizes.Add(rect.Size), width, height);
	});

	[Fact]
	public Task ViewThatGrowsBeyondABitmapAndShrinksAgainIsDrawnInEachSize() => WithoutUnhandledExceptions(() =>
	{
		// Arrange
		var drawnHeight = 0f;
		var largeHeight = LargestBitmapSize + 1000;

		return WithViewAsync(async view =>
		{
			await AssertHeightIsDrawnAsync(100);
			Assert.IsType<CanvasControl>(GetCanvasControl(view));

			// Act
			view.Height = largeHeight;

			// Assert
			await AssertHeightIsDrawnAsync(largeHeight);
			Assert.IsType<CanvasVirtualControl>(GetCanvasControl(view));

			// Act
			view.Height = 200;

			// Assert
			await AssertHeightIsDrawnAsync(200);
			Assert.IsType<CanvasControl>(GetCanvasControl(view));
		}, view => view.DrawAction = (_, rect) => drawnHeight = rect.Height, height: 100);

		Task AssertHeightIsDrawnAsync(float height) =>
			AssertionExtensions.AssertEventually(() => drawnHeight == height, timeout: 5000, message: $"The view was not drawn with a height of {height}.");
	});

	[Fact]
	public Task LineDrawnAtTheBottomOfAViewHigherThanABitmapIsKeptAndRendered() => WithoutUnhandledExceptions(() =>
	{
		// Arrange
		var height = LargestBitmapSize + 1000;
		var lineY = height - 20;
		var drawCount = 0;

		return WithViewAsync(async view =>
		{
			var recorder = new GestureRecorder(view);
			await AssertionExtensions.AssertEventually(() => drawCount > 0, timeout: 5000, message: "The view was never drawn.");
			var drawCountBeforeTheTouch = drawCount;

			// Act
			DrawingViewTestPlatform.Stroke(view, (20, lineY), (180, lineY));

			// Assert
			var line = Assert.Single(view.Lines);
			Assert.Same(line, Assert.Single(recorder.Completed));
			AssertPoint(180, lineY, line.Points[^1]);
			await AssertionExtensions.AssertEventually(() => drawCount > drawCountBeforeTheTouch, timeout: 5000, message: "The line did not redraw the view.");
			DrawingPixelAssert.SegmentHasColor(RenderBottom(view, height), (30, 80), (170, 80), red, because: "the line is 20 units above the bottom");
		}, view =>
		{
			view.Paint = new SolidPaint(white);
			view.LineColor = red;
			view.LineWidth = 10;
			view.DrawAction = (_, _) => drawCount++;
		}, height: height);
	});

	[Fact]
	public Task LineWithManyPointsInAViewHigherThanABitmapIsRendered() => WithViewAsync(view =>
	{
		// Arrange
		var height = LargestBitmapSize + 1000;
		var lineY = height - 20;
		view.Paint = new SolidPaint(white);
		view.Lines.Add(new MauiDrawingLine
		{
			LineColor = red,
			LineWidth = 10,
			ShouldSmoothPathWhenDrawn = false,
			Points = [.. Enumerable.Range(0, 2000).Select(index => new PointF(20 + (index * 0.08f), lineY))]
		});

		// Act
		var image = RenderBottom(view, height);

		// Assert
		DrawingPixelAssert.SegmentHasColor(image, (30, 80), (170, 80), red, because: "the line is 20 units above the bottom");
		return Task.CompletedTask;
	}, height: LargestBitmapSize + 1000);

	[Fact]
	public Task ViewLargerThanABitmapIsDrawnAgainAfterItReturnsToTheWindow() => WithoutUnhandledExceptions(() =>
	{
		// Arrange
		var drawCount = 0;

		return WithViewAsync(async view =>
		{
			await AssertionExtensions.AssertEventually(() => drawCount > 0, timeout: 5000, message: "The view was never drawn.");
			var parent = Assert.IsType<Microsoft.UI.Xaml.Controls.Panel>(view.Parent, exactMatch: false);
			var index = parent.Children.IndexOf(view);

			// Act
			parent.Children.RemoveAt(index);
			await AssertionExtensions.AssertEventually(() => !view.IsLoaded, timeout: 5000, message: "The view did not leave the window.");
			await Task.Delay(100);
			var drawCountBeforeTheReturn = drawCount;
			parent.Children.Insert(index, view);

			// Assert
			await AssertionExtensions.AssertEventually(() => drawCount > drawCountBeforeTheReturn, timeout: 5000, message: "The view was not drawn after it returned.");
		}, view => view.DrawAction = (_, _) => drawCount++, height: LargestBitmapSize + 1000);
	});

	// A higher display scale makes the shown CanvasControl too large at once, and Win2D renders it in the next frame. A test can't change the display
	// scale, so it raises the scale of the control.
	[Fact]
	public Task ReplacedControlThatIsLargerThanABitmapIsNotRendered() => WithoutUnhandledExceptions(() =>
	{
		// Arrange
		var drawCount = 0;

		return WithViewAsync(async view =>
		{
			await AssertionExtensions.AssertEventually(() => drawCount > 0, timeout: 5000, message: "The view was never drawn.");
			var canvasControl = Assert.IsType<CanvasControl>(GetCanvasControl(view));

			// Act
			canvasControl.DpiScale = LargestBitmapSize / 100f;
			view.Height = LargestBitmapSize + 1000;
			view.UpdateLayout();
			var drawCountBeforeTheNextFrame = drawCount;

			// Assert
			await AssertionExtensions.AssertEventually(() => drawCount > drawCountBeforeTheNextFrame, timeout: 5000, message: "The view was not drawn after it grew.");
			Assert.IsType<CanvasVirtualControl>(GetCanvasControl(view));
		}, view => view.DrawAction = (_, _) => drawCount++, height: 200);
	});

	static object? GetCanvasControl(MauiDrawingView view) => (view.Content as Microsoft.UI.Xaml.Controls.UserControl)?.Content;

	// The lowest 100 units of the view, with the drawable that the view draws in its window
	static DrawingPixelImage RenderBottom(MauiDrawingView view, float height)
	{
		var drawable = DrawingViewTestPlatform.GetDrawable(view) ?? throw new InvalidOperationException("The drawing view has no drawable.");
		using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), (float)DrawingViewTestPlatform.DefaultWidth, 100, 96);
		using (var session = target.CreateDrawingSession())
		{
			var canvas = new W2DCanvas { Session = session };
			canvas.Translate(0, 100 - height);
			drawable.Draw(canvas, new RectF(0, 0, (float)DrawingViewTestPlatform.DefaultWidth, height));
		}

		return DrawingViewTestPlatform.ToPixelImage(target, 1);
	}

	// Win2D throws while WinUI renders the frame, so the exception reaches no caller and would end the test app
	static async Task WithoutUnhandledExceptions(Func<Task> runTest)
	{
		var exceptions = new List<Exception>();
		Microsoft.UI.Xaml.Application.Current.UnhandledException += OnUnhandledException;
		try
		{
			await runTest();
		}
		finally
		{
			Microsoft.UI.Xaml.Application.Current.UnhandledException -= OnUnhandledException;

			// In the finally block, because this exception is the cause when the test fails too
			Assert.Empty(exceptions);
		}

		void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
		{
			exceptions.Add(e.Exception);
			e.Handled = true;
		}
	}
}
