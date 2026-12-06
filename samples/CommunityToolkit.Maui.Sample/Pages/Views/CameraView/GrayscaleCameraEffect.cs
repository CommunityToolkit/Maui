using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

sealed partial class GrayscaleCameraEffect : LiveCameraEffectScenario
{
	float intensity;

	public float Intensity
	{
		get => Volatile.Read(ref intensity);
		set
		{
			Volatile.Write(ref intensity, value);
			InvalidatePreviewEffect();
		}
	}

	public override Stream ApplyPhotoEffect(Stream photo) => ApplyPhotoEffect(photo, Intensity);

	protected override Func<Stream, Stream> CreatePhotoEffect()
	{
		var captureIntensity = Intensity;
		return photo => ApplyPhotoEffect(photo, captureIntensity);
	}

	static float[] CreateColorMatrix(float intensity)
	{
		var identity = 1f - intensity;
		var red = 0.2126f * intensity;
		var green = 0.7152f * intensity;
		var blue = 0.0722f * intensity;

		return [
			identity + red, green, blue, 0, 0,
			red, identity + green, blue, 0, 0,
			red, green, identity + blue, 0, 0,
			0, 0, 0, 1, 0
		];
	}

	static Stream ApplyPhotoEffect(Stream photo, float intensity)
	{
		if (intensity is 0)
		{
			return photo;
		}

#if IOS || MACCATALYST
		return RenderPhoto(photo, intensity);
#else
#if ANDROID
		if (OperatingSystem.IsAndroidVersionAtLeast(28))
		{
			return RenderPhoto(photo, intensity);
		}
#endif
		throw new PlatformNotSupportedException("Grayscale photo processing is unavailable on this platform.");
#endif
	}
}
