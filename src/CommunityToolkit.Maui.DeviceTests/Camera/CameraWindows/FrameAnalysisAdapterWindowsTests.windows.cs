using System.Runtime.InteropServices.WindowsRuntime;
using CommunityToolkit.Maui.Core;
using Windows.Graphics.Imaging;

namespace CommunityToolkit.Maui.DeviceTests;

// No camera needed: the bitmaps are made in memory, so these tests run on every Windows CI job and catch a broken
// IMemoryBufferByteAccess IID, vtable slot or row copy that the camera tests (skipped on CI runners without a webcam) never reach.
[Category(TestCategory.CameraWindows)]
[Collection(TestCollections.DisableParallelization)]
public class FrameAnalysisAdapterWindowsTests
{
	const int width = 4;
	const int height = 2;

	[Fact]
	public void BgraBitmapIsDeliveredAsBgra8888WithEveryRowIntact()
	{
		var pixels = Enumerable.Range(0, width * height * 4).Select(static value => (byte)(value + 1)).ToArray();
		using var bitmap = CreateBitmap(BitmapPixelFormat.Bgra8, pixels);

		var frame = DeliverFrame(bitmap, CameraFrameFormat.Bgra8888, CameraFrameFormat.Bgra8888);

		AotSafeAssert.Equal(CameraFrameFormat.Bgra8888, frame.Format);
		AssertGeometry(frame, rowBytes: width * 4);
		AotSafeAssert.SequenceEqual(pixels[..(width * 4)], frame.Rows[0]);
		AotSafeAssert.SequenceEqual(pixels[(width * 4)..], frame.Rows[1]);
	}

	[Fact]
	public void Nv12BitmapIsDeliveredAsGray8WithTheLumaRows()
	{
		var luma = Enumerable.Range(0, width * height).Select(static value => (byte)(value * 10 + 16)).ToArray();
		byte[] chroma = [128, 128, 128, 128];
		using var bitmap = CreateBitmap(BitmapPixelFormat.Nv12, [.. luma, .. chroma]);

		var frame = DeliverFrame(bitmap, CameraFrameFormat.Gray8, CameraFrameFormat.Gray8);

		AotSafeAssert.Equal(CameraFrameFormat.Gray8, frame.Format);
		AssertGeometry(frame, rowBytes: width);
		AotSafeAssert.SequenceEqual(luma[..width], frame.Rows[0]);
		AotSafeAssert.SequenceEqual(luma[width..], frame.Rows[1]);
	}

	[Fact]
	public void Nv12LumaOfVideoRangeIsDeliveredAsFullRangeGray8()
	{
		byte[] luma = [16, 235, 126, 0, 255, 17, 100, 200];
		byte[] chroma = [128, 128, 128, 128];
		using var bitmap = CreateBitmap(BitmapPixelFormat.Nv12, [.. luma, .. chroma]);

		var frame = DeliverFrame(bitmap, CameraFrameFormat.Gray8, CameraFrameFormat.Gray8, isVideoRange: true);

		var delivered = frame.Rows.SelectMany(static row => row).ToArray();
		AotSafeAssert.SequenceEqual(new byte[] { 0, 255, 128, 0, 255, 1, 98, 214 }, delivered);
	}

	[Theory]
	[InlineData(BitmapPixelFormat.Nv12, null!, true)]
	[InlineData(BitmapPixelFormat.Nv12, 2u, true)]
	[InlineData(BitmapPixelFormat.Nv12, 1u, false)]
	[InlineData(BitmapPixelFormat.Gray8, null!, false)]
	[InlineData(BitmapPixelFormat.Bgra8, null!, false)]
	public void OnlyNv12WithoutAFullRangeReportIsVideoRangeLuma(BitmapPixelFormat pixelFormat, uint? nominalRange, bool expected)
	{
		Assert.Equal(expected, FrameAnalysisAdapter.IsVideoRangeLuma(pixelFormat, nominalRange));
	}

