using AndroidX.Camera.Core;
using AndroidX.Camera.Core.ResolutionSelector;
using Java.Util.Concurrent;

namespace CommunityToolkit.Maui.Core;

public abstract partial class PlatformCameraScenario : CameraScenario
{
	/// <summary>
	/// Prepares the CameraX use case for this session before it is bound to the camera.
	/// </summary>
	/// <param name="executor">The background executor to use for frame analysis.</param>
	/// <param name="resolutionSelector">The capture resolution selector, or <see langword="null"/> when none is configured.</param>
	public virtual void OnAttached(IExecutorService executor, ResolutionSelector? resolutionSelector)
	{
	}

	/// <summary>
	/// Gets the CameraX use case to bind after this scenario is prepared.
	/// </summary>
	public abstract UseCase UseCase { get; }
}
