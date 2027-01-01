namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Defines how the <see cref="IMediaElement"/> interacts with audio from other applications.
/// </summary>
/// <remarks>
/// On iOS and Mac Catalyst, this controls the category and options of the <c>AVAudioSession</c>. The app has only one, so the last
/// <see cref="IMediaElement"/> to apply its mode wins when several coexist. While it lets other apps' audio play, iOS may not show the media's
/// controls on the lock screen and in Control Center.
/// On Android, this controls ExoPlayer's audio focus handling. A mode that requests the audio focus also pauses the media when another app or
/// another <see cref="IMediaElement"/> takes the focus, or the user unplugs their headphones.
/// Windows and Mac Catalyst have no exclusive audio: other apps' audio keeps playing in every mode.
/// </remarks>
public enum AudioInterruptionMode
{
	/// <summary>
	/// Each platform's behavior from before this setting existed: exclusive audio on iOS, and audio that mixes with other apps' audio on Android,
	/// Mac Catalyst and Windows. Choose <see cref="DoNotMix"/> for exclusive audio on Android too.
	/// </summary>
	Default = 0,

	/// <summary>
	/// Exclusive audio: pauses audio from other applications. On Windows and Mac Catalyst, which have no exclusive audio, their audio keeps playing.
	/// </summary>
	DoNotMix = 1,

	/// <summary>Allows concurrent audio from other applications.</summary>
	MixWithOthers = 2,

	/// <summary>
	/// Other applications reduce their audio volume while the media plays, which is meant for short clips: their audio comes back up once the media
	/// pauses, stops or ends. On iOS and Mac Catalyst they stay ducked while another <see cref="IMediaElement"/> of the app still uses the audio
	/// session. On Windows they are ducked by as much as the user chose in the Communications tab of the Windows sound settings, but not on a
	/// Bluetooth device, which would lose its stereo sound. On Android this behaves like <see cref="DoNotMix"/>, because ExoPlayer only requests full
	/// audio focus.
	/// </summary>
	DuckOthers = 3,

	/// <summary>
	/// Never interrupts audio from other applications. On iOS and Mac Catalyst this uses the Ambient category, which the Ring/Silent switch and
	/// the screen lock silence. On Android and Windows this behaves like <see cref="MixWithOthers"/>.
	/// </summary>
	NonInterrupting = 4,

	/// <summary>
	/// Behaves like <see cref="NonInterrupting"/> while the media is muted or at volume 0, and like <see cref="DoNotMix"/> while it is audible,
	/// including from the start with the default <c>Volume</c> and <c>ShouldMute</c>. Muting again doesn't resume audio that other apps paused.
	/// </summary>
	InterruptWhenAudible = 5,
}
