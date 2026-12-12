namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Represents how a media element is shown: in its place on the page, or full screen.
/// </summary>
/// <remarks>
/// To find out whether the media element is full screen, compare with <see cref="FullScreen"/>, and not with <see cref="Default"/>: another value,
/// such as picture-in-picture, can be added later.
/// </remarks>
public enum MediaElementScreenState
{
	/// <summary>
	/// The media element is shown in its place on the page, not full screen. It is also the value while the media element has no handler.
	/// On iOS and Mac Catalyst it is also the value while the video plays in picture-in-picture.
	/// </summary>
	Default = 0,

	/// <summary>
	/// The platform's player shows the media element full screen, over the rest of the app.
	/// </summary>
	FullScreen = 1,
}