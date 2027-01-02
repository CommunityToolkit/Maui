using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using Microsoft.Maui;

namespace CommunityToolkit.Maui.Core;

/// <summary>
/// With MediaElement you can play multimedia inside your app.
/// </summary>
public interface IMediaElement : IView, IAsynchronousMediaElementHandler
{
	/// <summary>
	/// Occurs when <see cref="CurrentState"/> changed.
	/// </summary>
	/// <remarks>On Windows it is raised on the UI thread.</remarks>
	event EventHandler<MediaStateChangedEventArgs> StateChanged;

	/// <summary>
	/// Occurs when <see cref="Position"/> changes.
	/// </summary>
	/// <remarks>
	/// Usually raised several times a second while the media plays, and when the position jumps (a seek, <see cref="Stop"/>, a new <see cref="Source"/>).
	/// How often depends on the platform and on <see cref="Speed"/>: use it to show progress, not to measure time.
	/// </remarks>
	event EventHandler<MediaPositionChangedEventArgs> PositionChanged;

	/// <summary>
	/// Occurs when the video enters or leaves full screen or picture-in-picture.
	/// </summary>
	/// <remarks>
	/// It is raised on the UI thread, once <see cref="FullScreenState"/> has the new value, and once per move: from full screen to
	/// picture-in-picture it is raised once, with no <see cref="MediaElementScreenState.Default"/> in between. Moves between the page and
	/// picture-in-picture raise it too: to react only when full screen ends, check that
	/// <see cref="FullScreenStateChangedEventArgs.PreviousState"/> is <see cref="MediaElementScreenState.FullScreen"/>. It is also raised, with
	/// <see cref="FullScreenStateChangedEventArgs.NewState"/> set to <see cref="MediaElementScreenState.Default"/>, while the handler of a media
	/// element that is shown full screen or in picture-in-picture disconnects. See <see cref="FullScreenState"/> for when each platform changes it.
	/// </remarks>
	event EventHandler<FullScreenStateChangedEventArgs> FullScreenStateChanged;

	/// <summary>
	/// Gets the media aspect ratio.
	/// </summary>
	/// <remarks>Not functional for non-visual media.</remarks>
	Aspect Aspect { get; }

	/// <summary>
	/// Gets whether, on iOS and Android, this media element stops the audio of other apps, such as the user's music, or plays together with it.
	/// </summary>
	/// <remarks>
	/// The default is <see cref="Core.AudioInterruptionMode.MixWithOthers"/>: other apps' audio keeps playing on every platform. On Windows and Mac Catalyst,
	/// it keeps playing in every mode. In this default mode, the iOS lock screen and Control Center don't show the media's title, artwork and controls (Now Playing),
	/// because Apple leaves out apps whose audio mixes. Set <see cref="Core.AudioInterruptionMode.DoNotMix"/> if the media needs them. The mode can be
	/// changed while media plays. In every mode, audible media pauses when the headphones that play it are disconnected.
	/// See <see cref="Core.AudioInterruptionMode"/> for what each mode does on each platform, and for media elements that play at the same time.
	/// </remarks>
	AudioInterruptionMode AudioInterruptionMode { get; }

	/// <summary>
	/// The current state of the <see cref="MediaElement"/>.
	/// </summary>
	/// <remarks>
	/// The media can pause without the app calling <see cref="MediaElement.Pause"/>. In every mode, audible media pauses when the headphones, or another device
	/// that plays it, are disconnected. It stays paused until it is played again. See <see cref="Core.AudioInterruptionMode"/> for the differences between the
	/// platforms, and for phone calls on Android.
	/// </remarks>
	MediaElementState CurrentState { get; }

