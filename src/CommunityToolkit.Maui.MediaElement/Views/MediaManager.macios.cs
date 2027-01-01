using AVFoundation;
using AVKit;
using CommunityToolkit.Maui.Media.Services;
using CommunityToolkit.Maui.Views;
using CoreFoundation;
using CoreGraphics;
using CoreMedia;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;

namespace CommunityToolkit.Maui.Core.Views;

public partial class MediaManager : IDisposable
{
	const string playableKey = "playable";
	const string tracksKey = "tracks";
	const string noTracksToPlayMessage = "The media has no tracks to play.";

	// Media time, not real time: about every 200 ms at a Speed of 1, 100 ms at 2 and 400 ms at 0.5. The player also calls the observer when its time jumps
	// (a seek, Stop()) and when playback starts or stops, so SeekTo and Stop don't update the Position themselves.
	static readonly CMTime positionUpdateInterval = CMTime.FromSeconds(0.2, 1000);

	// AVAudioSession is shared by the whole app, so only the last manager that uses it may deactivate it: deactivating it earlier would stop
	// another MediaElement that still plays, and let the app that it interrupted resume. A manager whose category is Ambient also uses it.
	static int managersHoldingTheAudioSession;

	// Ambient doesn't activate the session, so managers that only used Ambient leave a session that the app may have activated itself alone
	static bool hasActivatedTheAudioSession;

	Metadata? metaData;
	StreamAssetResourceLoader? streamResourceLoader;
	CancellationTokenSource? playerItemCancellationTokenSource;

	PlayerViewControllerDelegate? playerViewControllerDelegate;
	float? previousSpeed;
	bool isHoldingTheAudioSession;

	bool hasMediaOpened;
	bool hasMediaFailed;

	// Opened media without a video track shows its artwork as the poster, so a change of the artwork replaces the poster
	bool showsArtworkPoster;

	// Only the player that added the observer can remove it (any other throws, which ends the app), so the token is kept with its player
	(AVPlayer Player, NSObject Token)? periodicTimeObserver;

	/// <summary>
	/// The update of the poster that the last opened media or change of its artwork started. It never fails: a failure is logged.
	/// </summary>
	internal Task PosterUpdateTask { get; private set; } = Task.CompletedTask;

	/// <summary>
	/// The default <see cref="NSKeyValueObservingOptions"/> flags used in the iOS and macOS observers.
	/// </summary>
	protected NSKeyValueObservingOptions ValueObserverOptions => NSKeyValueObservingOptions.Initial | NSKeyValueObservingOptions.New;

	/// <summary>
	/// Observer that tracks the status of the current item, both when it becomes ready to play and when it fails.
	/// </summary>
	protected IDisposable? CurrentItemErrorObserver { get; set; }

	/// <summary>
	/// Observer that tracks when an error has occurred with media playback.
	/// </summary>
	protected NSObject? ErrorObserver { get; set; }

	/// <summary>
	/// Observer that tracks when the media has failed to play to the end.
	/// </summary>
	protected NSObject? ItemFailedToPlayToEndTimeObserver { get; set; }

	/// <summary>
	/// Observer that tracks when the playback of media has stalled.
	/// </summary>
	protected NSObject? PlaybackStalledObserver { get; set; }

	/// <summary>
	/// Observer that tracks when the media has played to the end.
	/// </summary>
	protected NSObject? PlayedToEndObserver { get; set; }

	/// <summary>
	/// The current media playback item.
	/// </summary>
	protected AVPlayerItem? PlayerItem { get; set; }

	/// <summary>
	/// The <see cref="AVPlayerViewController"/> that hosts the media Player.
	/// </summary>
	protected AVPlayerViewController? PlayerViewController { get; set; }

	/// <summary>
	/// Observer that tracks the playback rate of the media.
	/// </summary>
	protected IDisposable? RateObserver { get; set; }

	/// <summary>
	/// Observer that tracks the status of the media.
	/// </summary>
	protected IDisposable? StatusObserver { get; set; }

	/// <summary>
	/// Observer that tracks the time control status of the media.
	/// </summary>
	protected IDisposable? TimeControlStatusObserver { get; set; }

	/// <summary>
	/// Observer that tracks the volume of the media playback.
	/// </summary>
	protected IDisposable? VolumeObserver { get; set; }

	/// <summary>
	/// Observer that tracks if the audio is muted.
	/// </summary>
	protected IDisposable? MutedObserver { get; set; }

	// The player plays, or waits to play: Play() was called and the media has not paused, stopped or ended since
	bool IsPlaybackRunning => Player is { TimeControlStatus: not AVPlayerTimeControlStatus.Paused };

	/// <summary>
	/// Creates the corresponding platform view of <see cref="MediaElement"/> on iOS and macOS.
	/// </summary>
	/// <remarks>After a failed source, the next source gets a new <see cref="AVPlayer"/>; <see cref="PlayerViewController"/>.Player always holds the current one. Calling it again disposes the current <see cref="AVPlayer"/>, with its observers, remote-command targets and Now Playing info.</remarks>
	/// <returns>The platform native counterpart of <see cref="MediaElement"/>.</returns>
	public (PlatformMediaElement Player, AVPlayerViewController PlayerViewController) CreatePlatformView()
	{
		ReleasePreviousPlayer();

		ReleasePlayerViewControllerDelegate();

		Player = new();
		playerViewControllerDelegate = new PlayerViewControllerDelegate(Logger);
		playerViewControllerDelegate.FullScreenStateChanged += OnFullScreenStateChanged;
		playerViewControllerDelegate.PictureInPictureEnded += OnPictureInPictureEnded;

		PlayerViewController = new()
		{
			Player = Player,
			Delegate = playerViewControllerDelegate,
		};
		PlayerViewController.ShowsPlaybackControls = MediaElement.ShouldShowPlaybackControls;
		PlayerViewController.AllowsPictureInPicturePlayback = MediaElement.ShouldAllowPictureInPicture;

		// Pre-initialize Volume and Muted properties to the player object
		Player.Muted = MediaElement.ShouldMute;
		var volumeDiff = Math.Abs(Player.Volume - MediaElement.Volume);
		if (volumeDiff > 0.01)
		{
			Player.Volume = (float)MediaElement.Volume;
		}

		UIApplication.SharedApplication.BeginReceivingRemoteControlEvents();

#if IOS
		PlayerViewController.UpdatesNowPlayingInfoCenter = false;
#else
		PlayerViewController.UpdatesNowPlayingInfoCenter = true;
#endif
		ApplyAudioInterruptionMode();

		AddPlayerObservers(ValueObserverOptions);
		RateObserver = AVPlayer.Notifications.ObserveRateDidChange(RateChanged);
		AddPlayedToEndObserver();
		AddErrorObservers();

		return (Player, PlayerViewController);
	}

