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
	/// Called when a preview session prepares an analysis or platform scenario.
	/// </summary>
	/// <remarks>Use this hook to initialize session resources. Photo effects run per capture without attaching to a session.</remarks>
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
	/// Releases resources owned by the scenario.
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Releases resources held by this scenario.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> to release managed resources.</param>
	protected virtual void Dispose(bool disposing)
	{
	}
}
