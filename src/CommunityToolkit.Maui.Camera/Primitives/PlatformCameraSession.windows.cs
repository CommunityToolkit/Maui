using Windows.Media.Capture;
using Windows.Media.Capture.Frames;

namespace CommunityToolkit.Maui.Core;

public sealed partial class PlatformCameraSession
{
	internal PlatformCameraSession(CameraInfo camera, MediaCapture mediaCapture, MediaFrameSource? previewFrameSource)
	{
		Camera = camera;
		MediaCapture = mediaCapture;
		PreviewFrameSource = previewFrameSource;
	}

	/// <summary>Gets the <c>MediaCapture</c> that shows the preview in this session.</summary>
	/// <remarks>The toolkit owns it and disposes it when the session ends. Don't dispose it or initialize it again.</remarks>
	public MediaCapture MediaCapture { get; }

	/// <summary>
	/// Gets the color video source that the preview shows, or <see langword="null"/> if the camera has none.
	/// Create your <c>MediaFrameReader</c> from it to analyze the same stream the user sees.
	/// </summary>
	public MediaFrameSource? PreviewFrameSource { get; }
}
