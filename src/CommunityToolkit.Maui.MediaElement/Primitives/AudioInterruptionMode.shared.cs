namespace CommunityToolkit.Maui.Core;

/// <summary>
/// Defines whether a <see cref="IMediaElement"/> stops the audio of other apps, such as the user's music, or plays together with it.
/// </summary>
/// <remarks>
/// <para>
/// Media is audible while it is unmuted and its <see cref="IMediaElement.Volume"/> is above 0. Otherwise it is silent. Media without a sound track
/// counts as audible too, so mute it.
/// </para>
/// <para>When a mode applies, and what else it does:</para>
/// <list type="bullet">
/// <item><description>
/// iOS: <see cref="DoNotMix"/> and an audible <see cref="InterruptWhenAudible"/> stop other apps' audio when their media starts to play, not when the
/// <c>MediaElement</c> is created. While media plays, a change of the mode, <see cref="IMediaElement.ShouldMute"/> or <see cref="IMediaElement.Volume"/>
/// applies at once. While it is paused, such a change doesn't stop other apps' audio until the media plays. iOS may show media controls on the lock screen
/// and in Control Center (Now Playing) only for media that stops other apps' audio. Media that lets it play can also hide the controls of media that was
/// paused before, as soon as its <c>MediaElement</c> is created. This lasts until media that stops other apps' audio plays.
/// </description></item>
/// <item><description>
/// Mac Catalyst: <c>MediaElement</c> sets up the audio in the same way as on iOS. Whether that stops other apps' audio is up to macOS.
/// </description></item>
/// <item><description>
/// Android: <see cref="DoNotMix"/> takes Android's audio focus when its media starts to play, <see cref="InterruptWhenAudible"/> once its media plays and is
/// audible. Android then tells the app that had the focus to stop. That app doesn't resume by itself when the media ends. The media pauses when
/// another app or another <c>MediaElement</c> takes the focus for good. During a short interruption, such as a phone call,
/// <see cref="IMediaElement.CurrentState"/> is <see cref="MediaElementState.Paused"/>, then <see cref="MediaElementState.Playing"/> again. The other modes
/// don't take the focus.
/// </description></item>
/// <item><description>
/// Windows: <see cref="DoNotMix"/> asks other apps to pause each time its media starts to play, <see cref="InterruptWhenAudible"/> once its media plays and
/// is audible. This reaches only apps that Windows shows media controls for, such as web browsers. Other apps, such as most games, keep playing. The
/// paused apps don't resume by themselves. When another app starts to play later, both play.
/// </description></item>
/// </list>
/// <para>
/// On iOS and Mac Catalyst, all <c>MediaElement</c>s of an app share one audio session. When several play, the strongest mode applies to all of them:
/// <see cref="DoNotMix"/> and an audible <see cref="InterruptWhenAudible"/> win over <see cref="MixWithOthers"/>, which wins over a silent
/// <see cref="InterruptWhenAudible"/>. When one pauses, ends or is closed, the strongest mode of those that still play applies.
/// A category that the app itself sets on that session after the <c>MediaElement</c> was created, for example to record audio, stays in place when the media
/// plays. It then decides whether other apps' audio stops. Changing the mode replaces it, at the latest when the media plays again. Only a change between
/// <see cref="DoNotMix"/> and an audible <see cref="InterruptWhenAudible"/> leaves it in place, because both use the same category.
/// </para>
/// <para>
/// On iOS and Mac Catalyst, the apps that were stopped are told that they can resume once the handler of every <c>MediaElement</c> that has played is
/// disconnected, for example because its page was closed. Pausing or muting the media, or calling <c>MediaElement.Dispose()</c>, doesn't do that.
/// </para>
/// <para>
/// In every mode, audible media that plays is paused when the system reports that the headphones, or another device that played the sound, were unplugged or
/// disconnected. It stays paused until it is played again. <c>MediaElement</c> doesn't pause silent media then, but on iOS and Mac Catalyst the system's
/// player may.
/// </para>
/// <para>
/// When other headphones take over from the disconnected ones, the media pauses on iOS and Mac Catalyst and keeps playing on Windows. Android reports no disconnect
/// while another kind of external output, such as a Bluetooth headset, a USB device or an HDMI display, is still connected: the media then keeps playing.
/// </para>
/// <para>
/// Windows doesn't report headphones in a jack that it doesn't list as a device of its own: the media then keeps playing. When the removed device was the
/// only audio output, playback fails instead: <c>MediaElement.MediaFailed</c> is raised. The media can play on by itself once an output is connected again,
/// while <see cref="IMediaElement.CurrentState"/> is still <see cref="MediaElementState.Failed"/>.
/// </para>
/// </remarks>
public enum AudioInterruptionMode
{
	/// <summary>
	/// Plays the media together with other apps' audio, such as the user's music, which keeps playing. This is the default.
	/// </summary>
	/// <remarks>
	/// <para>
	/// On iOS, the lock screen and Control Center may then not show the media's title, artwork and controls (Now Playing): Apple leaves out apps whose audio
	/// mixes with other apps' audio. Choose <see cref="DoNotMix"/> for media that needs them.
	/// </para>
	/// <para>
	/// On iOS, another <c>MediaElement</c> of the app can still stop other apps' audio, for example one in <see cref="DoNotMix"/> mode that plays.
	/// </para>
	/// </remarks>
	MixWithOthers = 0,

	/// <summary>
	/// Stops other apps' audio on iOS and Android when the media starts to play, even if it is muted. On Windows, it pauses the apps that Windows shows media
	/// controls for.
	/// </summary>
	/// <remarks>
	/// Choose it for music, podcasts and films that need media controls on the iOS lock screen. On Android and Windows, the other apps don't resume by
	/// themselves when the media ends.
	/// </remarks>
	DoNotMix = 1,

	/// <summary>
	/// Lets other apps' audio play while this media is muted or its volume is 0. On iOS and Android, other apps' audio stops as soon as the media plays
	/// while it is unmuted and its volume is above 0. On Windows, it then pauses the apps that Windows shows media controls for.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A <c>MediaElement</c> is unmuted at full volume by default: mute it before it plays to leave the user's music alone. Muting it again doesn't make other
	/// apps resume.
	/// </para>
	/// <para>
	/// On iOS and Mac Catalyst, silent media can put the audio session of the whole app in Apple's Ambient category. On iOS, Silent mode and locking
	/// the screen then silence all of the app's audio, not only this media. For background playback and picture-in-picture, prefer another mode: Apple
	/// describes both for its Playback category, which the other modes use.
	/// </para>
	/// </remarks>
	InterruptWhenAudible = 2,
}
