using System.Buffers.Binary;

namespace CommunityToolkit.Maui.Core;

static class BitmapStream
{
	const int headerSize = 122;

	internal static Stream Create(ReadOnlySpan<byte> pixels, int width, int height, int rowStride, bool isRgba)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
		var rowSize = checked(width * 4);
		ArgumentOutOfRangeException.ThrowIfLessThan(rowStride, rowSize);
		if (pixels.Length < checked((height - 1) * rowStride + rowSize))
		{
			throw new ArgumentException("The pixel buffer is shorter than the specified image layout.", nameof(pixels));
		}

		var pixelSize = checked(rowSize * height);
		var bytes = new byte[checked(headerSize + pixelSize)];
		bytes[0] = (byte)'B';
		bytes[1] = (byte)'M';
		WriteInt32(bytes, 2, bytes.Length);
		WriteInt32(bytes, 10, headerSize);
		WriteInt32(bytes, 14, 108);
		WriteInt32(bytes, 18, width);
		WriteInt32(bytes, 22, -height);
		BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), 1);
		BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), 32);
		WriteInt32(bytes, 30, 3);
		WriteInt32(bytes, 34, pixelSize);

		// V4 masks describe the native channel order without a managed per-pixel conversion.
		WriteInt32(bytes, 54, isRgba ? 0x000000FF : 0x00FF0000);
		WriteInt32(bytes, 58, 0x0000FF00);
		WriteInt32(bytes, 62, isRgba ? 0x00FF0000 : 0x000000FF);
		BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(66), 0xFF000000);
		WriteInt32(bytes, 70, 0x73524742);

		for (var row = 0; row < height; row++)
		{
			pixels.Slice(row * rowStride, rowSize).CopyTo(bytes.AsSpan(headerSize + row * rowSize, rowSize));
		}

		return new MemoryStream(bytes, writable: false);
	}

	static void WriteInt32(byte[] bytes, int offset, int value) =>
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
}
