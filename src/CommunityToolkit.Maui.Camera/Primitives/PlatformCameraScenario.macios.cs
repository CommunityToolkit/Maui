using AVFoundation;

namespace CommunityToolkit.Maui.Core;

public abstract partial class PlatformCameraScenario : CameraScenario
{
	/// <summary>
	/// Gets the output to add to the capture session before calling the attachment hook.
	/// </summary>
	public abstract AVCaptureOutput Output { get; }
}
