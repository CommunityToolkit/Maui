namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Represents where the media element's video is shown: in its place on the page, full screen, or in picture-in-picture.
/// </summary>
/// <remarks>
/// Compare with <see cref="FullScreen"/> and <see cref="PictureInPicture"/>, and not with <see cref="Default"/>: another value can be added later.
/// </remarks>
public enum MediaElementScreenState
{
	/// <summary>
	/// The video is shown in its place on the page. It is also the value while the media element has no handler.
	/// </summary>
	Default = 0,

	/// <summary>
	/// The platform's player shows the video full screen, over the rest of the app.
	/// </summary>
	FullScreen = 1,

	/// <summary>
	/// The video plays in picture-in-picture: in the system's small floating window on Android, iOS and Mac Catalyst, or on Windows in the
	/// app's own window, shrunk to a small always-on-top window that shows only the video.
	/// </summary>
	PictureInPicture = 2,
}
