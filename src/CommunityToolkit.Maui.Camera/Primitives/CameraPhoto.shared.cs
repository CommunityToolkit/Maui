namespace CommunityToolkit.Maui.Core;

/// <summary>
/// A still photo that the camera captured, as encoded image file bytes, passed to <see cref="CameraPhotoEffect.ApplyPhotoEffect"/>.
/// </summary>
public sealed class CameraPhoto
{
	/// <summary>Creates a photo, for example to unit-test a <see cref="CameraPhotoEffect"/>.</summary>
	/// <param name="stream">A readable stream with the encoded image, positioned at its start.</param>
	/// <param name="contentType">The MIME type of the image, such as <c>image/jpeg</c>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="contentType"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="stream"/> can't be read, or <paramref name="contentType"/> is empty or white space.</exception>
	public CameraPhoto(Stream stream, string contentType)
	{
		ArgumentNullException.ThrowIfNull(stream);
		ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

		if (!stream.CanRead)
		{
			throw new ArgumentException("The stream must be readable.", nameof(stream));
		}

		Stream = stream;
		ContentType = contentType;
	}

	/// <summary>Gets the encoded image, positioned at its start. The toolkit owns it: read it, but don't dispose it.</summary>
	public Stream Stream { get; }

	/// <summary>
	/// Gets the MIME type of <see cref="Stream"/>. The toolkit captures JPEG (<c>image/jpeg</c>) on every platform today;
	/// check this value if your effect handles only some formats.
	/// </summary>
	public string ContentType { get; }
}