	/// <summary>
	/// Gets where the video is shown: in its place on the page (<see cref="MediaElementScreenState.Default"/>), full screen
	/// (<see cref="MediaElementScreenState.FullScreen"/>), or in picture-in-picture (<see cref="MediaElementScreenState.PictureInPicture"/>). The user
	/// enters full screen and picture-in-picture from the platform's playback controls, which are shown only while
	/// <see cref="MediaElement.ShouldShowPlaybackControls"/> is <see langword="true"/> (the default is <see langword="false"/>).
	/// </summary>
	/// <remarks>
	/// <para>
	/// Compare it with <see cref="MediaElementScreenState.FullScreen"/> and <see cref="MediaElementScreenState.PictureInPicture"/>, and not with
	/// <see cref="MediaElementScreenState.Default"/>: another value can be added later. While picture-in-picture shows, it is
	/// <see cref="MediaElementScreenState.PictureInPicture"/>, also where the platform still counts the video as full screen.
	/// </para>
	/// <para>
	/// An app can't set this property, and MediaElement has no method that enters or leaves full screen or picture-in-picture. To react to a
	/// change, bind to this property or handle <see cref="FullScreenStateChanged"/>. See <see cref="ShouldAllowPictureInPicture"/> for how
	/// picture-in-picture starts and ends on each platform.
	/// </para>
	/// <para>
	/// Only the media element's own full screen counts: on Android, the video covers the app's window and the status and navigation bars are
	/// hidden; on Windows, the media element is shown in a full-screen popup over the window; on iOS and Mac Catalyst, AVKit shows its
	/// full-screen player. A window that is full screen on its own, for example through its AppWindow presenter on Windows or the green button
	/// on Mac Catalyst, leaves it <see cref="MediaElementScreenState.Default"/>.
	/// </para>
	/// <para>
	/// On Android and Windows it changes as soon as the media element has moved into or out of full screen. On iOS and Mac Catalyst it changes
	/// once AVKit's full-screen animation has ended, and not when the user cancels it, for example a swipe down released early. On Android, full
	/// screen also ends when the media element leaves its window, for example when its page is closed.
	/// </para>
	/// <para>
	/// On Android and Windows, full screen also ends when navigation covers, hides or pops the page of the media element, unless the toolkit's
	/// Popup covers it. On iOS and Mac Catalyst only the user can leave full screen.
	/// </para>
	/// <para>
	/// Picture-in-picture changes it once picture-in-picture has started or ended, never when the user only asks for it: a start that the platform
	/// refuses or that fails changes nothing. Only the media element's own picture-in-picture counts: a window that the app itself put in
	/// picture-in-picture or in compact overlay leaves it where it was. The one exception is Android, while the video is full screen and
	/// <see cref="ShouldAllowPictureInPicture"/> is <see langword="true"/>: the window then shows only that video, so it changes to
	/// <see cref="MediaElementScreenState.PictureInPicture"/>, also when the app started picture-in-picture itself.
	/// </para>
	/// <para>
	/// It is <see cref="MediaElementScreenState.Default"/> while the media element has no handler. If the handler disconnects while the media
	/// element is shown full screen or in picture-in-picture, it changes to <see cref="MediaElementScreenState.Default"/> during the disconnect.
	/// </para>
	/// </remarks>
	MediaElementScreenState FullScreenState { get; }

	/// <summary>
	/// Gets the height (in pixels) of the loaded media in pixels.
	/// </summary>
	/// <remarks>Not reported for non-visual media.</remarks>
	int MediaHeight { get; internal set; }

	/// <summary>
	/// Gets the width (in pixels) of the loaded media in pixels.
	/// </summary>
	/// <remarks>Not reported for non-visual media.</remarks>
	int MediaWidth { get; internal set; }

	/// <summary>
	/// The current position of the playing media, as a time from its start.
	/// </summary>
	/// <remarks><see cref="PositionChanged"/> reports each change, and says how often to expect one.</remarks>
	TimeSpan Position { get; internal set; }

	/// <summary>
	/// Gets total duration of the loaded media.
	/// </summary>
	/// <remarks>Might not be available for some types, like live streams.</remarks>
	TimeSpan Duration { get; set; }

	/// <summary>
	/// Gets or sets whether the media should start playing as soon as it's loaded.
	/// </summary>
	/// <remarks>When this is <see langword="false"/>, a new <see cref="Source"/> does not start by itself, even when it replaces media that is playing. Call <see cref="Play"/> after you set the <see cref="Source"/>.</remarks>
	bool ShouldAutoPlay { get; set; }

	/// <summary>
	/// Gets or sets if the media playback will restart from the beginning when it reaches the end.
	/// </summary>
	bool ShouldLoopPlayback { get; set; }

	/// <summary>
	/// Gets or sets if media playback will prevent the device display from going to sleep.
	/// </summary>
	/// <remarks>If media is paused, stopped or has completed playing, the display will turn off.</remarks>
	bool ShouldKeepScreenOn { get; set; }

	/// <summary>
	/// Gets or sets if audio should be muted.
	/// </summary>
	bool ShouldMute { get; set; }

	/// <summary>
	/// Gets or sets whether the player should show the platform playback controls.
	/// </summary>
	bool ShouldShowPlaybackControls { get; set; }

