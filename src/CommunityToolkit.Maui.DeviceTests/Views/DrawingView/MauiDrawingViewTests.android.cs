using Android.Content;
using Android.Views;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using Microsoft.Maui.Graphics.Platform;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class MauiDrawingViewTests
{
	[Fact]
	public Task ViewIsCreatedWithTheGivenContext() => WithView(view =>
	{
		Assert.Same(MauiProgramDefaults.DefaultContext, view.Context);
	});

	[Fact]
	public Task DownAsksTheParentNotToInterceptTouchesAndUpOrCancelAllowsItAgain() => WithView(view =>
	{
		var parent = (DrawingViewTestPlatform.RecordingFrameLayout)view.Parent!;

		DrawingViewTestPlatform.TouchDown(view, 20, 20);
		AotSafeAssert.SequenceEqual(new[] { true }, parent.DisallowInterceptRequests);

		DrawingViewTestPlatform.TouchMove(view, 40, 40);
		AotSafeAssert.SequenceEqual(new[] { true }, parent.DisallowInterceptRequests);

		DrawingViewTestPlatform.TouchUp(view, 40, 40);
		AotSafeAssert.SequenceEqual(new[] { true, false }, parent.DisallowInterceptRequests);

		DrawingViewTestPlatform.TouchDown(view, 20, 20);
		DrawingViewTestPlatform.TouchCancel(view, 20, 20);
		AotSafeAssert.SequenceEqual(new[] { true, false, true, false }, parent.DisallowInterceptRequests);
	});

	[Fact]
	public Task DownOnADisabledViewLetsTheParentInterceptTouches() => WithView(view =>
	{
		// Arrange
		var parent = (DrawingViewTestPlatform.RecordingFrameLayout)view.Parent!;
		view.IsDrawingEnabled = false;

		// Act
		DrawingViewTestPlatform.TouchDown(view, 20, 20);

		// Assert
		AotSafeAssert.SequenceEqual(new[] { false }, parent.DisallowInterceptRequests);
	});

	// Android sends ACTION_CANCEL to a view that is removed while its parent still dispatches the gesture to it
	[Fact]
	public Task RemovingTheViewInDrawingLineCompletedDoesNotCancelTheCompletedLine() => WithView(view =>
	{
		// Arrange
		var parent = (DrawingViewTestPlatform.RecordingFrameLayout)view.Parent!;
		var recorder = new GestureRecorder(view);
		EventHandler<MauiDrawingLineCompletedEventArgs> removeView = (_, _) => parent.RemoveView(view);
		view.DrawingLineCompleted += removeView;

		// Act
		DrawingViewTestPlatform.Dispatch(parent, MotionEventActions.Down, 20, 20);
		DrawingViewTestPlatform.Dispatch(parent, MotionEventActions.Move, 40, 40);
		DrawingViewTestPlatform.Dispatch(parent, MotionEventActions.Up, 40, 40);

		// Assert
		Assert.Null(view.Parent);
		Assert.Same(Assert.Single(recorder.Completed), Assert.Single(view.Lines));
		Assert.Equal(0, recorder.Cancelled);
		GC.KeepAlive(removeView);
	});

	[Fact]
	public async Task TouchEventsWithoutAParentAreHandledAndDoNotThrow()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var view = DrawingViewTestPlatform.CreateView(200, 100);
			view.Initialize();
			var recorder = new GestureRecorder(view);
			Assert.Null(view.Parent);

			Assert.True(DrawingViewTestPlatform.TouchDown(view, 20, 20));
			Assert.True(DrawingViewTestPlatform.TouchMove(view, 40, 40));
			Assert.True(DrawingViewTestPlatform.TouchUp(view, 40, 40));
			Assert.True(DrawingViewTestPlatform.TouchDown(view, 20, 20));
			Assert.True(DrawingViewTestPlatform.TouchCancel(view, 20, 20));

			Assert.Single(recorder.Completed);
			Assert.Equal(1, recorder.Cancelled);
		});
	}

	[Theory]
	[InlineData(MotionEventActions.PointerDown)]
	[InlineData(MotionEventActions.PointerUp)]
	[InlineData(MotionEventActions.Outside)]
	[InlineData(MotionEventActions.HoverMove)]
	public Task UnhandledActionsReturnFalseWithoutRaisingEvents(MotionEventActions action) => WithView(view =>
	{
		var recorder = new GestureRecorder(view);
		DrawingViewTestPlatform.TouchDown(view, 20, 20);

		var handled = DrawingViewTestPlatform.Send(view, action, 60, 60);

		Assert.False(handled);
		AotSafeAssert.Empty(recorder.Points);
		Assert.Empty(recorder.Completed);
		Assert.Equal(0, recorder.Cancelled);
	});

	[Fact]
	public Task NullMotionEventThrowsArgumentNullException() => WithView(view =>
	{
		Assert.Throws<ArgumentNullException>(() => view.OnTouchEvent(null));
	});

	[Fact]
	public Task TouchPixelsAreReportedInDeviceIndependentUnits() => WithView(view =>
	{
		var recorder = new GestureRecorder(view);
		var density = DrawingViewTestPlatform.TouchDensity;

		DrawingViewTestPlatform.Send(view, MotionEventActions.Down, 105, 210);
		DrawingViewTestPlatform.Send(view, MotionEventActions.Move, 210, 105);

		AssertPoint(105 / density, 210 / density, Assert.Single(recorder.Started));
		AssertPoint(210 / density, 105 / density, Assert.Single(recorder.Points));
	});

	[Theory]
	[InlineData("left")]
	[InlineData("top")]
	[InlineData("right")]
	[InlineData("bottom")]
	public Task MoveOnOrBeyondAnEdgeDoesNotExtendThePathButIsStillReported(string edge) => WithViewAsync(async view =>
	{
		view.Paint = new SolidPaint(white);
		view.LineColor = red;
		view.LineWidth = 10;
		var recorder = new GestureRecorder(view);
		double widthInPixels = view.Width, heightInPixels = view.Height;
		DrawingViewTestPlatform.TouchDown(view, 100, 50);

		var (x, y) = edge switch
		{
			"left" => (0d, heightInPixels / 2),
			"top" => (widthInPixels / 2, 0d),
			"right" => (widthInPixels, heightInPixels / 2),
			"bottom" => (widthInPixels / 2, heightInPixels),
			_ => throw new ArgumentOutOfRangeException(nameof(edge))
		};
		DrawingViewTestPlatform.Send(view, MotionEventActions.Move, x, y);

		var density = DrawingViewTestPlatform.TouchDensity;
		AssertPoint(x / density, y / density, Assert.Single(recorder.Points));
		DrawingPixelAssert.DoesNotContainColor(await RenderAsync(view), red, because: $"the {edge} edge is not inside the view, so the in-progress path is not extended");
	});

	[Fact]
	public Task MoveJustInsideTheEdgesExtendsThePath() => WithViewAsync(async view =>
	{
		view.Paint = new SolidPaint(white);
		view.LineColor = red;
		view.LineWidth = 10;
		DrawingViewTestPlatform.TouchDown(view, 100, 50);

		DrawingViewTestPlatform.Send(view, MotionEventActions.Move, 1, view.Height / 2d);

		DrawingPixelAssert.SegmentHasColor(await RenderAsync(view), (20, 50), (80, 50), red);
	});

	[Theory]
	[InlineData("left", 150, 90, -100, 50, 75, 70, 75, 78)]
	[InlineData("right", 100, 90, 300, 50, 150, 70, 150, 80)]
	[InlineData("top", 50, 90, 100, -50, 75, 45, 75, 20)]
	[InlineData("bottom", 50, 10, 100, 150, 75, 55, 75, 80)]
	public Task StoredLinePointsOutsideTheViewAreClampedIntoItsBounds(string side, double startX, double startY, double endX, double endY, double clampedProbeX, double clampedProbeY, double unclampedProbeX, double unclampedProbeY) => WithViewAsync(async view =>
	{
		view.Paint = new SolidPaint(white);
		view.Lines.Add(new MauiDrawingLine { LineColor = red, LineWidth = 4, ShouldSmoothPathWhenDrawn = false, Points = [new((float)startX, (float)startY), new((float)endX, (float)endY)] });

		var image = await RenderAsync(view);

		DrawingPixelAssert.ColorAtUnits(image, clampedProbeX, clampedProbeY, red, because: $"{side}: the end point is clamped into the 200x100 view, bending the line");
		DrawingPixelAssert.NotColorAtUnits(image, unclampedProbeX, unclampedProbeY, red, because: $"{side}: the unclamped line would pass here");
	});

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task RenderedLineIsClampedAgainAfterTheViewIsResized(bool hasLineWithManyPoints) => WithViewAsync(async view =>
	{
		// Arrange
		view.Paint = new SolidPaint(white);
		view.Lines.Add(CreateLine((20, 20), (20, 300)));
		if (hasLineWithManyPoints)
		{
			view.Lines.Add(CreateLineWithManyPoints(y: 5));
		}

		var height = view.Height;
		await RenderAsync(view);

		// Act
		view.LayoutParameters = new Android.Widget.FrameLayout.LayoutParams(view.Width, height * 2);
		await AssertionExtensions.AssertEventually(() => view.Height == height * 2, message: "The view was not resized.");
		var image = await RenderAsync(view);

		// Assert
		DrawingPixelAssert.SegmentHasColor(image, (20, 30), (20, 190), red, because: "the line reaches the bottom of the resized view");
	});

	// Android 8.1 and older draws nothing for a bitmap that is larger than the largest texture of the GPU. Only the canvas of a window has that limit.
	[Fact]
	public Task ViewThatIsHigherThanTheLargestBitmapOfTheCanvasKeepsNoImageOfItsLines() => WithViewAsync(async view =>
	{
		// Arrange
		var maximumBitmapHeight = 0;
		var drawnHeight = 0;
		view.Lines.Add(CreateLineWithManyPoints(y: 50));
		view.DrawAction = (canvas, _) =>
		{
			if (canvas is ScalingCanvas { ParentCanvas: PlatformCanvas { Canvas: Android.Graphics.Canvas { IsHardwareAccelerated: true } windowCanvas } })
			{
				maximumBitmapHeight = windowCanvas.MaximumBitmapHeight;
				drawnHeight = view.Height;
			}
		};
		await AssertionExtensions.AssertEventually(() => drawnHeight == view.Height, timeout: 5000, message: "The view was not drawn in its window.");
		Assert.True(GetLinesLayer(view).HasImage);

		// Act
		view.LayoutParameters = new Android.Widget.FrameLayout.LayoutParams(20, maximumBitmapHeight + 1);
		await AssertionExtensions.AssertEventually(() => drawnHeight == maximumBitmapHeight + 1, timeout: 5000, message: "The resized view was not drawn in its window.");

		// Assert
		Assert.False(GetLinesLayer(view).HasImage);
	});

	[Fact]
	public Task EmptyStoredLineIsNormalizedWithoutError() => WithViewAsync(async view =>
	{
		view.Paint = new SolidPaint(white);
		view.Lines.Add(new MauiDrawingLine { LineColor = red, Points = [] });

		DrawingPixelAssert.DoesNotContainColor(await RenderAsync(view), red);
	});

	[Fact]
	public Task LineDrawnBeyondTheViewKeepsItsPointsAndIsClampedWhenRendered() => WithViewAsync(async view =>
	{
		view.Paint = new SolidPaint(white);
		view.LineColor = red;
		view.LineWidth = 4;
		view.ShouldClearOnFinish = false;
		var recorder = new GestureRecorder(view);

		DrawingViewTestPlatform.TouchDown(view, 100, 80);
		DrawingViewTestPlatform.TouchMove(view, -100, -20);
		DrawingViewTestPlatform.TouchUp(view, -100, -20);

		var line = Assert.Single(recorder.Completed);
		Assert.Equal(2, line.Points.Count);
		AssertPoint(-100, -20, line.Points[1]);
		var image = await RenderAsync(view);
		DrawingPixelAssert.ColorAtUnits(image, 50, 40, red, because: "the end point (-100,-20) is clamped to (0,0)");
		DrawingPixelAssert.NotColorAtUnits(image, 50, 55, red, because: "the unclamped line would pass here");
	});

	// The Handle checks are preconditions, not evidence: Java.Lang.Object.Dispose() releases the peer itself and Java.Lang.Object.Dispose(bool)
	// is empty (Mono.Android 36), so the product's base.Dispose(disposing) call has no observable effect on Android.
	[Fact]
	public async Task DisposeReleasesTheNativePeer()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var view = DrawingViewTestPlatform.CreateView(100, 100);
			view.Initialize();
			var cachedPlatformPath = new PlatformPathProbe();
			GetCurrentPath(view).PlatformPath = cachedPlatformPath;
			Assert.NotEqual(IntPtr.Zero, view.Handle);

			view.Dispose();

			Assert.Equal(IntPtr.Zero, view.Handle);
			Assert.True(cachedPlatformPath.IsDisposed, "Dispose(true) did not dispose the in-progress PathF.");
		});
	}

	[Fact]
	public async Task DisposeWithoutDisposingKeepsTheNativePeer()
	{
		SetupBuilder();

		await InvokeOnMainThreadAsync(() =>
		{
			var probe = new DisposeProbe(MauiProgramDefaults.DefaultContext);
			probe.Initialize();
			var cachedPlatformPath = new PlatformPathProbe();
			GetCurrentPath(probe).PlatformPath = cachedPlatformPath;

			probe.CallDispose(false);

			Assert.NotEqual(IntPtr.Zero, probe.Handle); // precondition (see DisposeReleasesTheNativePeer)
			Assert.False(cachedPlatformPath.IsDisposed, "Dispose(false) disposed the in-progress PathF.");
			probe.Dispose();
			Assert.True(cachedPlatformPath.IsDisposed);
		});
	}

	sealed class DisposeProbe(Context context) : MauiDrawingView(context)
	{
		public void CallDispose(bool disposing) => Dispose(disposing);
	}
}