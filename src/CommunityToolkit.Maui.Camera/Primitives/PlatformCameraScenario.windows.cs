using Windows.Media.Capture;

namespace CommunityToolkit.Maui.Core;

public abstract partial class PlatformCameraScenario : CameraScenario
{
	/// <summary>Starts platform processing for the current Windows capture session.</summary>
	/// <param name="mediaCapture">The session's media capture.</param>
	/// <param name="token">Signals cancellation if attachment is canceled or the capture session stops.</param>
	/// <returns>A task that returns a session-specific registration, or <see langword="null"/> if no registration is needed.
	/// The toolkit disposes any returned registration when the session ends or if attachment finishes after cancellation.</returns>
	public virtual Task<IDisposable?> OnAttached(MediaCapture mediaCapture, CancellationToken token = default) =>
		Task.FromResult<IDisposable?>(null);
}
