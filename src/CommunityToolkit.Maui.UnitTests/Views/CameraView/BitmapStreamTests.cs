using CommunityToolkit.Maui.Core;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class BitmapStreamTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Create_PaddedPixelRows_WritesTightlyPackedTopDownBitmap(bool isRgba)
	{
		byte[] pixels = [255, 0, 0, 255, 99, 99, 99, 99, 0, 255, 0, 255];

		using var stream = BitmapStream.Create(pixels, 1, 2, 8, isRgba);
		using var reader = new BinaryReader(stream);

		Assert.Equal(0, stream.Position);
		Assert.Equal((byte)'B', reader.ReadByte());
		Assert.Equal((byte)'M', reader.ReadByte());
		Assert.Equal(stream.Length, reader.ReadInt32());
		stream.Position = 10;
		var pixelOffset = reader.ReadInt32();
		stream.Position = 18;
		Assert.Equal(1, reader.ReadInt32());
		Assert.Equal(-2, reader.ReadInt32());
		stream.Position = 54;
		var redMask = reader.ReadUInt32();
		var greenMask = reader.ReadUInt32();
		var blueMask = reader.ReadUInt32();
		Assert.Equal(isRgba ? 255u : 16711680u, redMask);
		Assert.Equal(65280u, greenMask);
		Assert.Equal(isRgba ? 16711680u : 255u, blueMask);
		stream.Position = pixelOffset;
		Assert.Equal(new byte[] { 255, 0, 0, 255, 0, 255, 0, 255 }, reader.ReadBytes(8));
		Assert.Equal(stream.Length, stream.Position);
	}

	[Fact]
	public void Create_IncompletePixelBuffer_ThrowsArgumentException()
	{
		Assert.Throws<ArgumentException>(() => BitmapStream.Create(new byte[11], 1, 2, 8, isRgba: true));
	}

	[Theory]
	[InlineData(0, 1, 4)]
	[InlineData(1, 0, 4)]
	[InlineData(2, 1, 4)]
	public void Create_InvalidDimensionsOrStride_ThrowsArgumentOutOfRangeException(int width, int height, int stride)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => BitmapStream.Create(new byte[8], width, height, stride, isRgba: false));
	}
}