	/// <summary>
	/// Releases the managed and unmanaged resources used by the <see cref="MediaManager"/>.
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	protected virtual partial void PlatformUpdateAudioInterruptionMode()
	{
		// Without a player, Dispose doesn't release the session, so activating it here would hold it for good
		if (Player is null)
		{
			return;
		}

		ApplyAudioInterruptionMode();
	}

	protected virtual partial void PlatformPlay()
	{
		// Media that played to its end has nothing left to play: Play() starts it again from its start, as on Android.
		if (Player is not null && PlayerItem is not null && Player.CurrentTime == PlayerItem.Duration)
		{
			Player.Seek(CMTime.Zero);
		}

		PlayAtSpeed();
	}

	protected virtual partial void PlatformPause()
	{
		Player?.Pause();
	}

	protected virtual async partial Task PlatformSeek(TimeSpan position, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		var seekTaskCompletionSource = new TaskCompletionSource();

		if (Player?.CurrentItem is null)
		{
			throw new InvalidOperationException($"{nameof(AVPlayer)}.{nameof(AVPlayer.CurrentItem)} is not yet initialized");
		}

		if (Player.Status is not AVPlayerStatus.ReadyToPlay)
		{
			throw new InvalidOperationException($"{nameof(AVPlayer)}.{nameof(AVPlayer.Status)} must first be set to {AVPlayerStatus.ReadyToPlay}");
		}

		// AVPlayer moves the playhead to a nearby key frame, which for the end of the media is one before the end: the end is sought without a
		// tolerance before it, so SeekTo(Duration) goes to the end.
		var (seekToTime, isEnd) = ClampToSeekableTimeRanges(Player.CurrentItem, position);
		Player.Seek(seekToTime, isEnd ? CMTime.Zero : CMTime.PositiveInfinity, CMTime.PositiveInfinity, _ =>
		{
			// AVPlayer reports a seek that something else interrupted (Stop(), another seek, the scrubber of the playback controls, a remote
			// command or the restart of a looping media) as not finished. The seek has ended all the same: like on Android, SeekTo completes and
			// raises SeekCompleted
			seekTaskCompletionSource.TrySetResult();
		});

		await seekTaskCompletionSource.Task.WaitAsync(token);

		MediaElement.SeekCompleted();
	}

	protected virtual partial void PlatformStop()
	{
		// There's no Stop method so pause the video and reset its position
		Player?.Seek(CMTime.Zero);
		Player?.Pause();

		MediaElement.CurrentStateChanged(MediaElementState.Stopped);
	}

	protected virtual partial void PlatformUpdateAspect()
	{
		if (PlayerViewController is null)
		{
			return;
		}

		PlayerViewController.VideoGravity = MediaElement.Aspect switch
		{
			Aspect.Fill => AVLayerVideoGravity.Resize,
			Aspect.AspectFill => AVLayerVideoGravity.ResizeAspectFill,
			_ => AVLayerVideoGravity.ResizeAspect,
		};
	}

	protected virtual partial ValueTask PlatformUpdateSource()
	{
		// First, because the Pause() below already reads the artwork of the new media: an artwork that cannot be loaded is logged once
		metaData?.ForgetResolvedArtwork();

		// AVPlayer keeps its rate when its media is replaced, and would start this source without ShouldAutoPlay. It is paused before Opening is raised,
		// so that Paused is reported for the previous media
		if (!MediaElement.ShouldAutoPlay && Player is not null && Player.Rate is not 0)
		{
			Player.Pause();
		}

		MediaElement.CurrentStateChanged(MediaElementState.Opening);

		if (Player is null)
		{
			return ValueTask.CompletedTask;
		}

		// A failed AVPlayer cannot play again (AVPlayer.status). Before iOS 17 an AVPlayer whose item failed never readies another item either
		if (Player.Status is AVPlayerStatus.Failed
			|| (!OperatingSystem.IsIOSVersionAtLeast(17) && Player.CurrentItem?.Status is AVPlayerItemStatus.Failed))
		{
			ReplacePlayer(Player);
		}

		// Clean up previous stream resource loader if switching sources
		if (MediaElement.Source is not StreamMediaSource)
		{
			streamResourceLoader?.Dispose();
			streamResourceLoader = null;
		}

		// Metadata is retained for the app's lifetime by the shared MPRemoteCommandCenter, so pass a weak-reference
		// playback callback. Passing PlayAtSpeed directly would give Metadata a strong reference to this MediaManager and,
		// through it, its MediaElement and MauiContext, keeping them (and their managed view trees) alive after disposal.
		metaData ??= new(Player, CreatePlaybackCallback(new WeakReference<MediaManager>(this)), Logger);

		static Action CreatePlaybackCallback(WeakReference<MediaManager> manager)
		{
			return () =>
			{
				if (manager.TryGetTarget(out var target))
				{
					target.PlayAtSpeed();
				}
			};
		}
		Metadata.ClearNowPlaying();
		PlayerViewController?.ContentOverlayView?.Subviews.FirstOrDefault()?.RemoveFromSuperview();
		showsArtworkPoster = false;

		// Only a failure to create the asset or the item of the source is a failure of the source (below: MediaFailed). The events that the update
		// raises (StateChanged, also from the observers of the player while its item is replaced) are not in this part: the MediaElement catches the
		// exceptions of their handlers and reports them once the update has ended (UpdateSource), so they do not stop the update
		Exception? sourceException = null;
		try
		{
			PlayerItem = CreateAsset() is AVAsset asset ? new AVPlayerItem(asset) : null;
		}
		catch (Exception exception)
		{
			// The source cannot be applied: it fails (below) instead of the previous media staying in the player
			sourceException = exception;
			PlayerItem = null;
		}

		metaData.SetMetadata(PlayerItem, MediaElement);
		DestroyPlayerItemStatusObserver();

		hasMediaOpened = false;
		hasMediaFailed = false;

		var playerItem = PlayerItem;
		Player.ReplaceCurrentItemWithPlayerItem(playerItem);

		// A resting player doesn't call the position observer when its media is taken away
		if (playerItem is null)
		{
			PlatformUpdatePosition();
		}

		// A StateChanged handler raised during the `ReplaceCurrentItemWithPlayerItem` can change the source or disconnect the handler
		if (Player is null || !ReferenceEquals(PlayerItem, playerItem))
		{
			return ValueTask.CompletedTask;
		}

		if (playerItem is null)
		{
			if (sourceException is not null)
			{
				ReportMediaFailure(sourceException.Message, sourceException);
			}
			else
			{
				MediaElement.MediaWidth = MediaElement.MediaHeight = 0;

				MediaElement.CurrentStateChanged(MediaElementState.None);
			}
		}
		else
		{
			// Bind the callback to the observed item and its token, which is canceled when the source changes or the player is disposed
			playerItemCancellationTokenSource = new();
			var token = playerItemCancellationTokenSource.Token;

			var observer = playerItem.AddObserver("status", ValueObserverOptions,
				_ => DispatchQueue.MainQueue.DispatchAsync(() => PlayerItemStatusChanged(playerItem, token).SafeFireAndForget(OnPlayerItemStatusChangedException, continueOnCapturedContext: true)));

			// The initial notification runs before `AddObserver` returns, and an event handler it raises can change the source or disconnect the handler
			if (Player is null || !ReferenceEquals(PlayerItem, playerItem))
			{
				observer.Dispose();
				return ValueTask.CompletedTask;
			}

			CurrentItemErrorObserver = observer;
		}

		return ValueTask.CompletedTask;
	}