	[Fact]
	public void GrayBgraBitmapIsConvertedToTheSameGray8Brightness()
	{
		byte[] brightness = [0, 64, 128, 255, 10, 90, 170, 250];
		var pixels = brightness.SelectMany(static value => new byte[] { value, value, value, 255 }).ToArray();
		using var bitmap = CreateBitmap(BitmapPixelFormat.Bgra8, pixels);

		var frame = DeliverFrame(bitmap, CameraFrameFormat.Bgra8888, CameraFrameFormat.Gray8);

		AotSafeAssert.Equal(CameraFrameFormat.Gray8, frame.Format);
		AssertGeometry(frame, rowBytes: width);
		var delivered = frame.Rows.SelectMany(static row => row).ToArray();
		for (var index = 0; index < brightness.Length; index++)
		{
			Assert.True(Math.Abs(delivered[index] - brightness[index]) <= 1, $"Pixel {index} is {delivered[index]}, expected about {brightness[index]}.");
		}
	}

	[Fact]
	public void StoppedAdapterDeliversNoFrame()
	{
		using var bitmap = CreateBitmap(BitmapPixelFormat.Bgra8, new byte[width * height * 4]);
		var grayscale = Array.Empty<byte>();
		var wasDelivered = false;

		var result = FrameAnalysisAdapter.TryDeliverFrame(bitmap, CameraFrameFormat.Bgra8888, CameraFrameFormat.Bgra8888, TimeSpan.Zero,
			false, ref grayscale, _ => wasDelivered = true, static () => true);

		Assert.False(result);
		Assert.False(wasDelivered);
	}

	[Theory]
	[InlineData(BitmapPixelFormat.Bgra8, CameraFrameFormat.Gray8)]
	[InlineData(BitmapPixelFormat.Bgra8, CameraFrameFormat.Bgra8888)]
	[InlineData(BitmapPixelFormat.Nv12, CameraFrameFormat.Gray8)]
	public void ReadableBitmapNeedsNoConversion(BitmapPixelFormat pixelFormat, CameraFrameFormat analysisFormat)
	{
		using var bitmap = CreateBitmap(pixelFormat, new byte[GetBitmapLength(pixelFormat)]);

		using var converted = FrameAnalysisAdapter.ConvertToBgra8IfUnreadable(bitmap, analysisFormat);

		Assert.Null(converted);
	}

	[Fact]
	public void Yuy2BitmapIsConvertedToBgra8AndDeliveredAsGray8()
	{
		using var bitmap = CreateBitmap(BitmapPixelFormat.Yuy2, CreateYuy2Pixels(luma: 128));

		using var converted = FrameAnalysisAdapter.ConvertToBgra8IfUnreadable(bitmap, CameraFrameFormat.Gray8);

		Assert.NotNull(converted);
		AotSafeAssert.Equal(BitmapPixelFormat.Bgra8, converted.BitmapPixelFormat);
		var sourceFormat = FrameAnalysisAdapter.GetSourceFormat(converted.BitmapPixelFormat, CameraFrameFormat.Gray8);
		AotSafeAssert.Equal(CameraFrameFormat.Bgra8888, sourceFormat);
		var frame = DeliverFrame(converted, sourceFormat, CameraFrameFormat.Gray8);
		AotSafeAssert.Equal(CameraFrameFormat.Gray8, frame.Format);
		AssertGeometry(frame, rowBytes: width);
		AotSafeAssert.All(frame.Rows.SelectMany(static row => row), value => Assert.InRange(value, 120, 136));
	}

	[Fact]
	public void Nv12BitmapIsConvertedToBgra8AndDeliveredAsBgra8888()
	{
		byte[] nv12 = [.. Enumerable.Repeat((byte)128, width * height), .. Enumerable.Repeat((byte)128, width * height / 2)];
		using var bitmap = CreateBitmap(BitmapPixelFormat.Nv12, nv12);

		using var converted = FrameAnalysisAdapter.ConvertToBgra8IfUnreadable(bitmap, CameraFrameFormat.Bgra8888);

		Assert.NotNull(converted);
		AotSafeAssert.Equal(BitmapPixelFormat.Bgra8, converted.BitmapPixelFormat);
		var sourceFormat = FrameAnalysisAdapter.GetSourceFormat(converted.BitmapPixelFormat, CameraFrameFormat.Bgra8888);
		AotSafeAssert.Equal(CameraFrameFormat.Bgra8888, sourceFormat);
		var frame = DeliverFrame(converted, sourceFormat, CameraFrameFormat.Bgra8888);
		AotSafeAssert.Equal(CameraFrameFormat.Bgra8888, frame.Format);
		AssertGeometry(frame, rowBytes: width * 4);
	}

