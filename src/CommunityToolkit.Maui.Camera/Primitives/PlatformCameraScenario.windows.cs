using Windows.Media.Capture;

namespace CommunityToolkit.Maui.Core;

/// <summary>Windows implementation of <see cref="PlatformCameraScenario"/>.</summary>
public abstract partial class PlatformCameraScenario : CameraScenario
{
	/// <summary>Attaches the scenario to a camera session.</summary>
	/// <param name="mediaCapture">The session's media capture.</param>
	/// <param name="token">Cancels attachment when the session stops.</param>
	/// <returns>A session-specific registration that the toolkit disposes when the session stops, or null.</returns>
	public virtual Task<IDisposable?> OnAttached(MediaCapture mediaCapture, CancellationToken token = default) =>
		Task.FromResult<IDisposable?>(null);
}
