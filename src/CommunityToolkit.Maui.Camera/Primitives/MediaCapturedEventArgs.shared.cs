namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Event args containing all contextual information related to media capture event.
/// </summary>
public class MediaCapturedEventArgs : EventArgs
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MediaCapturedEventArgs"/> class.
	/// </summary>
	/// <param name="stream">The <see cref="Stream"/> pointing to the newly captured media.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is <see langword="null"/>.</exception>
	public MediaCapturedEventArgs(Stream stream)
	{
		ArgumentNullException.ThrowIfNull(stream);

		Media = stream;
	}

	/// <summary>
	/// Gets the <see cref="Stream"/> pointing to the newly captured media.
	/// </summary>
	/// <remarks>
	/// Leave it open and copy what you need. Disposing it makes an awaited <c>CaptureImage</c> throw a <see cref="CameraException"/> and raises <c>MediaCaptureFailed</c>.
	/// </remarks>
	public Stream Media { get; }
}