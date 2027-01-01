#if !(ANDROID || IOS || WINDOWS || MACCATALYST)
global using PlatformMediaElement = System.Object;
#elif ANDROID
global using PlatformMediaElement = AndroidX.Media3.ExoPlayer.IExoPlayer;
#elif IOS || MACCATALYST
global using PlatformMediaElement = AVFoundation.AVPlayer;
#elif WINDOWS
global using PlatformMediaElement = Microsoft.UI.Xaml.Controls.MediaPlayerElement;
#endif

using Microsoft.Extensions.Logging;
using Microsoft.Maui;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Controls;
using Microsoft.Extensions.DependencyInjection;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// A class that acts as a manager for an <see cref="IMediaElement"/> instance.
/// </summary>
public partial class MediaManager
{
	/// <summary>
	/// Initializes a new instance of the <see cref="MediaManager"/> class.
	/// </summary>
	/// <param name="context">This application's <see cref="IMauiContext"/>.</param>
	/// <param name="mediaElement">The <see cref="IMediaElement"/> instance that is managed through this class.</param>
	/// <param name="dispatcher">The <see cref="IDispatcher"/> instance that allows propagation to the main thread.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/>, <paramref name="mediaElement"/> or <paramref name="dispatcher"/> is <see langword="null"/>.</exception>
	public MediaManager(Microsoft.Maui.IMauiContext context, IMediaElement mediaElement, IDispatcher dispatcher)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(mediaElement);
		ArgumentNullException.ThrowIfNull(dispatcher);

		MauiContext = context;
		Dispatcher = dispatcher;
		MediaElement = mediaElement;

		Logger = MauiContext.Services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(MediaManager));
	}

	/// <summary>
	/// The <see cref="IMediaElement"/> instance managed by this manager.
	/// </summary>
	protected IMediaElement MediaElement { get; }

	/// <summary>
	/// The <see cref="IMauiContext"/> used by this class.
	/// </summary>
	protected Microsoft.Maui.IMauiContext MauiContext { get; }

	/// <summary>
	/// The <see cref="IDispatcher"/> that allows propagation to the main thread
	/// </summary>
	protected Microsoft.Maui.Dispatching.IDispatcher Dispatcher { get; }

	/// <summary>
	/// Gets the <see cref="ILogger"/> instance for logging purposes.
	/// </summary>
	protected ILogger Logger { get; }


#if ANDROID || IOS || MACCATALYST || WINDOWS
	/// <summary>
	/// The platform-specific media player.
	/// </summary>
	protected PlatformMediaElement? Player { get; set; }
#endif

#if ANDROID || IOS || MACCATALYST || WINDOWS
	bool IsAudible => MediaElement.Volume > 0 && !MediaElement.ShouldMute;
#endif

#if ANDROID
	// What IsAudible was when the mode was last applied: InterruptWhenAudible reapplies it only when that changes, so dragging a volume
	// slider doesn't set the audio attributes many times a second
	bool? wasAudibleWhenApplied;