	protected virtual partial void PlatformUpdateSpeed()
	{
		if (PlayerViewController?.Player is not AVPlayer player)
		{
			return;
		}

		var speed = (float)MediaElement.Speed;
		var previous = previousSpeed;
		previousSpeed = speed;

		// The playback controls of the AVPlayerViewController call AVPlayer.Play(), which starts at the default rate, so the default rate follows
		// the Speed (setting it does not start playback). Before iOS 16 and Mac Catalyst 16 there is no default rate: the playback controls start
		// playback at a rate of 1, which RateChanged reports as the Speed.
		if (speed > 0 && OperatingSystem.IsIOSVersionAtLeast(16))
		{
			player.DefaultRate = speed;
		}

		// RateChanged copies the player's rate into Speed, so don't send it back: setting the rate again starts a new rate change, and when
		// two rates are set in the same main-loop turn AVPlayer reports the earlier one again afterwards, so the two would keep replacing each other.
		// Skip only when the requested rate (as the same float AVPlayer last stored, Rate was set to (float)Speed) matches the native rate
		// within a 0.005 rounding margin to handle floating point math.
		if (Math.Abs(speed - player.Rate) < .005)
		{
			return;
		}

		// Setting the rate starts playback: it changes while the media plays (a Speed of 0 pauses it), and a positive Speed that
		// follows a Speed of 0 resumes playback, as on Android and Windows; any other change waits for the next start of playback.
		if (player.Rate is not 0)
		{
			player.Rate = speed;
		}
		else if (previous is 0 && speed > 0)
		{
			PlayAtSpeed();
		}
	}

	protected virtual partial void PlatformUpdateShouldShowPlaybackControls()
	{
		if (PlayerViewController is null)
		{
			return;
		}

		PlayerViewController.ShowsPlaybackControls =
			MediaElement.ShouldShowPlaybackControls;
	}

	protected virtual partial void PlatformUpdateShouldAllowPictureInPicture()
	{
		// Turning AVKit's property off ends a picture-in-picture that already shows (seen on iPadOS 18, 26 and 27), and the setting must not:
		// PictureInPictureEnded applies it once picture-in-picture has ended
		if (PlayerViewController is null || (!MediaElement.ShouldAllowPictureInPicture && playerViewControllerDelegate?.IsPictureInPictureActive is true))
		{
			return;
		}

		PlayerViewController.AllowsPictureInPicturePlayback = MediaElement.ShouldAllowPictureInPicture;
	}

	protected virtual partial void PlatformUpdatePosition()
	{
		if (Player is null)
		{
			return;
		}

		if (PlayerItem is not null)
		{
			if (PlayerItem.Duration == CMTime.Indefinite)
			{
				var range = PlayerItem.SeekableTimeRanges.LastOrDefault();

				if (range?.CMTimeRangeValue is not null)
				{
					MediaElement.Duration = ConvertTime(range.CMTimeRangeValue.Duration);
					MediaElement.Position = ConvertTime(PlayerItem.CurrentTime);
				}
			}
			else
			{
				MediaElement.Duration = ConvertTime(PlayerItem.Duration);
				MediaElement.Position = ConvertTime(PlayerItem.CurrentTime);
			}
		}
		else
		{
			Player.Pause();
			MediaElement.Duration = MediaElement.Position = TimeSpan.Zero;
		}
	}

	protected virtual partial void PlatformUpdateVolume()
	{
		if (Player is null)
		{
			return;
		}

		// A change to or from 0 is always applied: InterruptWhenAudible follows it, so the player must be silent exactly when it is
		var volumeDiff = Math.Abs(Player.Volume - MediaElement.Volume);
		if (volumeDiff > 0.01 || MediaElement.Volume is 0.0 || Player.Volume is 0f)
		{
			Player.Volume = (float)MediaElement.Volume;
		}

		UpdateAudioSessionForAudibility();
	}


	protected virtual partial void PlatformUpdateShouldKeepScreenOn()
	{
		if (Player is null)
		{
			return;
		}

		UIApplication.SharedApplication.IdleTimerDisabled = MediaElement.ShouldKeepScreenOn;
	}


	protected virtual partial void PlatformUpdateShouldMute()
	{
		if (Player is null)
		{
			return;
		}

		Player.Muted = MediaElement.ShouldMute;

		UpdateAudioSessionForAudibility();
	}

	protected virtual partial void PlatformUpdateShouldLoopPlayback()
	{
		// no-op we loop through using the PlayedToEndObserver
	}

