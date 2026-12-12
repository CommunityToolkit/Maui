using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

// Immutable on purpose: the view reads PhotoEffect when a capture starts, so a new instance keeps each photo matched to the preview at the shutter
sealed partial class GrayscalePhotoEffect : CameraPhotoEffect
{
	public float Intensity { get; init; }

	public override ValueTask<Stream> ApplyPhotoEffect(CameraPhoto photo, CancellationToken token = default)
	{
		if (Intensity is 0)
		{
			return ValueTask.FromResult(photo.Stream);
		}

#if IOS || MACCATALYST
		return ValueTask.FromResult(GrayscaleColorFilter.RenderPhoto(photo.Stream, Intensity));
#else
#if ANDROID
		if (OperatingSystem.IsAndroidVersionAtLeast(28))
		{
			return ValueTask.FromResult(GrayscaleColorFilter.RenderPhoto(photo.Stream, Intensity));
		}
#endif
		throw new PlatformNotSupportedException("Grayscale photo processing is unavailable on this platform.");
#endif
	}
}