using AVFoundation;

namespace CommunityToolkit.Maui.Core;

public abstract partial class PlatformCameraScenario
{
	/// <summary>
	/// Creates the AVFoundation output, for example an <c>AVCaptureMetadataOutput</c> for barcodes or an <c>AVCaptureVideoDataOutput</c> for Vision,
	/// that the toolkit adds to the capture session for one preview session.
	/// </summary>
	/// <param name="session">What the toolkit provides for this session, such as <see cref="PlatformCameraSession.Camera"/>.</param>
	/// <returns>A new output. The toolkit adds it to the capture session and removes it when the session ends.
	/// It doesn't dispose it: release it in <see cref="CameraScenario.OnDetached"/>, which runs even when the output couldn't be added.</returns>
	/// <remarks>
	/// <para>Called on the main thread at the start of each preview session, while the capture session is being configured, before
	/// <see cref="CameraScenario.OnAttached"/>. An output that was disposed can't be added again, so return a new one each time.</para>
	/// <para>Set what needs the output to be in a session in <see cref="CameraScenario.OnAttached"/>, for example
	/// <c>AVCaptureMetadataOutput.MetadataObjectTypes</c>, which must be a subset of <c>AvailableMetadataObjectTypes</c>.</para>
	/// <para>If the session can't add the output, the preview continues without the scenario and the view raises <see cref="Views.CameraView.ErrorOccurred"/>.
	/// <see cref="CameraScenario.OnAttached"/> doesn't run then, but <see cref="CameraScenario.OnDetached"/> does.</para>
	/// <para>On iOS 15, an <c>AVCaptureVideoDataOutput</c> is removed while a video recording runs, because iOS 15 can't record and deliver video frames at the same time.
	/// A session that starts during a recording calls this method, then <see cref="CameraScenario.OnDetached"/>, and doesn't add the output.</para>
	/// </remarks>
	protected abstract AVCaptureOutput CreateCaptureOutput(PlatformCameraSession session);

	internal AVCaptureOutput CreateCaptureOutputForSession(PlatformCameraSession session)
	{
		var output = CreateCaptureOutput(session);

		// The session began even when the output is unusable, so OnDetached can release what the create method made
		BeginSession();
		return output ?? throw new CameraException($"{nameof(CreateCaptureOutput)} returned null.");
	}
}
