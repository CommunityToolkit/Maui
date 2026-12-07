using System.Buffers.Binary;
using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;

namespace CommunityToolkit.Maui.Sample;

/// <summary>
/// A <see cref="CameraPhotoEffect"/> that shrinks photos so that neither side is longer than <see cref="MaximumSize"/>.
/// </summary>
public sealed partial class ResizePhotoEffect : CameraPhotoEffect
{
	const int upright = 1;

	/// <summary>
	/// Backing BindableProperty for the <see cref="MaximumSize"/> property.
	/// </summary>
	public static readonly BindableProperty MaximumSizeProperty =
		BindableProperty.Create(nameof(MaximumSize), typeof(float), typeof(ResizePhotoEffect), 1024f);

	/// <summary>
	/// The longest side, in pixels, that a shrunk photo keeps.
	/// </summary>
	public float MaximumSize
	{
		get => (float)GetValue(MaximumSizeProperty);
		set => SetValue(MaximumSizeProperty, value);
	}

	/// <inheritdoc/>
	public override async ValueTask<Stream> ApplyPhotoEffect(CameraPhoto photo, CancellationToken token = default)
	{
		var original = new MemoryStream();
		await photo.Stream.CopyToAsync(original, token);

		// Decoding drops the EXIF orientation on some platforms, so a photo that is not stored upright would come out sideways.
		// A real app rotates the pixels first.
		if (ReadExifOrientation(original.GetBuffer().AsSpan(0, (int)original.Length)) is not upright)
		{
			original.Position = 0;
			return original;
		}

		original.Position = 0;
		using var image = PlatformImage.FromStream(original);
		var shrunk = new MemoryStream();
		image.Downsize(MaximumSize).Save(shrunk, ImageFormat.Jpeg);
		shrunk.Position = 0;
		return shrunk;
	}

	/// <summary>
	/// Reads the EXIF orientation of a JPEG.
	/// </summary>
	/// <param name="jpeg">The bytes of the JPEG.</param>
	/// <returns>The orientation from 1 to 8, or 1 when the JPEG has none.</returns>
	public static int ReadExifOrientation(ReadOnlySpan<byte> jpeg)
	{
		const int orientationTag = 0x0112;
		const int startOfScan = 0xDA;
		ReadOnlySpan<byte> exifHeader = "Exif\0\0"u8;

		if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
		{
			return upright;
		}

		var offset = 2;
		while (offset + 4 <= jpeg.Length && jpeg[offset] is 0xFF)
		{
			var marker = jpeg[offset + 1];
			if (marker is startOfScan)
			{
				break;
			}

			var segmentLength = (jpeg[offset + 2] << 8) | jpeg[offset + 3];
			var segmentStart = offset + 4;
			var segmentEnd = Math.Min(offset + 2 + segmentLength, jpeg.Length);
			if (marker is 0xE1 && segmentEnd - segmentStart > exifHeader.Length && jpeg.Slice(segmentStart, exifHeader.Length).SequenceEqual(exifHeader))
			{
				return ReadOrientationFromTiff(jpeg[(segmentStart + exifHeader.Length)..segmentEnd], orientationTag);
			}

			offset += 2 + segmentLength;
		}

		return upright;
	}

	static int ReadOrientationFromTiff(ReadOnlySpan<byte> tiff, int orientationTag)
	{
		const int headerLength = 8;
		const int entryLength = 12;

		if (tiff.Length < headerLength)
		{
			return upright;
		}

		var isLittleEndian = tiff[0] is (byte)'I';
		var firstDirectoryOffset = (int)ReadUInt32(tiff, 4, isLittleEndian);
		if (firstDirectoryOffset < headerLength || firstDirectoryOffset > tiff.Length - 2)
		{
			return upright;
		}

		var entryCount = ReadUInt16(tiff, firstDirectoryOffset, isLittleEndian);
		for (var entry = 0; entry < entryCount; entry++)
		{
			var entryOffset = firstDirectoryOffset + 2 + (entry * entryLength);
			if (entryOffset + entryLength > tiff.Length)
			{
				break;
			}

			if (ReadUInt16(tiff, entryOffset, isLittleEndian) == orientationTag)
			{
				var orientation = ReadUInt16(tiff, entryOffset + 8, isLittleEndian);
				return orientation is >= 1 and <= 8 ? orientation : upright;
			}
		}

		return upright;
	}

	static ushort ReadUInt16(ReadOnlySpan<byte> bytes, int offset, bool isLittleEndian) => isLittleEndian
		? BinaryPrimitives.ReadUInt16LittleEndian(bytes[offset..])
		: BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]);

	static uint ReadUInt32(ReadOnlySpan<byte> bytes, int offset, bool isLittleEndian) => isLittleEndian
		? BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..])
		: BinaryPrimitives.ReadUInt32BigEndian(bytes[offset..]);
}
