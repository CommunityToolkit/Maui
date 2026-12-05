using AndroidX.Camera.Core;
using AndroidX.Camera.Core.ResolutionSelector;
using Java.Util.Concurrent;

namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Android based implementation of <see cref="PlatformCameraScenario"/>.
/// </summary>
public abstract partial class PlatformCameraScenario : CameraScenario
{
	/// <summary>
	/// Called when the scenario is attached to the camera.
	/// </summary>
	/// <param name="executor">The background executor to use for frame analysis.</param>
	/// <param name="resolutionSelector">The camera view's capture resolution selector, if configured.</param>
	public virtual void OnAttached(IExecutorService executor, ResolutionSelector? resolutionSelector) => OnAttached();

	/// <summary>
	/// Gets the <see cref="UseCase"/> for this scenario.
	/// </summary>
	public abstract UseCase UseCase { get; }
}
