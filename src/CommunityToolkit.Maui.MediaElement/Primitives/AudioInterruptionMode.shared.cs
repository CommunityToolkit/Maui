namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Defines how the <see cref="IMediaElement"/> interacts with audio from other applications.
/// </summary>
/// <remarks>
/// On iOS and Mac Catalyst, this controls the category and options of the <c>AVAudioSession</c>. The app has only one, so the last
/// <see cref="IMediaElement"/> to apply its mode wins when several coexist. While it lets other apps' audio play, iOS may not show the media's
/// controls on the lock screen and in Control Center.
/// On Android, this controls ExoPlayer's audio focus handling. A mode that requests the audio focus also pauses the media when another app or
/// another <see cref="IMediaElement"/> takes the focus.
/// On Android, iOS and Mac Catalyst, every mode except <see cref="Default"/> also pauses media that can be heard (not muted, <c>Volume</c> above
/// 0) when the user unplugs or disconnects their headphones. On Windows, that media keeps playing.
/// On Windows and Mac Catalyst, <c>MediaElement</c> doesn't stop other apps' audio: it keeps playing in every mode.
/// </remarks>
public enum AudioInterruptionMode
{
	/// <summary>
	/// Each platform's behavior from before this setting existed: exclusive audio on iOS, and audio that mixes with other apps' audio on Android,
	/// Mac Catalyst and Windows. Choose <see cref="DoNotMix"/> for exclusive audio on Android too.
	/// </summary>
	Default = 0,

	/// <summary>
	/// Exclusive audio: pauses audio from other applications. On Windows and Mac Catalyst, <c>MediaElement</c> doesn't stop their audio, so it keeps playing.
	/// </summary>
	DoNotMix = 1,

	/// <summary>Allows concurrent audio from other applications.</summary>
	MixWithOthers = 2,

	/// <summary>
	/// While the media is muted or at volume 0, other applications' audio keeps playing, and on iOS and Mac Catalyst Silent mode and the screen
	/// lock silence this app's audio. While it is audible, this behaves like <see cref="DoNotMix"/>, including from the start with the default
	/// <c>Volume</c> and <c>ShouldMute</c>. Muting again doesn't resume audio that other apps paused.
	/// </summary>
	InterruptWhenAudible = 3,
}
