namespace CommunityToolkit.Maui.Core;

/// <summary>Transforms a still image captured by the camera before the view delivers it.</summary>
/// <remarks>The view selects the scenario when each photo capture starts. Photo effects run per capture
/// without attaching to the native session. This contract applies to still photos.</remarks>
public abstract class CameraEffectScenario : CameraScenario
{
	readonly SemaphoreSlim photoEffectSemaphore = new(1, 1);

	/// <summary>Applies the effect to an encoded camera image.</summary>
	/// <param name="photo">The readable, encoded photo stream at the beginning of the image. The caller owns this stream.</param>
	/// <returns>A readable stream positioned at the beginning of the encoded result. Return <paramref name="photo"/>
	/// to deliver the original image, after rewinding it if needed. Ownership of a replacement stream passes to the caller.</returns>
	/// <remarks>This method runs on a background thread. Use the input stream only for the
	/// duration of the call and leave it open. The view serializes effect callbacks on the same instance.
	/// If a caller cancels a capture while the effect is running, the effect can finish in the background.
	/// An exception fails a capture that is still waiting for the result.</remarks>
	public abstract Stream ApplyPhotoEffect(Stream photo);

	internal async Task<Stream> ApplyPhotoEffectAsync(Stream photo, CancellationToken token)
	{
		await photoEffectSemaphore.WaitAsync(token).ConfigureAwait(false);
		try
		{
			return await Task.Run(() => ApplyPhotoEffect(photo), token).ConfigureAwait(false);
		}
		finally
		{
			photoEffectSemaphore.Release();
		}
	}
}
