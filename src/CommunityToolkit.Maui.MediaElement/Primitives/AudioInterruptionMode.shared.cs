namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Defines how the <see cref="IMediaElement"/> interacts with audio from other applications.
/// </summary>
/// <remarks>
/// On iOS/macOS, this controls the <c>AVAudioSession</c> category options.
/// Because <c>AVAudioSession</c> is a shared singleton, the last <see cref="IMediaElement"/>
/// to apply its mode wins when multiple instances coexist.
/// On Android, this controls ExoPlayer's audio focus handling.
/// On Windows, every mode mixes with other applications' audio.
/// </remarks>
public enum AudioInterruptionMode
{
	/// <summary>
	/// Each platform's behavior from before this setting existed: exclusive audio on iOS/macOS, and on Android no audio focus
	/// request, so other apps' audio keeps playing. Choose <see cref="DoNotMix"/> for exclusive audio on every platform.
	/// </summary>
	Default = 0,

	/// <summary>Exclusive audio: pauses audio from other applications.</summary>
	DoNotMix = 1,

	/// <summary>Allows concurrent audio from other applications.</summary>
	MixWithOthers = 2,

	/// <summary>
	/// Other applications reduce their audio volume while the media plays, which is meant for short clips: on iOS/macOS their audio comes back
	/// up once the media pauses, stops or ends. On Android this behaves like <see cref="DoNotMix"/>, because ExoPlayer only requests full audio focus.
	/// </summary>
	DuckOthers = 3,

	/// <summary>No audio session impact. On iOS/macOS this uses the Ambient category, which the Ring/Silent switch and screen lock silence.</summary>
	NonInterrupting = 4,

	/// <summary>
	/// Behaves like <see cref="NonInterrupting"/> while the media is muted or at volume 0, and like <see cref="DoNotMix"/> while it is audible,
	/// including from the start with the default <c>Volume</c> and <c>ShouldMute</c>. Muting again doesn't resume audio that other apps paused.
	/// </summary>
	InterruptWhenAudible = 5,
}