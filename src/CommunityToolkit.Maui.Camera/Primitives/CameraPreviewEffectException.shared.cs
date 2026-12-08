namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Reports that a <see cref="CameraPreviewEffect"/> failed: it can't be shown on this device or viewfinder, or one of its methods threw.
/// <see cref="Views.CameraView.ErrorOccurred"/> delivers it in <see cref="ErrorOccurredEventArgs.Exception"/>.
/// </summary>
/// <remarks>
/// <see cref="Exception.InnerException"/> holds the cause: a <see cref="PlatformNotSupportedException"/> where preview effects can't run
/// (Android 11 or earlier, Windows), a <see cref="CameraException"/> when the camera can't feed the effect, or the exception that the effect's method threw.
/// The preview keeps running without the effect.
/// </remarks>
public sealed class CameraPreviewEffectException : CameraException
{
	/// <summary>Initializes a new instance of the <see cref="CameraPreviewEffectException"/> class. The toolkit creates these;
	/// create one yourself to unit-test an <see cref="Views.CameraView.ErrorOccurred"/> handler.</summary>
	/// <param name="message">What failed.</param>
	/// <param name="previewEffect">The effect that failed.</param>
	/// <param name="innerException">The cause, or <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="previewEffect"/> is <see langword="null"/>.</exception>
	public CameraPreviewEffectException(string message, CameraPreviewEffect previewEffect, Exception? innerException) : base(message, innerException)
	{
		ArgumentNullException.ThrowIfNull(previewEffect);
		PreviewEffect = previewEffect;
	}

	/// <summary>Gets the effect that failed: the instance that was assigned to <see cref="Views.CameraView.PreviewEffect"/>.</summary>
	public CameraPreviewEffect PreviewEffect { get; }
}