	/// <summary>
	/// Releases the unmanaged resources used by the <see cref="MediaManager"/> and optionally releases the managed resources.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> to release both managed and unmanaged resources; <see langword="false"/> to release only unmanaged resources.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (disposing)
		{
			// Disposed before Pause(), which raises the time control status observer even for a player that is already paused: it would publish this
			// player's Now Playing info again, and Metadata.Dispose would then clear it while another MediaElement's media is shown
			metaData?.Dispose();
			metaData = null;

			if (Player is not null)
			{
				Player.Pause();
				Player.InvokeOnMainThread(() => { UIApplication.SharedApplication.EndReceivingRemoteControlEvents(); });
				// disable the idle timer so screen turns off when media is not playing
				UIApplication.SharedApplication.IdleTimerDisabled = false;

				ReleaseTheAudioSession();

				DestroyErrorObservers();
				DestroyPlayedToEndObserver();

				RateObserver?.Dispose();
				RateObserver = null;

				DestroyPlayerItemStatusObserver();

				Player.ReplaceCurrentItemWithPlayerItem(null);

				RemovePlayerObservers();

				Player.Dispose();
				Player = null;
			}

			streamResourceLoader?.Dispose();
			streamResourceLoader = null;

			// An event handler raised above (for example a StateChanged handler of the Pause()) can have set a source, whose update created a
			// new Metadata
			metaData?.Dispose();
			metaData = null;

			// Before the controller is disposed: the setter of a disposed wrapper silently does nothing
			ReleasePlayerViewControllerDelegate();

			PlayerViewController?.Dispose();
			PlayerViewController = null;
		}
	}

	private protected virtual partial ValueTask PlatformUpdateMetadataArtwork()
	{
		// Without an item there is no media: the media that is loaded later reads its artwork itself
		if (Player is null || metaData is null || PlayerItem is not AVPlayerItem playerItem)
		{
			return ValueTask.CompletedTask;
		}

		metaData.SetMetadataOfChangedArtwork(playerItem, MediaElement);

		// The poster keeps the previous artwork until the new image has loaded: awaiting UpdateMetadataArtwork waits for it
		return showsArtworkPoster ? new ValueTask(SetPoster(playerItem)) : ValueTask.CompletedTask;
	}

	static string GetStreamContentType(Stream stream)
	{
		// The file type header is 12 bytes long.
		if (stream is not { CanSeek: true, Length: >= 12 })
		{
			return StreamAssetResourceLoader.DefaultContentType;
		}

		var originalPosition = stream.Position;
		try
		{
			stream.Position = 0;
			var buffer = new byte[12];

			// Stream.Read may return fewer bytes than requested before the end of the stream
			var bytesRead = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);

			if (bytesRead >= 12)
			{
				// Check for MP4/M4V/MOV signature (ftyp box at offset 4)
				if (buffer[4] == 0x66 && buffer[5] == 0x74 && buffer[6] == 0x79 && buffer[7] == 0x70)
				{
					// Check specific brand
					var brand = System.Text.Encoding.ASCII.GetString(buffer, 8, 4);

					// Most iOS videos will be either mp4, m4v, or qt (QuickTime)
					// For AVFoundation, we should use UTI: "public.mpeg-4" or "com.apple.quicktime-movie"
					return brand.StartsWith("qt", StringComparison.Ordinal)
						? "com.apple.quicktime-movie"
						: StreamAssetResourceLoader.DefaultContentType;
				}
			}
		}
		finally
		{
			stream.Position = originalPosition;
		}

		// Default to MPEG-4 (MP4) - covers most cases
		// Using UTI format for iOS/macOS
		return "public.mpeg-4";
	}

	void UpdateAudioSessionForAudibility()
	{
		if (MediaElement.AudioInterruptionMode is Core.AudioInterruptionMode.InterruptWhenAudible && IsAudible != wasAudibleWhenApplied)
		{
			ApplyAudioInterruptionMode();
		}
	}

	void ApplyAudioInterruptionMode()
	{
		// DuckOthers lowers other apps' audio from the activation of the session to its deactivation, and Apple asks to duck only for a few
		// seconds: the session ducks while the media plays, and is deactivated, which brings the other apps' audio back up, while it doesn't
		var isDuckingPaused = MediaElement.AudioInterruptionMode is Core.AudioInterruptionMode.DuckOthers && !IsPlaybackRunning;
		wasAudibleWhenApplied = IsAudible;

		AVAudioSessionCategoryOptions? options;
		(var category, options) = MediaElement.AudioInterruptionMode switch
		{
			// Default makes MediaElement's call from before AudioInterruptionMode existed, which passes no options: on Mac Catalyst
			// that keeps options the app set itself, such as MixWithOthers, and passing them would change what existing apps hear
			Core.AudioInterruptionMode.Default => (AVAudioSessionCategory.Playback, null),
			Core.AudioInterruptionMode.MixWithOthers => (AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers),
			Core.AudioInterruptionMode.DuckOthers when isDuckingPaused => (AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers),
			Core.AudioInterruptionMode.DuckOthers => (AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.DuckOthers | AVAudioSessionCategoryOptions.MixWithOthers),
			Core.AudioInterruptionMode.NonInterrupting => (AVAudioSessionCategory.Ambient, (AVAudioSessionCategoryOptions)0),
			Core.AudioInterruptionMode.InterruptWhenAudible when !IsAudible => (AVAudioSessionCategory.Ambient, (AVAudioSessionCategoryOptions)0),
			_ => (AVAudioSessionCategory.Playback, (AVAudioSessionCategoryOptions?)0),
		};

		SetAudioSessionCategory(category, options, shouldUseTheSession: !isDuckingPaused);
		if (isDuckingPaused)
		{
			// Deactivated only if no other MediaElement still holds the shared session (see ReleaseTheAudioSession)
			ReleaseTheAudioSession();
		}
	}

	// Every mode but Default passes its options: SetCategory without them keeps the previous call's options on Mac Catalyst
	void SetAudioSessionCategory(AVAudioSessionCategory category, AVAudioSessionCategoryOptions? options, bool shouldUseTheSession)
	{
		var avSession = AVAudioSession.SharedInstance();
		var categoryError = options is AVAudioSessionCategoryOptions categoryOptions ? avSession.SetCategory(category, categoryOptions) : avSession.SetCategory(category);
		if (categoryError is not null)
		{
			Logger.LogWarning("Failed to set the audio session category {Category}: {Error}", category, categoryError.LocalizedDescription);
			return;
		}

		if (!shouldUseTheSession)
		{
			return;
		}

		if (category is AVAudioSessionCategory.Playback)
		{
			var activationError = avSession.SetActive(true);
			if (activationError is not null)
			{
				// The session wasn't activated, so this manager interrupted no app and mustn't count as holding the session
				Logger.LogWarning("{LogMessage}: {Error}", "Failed to activate the audio session", activationError.LocalizedDescription);
				return;
			}

			hasActivatedTheAudioSession = true;
		}

		if (!isHoldingTheAudioSession)
		{
			isHoldingTheAudioSession = true;
			Interlocked.Increment(ref managersHoldingTheAudioSession);
		}
	}

	static TimeSpan ConvertTime(CMTime cmTime) => TimeSpan.FromSeconds(double.IsNaN(cmTime.Seconds) ? 0 : cmTime.Seconds);

	// The seekable time ranges span the media, or the window of a live stream. Without any, only a position before the start of the media can
	// be clamped, to the start.
	static (CMTime Time, bool IsEnd) ClampToSeekableTimeRanges(AVPlayerItem item, TimeSpan position)
	{
		var time = new CMTime(Convert.ToInt64(position.TotalMilliseconds), 1000);
		var ranges = item.SeekableTimeRanges.Select(static value => value.CMTimeRangeValue).ToArray();
		if (ranges.Length is 0)
		{
			return (time < CMTime.Zero ? CMTime.Zero : time, false);
		}

		var start = ranges[0].Start;
		var end = ranges[0].Start + ranges[0].Duration;
		foreach (var range in ranges.Skip(1))
		{
			var rangeEnd = range.Start + range.Duration;
			start = range.Start < start ? range.Start : start;
			end = rangeEnd > end ? rangeEnd : end;
		}

		// The Duration is the end as a TimeSpan (ConvertTime), which the whole milliseconds of time can round down to before the end (a media of
		// 61061/30000 s, 2035.3667 ms, is sought as 2035 ms): a position at or after the end as a TimeSpan is the end too
		var isEnd = time >= end || (end.IsNumeric && position >= ConvertTime(end));

		return time < start ? (start, false) : isEnd ? (end, true) : (time, false);
	}

	static (int Width, int Height) GetVideoDimensions(AVPlayerItem avPlayerItem, AVAssetTrack? videoTrack)
	{
		if (videoTrack is null)
		{
			// HLS doesn't have tracks, try to get the dimensions this way
			return !avPlayerItem.PresentationSize.IsEmpty
				? ((int)avPlayerItem.PresentationSize.Width, (int)avPlayerItem.PresentationSize.Height)
				// If all else fails, just return 0, 0
				: (0, 0);
		}

		// Get the natural size of the video
		var size = videoTrack.NaturalSize;
		var preferredTransform = videoTrack.PreferredTransform;

		// Apply the preferred transform to get the correct dimensions
		var transformedSize = CGAffineTransform.CGRectApplyAffineTransform(new CGRect(CGPoint.Empty, size), preferredTransform);
		var width = Math.Abs(transformedSize.Width);
		var height = Math.Abs(transformedSize.Height);

		return ((int)width, (int)height);
	}

	static async Task<AVAssetTrack?> GetTrack(AVAsset asset, CancellationToken token)
	{
		var tracks = await asset.LoadTracksWithMediaTypeAsync(AVMediaTypes.Video.GetConstant() ?? "0").WaitAsync(token);

		return tracks.Count <= 0 ? null : tracks[0];
	}

	static async Task<bool> HasNoTracksToPlay(AVAsset asset, CancellationToken token)
	{
		try
		{
			await asset.LoadValuesTaskAsync([playableKey, tracksKey]).WaitAsync(token);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			return false;
		}

		// Playable is read first: reading Tracks creates the managed wrappers of the tracks, which only an asset that cannot play may get
		// here (the video track of playable media is loaded with LoadTracksWithMediaTypeAsync once it is ready)
		return asset.StatusOfValue(playableKey, out _) is AVKeyValueStatus.Loaded
			&& asset.StatusOfValue(tracksKey, out _) is AVKeyValueStatus.Loaded
			&& !asset.Playable
			&& asset.Tracks.Length is 0;
	}

	AVAsset? CreateAsset()
	{
		AVAsset? asset = null;
		if (MediaElement.Source is UriMediaSource uriMediaSource)
		{
			var uri = uriMediaSource.Uri;
			if (!string.IsNullOrWhiteSpace(uri?.AbsoluteUri))
			{
				var nsUrl = new NSUrl(uri.AbsoluteUri);
				var headers = uriMediaSource.HttpHeaders;
				if (headers.Count > 0)
				{
					var pairs = headers.ToArray();
					var nativeHeaders = NSDictionary.FromObjectsAndKeys(
						pairs.Select(p => p.Value).ToArray<object>(),
						pairs.Select(p => p.Key).ToArray<object>());
					var options = new NSDictionary("AVURLAssetHTTPHeaderFieldsKey", nativeHeaders);
					asset = new AVUrlAsset(nsUrl, new AVUrlAssetOptions(options));
				}
				else
				{
					asset = AVAsset.FromUrl(nsUrl);
				}
			}
		}
		else if (MediaElement.Source is FileMediaSource fileMediaSource)
		{
			var uri = fileMediaSource.Path;

			if (!string.IsNullOrWhiteSpace(uri))
			{
				asset = AVAsset.FromUrl(NSUrl.CreateFileUrl(uri));
			}
		}
		else if (MediaElement.Source is ResourceMediaSource resourceMediaSource)
		{
			var path = resourceMediaSource.Path;

			if (!string.IsNullOrWhiteSpace(path) && Path.HasExtension(path))
			{
				string directory = Path.GetDirectoryName(path) ?? "";
				string filename = Path.GetFileNameWithoutExtension(path);
				string extension = Path.GetExtension(path)[1..];
				var url = NSBundle.MainBundle.GetUrlForResource(filename,
					extension, directory);

				if (url is not null)
				{
					asset = AVAsset.FromUrl(url);
				}
				else
				{
					Logger.LogWarning("Resource file was not found.");
				}
			}
			else
			{
				Logger.LogWarning("Invalid file path for ResourceMediaSource.");
			}
		}
		else if (MediaElement.Source is StreamMediaSource streamMediaSource)
		{
			if (streamMediaSource.Stream is not null)
			{
				// Create a custom URL scheme for the stream
				var streamUrl = new NSUrl("stream://media");

				// Create an AVURLAsset with the custom scheme
				var urlAsset = new AVUrlAsset(streamUrl);

				// A stream that cannot be read throws here: the new source fails instead of the previous media staying in the player.
				streamResourceLoader?.Dispose();
				streamResourceLoader = null;
				streamResourceLoader = new StreamAssetResourceLoader(streamMediaSource.Stream, GetStreamContentType(streamMediaSource.Stream));

				// Assign the resource loader delegate to a serial background queue to avoid blocking the UI thread
				var resourceLoaderQueue = new DispatchQueue("CommunityToolkit.Maui.MediaElement.StreamResourceLoader");
				urlAsset.ResourceLoader.SetDelegate(streamResourceLoader, resourceLoaderQueue);

				asset = urlAsset;
			}
		}
		else if (MediaElement.Source is not null)
		{
			throw new NotSupportedException($"{MediaElement.Source.GetType().FullName} is not yet supported for {nameof(MediaElement.Source)}");
		}

		return asset;
	}

	void AddPlayerObservers(NSKeyValueObservingOptions options)
	{
		if (Player is null)
		{
			return;
		}

		// Overwriting a live observer would only log "observer object was not disposed" and leave its registration on the old player
		RemovePlayerObservers();

		MutedObserver = Player.AddObserver("muted", options, MutedChanged);
		VolumeObserver = Player.AddObserver("volume", options, VolumeChanged);
		StatusObserver = Player.AddObserver("status", options, StatusChanged);
		TimeControlStatusObserver = Player.AddObserver("timeControlStatus", options, TimeControlStatusChanged);
		// The time passed to the block can be older than a seek made in the same turn, so PlatformUpdatePosition reads the player
		periodicTimeObserver = (Player, Player.AddPeriodicTimeObserver(positionUpdateInterval, DispatchQueue.MainQueue, _ => PlatformUpdatePosition()));
	}

	void RemovePlayerObservers()
	{
		if (periodicTimeObserver is (AVPlayer observedPlayer, NSObject token))
		{
			observedPlayer.RemoveTimeObserver(token);
			token.Dispose();
			periodicTimeObserver = null;
		}

		MutedObserver?.Dispose();
		MutedObserver = null;
		VolumeObserver?.Dispose();
		VolumeObserver = null;
		StatusObserver?.Dispose();
		StatusObserver = null;
		TimeControlStatusObserver?.Dispose();
		TimeControlStatusObserver = null;
	}

	void ReleaseTheAudioSession()
	{
		if (!isHoldingTheAudioSession)
		{
			return;
		}

		isHoldingTheAudioSession = false;
		if (Interlocked.Decrement(ref managersHoldingTheAudioSession) > 0 || !hasActivatedTheAudioSession)
		{
			return;
		}

		hasActivatedTheAudioSession = false;

		// The session interrupted other apps' audio when it was activated (SetAudioSessionCategory): NotifyOthersOnDeactivation lets an app
		// that paused for it, such as a music app, resume
		var deactivationError = AVAudioSession.SharedInstance().SetActive(false, AVAudioSessionSetActiveOptions.NotifyOthersOnDeactivation);
		if (deactivationError is not null)
		{
			Logger.LogWarning("{LogMessage}: {Error}", "Failed to deactivate the audio session", deactivationError.LocalizedDescription);
		}
	}

	void ReleasePreviousPlayer()
	{
		RateObserver?.Dispose();
		RateObserver = null;
		RemovePlayerObservers();

		// Its remote command handlers target the player that is released below
		metaData?.Dispose();
		metaData = null;

		if (Player is null)
		{
			return;
		}

		DestroyPlayerItemStatusObserver();
		Player.ReplaceCurrentItemWithPlayerItem(null);
		Player.Dispose();
		Player = null;
	}

	void ReplacePlayer(AVPlayer unusablePlayer)
	{
		RemovePlayerObservers();

		metaData?.Dispose();
		metaData = null;

		var player = new AVPlayer
		{
			Muted = unusablePlayer.Muted,
			Volume = unusablePlayer.Volume
		};
		if (OperatingSystem.IsIOSVersionAtLeast(16))
		{
			player.DefaultRate = unusablePlayer.DefaultRate;
		}

		Player = player;
		if (PlayerViewController is not null)
		{
			PlayerViewController.Player = player;
		}

		// The Initial notification of the new player's Unknown status would report Stopped while the source is Opening
		AddPlayerObservers(NSKeyValueObservingOptions.New);

		unusablePlayer.ReplaceCurrentItemWithPlayerItem(null);
		unusablePlayer.Dispose();
	}

	// Starts the update of the poster, which replaces an update that is still loading its image
	Task SetPoster(AVPlayerItem playerItem) => PosterUpdateTask = UpdatePoster(playerItem, ReplaceMetadataArtworkUpdate());

	// Runs on the main thread, except the load of the image: a download (up to its timeout) or a large file would block it
	async Task UpdatePoster(AVPlayerItem playerItem, CancellationToken token)
	{
		try
		{
			// An item without any track shows no poster. The artwork is resolved here, on the main thread; the image (and the read of a stream
			// artwork, which Now Playing shares) loads off it
			if (metaData is not Metadata metadata
				|| playerItem.Asset.Tracks.Length == 0
				|| PlayerViewController?.View is null
				|| PlayerViewController.ContentOverlayView is null
				|| metadata.ResolveArtwork(MediaElement) is not ResolvedArtwork artwork)
			{
				RemovePoster();
				return;
			}

			var image = await Task.Run(() => metadata.LoadImage(artwork, token), token);

			// A newer source or artwork has replaced this update while the image loaded: showing it would bring back the previous artwork
			if (token.IsCancellationRequested || !ReferenceEquals(PlayerItem, playerItem) || PlayerViewController?.ContentOverlayView is not UIView overlay)
			{
				return;
			}

			RemovePoster();

			// Artwork that cannot be read or decoded shows no poster (an image without a size has no aspect ratio to keep), which LoadImage logs
			if (image is null)
			{
				return;
			}

			var imageView = new UIImageView(image)
			{
				ContentMode = UIViewContentMode.ScaleAspectFit,
				TranslatesAutoresizingMaskIntoConstraints = false,
				ClipsToBounds = true,
				AutoresizingMask = UIViewAutoresizing.FlexibleDimensions
			};

			overlay.AddSubview(imageView);
			NSLayoutConstraint.ActivateConstraints(
			[
				imageView.CenterXAnchor.ConstraintEqualTo(overlay.CenterXAnchor),
				imageView.CenterYAnchor.ConstraintEqualTo(overlay.CenterYAnchor),
				imageView.WidthAnchor.ConstraintLessThanOrEqualTo(overlay.WidthAnchor),
				imageView.HeightAnchor.ConstraintLessThanOrEqualTo(overlay.HeightAnchor),

				// Maintain the aspect ratio
				imageView.WidthAnchor.ConstraintEqualTo(imageView.HeightAnchor, image.Size.Width / image.Size.Height)
			]);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			// A newer source or artwork replaced this update before its image started to load
		}
		catch (Exception exception)
		{
			// A poster that cannot be shown is no failure of the media, which keeps the poster it has
			Logger.LogWarning(exception, "Unable to set the poster from the metadata artwork");
		}
	}

	void RemovePoster() => PlayerViewController?.ContentOverlayView?.Subviews.FirstOrDefault()?.RemoveFromSuperview();

	void VolumeChanged(NSObservedChange e)
	{
		if (Player is null)
		{
			return;
		}

		// Like PlatformUpdateVolume, a change to or from 0 is always applied: InterruptWhenAudible follows it
		var volumeDiff = Math.Abs(Player.Volume - MediaElement.Volume);
		if (volumeDiff > 0.01 || (Player.Volume is 0f) != (MediaElement.Volume is 0.0))
		{
			MediaElement.Volume = Player.Volume;
		}
	}


	void MutedChanged(NSObservedChange e)
	{
		if (Player is null)
		{
			return;
		}

		MediaElement.ShouldMute = Player.Muted;
	}

	void AddErrorObservers()
	{
		DestroyErrorObservers();

		ItemFailedToPlayToEndTimeObserver = AVPlayerItem.Notifications.ObserveItemFailedToPlayToEndTime(ErrorOccurred);
		PlaybackStalledObserver = AVPlayerItem.Notifications.ObservePlaybackStalled(ErrorOccurred);
		ErrorObserver = AVPlayerItem.Notifications.ObserveNewErrorLogEntry(ErrorOccurred);
	}

	void AddPlayedToEndObserver()
	{
		DestroyPlayedToEndObserver();

		PlayedToEndObserver = AVPlayerItem.Notifications.ObserveDidPlayToEndTime(PlayedToEnd);
	}

	void DestroyErrorObservers()
	{
		ItemFailedToPlayToEndTimeObserver?.Dispose();
		PlaybackStalledObserver?.Dispose();
		ErrorObserver?.Dispose();
	}

	void DestroyPlayedToEndObserver()
	{
		PlayedToEndObserver?.Dispose();
	}

	void DestroyPlayerItemStatusObserver()
	{
		CurrentItemErrorObserver?.Dispose();
		CurrentItemErrorObserver = null;

		playerItemCancellationTokenSource?.Cancel();
		playerItemCancellationTokenSource?.Dispose();
		playerItemCancellationTokenSource = null;

		CancelMetadataArtworkUpdate();
	}


	async ValueTask PlayerItemStatusChanged(AVPlayerItem playerItem, CancellationToken token)
	{
		if (token.IsCancellationRequested)
		{
			return;
		}

		switch (playerItem.Status)
		{
			case AVPlayerItemStatus.ReadyToPlay:
				if (hasMediaOpened || hasMediaFailed)
				{
					return;
				}

				hasMediaOpened = true;

				// The video track is only used for the dimensions and the poster, so failing to load it must not prevent MediaOpened
				AVAssetTrack? videoTrack = null;
				var didLoadTracks = false;
				try
				{
					videoTrack = await GetTrack(playerItem.Asset, token);
					didLoadTracks = true;
				}
				catch (OperationCanceledException) when (token.IsCancellationRequested)
				{
					return;
				}
				catch (Exception ex)
				{
					Logger.LogWarning(ex, "{LogMessage}", "Failed to load the video track; using the presentation size instead.");
				}

				if (token.IsCancellationRequested)
				{
					return;
				}

				// iOS 16.4 can make the item of media without any track ReadyToPlay, though there is nothing to play
				var hasNoTracksToPlay = didLoadTracks && videoTrack is null && await HasNoTracksToPlay(playerItem.Asset, token);

				// The item can fail while its tracks are loading
				if (token.IsCancellationRequested || Player is null || playerItem.Status is not AVPlayerItemStatus.ReadyToPlay)
				{
					return;
				}

				if (hasNoTracksToPlay)
				{
					ReportMediaFailure(noTracksToPlayMessage);
					return;
				}

				// Event handlers raised below run synchronously and may change the source or disconnect the handler, which cancels the token
				(MediaElement.MediaWidth, MediaElement.MediaHeight) = GetVideoDimensions(playerItem, videoTrack);

				// Handles CMTime.Indefinite durations (e.g. HLS/live) via the seekable range
				PlatformUpdatePosition();
				if (token.IsCancellationRequested)
				{
					return;
				}

				// Start playback before raising MediaOpened so a Pause(), Stop() or SeekTo() from a MediaOpened handler isn't overridden. A Speed
				// of 0 pauses the media (PlatformUpdateSpeed): Play() would start it at the default rate, which RateChanged would make the Speed
				if (MediaElement.ShouldAutoPlay && MediaElement.Speed is not 0)
				{
					// Start at the requested Speed with a single rate change. Play() followed by setting Rate changes the rate twice,
					// and RateChanged, which copies the player's rate into Speed, then keeps switching Speed between 1 and the requested value
					PlayAtSpeed();
					if (token.IsCancellationRequested)
					{
						return;
					}
				}

				MediaElement.CurrentStateChanged(Player.TimeControlStatus switch
				{
					AVPlayerTimeControlStatus.Playing => MediaElementState.Playing,
					AVPlayerTimeControlStatus.WaitingToPlayAtSpecifiedRate => MediaElementState.Buffering,
					_ => MediaElementState.Paused
				});
				if (token.IsCancellationRequested)
				{
					return;
				}

				MediaElement.MediaOpened();

				if (!token.IsCancellationRequested && didLoadTracks && videoTrack is null)
				{
					showsArtworkPoster = true;
					await SetPoster(playerItem);
				}

				break;

			case AVPlayerItemStatus.Failed:
				var error = playerItem.Error;
				var message = error is not null
					? $"{error.LocalizedDescription} - {error.LocalizedFailureReason}"
					: "AVPlayerItem failed.";

				ReportMediaFailure(message);
				break;

			case AVPlayerItemStatus.Unknown:
				// Most iOS versions, including 15.5, 17 and 18, leave the item of media without any track Unknown (iOS 16.4 can make it ReadyToPlay), so such media
				// would be neither opened nor failed. The tracks of media that cannot be read fail to load instead, and its item fails.
				var hasNoTracks = await HasNoTracksToPlay(playerItem.Asset, token);

				if (!token.IsCancellationRequested && Player is not null && playerItem.Status is AVPlayerItemStatus.Unknown && hasNoTracks)
				{
					ReportMediaFailure(noTracksToPlayMessage);
				}

				break;
		}
	}

	void ReportMediaFailure(string message, Exception? exception = null)
	{
		hasMediaFailed = true;

		// Only media that opens gets a size: a failed source must not keep the size of the previous media
		MediaElement.MediaWidth = MediaElement.MediaHeight = 0;

		MediaElement.MediaFailed(new MediaFailedEventArgs(message));
		Logger.LogError(exception, "{LogMessage}", message);
	}

	void OnPlayerItemStatusChangedException(Exception exception)
	{
		Logger.LogError(exception, "{LogMessage}", "Failed to handle AVPlayerItem status change.");
	}

	void StatusChanged(NSObservedChange obj)
	{
		if (Player is null)
		{
			return;
		}

		var newState = Player.Status switch
		{
			AVPlayerStatus.Unknown => MediaElementState.Stopped,

			// The player can become ready after its item was removed (a cleared source) or while its item cannot be played (it failed,
			// or it has no tracks, which iOS 16.4 reports as ready): only media that is ready to play is paused
			AVPlayerStatus.ReadyToPlay when PlayerItem?.Status is AVPlayerItemStatus.ReadyToPlay && !hasMediaFailed => MediaElementState.Paused,
			AVPlayerStatus.Failed => MediaElementState.Failed,
			_ => MediaElement.CurrentState
		};

		MediaElement.CurrentStateChanged(newState);
	}


	void TimeControlStatusChanged(NSObservedChange obj)
	{
		// Before the checks below: media that failed while it played no longer does, and must let the audio of other apps come back up
		if (MediaElement.AudioInterruptionMode is Core.AudioInterruptionMode.DuckOthers && Player is not null)
		{
			ApplyAudioInterruptionMode();
		}

		if (Player is null || Player.Status is AVPlayerStatus.Unknown
						   || Player.CurrentItem?.Error is not null)
		{
			return;
		}

		var newState = Player.TimeControlStatus switch
		{
			AVPlayerTimeControlStatus.Paused => MediaElementState.Paused,
			AVPlayerTimeControlStatus.Playing => MediaElementState.Playing,
			AVPlayerTimeControlStatus.WaitingToPlayAtSpecifiedRate => MediaElementState.Buffering,
			_ => MediaElement.CurrentState
		};

		metaData?.SetMetadata(PlayerItem, MediaElement);

		MediaElement.CurrentStateChanged(newState);
	}


	void ErrorOccurred(object? sender, NSNotificationEventArgs args)
	{
		string message;

		// The observers receive the notifications of every AVPlayerItem in the app: those of another player's item are not this media's
		if (args.Notification?.Object is AVPlayerItem notifiedItem && !notifiedItem.Equals(Player?.CurrentItem))
		{
			return;
		}

		var error = Player?.CurrentItem?.Error;
		if (error is not null)
		{
			message = error.LocalizedDescription;

			MediaElement.MediaFailed(new MediaFailedEventArgs(message));
			Logger.LogError("{LogMessage}", message);
		}
		else
		{
			// Non-fatal error, just log
			message = args.Notification?.ToString() ??
					  "Media playback failed for an unknown reason.";

			Logger.LogWarning("{LogMessage}", message);
		}
	}


	void PlayedToEnd(object? sender, NSNotificationEventArgs args)
	{
		if (args.Notification.Object != PlayerViewController?.Player?.CurrentItem || Player is null)
		{
			return;
		}

		if (MediaElement.ShouldLoopPlayback)
		{
			PlayerViewController?.Player?.Seek(CMTime.Zero);
			PlayAtSpeed();
		}
		else
		{
			try
			{
				DispatchQueue.MainQueue.DispatchAsync(MediaElement.MediaEnded);
			}
			catch (Exception e)
			{
				Logger.LogWarning(e, "{LogMessage}", $"Failed to play media to end.");
			}
		}
	}


	void RateChanged(object? sender, NSNotificationEventArgs args)
	{
		// The observer receives the rate changes of every AVPlayer in the app
		if (Player is not AVPlayer player || !ReferenceEquals(args.Notification?.Object, player))
		{
			return;
		}

		// The notification is disposed once this handler returns (NSNotificationCenter.AddObserver), so the dispatched update only uses the player
		if (Dispatcher.IsDispatchRequired)
		{
			Dispatcher.Dispatch(() => UpdateSpeedFromRate(player));
			return;
		}

		UpdateSpeedFromRate(player);
	}

	void UpdateSpeedFromRate(AVPlayer player)
	{
		// A dispatched update can run after the player was disposed. AVPlayer reports a rate of 0 while paused, that is not a change of the requested Speed
		if (!ReferenceEquals(player, Player) || player.Rate is 0)
		{
			return;
		}

		if (!AreFloatingPointNumbersEqual(MediaElement.Speed, player.Rate))
		{
			MediaElement.Speed = player.Rate;
		}

		metaData?.PublishPlaybackRate(MediaElement.Speed);
	}

	void PlayAtSpeed()
	{
		// A player without media that is told to play waits for media, which would be reported as Buffering although there is no Source
		if (Player is null || PlayerItem is null)
		{
			return;
		}

		// AVPlayer.Play() starts playback at its default rate (1 unless PlatformUpdateSpeed set it), setting the rate starts playback at the requested Speed
		if (MediaElement.Speed is 0)
		{
			Player.Play();
		}
		else
		{
			Player.Rate = (float)MediaElement.Speed;
		}
	}

	void OnFullScreenStateChanged(object? sender, FullScreenStateChangedEventArgs e)
	{
		ReportFullScreenState(e.NewState);
	}

	void OnPictureInPictureEnded(object? sender, EventArgs e)
	{
		PlatformUpdateShouldAllowPictureInPicture();
	}

	void ReleasePlayerViewControllerDelegate()
	{
		if (playerViewControllerDelegate is null)
		{
			return;
		}

		// The controller can outlive this manager, so it must not keep pointing at a disposed delegate
		PlayerViewController?.Delegate = null;
		playerViewControllerDelegate.FullScreenStateChanged -= OnFullScreenStateChanged;
		playerViewControllerDelegate.PictureInPictureEnded -= OnPictureInPictureEnded;
		playerViewControllerDelegate.Dispose();
		playerViewControllerDelegate = null;
	}
}