	[Theory]
	[InlineData(BitmapPixelFormat.Bgra8, CameraFrameFormat.Gray8, CameraFrameFormat.Bgra8888)]
	[InlineData(BitmapPixelFormat.Nv12, CameraFrameFormat.Gray8, CameraFrameFormat.Gray8)]
	[InlineData(BitmapPixelFormat.Nv12, CameraFrameFormat.Bgra8888, CameraFrameFormat.Unknown)]
	[InlineData(BitmapPixelFormat.Yuy2, CameraFrameFormat.Gray8, CameraFrameFormat.Unknown)]
	public void SourceFormatFollowsThePixelFormatAndTheAnalysisFormat(BitmapPixelFormat pixelFormat, CameraFrameFormat analysisFormat, CameraFrameFormat expected)
		=> AotSafeAssert.Equal(expected, FrameAnalysisAdapter.GetSourceFormat(pixelFormat, analysisFormat));

	static int GetBitmapLength(BitmapPixelFormat pixelFormat) => pixelFormat switch
	{
		BitmapPixelFormat.Bgra8 => width * height * 4,
		_ => width * height * 3 / 2
	};

	static byte[] CreateYuy2Pixels(byte luma)
	{
		var pixels = new byte[width * height * 2];
		for (var index = 0; index < pixels.Length; index += 2)
		{
			pixels[index] = luma;
			pixels[index + 1] = 128;
		}

		return pixels;
	}

	static SoftwareBitmap CreateBitmap(BitmapPixelFormat pixelFormat, byte[] bytes)
	{
		var bitmap = new SoftwareBitmap(pixelFormat, width, height, BitmapAlphaMode.Ignore);
		bitmap.CopyFromBuffer(bytes.AsBuffer());
		return bitmap;
	}

	static DeliveredFrame DeliverFrame(SoftwareBitmap bitmap, CameraFrameFormat sourceFormat, CameraFrameFormat analysisFormat, bool isVideoRange = false)
	{
		var grayscale = Array.Empty<byte>();
		DeliveredFrame? delivered = null;

		var result = FrameAnalysisAdapter.TryDeliverFrame(bitmap, sourceFormat, analysisFormat, TimeSpan.FromMilliseconds(5), isVideoRange, ref grayscale,
			frame =>
			{
				var rows = new byte[frame.Height][];
				for (var row = 0; row < frame.Height; row++)
				{
					rows[row] = frame.GetRow(row).ToArray();
				}

				delivered = new(frame.Format, frame.Width, frame.Height, frame.RowStride, rows, frame.Timestamp);
			},
			static () => false);

		Assert.True(result, "The adapter did not deliver the frame.");
		var deliveredFrame = delivered ?? throw new InvalidOperationException("The adapter returned true without calling the receiver.");
		AotSafeAssert.Equal(TimeSpan.FromMilliseconds(5), deliveredFrame.Timestamp);
		return deliveredFrame;
	}

	static void AssertGeometry(DeliveredFrame frame, int rowBytes)
	{
		Assert.Equal(width, frame.Width);
		Assert.Equal(height, frame.Height);
		Assert.True(frame.RowStride >= rowBytes, $"RowStride {frame.RowStride} is shorter than a row of {rowBytes} bytes.");
		Assert.Equal(height, frame.Rows.Length);
		Assert.All(frame.Rows, row => Assert.Equal(rowBytes, row.Length));
	}

	sealed record DeliveredFrame(CameraFrameFormat Format, int Width, int Height, int RowStride, byte[][] Rows, TimeSpan Timestamp);
}