#endif

	// A change of the artwork that nothing has read yet. Volatile: on Windows MediaOpened reads the artwork on the player's thread
	volatile bool hasUnreadMetadataArtworkChange;

	// Exchanged atomically: on Windows MediaOpened replaces it on the player's thread while the UI thread can cancel it
	CancellationTokenSource? metadataArtworkCancellationTokenSource;

	/// <summary>
	/// A helper method to determine if two floating-point numbers are equal.
	/// </summary>
	/// <param name="number1"></param>
	/// <param name="number2"></param>
	/// <param name="tolerance"></param>
	/// <returns></returns>
	public static bool AreFloatingPointNumbersEqual(in double number1, in double number2, double tolerance = 0.01) => Math.Abs(number1 - number2) <= tolerance;

	/// <summary>
	/// Invokes the play operation on the platform element.
	/// </summary>
	public void Play()
	{
		PlatformPlay();
	}

	/// <summary>
	/// Invokes the pause operation on the platform element.
	/// </summary>
	public void Pause()
	{
		PlatformPause();
	}

	/// <summary>
	/// Invokes the seek operation on the platform element.
	/// </summary>
	/// <param name="position">The position to seek to.</param>
	/// <param name="token"><see cref="CancellationToken"/> ></param>
	public Task Seek(TimeSpan position, CancellationToken token = default)
	{
		return PlatformSeek(position, token);
	}

	/// <summary>
	/// Invokes the stop operation on the platform element.
	/// </summary>
	public void Stop()
	{
		PlatformStop();
	}

	/// <summary>
	/// Update the media aspect.
	/// </summary>
	public void UpdateAspect()
	{
		PlatformUpdateAspect();
	}

	/// <summary>
	/// Update the media source.
	/// </summary>
	/// <remarks>
	/// An exception thrown by a handler of an event that the update raises, PropertyChanging and PropertyChanged included, neither ends the update
	/// nor is thrown by it: it is logged, and reported through MediaFailed once the update has ended (see <see cref="IMediaElement.Source"/>).
	/// On Android, so is a refusal of the system to start the foreground service of the media notification while a source is applied.
	/// Other exceptions of the update are thrown.
	/// </remarks>
	/// <returns>A task that completes when the update has ended.</returns>
	public ValueTask UpdateSource()
	{
		// The new media reads the artwork itself
		hasUnreadMetadataArtworkChange = false;
		CancelMetadataArtworkUpdate();

		return MediaElement.RunSourceUpdate(PlatformUpdateSource, Logger);
	}

	/// <summary>
	/// Update the media playback speed.
	/// </summary>
	public void UpdateSpeed()
	{
		PlatformUpdateSpeed();
	}

	/// <summary>
	/// Update whether the screen should stay on while media is being played.
	/// </summary>
	public void UpdateShouldKeepScreenOn()
	{
		PlatformUpdateShouldKeepScreenOn();
	}

	/// <summary>
	/// Update whether the audio should be muted.
	/// </summary>
	public void UpdateShouldMute()
	{
		PlatformUpdateShouldMute();
	}

	/// <summary>
	/// Update whether the media should start playing from the beginning
	/// when it reached the end.
	/// </summary>
	public void UpdateShouldLoopPlayback()
	{
		PlatformUpdateShouldLoopPlayback();
	}

	/// <summary>
	/// Update whether to show the platform playback controls.
	/// </summary>
	public void UpdateShouldShowPlaybackControls()
	{
		PlatformUpdateShouldShowPlaybackControls();
	}

	/// <summary>
	/// Update whether the user can play the video in picture-in-picture.
	/// </summary>
	public void UpdateShouldAllowPictureInPicture()
	{
		PlatformUpdateShouldAllowPictureInPicture();
	}

	/// <summary>
	/// Copies the current position of the platform's player into <see cref="IMediaElement.Position"/>.
	/// </summary>
	/// <remarks>
	/// The player that <c>CreatePlatformView</c> creates reports its position by itself. A handler or <see cref="MediaManager"/> that creates its own player
	/// calls this method on the UI thread, several times a second while the media plays, to keep the position up to date.
	/// On Windows this method reads only the player that <c>CreatePlatformView</c> creates.
	/// On iOS and Mac Catalyst it also sets <see cref="IMediaElement.Duration"/>; a player without media is paused, and both become zero.
	/// </remarks>
	public void UpdateStatus()
	{
		PlatformUpdatePosition();
	}

	/// <summary>
	/// Update the media playback volume.
	/// </summary>
	public void UpdateVolume()
	{
		PlatformUpdateVolume();
	}

	/// <summary>
	/// Update the audio interruption mode.
	/// </summary>
	public void UpdateAudioInterruptionMode()
	{
		PlatformUpdateAudioInterruptionMode();
	}

	/// <summary>
	/// Update the artwork of the loaded media from <see cref="IMediaElement.MetadataArtworkSource"/> (or, while it is <see langword="null"/>,
	/// <see cref="IMediaElement.MetadataArtworkUrl"/>).
	/// </summary>
	/// <remarks>
	/// The update starts on the next dispatcher turn, and a new source before then withdraws it. Without loaded media it changes nothing: media
	/// that is loaded later reads its artwork itself. Artwork that cannot be loaded is logged and left out.
	/// </remarks>
	/// <returns>A task that completes when the update has ended or was withdrawn.</returns>
	internal async ValueTask UpdateMetadataArtwork()
	{
		hasUnreadMetadataArtworkChange = true;

		// The handler cannot observe a failure, which would end the app: it is logged, and the media keeps the artwork it has
		try
		{
			// On the next turn, artwork that is set together with a new Source is read by that Source only
			await Dispatcher.DispatchAsync(async () =>
			{
				if (hasUnreadMetadataArtworkChange)
				{
					hasUnreadMetadataArtworkChange = false;
					await PlatformUpdateMetadataArtwork();
				}
			});
		}
		catch (Exception exception)
		{
			Logger.LogWarning(exception, "Unable to update the artwork of the loaded media");
		}
	}

	/// <summary>
	/// Passes on to the <see cref="IMediaElement"/> whether the platform view is now shown full screen.
	/// </summary>
	/// <param name="newState">The screen state that the platform view entered.</param>
	internal void ReportFullScreenState(MediaElementScreenState newState)
	{
		MediaElement.ReportFullScreenState(newState);
	}

	/// <summary>
	/// Invokes the platform play functionality and starts media playback.
	/// </summary>
	protected virtual partial void PlatformPlay();

	/// <summary>
	/// Invokes the platform pause functionality and pauses media playback.
	/// </summary>
	protected virtual partial void PlatformPause();

	/// <summary>
	/// Invokes the platform seek functionality and seeks to a specific position.
	/// </summary>
	/// <param name="position">The position to seek to.</param>
	/// <param name="token"><see cref="CancellationToken"/></param>
	protected virtual partial Task PlatformSeek(TimeSpan position, CancellationToken token);

	/// <summary>
	/// Invokes the platform stop functionality and stops media playback.
	/// </summary>
	protected virtual partial void PlatformStop();

	/// <summary>
	/// Invokes the platform functionality to update the media aspect.
	/// </summary>
	protected virtual partial void PlatformUpdateAspect();

	/// <summary>
	/// Invokes the platform functionality to update the media source.
	/// </summary>
	protected virtual partial ValueTask PlatformUpdateSource();

	/// <summary>
	/// Invokes the platform functionality to update the media playback speed.
	/// </summary>
	protected virtual partial void PlatformUpdateSpeed();

	/// <summary>
	/// Invokes the platform functionality to toggle the media playback loop behavior.
	/// </summary>
	protected virtual partial void PlatformUpdateShouldLoopPlayback();

	/// <summary>
	/// Invokes the platform functionality to toggle keeping the screen on
	/// during media playback.
	/// </summary>
	protected virtual partial void PlatformUpdateShouldKeepScreenOn();

	/// <summary>
	/// Invokes the platform functionality to toggle muting the audio.
	/// </summary>
	protected virtual partial void PlatformUpdateShouldMute();

	/// <summary>
	/// Invokes the platform functionality to show or hide the platform playback controls.
	/// </summary>
	protected virtual partial void PlatformUpdateShouldShowPlaybackControls();

	/// <summary>
	/// Invokes the platform functionality to allow or refuse picture-in-picture.
	/// </summary>
	/// <remarks>
	/// On iOS and Mac Catalyst it sets whether AVKit's player offers picture-in-picture. On Android and Windows it does nothing: the platform view
	/// follows <see cref="IMediaElement.ShouldAllowPictureInPicture"/> itself, so an override can't refuse picture-in-picture there. To refuse it on
	/// every platform, set <see cref="IMediaElement.ShouldAllowPictureInPicture"/> to <see langword="false"/>.
	/// </remarks>
	protected virtual partial void PlatformUpdateShouldAllowPictureInPicture();

	/// <summary>
	/// Invokes the platform functionality to update the media playback position.
	/// </summary>
	/// <remarks>
	/// Follows the player that <c>CreatePlatformView</c> creates while its media plays; nothing polls while the media rests. A command that moves the media
	/// (<see cref="PlatformSeek"/>, <see cref="PlatformStop"/>, a source that leaves the player) therefore ends with the position up to date: the manager
	/// sets it, unless the player documents an event for that command.
	/// </remarks>
	protected virtual partial void PlatformUpdatePosition();

	/// <summary>
	/// Invokes the platform functionality to update the media playback volume.
	/// </summary>
	protected virtual partial void PlatformUpdateVolume();

	/// <summary>
	/// Invokes the platform functionality to update the audio interruption mode.
	/// </summary>
	protected virtual partial void PlatformUpdateAudioInterruptionMode();

	/// <summary>
	/// Invokes the platform functionality to update the artwork of the loaded media.
	/// </summary>
	private protected virtual partial ValueTask PlatformUpdateMetadataArtwork();

	// A newer artwork, a newer source and Dispose cancel the artwork update that started last, which then applies nothing
	CancellationToken ReplaceMetadataArtworkUpdate()
	{
		var replacement = new CancellationTokenSource();
		var token = replacement.Token;
		CancelMetadataArtworkUpdate(replacement);
		return token;
	}

	void CancelMetadataArtworkUpdate(CancellationTokenSource? replacement = null)
	{
		var replaced = Interlocked.Exchange(ref metadataArtworkCancellationTokenSource, replacement);
		replaced?.Cancel();
		replaced?.Dispose();
	}
}