	/// <summary>
	/// Gets or sets whether the user can play the video in picture-in-picture. The default is <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The user starts picture-in-picture with the picture-in-picture button of the playback controls: AVKit's own button on iOS and Mac
	/// Catalyst, a button next to the full-screen button on Android and Windows. On iOS and Android it also starts when the user leaves the app
	/// while the video plays full screen, except on Android while the media element is on a modal page or in a Popup or Popover. Both ways need
	/// <see cref="ShouldShowPlaybackControls"/> set to <see langword="true"/>. On Android and Windows the button shows only for media with a video
	/// (<see cref="MediaWidth"/> and <see cref="MediaHeight"/> above 0). On Android it also hides while the user has turned picture-in-picture off
	/// for the app in the device's settings.
	/// </para>
	/// <para>
	/// Apps need setup: on Android, <c>SupportsPictureInPicture = true</c> on the <c>[Activity]</c> attribute of MainActivity, whose
	/// <c>ConfigurationChanges</c> must include <c>ScreenSize</c>, <c>SmallestScreenSize</c>, <c>ScreenLayout</c> and <c>Orientation</c>, as in the
	/// .NET MAUI template; on iOS and Mac Catalyst, the <c>audio</c> background mode. Without it, picture-in-picture isn't available and
	/// <see cref="FullScreenState"/> never becomes <see cref="MediaElementScreenState.PictureInPicture"/>. On Windows the app's whole window becomes
	/// the picture-in-picture window.
	/// </para>
	/// <para>
	/// On Android and Windows, leaving picture-in-picture puts the video back where it was (on the page or full screen), and closing the
	/// picture-in-picture window pauses the video and puts it back on the page. On Windows, the window's close button does that while
	/// picture-in-picture shows, and doesn't close the window.
	/// </para>
	/// <para>
	/// On iOS and Mac Catalyst, AVKit decides what happens when picture-in-picture ends. Normally, the video goes back on the page, also when it was
	/// full screen before. It pauses when the user closes the picture-in-picture window, and plays on when the user returns it to the app with the
	/// window's button. On iOS, it pauses in both cases while another page hides its page. The user can open another page of the app while
	/// picture-in-picture shows, and the media element doesn't navigate back to its page when picture-in-picture ends.
	/// </para>
	/// <para>
	/// On every platform, a video in picture-in-picture keeps playing while another page covers or hides its page. When picture-in-picture then
	/// ends, the video pauses and doesn't go back to full screen. <see cref="MediaElementOptions.SetShouldPauseOnNavigation"/> turns that pause off.
	/// </para>
	/// <para>
	/// Setting it to <see langword="false"/> hides the button and stops the automatic start, but doesn't end a picture-in-picture that is already
	/// showing: on Windows the button stays while picture-in-picture shows, so that the user can leave it.
	/// </para>
	/// <para>
	/// On Android, the media element sets the aspect ratio, the source rectangle and the automatic start of the activity's picture-in-picture, and
	/// turns the automatic start off when full-screen playback ends, also when the app had turned it on. An app with its own picture-in-picture code
	/// sets this property to <see langword="false"/> on Android only, so that its iOS users keep picture-in-picture.
	/// </para>
	/// </remarks>
	bool ShouldAllowPictureInPicture { get; set; }

	/// <summary>
	/// Gets or sets the source of the media to play.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A source without data (a <see cref="UriMediaSource"/> without <see cref="UriMediaSource.Uri"/>, a <see cref="FileMediaSource"/> or
	/// <see cref="ResourceMediaSource"/> without a path, a <see cref="StreamMediaSource"/> without a stream) empties the player and reports
	/// <see cref="MediaElementState.None"/>, like a <see langword="null"/> source. On iOS and Mac Catalyst, a <see cref="ResourceMediaSource"/> whose
	/// file is not in the app bundle, or whose path has no extension, is handled the same way, and a warning is logged. A kind of
	/// <see cref="MediaSource"/> that the platform does not support is reported through <see cref="MediaFailed(MediaFailedEventArgs)"/>.
	/// </para>
	/// <para>
	/// A source that cannot be applied or played is reported through <see cref="MediaFailed(MediaFailedEventArgs)"/>. The change of the source raises
	/// events while it applies the source: <see cref="StateChanged"/> (for example for <see cref="MediaElementState.Opening"/>), PropertyChanging and
	/// PropertyChanged (for example of <see cref="Position"/> or <see cref="Duration"/>) and MediaFailed for a source that cannot be applied. An
	/// exception thrown by one of their handlers is not a failure of the source, and does not reach the code that set the source, which is often
	/// MAUI's (XAML, a binding): it is caught and logged, the change goes on and applies the source, and once the change has ended the first of
	/// these exceptions is reported through MediaFailed, without setting <see cref="CurrentState"/> to <see cref="MediaElementState.Failed"/> (see
	/// <see cref="MediaFailed(MediaFailedEventArgs)"/>). The events that the player raises afterwards, for example MediaOpened once the media is
	/// ready to play, are not part of the change. On Windows that includes <see cref="StateChanged"/> for <see cref="MediaElementState.Opening"/>,
	/// which the player raises there. An exception that a handler throws for an event of the player can end the app, so catch it in the handler:
	/// only an exception of a MediaOpened handler is always caught and logged.
	/// </para>
	/// <para>
	/// On Android, when the system refuses to start the foreground service of the media notification (see
	/// <see cref="MediaElement.IsAndroidForegroundServiceEnabled"/>) while a source is applied, for example on Android 12 and later while the app is
	/// in the background, the change reports it like an exception of an event handler: once through <see cref="MediaFailed(MediaFailedEventArgs)"/>,
	/// without setting <see cref="CurrentState"/> to <see cref="MediaElementState.Failed"/>. The media plays without the notification, and the next
	/// change of the source tries to start the service again.
	/// </para>
	/// </remarks>
	MediaSource? Source { get; set; }

