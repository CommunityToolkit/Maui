#if ANDROID
using System.Runtime.Versioning;
using Android.Graphics;
using Java.Nio;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

sealed partial class GrayscaleCameraEffect
{
	[SupportedOSPlatform("android31.0")]
	protected override RenderEffect? CreatePreviewEffect()
	{
		var intensity = Intensity;
		if (intensity is 0)
		{
			return null;
		}

		using var filter = CreateNativeColorFilter(intensity);
		return RenderEffect.CreateColorFilterEffect(filter);
	}

	static ColorMatrixColorFilter CreateNativeColorFilter(float intensity)
	{
		using var matrix = new ColorMatrix(CreateColorMatrix(intensity));
		return new ColorMatrixColorFilter(matrix);
	}

	[SupportedOSPlatform("android28.0")]
	static Stream RenderPhoto(Stream photo, float intensity)
	{
		using var encoded = new MemoryStream();
		photo.CopyTo(encoded);
		using var bytes = ByteBuffer.Wrap(encoded.ToArray());
		using var source = ImageDecoder.CreateSource(bytes);
		using var decoder = new SoftwareBitmapDecoder();
		using var bitmap = ImageDecoder.DecodeBitmap(source, decoder)
			?? throw new CameraException("Unable to decode the captured photo.");
		using var result = Bitmap.CreateBitmap(bitmap.Width, bitmap.Height, Bitmap.Config.Argb8888!)
			?? throw new CameraException("Unable to allocate a filtered photo.");
		using var canvas = new Canvas(result);
		using var filter = CreateNativeColorFilter(intensity);
		using var paint = new global::Android.Graphics.Paint();
		paint.SetColorFilter(filter);
		canvas.DrawBitmap(bitmap, 0, 0, paint);

		var output = new MemoryStream();
		try
		{
			if (!result.Compress(Bitmap.CompressFormat.Jpeg!, 95, output))
			{
				throw new CameraException("Unable to encode a filtered photo.");
			}

			output.Position = 0;
			return output;
		}
		catch
		{
			output.Dispose();
			throw;
		}
	}

	[SupportedOSPlatform("android28.0")]
	sealed class SoftwareBitmapDecoder : Java.Lang.Object, ImageDecoder.IOnHeaderDecodedListener
	{
		public void OnHeaderDecoded(ImageDecoder decoder, ImageDecoder.ImageInfo info, ImageDecoder.Source source) =>
			decoder.Allocator = ImageDecoderAllocator.Software;
	}
}
#endif