#if !(WINDOWS || ANDROID || IOS || MACCATALYST)
partial class MediaManager
{
	protected virtual partial Task PlatformSeek(TimeSpan position, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		return Task.CompletedTask;
	}
	protected virtual partial void PlatformPlay() { }
	protected virtual partial void PlatformPause() { }
	protected virtual partial void PlatformStop() { }
	protected virtual partial void PlatformUpdateAspect() { }
	protected virtual partial ValueTask PlatformUpdateSource() => ValueTask.CompletedTask;
	protected virtual partial void PlatformUpdateSpeed() { }
	protected virtual partial void PlatformUpdateShouldShowPlaybackControls() { }
	protected virtual partial void PlatformUpdateShouldAllowPictureInPicture() { }
	protected virtual partial void PlatformUpdatePosition() { }
	protected virtual partial void PlatformUpdateVolume() { }
	protected virtual partial void PlatformUpdateShouldKeepScreenOn() { }
	protected virtual partial void PlatformUpdateShouldMute() { }
	protected virtual partial void PlatformUpdateShouldLoopPlayback() { }
	protected virtual partial void PlatformUpdateAudioInterruptionMode() { }
	private protected virtual partial ValueTask PlatformUpdateMetadataArtwork() => ValueTask.CompletedTask;
}
#endif