	/// <summary>
	/// Gets or sets the speed with which the media should be played.
	/// </summary>
	/// <remarks>A value of 1 means normal speed.
	/// Anything more than 1 is faster speed, anything less than 1 is slower speed.</remarks>
	double Speed { get; set; }

	/// <summary>
	/// Gets or sets the volume of the audio for the media.
	/// </summary>
	/// <remarks>A value of 1 indicates full volume, 0 is silence.</remarks>
	double Volume { get; set; }

	/// <inheritdoc cref="MediaElement.MetadataTitle"/>
	string MetadataTitle { get; set; }

	/// <inheritdoc cref="MediaElement.MetadataArtist"/>
	string MetadataArtist { get; set; }

	/// <inheritdoc cref="MediaElement.MetadataArtworkSource"/>
	MediaSource? MetadataArtworkSource { get; set; }

	/// <inheritdoc cref="MediaElement.MetadataArtworkUrl"/>
	[Obsolete(MetadataArtworkResolver.MetadataArtworkUrlObsoleteMessage)]
	string MetadataArtworkUrl { get; set; }

	/// <summary>
	/// Occurs when the media has ended playing successfully.
	/// </summary>
	/// <remarks>This does not trigger when the media has failed during playback. On Windows it is raised on the UI thread.</remarks>
	void MediaEnded();

	/// <summary>
	/// Occurs when the media has failed loading.
	/// </summary>
	/// <param name="args">Event arguments containing extra information about this event.</param>
	/// <remarks>
	/// <para>
	/// A source that cannot be applied, for example a stream that cannot be read, is reported like a source that cannot be played. On Windows the event
	/// is raised on the UI thread.
	/// </para>
	/// <para>
	/// The event is also raised, once per change of the source, when event handlers threw exceptions while the source changed (see
	/// <see cref="Source"/>). Its <see cref="MediaFailedEventArgs.ErrorMessage"/> then names the first exception: its type and its message. The source
	/// stays applied and <see cref="CurrentState"/> is not set to <see cref="MediaElementState.Failed"/>. An exception that a MediaFailed handler throws
	/// while such an exception is reported is only logged.
	/// </para>
	/// <para>
	/// On Android it is raised the same way when the system refuses to start the foreground service of the media notification while a source is
	/// applied, for example on Android 12 and later while the app is in the background (see <see cref="Source"/>). The media plays without the
	/// notification.
	/// </para>
	/// </remarks>
	void MediaFailed(MediaFailedEventArgs args);

	/// <summary>
	/// Occurs when the media has been loaded and is ready to play.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The player raises it once per source, the first time it has loaded the media and is ready to play it. It is not part of the change of
	/// <see cref="Source"/>, so an exception that a handler throws is not reported through <see cref="MediaFailed(MediaFailedEventArgs)"/>. It is
	/// logged, and the media stays open.
	/// </para>
	/// <para>
	/// When it is raised, <see cref="Duration"/> and <see cref="Position"/> are already those of the opened media; the <see cref="Duration"/> of a
	/// live stream can be zero. On Android, iOS and Mac Catalyst, <see cref="CurrentState"/> is already set too. On Windows it is raised on the UI
	/// thread, and <see cref="CurrentState"/>, which an event of its own updates, can still be <see cref="MediaElementState.Opening"/>: handle
	/// <see cref="StateChanged"/> to follow it.
	/// </para>
	/// <para>
	/// On Android, media that failed to load can still open: a later Play() loads it again, so MediaOpened can follow MediaFailed for the
	/// same source. A Stop() before the media opens delays MediaOpened until a later Play() has loaded it, except while CurrentState is still
	/// Opening (its artwork, <see cref="MetadataArtworkSource"/>, is still loading): the media then opens once the artwork has loaded or failed to load.
	/// </para>
	/// </remarks>
	void MediaOpened();

