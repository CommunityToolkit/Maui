namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Defines how the <see cref="IMediaElement"/> interacts with audio from other applications.
/// </summary>
/// <remarks>
/// On iOS/macOS, this controls the <c>AVAudioSession</c> category options.
/// Because <c>AVAudioSession</c> is a shared singleton, the last <see cref="IMediaElement"/>
/// to apply its mode wins when multiple instances coexist.
/// On Android, this controls ExoPlayer's audio focus handling.
/// On Windows, this property currently has no behavioral effect.
/// </remarks>
public enum AudioInterruptionMode
{
	/// <summary>
	/// Each platform's behavior from before this setting existed: exclusive audio on iOS/macOS, and on Android no audio focus
	/// request, so other apps' audio keeps playing. Choose <see cref="DoNotMix"/> for exclusive audio on every platform.
	/// </summary>
	Default,

	/// <summary>Exclusive audio: pauses audio from other applications.</summary>
	DoNotMix,

	/// <summary>Allows concurrent audio from other applications.</summary>
	MixWithOthers,

	/// <summary>
	/// Other applications reduce their audio volume while this media plays. On Android this behaves like <see cref="DoNotMix"/>:
	/// ExoPlayer only requests full audio focus for media playback, so other apps pause instead of ducking.
	/// </summary>
	DuckOthers,

	/// <summary>No audio session impact; respects the silent switch on iOS. On iOS/macOS, uses the Ambient audio session category.</summary>
	NonInterrupting,

	/// <summary>
	/// Starts non-interrupting (no audio session impact), then automatically promotes to full playback
	/// when the user interacts (volume &gt; 0 and not muted, or explicit <c>Play()</c> call).
	/// Demotes back to non-interrupting when volume reaches 0 or audio is muted.
	/// On iOS/macOS, this dynamically switches between Ambient and Playback audio session categories.
	/// On Android, this dynamically toggles audio focus handling.
	/// </summary>
	AdaptiveInterruption,
}