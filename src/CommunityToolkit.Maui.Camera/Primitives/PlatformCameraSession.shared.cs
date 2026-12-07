namespace CommunityToolkit.Maui.Core;

/// <summary>
/// What the toolkit gives a <see cref="PlatformCameraScenario"/> for one preview session: the camera in use and, per platform, the native objects your pipeline needs.
/// </summary>
/// <remarks>
/// The toolkit creates a new instance for each session and passes it to the scenario's create method on the main thread.
/// Its values are valid until <see cref="CameraScenario.OnDetached"/>; don't use them afterwards.
/// </remarks>
public sealed partial class PlatformCameraSession
{
	/// <summary>
	/// Gets the camera this session uses, for example to check with <see cref="CameraInfo.Position"/> whether it faces the user.
	/// </summary>
	public CameraInfo Camera { get; }
}
