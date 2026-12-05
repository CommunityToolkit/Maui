namespace CommunityToolkit.Maui.Core;

/// <summary>Specifies the pixel layout of a camera frame.</summary>
public enum CameraFrameFormat
{
	/// <summary>An uninitialized or unknown format.</summary>
	Unknown = 0,

	/// <summary>One luminance byte per pixel. The brightness range depends on the camera.</summary>
	Gray8 = 1,

	/// <summary>Four bytes per pixel in blue, green, red, alpha order.</summary>
	Bgra8888 = 2
}
