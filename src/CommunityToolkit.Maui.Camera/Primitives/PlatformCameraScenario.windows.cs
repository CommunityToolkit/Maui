using Windows.Media.Capture;

namespace CommunityToolkit.Maui.Core;

public abstract partial class PlatformCameraScenario : CameraScenario
{
	/// <summary>
	/// Gets where Windows keeps camera frames for this scenario. Override it to return <see cref="MediaCaptureMemoryPreference.Cpu"/>
	/// when your processing reads pixels from <c>SoftwareBitmap</c>s.
	/// </summary>
	/// <remarks>
	/// <para><see cref="MediaCaptureMemoryPreference.Auto"/>, the default, lets Windows choose, which is often GPU memory.
	/// A <c>MediaFrameReader</c> then delivers frames without a <c>SoftwareBitmap</c>.
	/// <see cref="MediaCaptureMemoryPreference.Cpu"/> puts each frame in system memory, which costs some preview performance.</para>
	/// <para>The toolkit reads it once per session, on the main thread, before it opens the camera.</para>
	/// </remarks>
	protected virtual MediaCaptureMemoryPreference MemoryPreference => MediaCaptureMemoryPreference.Auto;

	/// <summary>
	/// Starts your processing on the session's <see cref="PlatformCameraSession.MediaCapture"/>, for example by creating and starting a
	/// <c>MediaFrameReader</c>, and returns the object that stops it.
	/// </summary>
	/// <param name="session">What the toolkit provides for this session: the <see cref="PlatformCameraSession.MediaCapture"/> that shows the preview,
	/// and the <see cref="PlatformCameraSession.PreviewFrameSource"/> it reads from.</param>
	/// <param name="token">Canceled when the session stops before this method finishes, for example because the app stopped the preview.
	/// Pass it to every asynchronous call you make.</param>
	/// <returns>An object whose <see cref="IDisposable.Dispose"/> stops your processing (for example, it unsubscribes from <c>FrameArrived</c> and
	/// disposes the reader), or <see langword="null"/> if there is nothing to stop. The toolkit disposes it when the session ends, before
	/// <see cref="CameraScenario.OnDetached"/>, and also when the session stopped while this method was running.
	/// <see cref="CameraScenario.OnAttached"/> and <see cref="CameraScenario.OnDetached"/> don't run for a session that stopped before this method returned.</returns>
	/// <remarks>
	/// <para>Called on the main thread after the camera opened and the preview started, before <see cref="CameraScenario.OnAttached"/>.
	/// The toolkit doesn't call it again until the previous call has finished and its result was disposed.</para>
	/// <para>If it throws, other than for <paramref name="token"/>, the preview continues without the scenario and the view raises
	/// <see cref="Views.CameraView.ErrorOccurred"/>.</para>
	/// <para>The base implementation does nothing and returns <see langword="null"/>.</para>
	/// </remarks>
	protected virtual Task<IDisposable?> AttachToMediaCapture(PlatformCameraSession session, CancellationToken token) =>
		Task.FromResult<IDisposable?>(null);

	internal MediaCaptureMemoryPreference SessionMemoryPreference => MemoryPreference;

	internal Task<IDisposable?> AttachToMediaCaptureForSession(PlatformCameraSession session, CancellationToken token) =>
		AttachToMediaCapture(session, token);
}
