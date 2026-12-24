namespace CommunityToolkit.Maui.Core;

/// <summary>
/// The base class of what you assign to <see cref="Views.CameraView.Scenario"/> to process the camera's live preview,
/// for example to scan barcodes. Derive from <see cref="FrameAnalysisCameraScenario"/> or <see cref="PlatformCameraScenario"/>, not from this class.
/// </summary>
/// <remarks>
/// <para>Pick the kind that fits:</para>
/// <list type="bullet">
/// <item><description><see cref="FrameAnalysisCameraScenario"/>: analyze preview frames in shared .NET code (barcodes, brightness, machine learning). Start here.</description></item>
/// <item><description><see cref="PlatformCameraScenario"/>: plug in a native pipeline, such as an ML Kit analyzer on Android or an <c>AVCaptureMetadataOutput</c> on iOS.</description></item>
/// </list>
/// <para>To change still photos, use <see cref="CameraPhotoEffect"/> with <see cref="Views.CameraView.PhotoEffect"/> instead.
/// To change what the viewfinder shows, use <see cref="CameraPreviewEffect"/> with <see cref="Views.CameraView.PreviewEffect"/>; it runs next to the scenario.</para>
/// <para>Lifetime: the view attaches the scenario to the camera each time a preview session starts and detaches it when the session ends.
/// One instance has many sessions: the preview stops and starts again, the app switches cameras, on Android the session also restarts
/// when the capture resolution or extension mode changes and when a video recording starts or stops, and on iOS 15 it restarts when a recording
/// that paused frame analysis stops.
/// <see cref="OnAttached"/> and <see cref="OnDetached"/> run in pairs on the main thread, so set up per-session resources in the first and release them in the second.
/// (A <see cref="PlatformCameraScenario"/> can also get an <see cref="OnDetached"/> call without <see cref="OnAttached"/>; see <see cref="OnDetached"/>.)
/// The toolkit never disposes a scenario. If yours owns resources that outlive one session, release them yourself, for example by implementing <see cref="IDisposable"/>.</para>
/// <para>Use one instance per <see cref="Views.CameraView"/> that runs at the same time. Another view can reuse an instance once the earlier view has stopped its preview or left the page; when a new page replaces the old one before the old one is gone, give each page its own instance.
/// If a second running view uses an instance that another view still has attached, the second view raises <see cref="Views.CameraView.ErrorOccurred"/> with a <see cref="CameraScenarioException"/> and runs its preview without the scenario. The first view isn't affected.</para>
/// <para>A scenario inherits the <see cref="BindableObject.BindingContext"/> of its view, so its bindable properties can bind to the page's view model.</para>
/// <para>If the scenario can't be attached, or one of its methods throws, the preview keeps running and the view raises
/// <see cref="Views.CameraView.ErrorOccurred"/> with a <see cref="CameraScenarioException"/>.</para>
/// </remarks>
public abstract class CameraScenario : BindableObject
{
	// Main thread only (the attach and detach paths), so a plain field is enough
	bool isInSession;

	// Interlocked, because two views on different threads can race to claim the same instance
	object? owner;

	private protected CameraScenario()
	{
	}

	/// <summary>
	/// Called on the main thread when a preview session starts using this scenario. Override it to set up what the session needs, such as a model, a buffer or a native delegate.
	/// </summary>
	/// <remarks>
	/// <para>It runs after the camera's native pipeline for this scenario is ready. For a <see cref="PlatformCameraScenario"/>, the object your create method returned
	/// is already bound to the camera or added to the capture session. For a <see cref="FrameAnalysisCameraScenario"/>,
	/// <see cref="FrameAnalysisCameraScenario.AnalyzeFrame"/> is not called before this method returns.</para>
	/// <para>Every call is followed by exactly one call to <see cref="OnDetached"/>, also when this method throws. If it throws, the session continues without the scenario.</para>
	/// <para>The preview start waits for this method, so keep it short. The base implementation does nothing.</para>
	/// </remarks>
	protected virtual void OnAttached()
	{
	}

	/// <summary>
	/// Called on the main thread when a preview session stops using this scenario. Override it to release what <see cref="OnAttached"/> set up.
	/// </summary>
	/// <remarks>
	/// <para>It runs after the toolkit has removed the scenario's native pipeline from the camera: when the preview stops, when the camera switches,
	/// when the view's handler disconnects, and in the other cases listed on <see cref="CameraScenario"/>. The same instance can be attached again later.</para>
	/// <para>For a <see cref="FrameAnalysisCameraScenario"/>, no <see cref="FrameAnalysisCameraScenario.AnalyzeFrame"/> call runs during or after this method,
	/// until the next <see cref="OnAttached"/>. The toolkit waits up to 1 second for a running call to return; if it is still running
	/// (for example because it waits for the main thread), this method runs anyway.</para>
	/// <para>For a <see cref="PlatformCameraScenario"/> on Android, iOS and Mac Catalyst, it also runs once when your create method
	/// (<c>CreateUseCase</c> or <c>CreateCaptureOutput</c>) returned but the toolkit couldn't use the result, for example because CameraX couldn't bind it.
	/// <see cref="OnAttached"/> didn't run in that case, so release only what exists.</para>
	/// <para>For a <see cref="PlatformCameraScenario"/>, callbacks you registered on a native executor or dispatch queue can still run after this method.
	/// Release what they use on that executor or queue.</para>
	/// <para>The base implementation does nothing.</para>
	/// </remarks>
	protected virtual void OnDetached()
	{
	}

	// Taken right before the platform create method, so a second view is rejected before any scenario hook runs
	internal void ClaimFor(object newOwner)
	{
		var currentOwner = Interlocked.CompareExchange(ref owner, newOwner, null);
		if (currentOwner is not null && !ReferenceEquals(currentOwner, newOwner))
		{
			throw new CameraException("This CameraScenario is already attached to another CameraView. Use one instance per CameraView.");
		}
	}

	// Only the owner releases, so the rejected view's cleanup can't free the first view's claim
	internal void ReleaseClaim(object releasingOwner) => Interlocked.CompareExchange(ref owner, null, releasingOwner);

	// Android and Apple managers call this right after the create method returned, so OnDetached runs even when the result couldn't be bound or added
	internal void BeginSession() => isInSession = true;

	// Set before the call so that a throwing OnAttached still gets its OnDetached
	internal virtual void AttachToSession()
	{
		isInSession = true;
		OnAttached();
	}

	internal virtual void DetachFromSession()
	{
		if (!isInSession)
		{
			return;
		}

		isInSession = false;
		OnDetached();
	}
}