using System.Numerics;
using CommunityToolkit.Maui.Core.Views;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.Maui.Graphics.Win2D;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class MauiDrawingViewTests
{
	// The limit of the toolkit, not of Win2D: a device that renders in software, as on CI, has larger bitmaps, so only a device with a GPU can show that
	// Win2D throws. The tests check which control is shown, because in software the W2DGraphicsView also draws these sizes.
	static int LargestBitmapSize => CanvasDevice.GetSharedDevice().GetBitmapSizeLimitInPixels();

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task ViewLargerThanABitmapIsDrawn(bool isWide) => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() =>
	{
		// Arrange
		var drawnSizes = new List<SizeF>();
		var (width, height) = isWide ? (LargestBitmapSize + 1000, 100) : (100, LargestBitmapSize + 1000);

		// Act
		return WithViewAsync(async view =>
		{
			await AssertionExtensions.AssertEventually(() => drawnSizes.Count > 0, timeout: 5000, message: "The view was never drawn.");

			// Assert
			AotSafeAssert.All(drawnSizes, size => AotSafeAssert.Equal(new SizeF(width, height), size));
			Assert.IsType<CanvasVirtualControl>(GetCanvasControl(view));
		}, view => view.DrawAction = (_, rect) => drawnSizes.Add(rect.Size), width, height);
	});

	[Fact]
	public Task ViewThatGrowsBeyondABitmapAndShrinksAgainIsDrawnInEachSize() => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() =>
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
	public Task LineDrawnAtTheBottomOfAViewHigherThanABitmapIsKeptAndRendered() => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() =>
	{
		// Arrange
		var height = LargestBitmapSize + 1000;
		var lineY = height - 20;
		var drawCount = 0;

		return WithViewAsync(async view =>
		{
			var recorder = new GestureRecorder(view);
			var drawCountBeforeTheTouch = await DrawingViewTestPlatform.WaitForDrawsToSettleAsync(() => drawCount);

			// Act
			DrawingViewTestPlatform.Stroke(view, (20, lineY), (180, lineY));

			// Assert
			var line = Assert.Single(view.Lines);
			Assert.Same(line, Assert.Single(recorder.Completed));
			AssertPoint(180, lineY, line.Points[^1]);
			await AssertionExtensions.AssertEventually(() => drawCount > drawCountBeforeTheTouch, timeout: 5000, message: "The line did not redraw the view.");
			DrawingPixelAssert.SegmentHasColor(RenderLowest100Units(view, height), (30, 80), (170, 80), red, because: "the line is 20 units above the bottom");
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
		var image = RenderLowest100Units(view, height);

		// Assert
		Assert.False(GetLinesLayer(view).HasImage);
		DrawingPixelAssert.SegmentHasColor(image, (30, 80), (170, 80), red, because: "the line is 20 units above the bottom");
		return Task.CompletedTask;
	}, height: LargestBitmapSize + 1000);

	[Fact]
	public Task ViewLargerThanABitmapIsDrawnAgainAfterItReturnsToTheWindow() => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() =>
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
			var drawCountBeforeTheReturn = await DrawingViewTestPlatform.WaitForDrawsToSettleAsync(() => drawCount);
			parent.Children.Insert(index, view);

			// Assert
			await AssertionExtensions.AssertEventually(() => drawCount > drawCountBeforeTheReturn, timeout: 5000, message: "The view was not drawn after it returned.");
			Assert.IsType<CanvasVirtualControl>(GetCanvasControl(view));
		}, view => view.DrawAction = (_, _) => drawCount++, height: LargestBitmapSize + 1000);
	});

	[Fact]
	public Task InvalidateRedrawsTheViewBeforeWhileAndAfterItIsLargerThanABitmap() => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() =>
	{
		// Arrange
		const int smallHeight = 100;
		var drawCount = 0;
		var drawnHeight = 0f;

		return WithViewAsync(async view =>
		{
			await AssertInvalidateRedrawsTheViewAsync(view, smallHeight, isLargerThanABitmap: false);
			await AssertInvalidateRedrawsTheViewAsync(view, LargestBitmapSize + 1000, isLargerThanABitmap: true);
			await AssertInvalidateRedrawsTheViewAsync(view, smallHeight, isLargerThanABitmap: false);
		}, view => view.DrawAction = (_, rect) =>
		{
			drawCount++;
			drawnHeight = rect.Height;
		}, height: smallHeight);

		async Task AssertInvalidateRedrawsTheViewAsync(MauiDrawingView view, int height, bool isLargerThanABitmap)
		{
			// Arrange
			view.Height = height;
			await AssertionExtensions.AssertEventually(() => drawnHeight == height, timeout: 5000, message: $"The view was not drawn with a height of {height}.");
			var drawCountBeforeInvalidate = await DrawingViewTestPlatform.WaitForDrawsToSettleAsync(() => drawCount);
			AotSafeAssert.Equal(isLargerThanABitmap, GetCanvasControl(view) is CanvasVirtualControl);

			// Act
			view.Invalidate();

			// Assert
			await AssertionExtensions.AssertEventually(() => drawCount > drawCountBeforeInvalidate, timeout: 5000, message: $"Invalidate did not redraw the view with a height of {height}.");
		}
	});

	// A higher display scale makes the shown CanvasControl too large at once, and Win2D renders it in the next frame. A test can't change the display
	// scale, so it raises the scale of the control. It checks the size in pixels, because Win2D doesn't throw for that size in software.
	[Fact]
	public Task ReplacedControlThatIsLargerThanABitmapIsNotRendered() => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() =>
	{
		// Arrange
		const int smallHeight = 200;
		var largeHeight = LargestBitmapSize + 1000;
		var drawnHeight = 0f;

		return WithViewAsync(async view =>
		{
			await AssertionExtensions.AssertEventually(() => drawnHeight == smallHeight, timeout: 5000, message: "The view was never drawn.");
			var replacedControl = Assert.IsType<CanvasControl>(GetCanvasControl(view));

			// Act
			replacedControl.DpiScale = LargestBitmapSize / 100f;
			view.Height = largeHeight;
			view.UpdateLayout();

			// Assert
			Assert.InRange(replacedControl.ConvertDipsToPixels(smallHeight, CanvasDpiRounding.Round), 0, LargestBitmapSize);
			await AssertionExtensions.AssertEventually(() => drawnHeight == largeHeight, timeout: 5000, message: "The view was not drawn after it grew.");
			Assert.IsType<CanvasVirtualControl>(GetCanvasControl(view));
		}, view => view.DrawAction = (_, rect) => drawnHeight = rect.Height, height: smallHeight);
	});

	[Fact]
	public void SoftwareRendererHasTheBitmapSizeLimitOfAGpu()
	{
		// Arrange
		using var softwareDevice = new CanvasDevice(forceSoftwareRenderer: true);

		// Act
		var limit = softwareDevice.GetBitmapSizeLimitInPixels();

		// Assert
		AotSafeAssert.Equal(16_384, limit);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task RightToLeftViewIsMirrored(bool isLargerThanABitmap) => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() =>
	{
		// Arrange
		var height = isLargerThanABitmap ? LargestBitmapSize + 1000 : 100;
		Matrix3x2? drawnTransform = null;

		// Act
		return WithViewAsync(async view =>
		{
			await AssertionExtensions.AssertEventually(() => drawnTransform is not null, timeout: 5000, message: "The view was never drawn.");

			// Assert
			var mirroredX = Vector2.Transform(new Vector2(20, 0), Assert.NotNull(drawnTransform)).X;
			Assert.InRange(mirroredX, DrawingViewTestPlatform.DefaultWidth - 20.1, DrawingViewTestPlatform.DefaultWidth - 19.9);
			AotSafeAssert.Equal(isLargerThanABitmap, GetCanvasControl(view) is CanvasVirtualControl);
		}, view =>
		{
			view.FlowDirection = Microsoft.UI.Xaml.FlowDirection.RightToLeft;
			view.DrawAction = (canvas, _) => drawnTransform = ((W2DCanvas)canvas).Session.Transform;
		}, height: height);
	});

	[Fact]
	public Task ViewLargerThanABitmapReusesItsCanvasForEachRedraw() => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() =>
	{
		// Arrange
		var canvases = new List<ICanvas>();

		return WithViewAsync(async view =>
		{
			await DrawingViewTestPlatform.WaitForDrawsToSettleAsync(() => canvases.Count);
			canvases.Clear();

			// Act
			await RedrawAsync(white);
			await RedrawAsync(blue);

			// Assert
			Assert.Single(canvases.Distinct());

			async Task RedrawAsync(Color background)
			{
				var drawCount = canvases.Count;
				view.Paint = new SolidPaint(background);
				await AssertionExtensions.AssertEventually(() => canvases.Count > drawCount, timeout: 5000, message: "The new background did not redraw the view.");
			}
		}, view => view.DrawAction = (canvas, _) => canvases.Add(canvas), height: LargestBitmapSize + 1000);
	});

	[Fact]
	public Task ShadowInAViewLargerThanABitmapUsesABitmapWithinTheLimit() => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() =>
	{
		// Arrange
		var shadowBitmapHeights = new List<int>();

		return WithViewAsync(async view =>
		{
			var drawCount = await DrawingViewTestPlatform.WaitForDrawsToSettleAsync(() => shadowBitmapHeights.Count);

			// Act
			view.Invalidate();

			// Assert
			await AssertionExtensions.AssertEventually(() => shadowBitmapHeights.Count > drawCount, timeout: 5000, message: "The view was not drawn again with its shadow.");
			AotSafeAssert.All(shadowBitmapHeights, height => Assert.InRange(height, 1, LargestBitmapSize));
			Assert.IsType<CanvasVirtualControl>(GetCanvasControl(view));
		}, view => view.DrawAction = (canvas, rect) =>
		{
			// A clip changes CanvasSize for a moment, so this also catches a clip that doesn't restore the limited size
			canvas.ClipRectangle(rect);
			canvas.SetShadow(new SizeF(4, 4), 4, Colors.Black);
			canvas.FillColor = red;
			canvas.FillRectangle(20, 20, 100, 40);

			// .NET MAUI makes the bitmap of a shadow as large as CanvasSize. Software rendering also accepts the size of this view, so only this number shows a wrong one.
			var platformCanvas = (W2DCanvas)canvas;
			shadowBitmapHeights.Add(platformCanvas.Session.ConvertDipsToPixels((float)platformCanvas.CanvasSize.Height, CanvasDpiRounding.Round));
		}, height: LargestBitmapSize + 1000);
	});

	[Theory]
	[InlineData(nameof(ICanvas.ClipRectangle))]
	[InlineData(nameof(ICanvas.ClipPath))]
	[InlineData(nameof(ICanvas.SubtractFromClip))]
	public Task ClippedContentAtTheBottomOfAViewHigherThanABitmapIsDrawn(string clipMethod) => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() =>
	{
		// Arrange
		const float width = (float)DrawingViewTestPlatform.DefaultWidth;
		var height = LargestBitmapSize + 1000;
		var clipBottom = height - 50;
		var drawCount = 0;
		W2DCanvas? canvasOfTheView = null;

		return WithViewAsync(async view =>
		{
			await DrawingViewTestPlatform.WaitForDrawsToSettleAsync(() => drawCount);
			var canvas = Assert.IsType<W2DCanvas>(canvasOfTheView, exactMatch: false);
			using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), width, 100, 96);

			// Act
			using (var session = target.CreateDrawingSession())
			{
				session.Clear(Microsoft.UI.Colors.Transparent);
				canvas.Session = session;
				canvas.Translate(0, 100 - height);
				Clip(canvas);
				canvas.FillColor = red;
				canvas.FillRectangle(0, 0, width, height);

				// Closes the clip, which must happen before its session closes
				canvas.ResetState();
				canvas.Session = null;
			}

			// Assert
			var lowest100Units = DrawingViewTestPlatform.ToPixelImage(target, 1);
			DrawingPixelAssert.ColorAtUnits(lowest100Units, 100, 25, red, because: "this part is inside the clip");
			DrawingPixelAssert.NotColorAtUnits(lowest100Units, 100, 75, red, because: "this part is outside the clip");
		}, view => view.DrawAction = (canvas, _) =>
		{
			canvasOfTheView = (W2DCanvas)canvas;
			drawCount++;
		}, height: height);

		void Clip(ICanvas canvas)
		{
			switch (clipMethod)
			{
				case nameof(ICanvas.ClipRectangle):
					canvas.ClipRectangle(0, 0, width, clipBottom);
					break;
				case nameof(ICanvas.ClipPath):
					var path = new PathF();
					path.AppendRectangle(0, 0, width, clipBottom);
					canvas.ClipPath(path);
					break;
				case nameof(ICanvas.SubtractFromClip):
					canvas.SubtractFromClip(0, clipBottom, width, height - clipBottom);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(clipMethod), clipMethod, null);
			}
		}
	});

	[Theory]
	[InlineData(0, false, true)]
	[InlineData(0, true, true)]
	[InlineData(1, false, false)]
	[InlineData(1, true, false)]
	public Task LineWithManyPointsKeepsAnImageOnlyWhenTheViewFitsInABitmap(int pixelsOverTheLimit, bool isWide, bool hasImage) => WithView(view =>
	{
		// Arrange
		view.Lines.Add(CreateLineWithManyPoints(y: 50));
		var drawable = DrawingViewTestPlatform.GetDrawable(view) ?? throw new InvalidOperationException("The drawing view has no drawable.");
		float longSide = LargestBitmapSize + pixelsOverTheLimit;
		var size = isWide ? new SizeF(longSide, 100) : new SizeF(100, longSide);
		using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 100, 100, 96);
		using var session = target.CreateDrawingSession();

		// Act
		drawable.Draw(new W2DCanvas { Session = session }, new RectF(PointF.Zero, size));

		// Assert
		AotSafeAssert.Equal(hasImage, GetLinesLayer(view).HasImage);
	});

	[Fact]
	public Task ViewThatGrowsBeyondABitmapReleasesTheImageOfItsLines() => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() => WithViewAsync(async view =>
	{
		// Arrange
		var largeHeight = LargestBitmapSize + 1000;
		view.Lines.Add(CreateLineWithManyPoints(y: 50));
		await RenderAsync(view);
		Assert.True(GetLinesLayer(view).HasImage);

		// Act
		view.Height = largeHeight;
		view.UpdateLayout();
		RenderLowest100Units(view, largeHeight);

		// Assert
		Assert.False(GetLinesLayer(view).HasImage);
	}));

	[Fact]
	public Task LineContinuesWhenTheViewGrowsBeyondABitmap() => DrawingViewTestPlatform.RunAndAssertNoUnhandledExceptionsAsync(() => WithViewAsync(async view =>
	{
		// Arrange
		var recorder = new GestureRecorder(view);
		DrawingViewTestPlatform.TouchDown(view, 20, 20);
		DrawingViewTestPlatform.TouchMove(view, 60, 60);

		// Act
		view.Height = LargestBitmapSize + 1000;
		await AssertionExtensions.AssertEventually(() => GetCanvasControl(view) is CanvasVirtualControl, timeout: 5000, message: "The view did not change its control.");
		DrawingViewTestPlatform.TouchMove(view, 100, 80);
		DrawingViewTestPlatform.TouchUp(view, 100, 80);

		// Assert
		var line = Assert.Single(view.Lines);
		Assert.Same(line, Assert.Single(recorder.Completed));
		AotSafeAssert.Equal(0, recorder.Cancelled);
		AssertPoint(20, 20, line.Points[0]);
		AssertPoint(100, 80, line.Points[^1]);
	}));

	static object? GetCanvasControl(MauiDrawingView view) => (view.Content as Microsoft.UI.Xaml.Controls.UserControl)?.Content;

	// DrawingViewTestPlatform.RenderAsync makes a bitmap as large as the view, which Win2D can't create on a GPU for these views
	static DrawingPixelImage RenderLowest100Units(MauiDrawingView view, float height)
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
}
