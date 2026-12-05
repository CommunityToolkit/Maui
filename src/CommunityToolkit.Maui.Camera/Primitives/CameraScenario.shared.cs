namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Base class for camera analysis, effects, and platform-specific processing.
/// </summary>
public abstract class CameraScenario : BindableObject, IDisposable
{
	private protected CameraScenario()
	{
	}
	
	/// <summary>
	/// Called before a session starts delivering camera frames to the scenario.
	/// </summary>
	public virtual void OnAttached()
	{
	}
	
	/// <summary>
	/// Called when the scenario is removed from a camera session or when attachment fails.
	/// </summary>
	/// <remarks>A frame callback that is already running can finish after this method is called.</remarks>
	public virtual void OnDetached()
	{
	}

	/// <summary>
	/// Disposes the scenario.
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Disposes the scenario.
	/// </summary>
	/// <param name="disposing">Whether the scenario is being disposed.</param>
	protected virtual void Dispose(bool disposing)
	{
	}
}
