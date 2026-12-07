using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.DeviceTests;

sealed class MarkerPhotoEffect : CameraPhotoEffect
{
	public static ReadOnlySpan<byte> MarkerBytes => "marker"u8;

	public string? ReceivedContentType { get; private set; }
	public byte[] ReceivedPrefix { get; private set; } = [];
	public int ApplyCount { get; private set; }

	public override async ValueTask<Stream> ApplyPhotoEffect(CameraPhoto photo, CancellationToken token = default)
	{
		ApplyCount++;
		ReceivedContentType = photo.ContentType;
		var prefix = new byte[2];
		await photo.Stream.ReadExactlyAsync(prefix, token);
		ReceivedPrefix = prefix;
		return new MemoryStream(MarkerBytes.ToArray());
	}

	public static void AssertReceivedAJpeg(MarkerPhotoEffect effect)
	{
		Assert.Equal(1, effect.ApplyCount);
		Assert.Equal("image/jpeg", effect.ReceivedContentType);
		AotSafeAssert.SequenceEqual(new byte[] { 0xFF, 0xD8 }, effect.ReceivedPrefix);
	}

	public static void AssertIsMarker(Stream captured)
	{
		using var copy = new MemoryStream();
		captured.CopyTo(copy);
		AotSafeAssert.SequenceEqual(MarkerBytes.ToArray(), copy.ToArray());
	}
}