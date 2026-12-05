using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class CameraFrameTests
{
	[Fact]
	public void CopiesPaddedRowsIntoPackedStorage()
	{
		var frame = new CameraFrame([1, 2, 99, 3, 4], 2, 2, null, 0, CameraFrameFormat.Gray8, 3);
		var destination = new byte[5];

		frame.CopyPixelsTo(destination, CameraFrameFormat.Gray8);

		Assert.Equal(new byte[] { 1, 2, 3, 4, 0 }, destination);
		Assert.Equal(new byte[] { 3, 4 }, frame.GetRow(1).ToArray());
	}

	[Fact]
	public void ConvertsPaddedBgraRowsToGray()
	{
		var frame = new CameraFrame([0, 0, 255, 255, 99, 99, 255, 0, 0, 0], 1, 2, null, 0, CameraFrameFormat.Bgra8888, 6);
		var destination = new byte[2];

		frame.CopyPixelsTo(destination, CameraFrameFormat.Gray8);

		Assert.Equal(new byte[] { 76, 28 }, destination);
	}

	[Fact]
	public void ConvertsGrayToOpaqueBgra()
	{
		var frame = new CameraFrame([0, 128], 2, 1, null, 0, CameraFrameFormat.Gray8, 2);
		var destination = new byte[8];

		frame.CopyPixelsTo(destination, CameraFrameFormat.Bgra8888);

		Assert.Equal(new byte[] { 0, 0, 0, 255, 128, 128, 128, 255 }, destination);
	}
}
