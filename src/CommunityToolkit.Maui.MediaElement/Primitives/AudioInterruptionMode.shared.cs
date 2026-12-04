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
	/// Other applications reduce their audio volume while this media plays. On Android this behaves like <see cref="DoNotMix"/>:
	/// ExoPlayer only requests full audio focus for media playback, so other apps pause instead of ducking.
	/// </summary>
	DuckOthers = 3,

	/// <summary>No audio session impact; respects the silent switch on iOS. On iOS/macOS, uses the Ambient audio session category.</summary>
	NonInterrupting = 4,

	/// <summary>
	/// Behaves like <see cref="NonInterrupting"/> while the media is muted or at volume 0, and like <see cref="DoNotMix"/> while it is audible
	/// or after an explicit <c>Play()</c>. With the default <c>Volume</c> of 1 and <c>ShouldMute</c> false it is exclusive from the start,
	/// so set <c>ShouldMute</c> or a <c>Volume</c> of 0 for autoplay that leaves other apps' audio alone.
	/// </summary>
	AdaptiveInterruption = 5,
}