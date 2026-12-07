namespace CommunityToolkit.Maui.Core;

/// <summary>
/// How far a <see cref="CameraFrame"/> must be rotated clockwise to look upright. Each value is the angle in degrees,
/// so <c>(int)frame.Rotation</c> can be passed to APIs that take degrees, such as ML Kit's <c>InputImage</c> or SkiaSharp's <c>SKCanvas.RotateDegrees</c>.
/// </summary>
/// <remarks>Only quarter turns exist: camera sensors are mounted at quarter turns, and devices report their orientation in quarter turns.
/// A slight tilt of the device is not a frame rotation.</remarks>
public enum CameraFrameRotation
{
	/// <summary>The frame is already upright.</summary>
	None = 0,

	/// <summary>Rotate the frame a quarter turn clockwise. A phone held upright usually needs this for its back camera.</summary>
	Clockwise90Degrees = 90,

	/// <summary>Turn the frame upside down.</summary>
	Clockwise180Degrees = 180,

	/// <summary>Rotate the frame three quarter turns clockwise, which is a quarter turn counterclockwise.</summary>
	Clockwise270Degrees = 270
}