	/// <summary>
	/// Pauses the currently playing media.
	/// </summary>
	void Pause();

	/// <summary>
	/// Starts playing the loaded media.
	/// </summary>
	/// <remarks>On Android, iOS and Mac Catalyst, media that has played to its end starts again from its start.</remarks>
	void Play();

	/// <summary>
	/// Seek to a specific position in the currently playing media.
	/// </summary>
	/// <param name="position">The requested position to seek to.</param>
	/// <param name="token">
	/// <see cref="CancellationToken"/> that ends the wait for the seek, with an <see cref="OperationCanceledException"/>. The seek itself goes on, and
	/// whether it then ends or fails is not reported to this call.
	/// </param>
	/// <remarks>
	/// <para>
	/// A <paramref name="position"/> outside of the current media item is clamped to it: a position before the start seeks to the start, and a
	/// position beyond <see cref="Duration"/> seeks to the end, like <see cref="Duration"/> itself. The seek then completes and raises
	/// <see cref="MediaElement.SeekCompleted"/> like any other.
	/// </para>
	/// <para>
	/// On Android, iOS and Mac Catalyst the returned task completes, and <see cref="MediaElement.SeekCompleted"/> is raised, once the seek has
	/// ended, also when something else interrupted it: <see cref="Stop"/>, another seek, the playback controls or the restart of a looping media.
	/// </para>
	/// <para>
	/// On Windows the returned task completes once the player has been given the position, and <see cref="MediaElement.SeekCompleted"/> is
	/// raised when the player reports that the seek has ended. Nothing is sought while no media is loaded or the loaded media cannot seek: the
	/// returned task completes, and <see cref="MediaElement.SeekCompleted"/> is not raised.
	/// If a new <see cref="Source"/> is set, or the handler disconnects, before the seek has ended, <see cref="MediaElement.SeekCompleted"/> might not
	/// be raised either: the returned task completes all the same.
	/// </para>
	/// </remarks>
	/// <exception cref="InvalidOperationException">The platform player cannot seek yet: it is not initialized, or (on iOS and Mac Catalyst) it has no media item or its media is not ready to play.</exception>
	Task SeekTo(TimeSpan position, CancellationToken token = default);

	/// <summary>
	/// Stops playing the currently playing media and resets the <see cref="Position"/>.
	/// </summary>
	/// <remarks>On Windows the position is reset only when the loaded media can seek.</remarks>
	void Stop();

	/// <summary>
	/// Occurs when a seek has ended.
	/// </summary>
	/// <remarks>
	/// On Windows it is raised on the UI thread, and <see cref="Position"/> is already the player's. An exception that a handler throws is not
	/// caught: on Windows it can end the app; on Android, iOS and Mac Catalyst it fails the task of <see cref="SeekTo(TimeSpan, CancellationToken)"/>.
	/// </remarks>
	internal void SeekCompleted();

	/// <summary>
	/// Triggers a <see cref="CurrentState"/> change.
	/// </summary>
	/// <param name="newState">The new state the <see cref="MediaElement"/> transitioned to.</param>
	internal void CurrentStateChanged(MediaElementState newState);

	/// <summary>
	/// Sets <see cref="FullScreenState"/> to what the platform view reports. <see cref="FullScreenStateChanged"/> is raised only when the value
	/// changes.
	/// </summary>
	/// <param name="newState">The screen state the platform view is now in.</param>
	internal void ReportFullScreenState(MediaElementScreenState newState);

	/// <summary>
	/// Runs the platform's update for a change of <see cref="Source"/>, catching the exceptions of the event handlers that it raises (see
	/// <see cref="Source"/>).
	/// </summary>
	internal ValueTask RunSourceUpdate(Func<ValueTask> updateSource, ILogger logger);

	/// <summary>
	/// Reports an exception that the update for a change of <see cref="Source"/> caught and that is not a failure of the source: once, through
	/// MediaFailed when the update ends, without setting <see cref="CurrentState"/> to <see cref="MediaElementState.Failed"/> (see <see cref="Source"/>).
	/// </summary>
	/// <param name="exception">The exception, which is logged and whose type and message end the report.</param>
	/// <param name="failure">What failed, which starts the report.</param>
	/// <param name="logger">The logger used when no update is running.</param>
	internal void ReportSourceUpdateException(Exception exception, string failure, ILogger logger);
}