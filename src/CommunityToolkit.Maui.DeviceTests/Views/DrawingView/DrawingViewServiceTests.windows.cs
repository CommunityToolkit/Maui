using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using Microsoft.Graphics.Canvas;
using Windows.Graphics.Imaging;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class DrawingViewServiceTests
{
	// Win2D has no bitmap that is larger than the MaximumBitmapSizeInPixels of its device
	[Fact]
	public async Task DrawingLargerThanABitmapIsScaledToTheDesiredSize()
	{
		// Arrange
		var canvasHeight = 2 * CanvasDevice.GetSharedDevice().GetLargestUsefulBitmapSize();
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

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ImageLargerThanABitmapHasTheWholeDrawing(bool useLines)
	{
		// Arrange
		var height = CanvasDevice.GetSharedDevice().GetLargestUsefulBitmapSize() + 1000;
		var canvasSize = new Size(100, height);
		var background = new SolidPaint(white);

		// Act
		using var stream = useLines
			? await DrawingViewService.GetImageStream(ImageLineOptions.FullCanvas([CreateLine(red, 20, (50, 100), (50, height - 100))], canvasSize, background, canvasSize))
			: await DrawingViewService.GetImageStream(new ImagePointOptions([new(50, 100), new(50, height - 100)], canvasSize, 20, red, background, canvasSize));

		// Assert
		var decoder = await BitmapDecoder.CreateAsync(stream.AsRandomAccessStream());
		Assert.Equal((100u, (uint)height), (decoder.PixelWidth, decoder.PixelHeight));
		Assert.Equal(white, await GetColorAsync(50, 50));
		Assert.Equal(white, await GetColorAsync(20, height / 2));
		Assert.Equal(white, await GetColorAsync(50, height - 50));
		for (var y = 200; y < height - 200; y += 100)
		{
			Assert.Equal(red, await GetColorAsync(50, y));
		}

		async Task<Color> GetColorAsync(int x, int y)
		{
			var transform = new BitmapTransform { Bounds = new BitmapBounds((uint)x, (uint)y, 1, 1) };
			var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight, transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
			var rgba = pixels.DetachPixelData();
			return Color.FromRgba(rgba[0], rgba[1], rgba[2], rgba[3]);
		}
	}
}
