namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Changes what the camera's live preview (the viewfinder) shows, for example a grayscale or color filter.
/// Assign an instance to <see cref="Views.CameraView.PreviewEffect"/> and override the preview method of each platform you target.
/// </summary>
/// <remarks>
/// <para>Android 12 (API 31) and later: override <c>CreateRenderEffect</c> to return a <c>RenderEffect</c>.
/// iOS and Mac Catalyst: override <c>ApplyPreviewEffect</c> to transform each frame as a Core Image <c>CIImage</c>. Windows doesn't support preview effects.</para>
/// <para>To avoid platform-compatibility warnings (CA1416), on Android put <c>[SupportedOSPlatform("android31.0")]</c> on the Android part of your subclass
/// (or under <c>#if ANDROID</c>), so iOS callers aren't flagged, and create it only after <c>OperatingSystem.IsAndroidVersionAtLeast(31)</c>.
/// On Windows, mark it <c>[UnsupportedOSPlatform("windows")]</c> and create it under <c>#if !WINDOWS</c>, or leave it out of the Windows build.</para>
/// <para>It changes only what the viewfinder shows. Photos, videos and the frames that <see cref="Views.CameraView.Scenario"/> analyzes stay unchanged.
/// To give photos the same look, also set <see cref="Views.CameraView.PhotoEffect"/>.</para>
/// <para>It runs next to a <see cref="Views.CameraView.Scenario"/>, so a view can scan barcodes while it shows a filtered preview.
/// One exception: on iOS 15, it can't run next to a <see cref="PlatformCameraScenario"/> whose output is an <c>AVCaptureVideoDataOutput</c>.</para>
/// <para>When a setting that the effect uses changes, call <see cref="InvalidatePreviewEffect"/>. You can call it from any thread.</para>
/// <para>If the effect can't run here or one of its methods throws, the preview keeps running without it and
/// <see cref="Views.CameraView.ErrorOccurred"/> reports a <see cref="CameraPreviewEffectException"/>.</para>
/// <para>An effect inherits the view's <see cref="BindableObject.BindingContext"/>, so its bindable properties can bind to the page's view model.
/// The toolkit never disposes an effect.</para>
/// </remarks>
public abstract partial class CameraPreviewEffect : BindableObject
{
	// One update serves every call made before it runs: a slider bound on a background thread can invalidate many times per frame
	int isInvalidationQueued;

	// Subscribed and raised on the main thread only
	internal event Action? PreviewEffectInvalidated;

	/// <summary>
	/// Tells the viewfinder that a setting this effect uses has changed, so that it shows the new look.
	/// </summary>
	/// <remarks>
	/// <para>You can call it from any thread. On Android, the toolkit then calls <c>CreateRenderEffect</c> again on the main thread:
	/// before this method returns when you call it on the main thread, and soon after when you call it on another thread.
	/// Calls made before that update runs share one update.</para>
	/// <para>On iOS and Mac Catalyst, <c>ApplyPreviewEffect</c> already runs for every frame, so a new setting shows with the next frame.
	/// This call matters there only after <c>ApplyPreviewEffect</c> threw: it makes the toolkit call it again.</para>
	/// <para>It does nothing while no viewfinder shows this effect.</para>
	/// </remarks>
	protected void InvalidatePreviewEffect()
	{
		if (PreviewEffectInvalidated is null)
		{
			return;
		}

		if (!Dispatcher.IsDispatchRequired)
		{
			PreviewEffectInvalidated?.Invoke();
			return;
		}

		if (Interlocked.Exchange(ref isInvalidationQueued, 1) is 0)
		{
			Dispatcher.Dispatch(RaiseQueuedInvalidation);
		}
	}

	void RaiseQueuedInvalidation()
	{
		// Cleared before the raise, so a setting changed during the update queues another one
		Volatile.Write(ref isInvalidationQueued, 0);
		PreviewEffectInvalidated?.Invoke();
	}
}