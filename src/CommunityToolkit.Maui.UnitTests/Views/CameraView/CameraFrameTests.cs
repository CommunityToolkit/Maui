using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class CameraFrameTests
{
	[Fact]
	public void CopiesPaddedRowsIntoPackedStorage()
	{
		var frame = new CameraFrame([1, 2, 99, 3, 4], 2, 2, CameraFrameFormat.Gray8, 3);
		var destination = new byte[5];

		frame.CopyPixelsTo(destination, CameraFrameFormat.Gray8);

		Assert.Equal(new byte[] { 1, 2, 3, 4, 0 }, destination);
		Assert.Equal(new byte[] { 3, 4 }, frame.GetRow(1).ToArray());
	}

	[Fact]
	public void ConvertsPaddedBgraRowsToGray()
	{
		var frame = new CameraFrame([0, 0, 255, 255, 99, 99, 255, 0, 0, 0], 1, 2, CameraFrameFormat.Bgra8888, 6);
		var destination = new byte[2];

		frame.CopyPixelsTo(destination, CameraFrameFormat.Gray8);

		Assert.Equal(new byte[] { 76, 28 }, destination);
	}

	[Fact]
	public void ConvertsGrayToOpaqueBgra()
	{
		var frame = new CameraFrame([0, 128], 2, 1, CameraFrameFormat.Gray8, 2);
		var destination = new byte[8];

		frame.CopyPixelsTo(destination, CameraFrameFormat.Bgra8888);

		Assert.Equal(new byte[] { 0, 0, 0, 255, 128, 128, 128, 255 }, destination);
	}

	[Theory]
	[InlineData(0, 2, CameraFrameFormat.Gray8, 2, 4, "width")]
	[InlineData(2, 0, CameraFrameFormat.Gray8, 2, 4, "height")]
	[InlineData(2, 2, CameraFrameFormat.Unknown, 2, 4, "format")]
	[InlineData(2, 2, (CameraFrameFormat)3, 2, 4, "format")]
	[InlineData(2, 2, CameraFrameFormat.Gray8, 1, 4, "rowStride")]
	[InlineData(2, 2, CameraFrameFormat.Bgra8888, 7, 64, "rowStride")]
	[InlineData(2, 2, CameraFrameFormat.Gray8, 2, 3, "pixels")]
	[InlineData(2, 2, CameraFrameFormat.Gray8, 4, 5, "pixels")]
	public void ConstructorRejectsInvalidLayouts(int width, int height, CameraFrameFormat format, int rowStride, int pixelCount, string expectedParameterName)
	{
		var pixels = new byte[pixelCount];

		var exception = Assert.Throws<ArgumentOutOfRangeException>(() =>
		{
			_ = new CameraFrame(pixels, width, height, format, rowStride);
		});

		Assert.Equal(expectedParameterName, exception.ParamName);
	}

	[Fact]
	public void ConstructorAcceptsTheShortestPaddedBuffer()
	{
		var frame = new CameraFrame([1, 2, 99, 99, 3, 4], 2, 2, CameraFrameFormat.Gray8, 4);

		Assert.Equal(new byte[] { 3, 4 }, frame.GetRow(1).ToArray());
		Assert.Equal(6, frame.Pixels.Length);
	}

	[Fact]
	public void ConstructorTrimsALongerBufferToTheFrame()
	{
		var pooledBuffer = new byte[64];
		Array.Fill(pooledBuffer, (byte)255);
		new byte[] { 1, 2, 3, 4 }.CopyTo(pooledBuffer, 0);
		var frame = new CameraFrame(pooledBuffer, 2, 2, CameraFrameFormat.Gray8, 2);
		var destination = new byte[4];

		frame.CopyPixelsTo(destination, CameraFrameFormat.Gray8);

		Assert.Equal(4, frame.Pixels.Length);
		Assert.Equal(new byte[] { 1, 2, 3, 4 }, destination);
	}

	[Theory]
	[InlineData(45)]
	[InlineData(-90)]
	[InlineData(360)]
	public void RotationRejectsUndefinedValues(int degrees)
	{
		var pixels = new byte[1];

		Assert.Throws<ArgumentOutOfRangeException>(() =>
		{
			_ = new CameraFrame(pixels, 1, 1, CameraFrameFormat.Gray8, 1) { Rotation = (CameraFrameRotation)degrees };
		});
	}

	[Fact]
	public void RotationValuesAreClockwiseDegrees()
	{
		Assert.Equal(0, (int)CameraFrameRotation.None);
		Assert.Equal(90, (int)CameraFrameRotation.Clockwise90Degrees);
		Assert.Equal(180, (int)CameraFrameRotation.Clockwise180Degrees);
		Assert.Equal(270, (int)CameraFrameRotation.Clockwise270Degrees);
	}

	[Theory]
	[InlineData(-90, CameraFrameRotation.Clockwise270Degrees)]
	[InlineData(450, CameraFrameRotation.Clockwise90Degrees)]
	[InlineData(89, CameraFrameRotation.Clockwise90Degrees)]
	[InlineData(44, CameraFrameRotation.None)]
	[InlineData(359, CameraFrameRotation.None)]
	[InlineData(180, CameraFrameRotation.Clockwise180Degrees)]
	public void ToFrameRotationRoundsToTheNearestQuarterTurn(int degrees, CameraFrameRotation expected)
	{
		Assert.Equal(expected, CameraFrame.ToFrameRotation(degrees));
	}

	[Theory]
	[InlineData(90, 0, CameraFrameRotation.Clockwise90Degrees)]
	[InlineData(0, 0, CameraFrameRotation.None)]
	[InlineData(180, 0, CameraFrameRotation.Clockwise180Degrees)]
	[InlineData(270, 0, CameraFrameRotation.Clockwise270Degrees)]
	[InlineData(90, 90, CameraFrameRotation.None)]
	[InlineData(0, 90, CameraFrameRotation.Clockwise270Degrees)]
	[InlineData(270, 90, CameraFrameRotation.Clockwise180Degrees)]
	public void GetFrameRotationSubtractsTheConnectionAngle(int horizonLevelAngle, int connectionAngle, CameraFrameRotation expected)
	{
		Assert.Equal(expected, CameraFrame.GetFrameRotation(horizonLevelAngle, connectionAngle));
	}

	[Fact]
	public void NanosecondsConvertToTheSameDuration()
	{
		var timestamp = CameraFrame.ConvertNanosecondsToTimestamp(33_333_333);

		Assert.Equal(333_333, timestamp.Ticks);
		Assert.Equal(TimeSpan.FromSeconds(1), CameraFrame.ConvertNanosecondsToTimestamp(1_000_000_000));
	}

	[Theory]
	[InlineData(1_000_000_000L, 1_000_000_000, 1)]
	[InlineData(600L, 600, 1)]
	[InlineData(90_000L * 86_400 * 30, 90_000, 30 * 86_400)]
	[InlineData(3_600_000_000_000L, 1_000_000_000, 3_600)]
	[InlineData(604_800_000_000_000L, 1_000_000_000, 604_800)]
	public void MediaTimeConvertsWithoutOverflowOrUnitErrors(long value, int timescale, int expectedSeconds)
	{
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), CameraFrame.ConvertMediaTimeToTimestamp(value, timescale));
	}

	[Fact]
	public void CreatedFramesDefaultToNoRotationAndZeroTimestamp()
	{
		var pixels = new byte[1];

		var defaultFrame = new CameraFrame(pixels, 1, 1, CameraFrameFormat.Gray8, 1);
		var configuredFrame = new CameraFrame(pixels, 1, 1, CameraFrameFormat.Gray8, 1)
		{
			Rotation = CameraFrameRotation.Clockwise90Degrees,
			Timestamp = TimeSpan.FromMilliseconds(33)
		};

		Assert.Equal(CameraFrameRotation.None, defaultFrame.Rotation);
		Assert.Equal(TimeSpan.Zero, defaultFrame.Timestamp);
		Assert.Equal(CameraFrameRotation.Clockwise90Degrees, configuredFrame.Rotation);
		Assert.Equal(TimeSpan.FromMilliseconds(33), configuredFrame.Timestamp);
	}
}