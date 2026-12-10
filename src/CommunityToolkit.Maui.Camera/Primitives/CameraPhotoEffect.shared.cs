namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Changes each still photo that a <see cref="Views.CameraView"/> captures before the app receives it, for example to resize it,
/// add a watermark or apply a filter. Assign an instance to <see cref="Views.CameraView.PhotoEffect"/> and override <see cref="ApplyPhotoEffect"/>.
/// </summary>
/// <remarks>
/// <para>It applies to photos only (<see cref="Views.CameraView.CaptureImage(CancellationToken)"/>, <see cref="Views.CameraView.CaptureImageCommand"/> and
/// <see cref="Views.CameraView.MediaCaptured"/>), not to the preview (see <see cref="CameraPreviewEffect"/>) or to video recordings.</para>
/// <para>It works next to <see cref="Views.CameraView.Scenario"/>, so a view can scan barcodes and apply a photo effect at the same time.</para>
/// <para>An effect inherits the view's <see cref="BindableObject.BindingContext"/>, so its bindable properties, such as a watermark text,
/// can bind to the page's view model. The toolkit never disposes an effect.</para>
/// </remarks>
public abstract class CameraPhotoEffect : BindableObject
{
	/// <summary>
	/// Applies the effect to one captured photo and returns the photo that the app receives.
	/// </summary>
	/// <param name="photo">The captured photo: an encoded image file (JPEG today; see <see cref="CameraPhoto.ContentType"/>) in
	/// <see cref="CameraPhoto.Stream"/>, positioned at its start. It is borrowed: read it before the returned task completes, and don't dispose it.</param>
	/// <param name="token">Canceled when the app cancels the capture or the camera handler disconnects. Pass it to the asynchronous calls you make; a canceled capture delivers no photo.</param>
	/// <returns>A readable stream with the encoded result, or <see cref="CameraPhoto.Stream"/> itself to deliver the photo unchanged.
	/// The toolkit moves a seekable result to its start and delivers it to the app, which owns it from then on.
	/// When you return a new stream, the toolkit disposes the input.</returns>
	/// <remarks>
	/// <para>The toolkit calls it on a background thread once per capture, after the camera answered and before <see cref="Views.CameraView.MediaCaptured"/>
	/// is raised and <see cref="Views.CameraView.CaptureImage(CancellationToken)"/> completes. Calls from the same view never overlap: the next capture's effect waits
	/// until this one returns, even after its capture was canceled. Calls from different views that share one instance can overlap.</para>
	/// <para>If it throws, the capture fails: the view raises <see cref="Views.CameraView.MediaCaptureFailed"/> with the exception's message,
	/// and <see cref="Views.CameraView.CaptureImage(CancellationToken)"/> throws a <see cref="CameraException"/> whose <see cref="Exception.InnerException"/> is your exception.
	/// The same happens when you return <see langword="null"/>. When the capture's token is canceled and your effect throws an <see cref="OperationCanceledException"/>,
	/// the capture ends as canceled instead: <see cref="Views.CameraView.CaptureImage(CancellationToken)"/> throws <see cref="OperationCanceledException"/> and no event is raised.</para>
	/// <para>A photo can store its orientation in metadata (EXIF) instead of rotating its pixels. If your effect decodes and re-encodes the image,
	/// apply or copy that orientation, or the result can look sideways.</para>
	/// <para>A synchronous effect can return <c>ValueTask.FromResult(result)</c>. The method is public so that unit tests can call it with a
	/// <see cref="CameraPhoto"/> they create.</para>
	/// </remarks>
	public abstract ValueTask<Stream> ApplyPhotoEffect(CameraPhoto photo, CancellationToken token = default);
}