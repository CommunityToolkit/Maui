using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class VideoRangeLumaTests
{
	[Theory]
	[InlineData(0, 0)]
	[InlineData(15, 0)]
	[InlineData(16, 0)]
	[InlineData(17, 1)]
	[InlineData(126, 128)]
	[InlineData(235, 255)]
	[InlineData(236, 255)]
	[InlineData(255, 255)]
	public void ToFullRangeExpandsVideoRangeLuma(byte videoRange, byte expectedFullRange)
	{
		Assert.Equal(expectedFullRange, VideoRangeLuma.ToFullRange(videoRange));
	}

	[Fact]
	public void ExpandToFullRangeChangesTheSpanInPlace()
	{
		byte[] luma = [0, 15, 16, 17, 126, 235, 236, 255];

		VideoRangeLuma.ExpandToFullRange(luma);

		Assert.Equal<byte>([0, 0, 0, 1, 128, 255, 255, 255], luma);
	}
}