// Only the callbacks overridden here are exported to Objective-C, so AVKit keeps its own behavior for the others: it dismisses its full-screen
// player when picture-in-picture starts, and it restores no user interface when picture-in-picture stops
sealed class PlayerViewControllerDelegate(ILogger logger) : AVPlayerViewControllerDelegate
{
	readonly WeakEventManager eventManager = new();

	MediaElementScreenState screenState = MediaElementScreenState.Default;
	bool isFullScreenPresented;

	internal event EventHandler<FullScreenStateChangedEventArgs> FullScreenStateChanged
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	internal event EventHandler PictureInPictureEnded
	{
		add => eventManager.AddEventHandler(value);
		remove => eventManager.RemoveEventHandler(value);
	}

	// From WillStart until DidStop or FailedToStart
	internal bool IsPictureInPictureActive { get; private set; }

	public override void WillBeginFullScreenPresentation(AVPlayerViewController playerViewController, IUIViewControllerTransitionCoordinator coordinator) =>
		UpdateFullScreenPresentationAfterTransition(coordinator, isPresented: true);

	public override void WillEndFullScreenPresentation(AVPlayerViewController playerViewController, IUIViewControllerTransitionCoordinator coordinator) =>
		UpdateFullScreenPresentationAfterTransition(coordinator, isPresented: false);

