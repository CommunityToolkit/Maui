using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using Microsoft.Graphics.Canvas;
using Windows.Graphics.Imaging;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class DrawingViewServiceTests
{
	// The sizes are larger than the limit of the toolkit, not always of Win2D: a device that renders in software, as on CI, has larger bitmaps
	[Fact]
	public async Task DrawingLargerThanABitmapIsScaledToTheDesiredSize()
	{
		// Arrange
		var canvasHeight = 2 * CanvasDevice.GetSharedDevice().GetBitmapSizeLimitInPixels();
		var bottom = canvasHeight - 100;
		var lines = new List<IDrawingLine> { CreateLine(red, 200, (200, bottom), (canvasHeight - 200, bottom)) };
		var options = ImageLineOptions.FullCanvas(lines, new Size(100, 100), new SolidPaint(white), new Size(canvasHeight, canvasHeight));

		// Act
		using var stream = await DrawingViewService.GetImageStream(options);

		// Assert
		var image = await DecodeAsync(stream);
		DrawingPixelAssert.SizeIs(image, 100, 100);
		DrawingPixelAssert.NotColorAtUnits(image, 50, 99, white, because: "the line is at the bottom of the drawing");
		DrawingPixelAssert.ColorAtUnits(image, 50, 50, white);
	}

	[Fact]
	public async Task SmallDrawingIsEnlargedToAnImageLargerThanABitmap()
	{
		// Arrange
		var length = CanvasDevice.GetSharedDevice().GetBitmapSizeLimitInPixels() + 1000;
		var options = ImageLineOptions.FullCanvas([CreateLine(red, 4, (10, 5), (990, 5))], new Size(length, length), new SolidPaint(white), new Size(1000, 10));

		// Act
		using var stream = await DrawingViewService.GetImageStream(options);

		// Assert
		var decoder = await BitmapDecoder.CreateAsync(stream.AsRandomAccessStream());
		var height = (uint)Math.Round(length / 100d, MidpointRounding.AwayFromZero);
		AotSafeAssert.Equal(((uint)length, height), (decoder.PixelWidth, decoder.PixelHeight));
		AotSafeAssert.Equal(DrawingRgba.FromColor(red), await ReadPixelAsync(decoder, length - 500, (int)height / 2));
		AotSafeAssert.Equal(DrawingRgba.FromColor(white), await ReadPixelAsync(decoder, length - 500, 5));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ImageLargerThanABitmapHasTheWholeDrawing(bool useLines, bool isWide)
	{
		// Arrange
		var length = CanvasDevice.GetSharedDevice().GetBitmapSizeLimitInPixels() + 1000;
		var canvasSize = isWide ? new Size(length, 100) : new Size(100, length);
		var background = new SolidPaint(white);

		// Not parallel to a side, so that an image with parts in the wrong place fails
		(float X, float Y)[] points = isWide ? [(100, 20), (length - 100, 80)] : [(20, 100), (80, length - 100)];

		// Act
		using var stream = useLines
			? await DrawingViewService.GetImageStream(ImageLineOptions.FullCanvas([CreateLine(red, 20, points)], canvasSize, background, canvasSize))
			: await DrawingViewService.GetImageStream(new ImagePointOptions(ToPoints(points), canvasSize, 20, red, background, canvasSize));

		// Assert
		var decoder = await BitmapDecoder.CreateAsync(stream.AsRandomAccessStream());
		AotSafeAssert.Equal(((uint)canvasSize.Width, (uint)canvasSize.Height), (decoder.PixelWidth, decoder.PixelHeight));
		AotSafeAssert.Equal(DrawingRgba.FromColor(white), await GetPixelAsync(50, 50));
		AotSafeAssert.Equal(DrawingRgba.FromColor(white), await GetPixelAsync(length / 2, 20));
		AotSafeAssert.Equal(DrawingRgba.FromColor(white), await GetPixelAsync(length - 50, 50));
		for (var along = 200; along < length - 200; along += 100)
		{
			var centerOfTheLine = 20 + (60 * (along - 100) / (length - 200));
			AotSafeAssert.Equal(DrawingRgba.FromColor(red), await GetPixelAsync(along, centerOfTheLine));
		}

		Task<DrawingRgba> GetPixelAsync(int along, int across) => isWide ? ReadPixelAsync(decoder, along, across) : ReadPixelAsync(decoder, across, along);
	}

	[Theory]
	[InlineData(0f, false)]
	[InlineData(0f, true)]
	[InlineData(0.5f, false)]
	[InlineData(0.5f, true)]
	public async Task ImageLargerThanABitmapHasTheSameBackgroundAsASmallOne(float alpha, bool isWide)
	{
		// Arrange
		var length = CanvasDevice.GetSharedDevice().GetBitmapSizeLimitInPixels() + 1000;
		var background = new SolidPaint(blue.WithAlpha(alpha));
		using var smallStream = await GetImageStreamAsync(new Size(100, 100));
		var smallDecoder = await BitmapDecoder.CreateAsync(smallStream.AsRandomAccessStream());
		var expected = await ReadPixelAsync(smallDecoder, 80, 80);

		// Act
		using var largeStream = await GetImageStreamAsync(isWide ? new Size(length, 100) : new Size(100, length));

		// Assert
		var decoder = await BitmapDecoder.CreateAsync(largeStream.AsRandomAccessStream());
		for (var along = 80; along < length; along += 500)
		{
			var actual = isWide ? await ReadPixelAsync(decoder, along, 80) : await ReadPixelAsync(decoder, 80, along);
			Assert.True(actual.IsNear(expected, tolerance: 2), $"Expected {expected} at {along} but found {actual}.");
		}

		ValueTask<Stream> GetImageStreamAsync(Size size) =>
			DrawingViewService.GetImageStream(ImageLineOptions.FullCanvas([CreateLine(red, 10, (10, 10), (40, 40))], size, background, size));
	}

	[Theory]
	[InlineData(2_000, 100)]
	[InlineData(40_000, 2_000)]
	public async Task ImageSizeIsRoundedTheSameWayForSmallAndLargeDrawings(int canvasWidth, int canvasHeight)
	{
		// Arrange
		var options = ImageLineOptions.FullCanvas([CreateLine(red, 20, (50, 50), (canvasWidth - 50, 50))], new Size(50, 50), new SolidPaint(white), new Size(canvasWidth, canvasHeight));

		// Act
		using var stream = await DrawingViewService.GetImageStream(options);

		// Assert
		DrawingPixelAssert.SizeIs(await DecodeAsync(stream), 50, 3);
	}

	[Fact]
	public async Task ImageOfMoreThanTwoGigabytesThrows()
	{
		// Arrange
		var size = new Size(30_000, 30_000);
		var options = ImageLineOptions.FullCanvas([CreateLine(red, 20, (50, 50), (100, 50))], size, new SolidPaint(white), size);

		// Act
		var exception = await Record.ExceptionAsync(() => DrawingViewService.GetImageStream(options).AsTask());

		// Assert
		Assert.Equal("desiredSize", Assert.IsType<ArgumentException>(exception).ParamName);
	}

	// Win2D can still write into the stream when the cancelled call disposes it
	[Fact]
	public async Task CancellingWhileALargeImageIsSavedThrowsOperationCanceledException()
	{
		// Arrange
		var size = new Size(1000, CanvasDevice.GetSharedDevice().GetBitmapSizeLimitInPixels() + 1000);
		var options = ImageLineOptions.FullCanvas([CreateLine(red, 20, (50, 50), (900, 900))], size, new SolidPaint(white), size);
		using var cancellation = new CancellationTokenSource();

		// Act
		var imageTask = DrawingViewService.GetImageStream(options, cancellation.Token).AsTask();
		await cancellation.CancelAsync();
		var exception = await Record.ExceptionAsync(() => imageTask);

		// Assert
		Assert.IsType<OperationCanceledException>(exception, exactMatch: false);
	}

	// Not DecodeAsync: it loads the image into one Win2D bitmap, which a GPU doesn't have in these sizes
	static async Task<DrawingRgba> ReadPixelAsync(BitmapDecoder decoder, int x, int y)
	{
		var transform = new BitmapTransform { Bounds = new BitmapBounds((uint)x, (uint)y, 1, 1) };
		var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight, transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
		var rgba = pixels.DetachPixelData();
		return new DrawingRgba(rgba[0], rgba[1], rgba[2], rgba[3]);
	}
}