	public override void WillStartPictureInPicture(AVPlayerViewController playerViewController)
	{
		IsPictureInPictureActive = true;
	}

	public override void DidStartPictureInPicture(AVPlayerViewController playerViewController)
	{
		IsPictureInPictureActive = true;
		ReportScreenState(MediaElementScreenState.PictureInPicture);
	}

	public override void FailedToStartPictureInPicture(AVPlayerViewController playerViewController, NSError error)
	{
		logger.LogWarning("{LogMessage}: {Error}", "Picture-in-picture failed to start", error.LocalizedDescription);
		EndPictureInPicture();
	}

	// AVKit can call it more than once: a second call finds the state already reported
	public override void DidStopPictureInPicture(AVPlayerViewController playerViewController) => EndPictureInPicture();

	// AVKit calls these before the transition runs, and the user can cancel an interactive one (a swipe down released early), so the state
	// changes only in the completion, when the transition wasn't cancelled. The bool only says whether the animation block was queued; Apple
	// says the completion can still run when it is false. The animation block isn't null: the binding throws ArgumentNullException for null,
	// which inside WillBeginFullScreenPresentation would end the app.
	void UpdateFullScreenPresentationAfterTransition(IUIViewControllerTransitionCoordinator coordinator, bool isPresented)
	{
		coordinator.AnimateAlongsideTransition(static _ => { }, context =>
		{
			if (!context.IsCancelled)
			{
				UpdateFullScreenPresentation(isPresented);
			}
		});
	}

	// From full screen, AVKit ends its full-screen player after DidStartPictureInPicture, about half a second later: reported, it would say
	// Default while picture-in-picture still shows. Full screen is only remembered then, and counts again once picture-in-picture has ended.
	void UpdateFullScreenPresentation(bool isPresented)
	{
		isFullScreenPresented = isPresented;

		if (!IsPictureInPictureActive)
		{
			ReportScreenState(isPresented ? MediaElementScreenState.FullScreen : MediaElementScreenState.Default);
		}
	}

	void EndPictureInPicture()
	{
		IsPictureInPictureActive = false;
		ReportScreenState(isFullScreenPresented ? MediaElementScreenState.FullScreen : MediaElementScreenState.Default);
		eventManager.HandleEvent(this, EventArgs.Empty, nameof(PictureInPictureEnded));
	}

	void ReportScreenState(MediaElementScreenState newState)
	{
		if (newState == screenState)
		{
			return;
		}

		var previousState = screenState;
		screenState = newState;
		eventManager.HandleEvent(this, new FullScreenStateChangedEventArgs(previousState, newState), nameof(FullScreenStateChanged));
	}
}