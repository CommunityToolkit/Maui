using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Android.App;
using Android.Content;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Media3.Common;
using AndroidX.Media3.Common.Text;
using AndroidX.Media3.Common.Util;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.ExoPlayer.Source;
using AndroidX.Media3.Session;
using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Core.Extensions;
using CommunityToolkit.Maui.Media.Services;
using CommunityToolkit.Maui.Services;
using CommunityToolkit.Maui.Views;
using Java.Net;
using Microsoft.Extensions.Logging;
using AudioAttributes = AndroidX.Media3.Common.AudioAttributes;
using DeviceInfo = AndroidX.Media3.Common.DeviceInfo;
using MediaMetadata = AndroidX.Media3.Common.MediaMetadata;

namespace CommunityToolkit.Maui.Core.Views;

public partial class MediaManager : Java.Lang.Object, IPlayerListener
{
	const int idleState = 1;
	const int bufferState = 2;
	const int readyState = 3;
	const int endedState = 4;

	static int managersBoundToTheService;

	const string mediaOpenedHandlerFailure = $"A {nameof(MediaElement.MediaOpened)} handler threw an exception";

	const string serviceStartFailure = $"Android refused to start {nameof(MediaControlsService)}, the foreground service of the media notification, so the media plays without the notification";

	const long positionUpdateIntervalMilliseconds = 200;

	// Device tests swap in a context whose start or bind of the service fails, which the application context never does for the declared service
	internal static Context? ServiceContextOverride { get; set; }

	static Context ServiceContext => ServiceContextOverride ?? global::Android.App.Application.Context;

	readonly HttpClient client = new();
	readonly SemaphoreSlim seekToSemaphoreSlim = new(1, 1);
	bool isAndroidForegroundServiceEnabled = false;
	bool isDisposed;

	// The media opens once, the first time the player is ready with it. A failed load keeps waiting: a Play() that prepares the player again
	// can still open the media.
	bool isWaitingForMediaToOpen;

	// ExoPlayer reports a change of PlayWhenReady that a handler of the opening media made only after the callback that opened the media, which
	// must open in the state the player is then in (see OpenMedia)
	bool isMediaOpenWaitingForPlayWhenReady;

	double? previousSpeed;

	TaskCompletionSource? seekToTaskCompletionSource;
	CancellationTokenSource? cancellationTokenSource;

	// Media3 raises no event while the position advances: the manager reads the position on the player's looper
	// while the media plays (OnIsPlayingChanged). The looper holds the update only while it is posted, and Dispose removes it.
	global::Android.OS.Handler? positionUpdateHandler;
	Java.Lang.Runnable? positionUpdate;

	MediaSession? session;
	BoundServiceConnection? connection;
	StreamDataSourceFactory? currentStreamDataSourceFactory;

	/// <summary>
	/// The platform native counterpart of <see cref="MediaElement"/>.
	/// </summary>
	protected PlayerView? PlayerView { get; set; }

	/// <summary>
	/// Occurs when ExoPlayer changes the playback parameters.
	/// </summary>
	/// <paramref name="playbackParameters">Object containing the new playback parameter values.</paramref>
	/// <remarks>
	/// This is part of the <see cref="IPlayerListener"/> implementation.
	/// While this method does not seem to have any references, it's invoked at runtime.
	/// </remarks>
	public void OnPlaybackParametersChanged(PlaybackParameters? playbackParameters)
	{
		if (playbackParameters is null || AreFloatingPointNumbersEqual(playbackParameters.Speed, MediaElement.Speed))
		{
			return;
		}

		MediaElement.Speed = playbackParameters.Speed;
	}

	public void UpdateNotifications()
	{
		if (connection?.Binder?.Service is null || !isAndroidForegroundServiceEnabled)
		{
			return;
		}

		if (session is not null && Player is not null)
		{
			connection.Binder.Service.UpdateNotifications(session, Player);
		}
	}

	/// <summary>
	/// Occurs when ExoPlayer changes the player state.
	/// </summary>
	/// <paramref name="playWhenReady">Indicates whether the player should start playing the media whenever the media is ready.</paramref>
	/// <paramref name="playbackState">The state that the player has transitioned to.</paramref>
	/// <remarks>
	/// This is part of the <see cref="IPlayerListener"/> implementation.
	/// While this method does not seem to have any references, it's invoked at runtime.
	/// </remarks>
	public void OnPlayerStateChanged(bool playWhenReady, int playbackState)
	{
		if (Player is null || MediaElement.Source is null)
		{
			return;
		}

		// ExoPlayer reports Media3's Player.STATE_* values (idleState to endedState), not android.media.session.PlaybackState values: the
		// PlaybackState arms only map the values that are not Media3 states.
		var newState = playbackState switch
		{
			// ExoPlayer is idle until a source is prepared: a source that is opening has not stopped, and a failed one stays failed
			idleState => MediaElement.CurrentState is MediaElementState.Opening or MediaElementState.Failed
				? MediaElement.CurrentState
				: MediaElementState.Stopped,

			bufferState => MediaElementState.Buffering,

			readyState => playWhenReady
				? MediaElementState.Playing
				: MediaElementState.Paused,

			endedState => MediaElementState.Stopped,

			PlaybackState.StateRewinding
				or PlaybackState.StateSkippingToNext
				or PlaybackState.StateSkippingToPrevious
				or PlaybackState.StateSkippingToQueueItem => playWhenReady
					? MediaElementState.Playing
					: MediaElementState.Paused,

			PlaybackState.StateConnecting
				or PlaybackState.StateBuffering => MediaElementState.Buffering,

			PlaybackState.StateNone => MediaElementState.None,

			PlaybackState.StateError => MediaElementState.Failed,

			_ => MediaElementState.None,
		};

		// The media waits for a change of PlayWhenReady only while the player stays ready. A player that is no longer ready (a handler stopped
		// it, or it buffers) opens the media at its next ready state through OnPlaybackStateChanged, after that state completed a pending seek:
		// opening it here first would run MediaOpened before that seek completes, and complete a seek made by a MediaOpened handler instead.
		// The media itself still waits to open (isWaitingForMediaToOpen).
		if (playbackState is not readyState)
		{
			isMediaOpenWaitingForPlayWhenReady = false;
		}

		MediaElement.CurrentStateChanged(newState);
		if (playbackState is readyState)
		{
			MediaElement.Duration = TimeSpan.FromMilliseconds(Player.Duration < 0 ? 0 : Player.Duration);
			MediaElement.Position = TimeSpan.FromMilliseconds(Player.CurrentPosition < 0 ? 0 : Player.CurrentPosition);

			if (isMediaOpenWaitingForPlayWhenReady && isWaitingForMediaToOpen && cancellationTokenSource is { IsCancellationRequested: false } sourceTokenSource && Player?.PlaybackState is readyState)
			{
				OpenMedia(sourceTokenSource);
			}
		}
	}

	/// <summary>
	/// Creates the corresponding platform view of <see cref="MediaElement"/> on Android.
	/// </summary>
	/// <returns>The platform native counterpart of <see cref="MediaElement"/>.</returns>
	/// <exception cref="NullReferenceException">Thrown when <see cref="Context"/> is <see langword="null"/> or when the platform view could not be created.</exception>
	[MemberNotNull(nameof(Player), nameof(PlayerView), nameof(session))]
	public (PlatformMediaElement platformView, PlayerView PlayerView) CreatePlatformView(AndroidViewType androidViewType, bool isAndroidServiceEnabled)
	{
		Player = new ExoPlayerBuilder(MauiContext.Context).Build() ?? throw new InvalidOperationException("Player cannot be null");
		Player.AddListener(this);
		this.isAndroidForegroundServiceEnabled = isAndroidServiceEnabled;
		if (androidViewType is AndroidViewType.SurfaceView)
		{
			PlayerView = new PlayerView(MauiContext.Context)
			{
				Player = Player,
				UseController = false,
				ControllerAutoShow = false,
				LayoutParameters = new RelativeLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
			};
		}
		else if (androidViewType is AndroidViewType.TextureView)
		{
			if (MauiContext.Context?.Resources is null)
			{
				throw new InvalidOperationException("Unable to retrieve Android Resources");
			}

			var resources = MauiContext.Context.Resources;
			var xmlResource = resources.GetXml(Microsoft.Maui.Resource.Layout.textureview);
			xmlResource.Read();

			var attributes = Xml.AsAttributeSet(xmlResource)!;

			PlayerView = new PlayerView(MauiContext.Context, attributes)
			{
				Player = Player,
				UseController = false,
				ControllerAutoShow = false,
				LayoutParameters = new RelativeLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent)
			};
		}
		else
		{
			throw new NotSupportedException($"{androidViewType} is not yet supported");
		}

		var mediaSession = new MediaSession.Builder(Platform.AppContext, Player);
		mediaSession.SetId(Convert.ToBase64String(Guid.NewGuid().ToByteArray())[..8]);

		session ??= mediaSession.Build() ?? throw new InvalidOperationException("Session cannot be null");
		ArgumentNullException.ThrowIfNull(session.Id);

		return (Player, PlayerView);
	}

	/// <summary>
	/// Occurs when ExoPlayer changes the playback state.
	/// </summary>
	/// <paramref name="playbackState">The state that the player has transitioned to.</paramref>
	/// <remarks>
	/// This is part of the <see cref="IPlayerListener"/> implementation.
	/// While this method does not seem to have any references, it's invoked at runtime.
	/// </remarks>
	public void OnPlaybackStateChanged(int playbackState)
	{
		if (MediaElement.Source is null)
		{
			return;
		}

		MediaElementState newState = MediaElement.CurrentState;
		switch (playbackState)
		{
			case bufferState:
				newState = MediaElementState.Buffering;
				break;
			case endedState:
				// MediaEnded() applies Stopped before it raises the event. A handler that sets another Source leaves it Opening
				MediaElement.MediaEnded();
				newState = MediaElement.CurrentState;
				break;
		}

		MediaElement.CurrentStateChanged(newState);

		if (playbackState is not readyState)
		{
			return;
		}

		// The seek completes after the state is applied: its SeekCompleted handler, which can run here, can pause or play the player, and the
		// state of before the handler must not overwrite what the handler did
		seekToTaskCompletionSource?.TrySetResult();

		// Like iOS, Mac Catalyst and Windows, the MediaElement opens its media when the player has loaded it and can play it: the first time the
		// player is ready after the update of the source handed the media to it, not before (when the duration is not known yet) and not for
		// media that fails to load. ExoPlayer reports the ready state through OnPlayerStateChanged first, which set Playing or Paused already.
		// ExoPlayer delivers the callbacks of one change one after the other, so a handler of Playing or Paused (or of this state change) can
		// have set another source, whose media the player is now loading: this ready state is then that of the replaced media, and the media
		// of the new source opens when the player is ready with it. Completing the seek can run a SeekCompleted handler that disconnects the
		// handler, which releases the player and cancels the token of the source: the media no longer opens, and the player is not read.
		if (isWaitingForMediaToOpen && cancellationTokenSource is { IsCancellationRequested: false } sourceTokenSource && Player?.PlaybackState is readyState)
		{
			OpenMedia(sourceTokenSource);
		}
	}

	/// <summary>
	/// Occurs when ExoPlayer encounters an error.
	/// </summary>
	/// <paramref name="error">An instance of <seealso cref="PlaybackException"/> containing details of the error.</paramref>
	/// <remarks>
	/// This is part of the <see cref="IPlayerListener"/> implementation.
	/// While this method does not seem to have any references, it's invoked at runtime.
	/// </remarks>
	public void OnPlayerError(PlaybackException? error)
	{
		var errorMessage = string.Empty;
		var errorCode = string.Empty;
		var errorCodeName = string.Empty;

		if (!string.IsNullOrWhiteSpace(error?.LocalizedMessage))
		{
			errorMessage = $"Error message: {error.LocalizedMessage}";
		}

		if (error?.ErrorCode is not null)
		{
			errorCode = $"Error code: {error.ErrorCode}";
		}

		if (!string.IsNullOrWhiteSpace(error?.ErrorCodeName))
		{
			errorCodeName = $"Error codename: {error.ErrorCodeName}";
		}

		var message = string.Join(", ", new[]
		{
			errorCodeName,
			errorCode,
			errorMessage
		}.Where(static s => !string.IsNullOrEmpty(s)));

		MediaElement.MediaFailed(new MediaFailedEventArgs(message));

		Logger.LogError("{LogMessage}", message);
	}

	public void OnVideoSizeChanged(VideoSize? videoSize)
	{
		MediaElement.MediaWidth = videoSize?.Width ?? 0;
		MediaElement.MediaHeight = videoSize?.Height ?? 0;
	}

	/// <summary>
	/// Occurs when ExoPlayer changes volume.
	/// </summary>
	/// <param name="volume">The new value for volume.</param>
	/// <remarks>
	/// This is part of the <see cref="IPlayerListener"/> implementation.
	/// While this method does not seem to have any references, it's invoked at runtime.
	/// </remarks>
	public void OnVolumeChanged(float volume)
	{
		if (Player is null)
		{
			return;
		}

		// When currently muted, ignore
		if (MediaElement.ShouldMute)
		{
			return;
		}

		MediaElement.Volume = volume;
	}

	/// <summary>
	/// Occurs when ExoPlayer starts or stops playing the media.
	/// </summary>
	/// <param name="isPlaying">Whether the player is playing.</param>
	/// <remarks>
	/// This is part of the <see cref="IPlayerListener"/> implementation.
	/// While this method does not seem to have any references, it's invoked at runtime.
	/// The position of the media is updated while it plays, and once more where it paused or ended.
	/// </remarks>
	public void OnIsPlayingChanged(bool isPlaying)
	{
		if (isDisposed)
		{
			return;
		}

		if (isPlaying)
		{
			StartPositionUpdates();
			return;
		}

		StopPositionUpdates();

		// Stop() and a new Source make the player idle and take the position back to the start themselves
		if (Player?.PlaybackState is not idleState)
		{
			PlatformUpdatePosition();
		}
	}

	/// <summary>
	/// Occurs when the position of the media jumps: a seek (also one that did not go through <see cref="MediaElement.SeekTo"/>), or the
	/// start of the next loop.
	/// </summary>
	/// <param name="oldPosition">The position before the jump.</param>
	/// <param name="newPosition">The position after the jump.</param>
	/// <param name="reason">Why the position jumped.</param>
	/// <remarks>
	/// This is part of the <see cref="IPlayerListener"/> implementation.
	/// While this method does not seem to have any references, it's invoked at runtime.
	/// </remarks>
	public void OnPositionDiscontinuity(PlayerPositionInfo? oldPosition, PlayerPositionInfo? newPosition, int reason)
	{
		// An emptied player waits for its new media: a handler that seeks on this report would seek a player without that media
		if (Player?.MediaItemCount is 0)
		{
			return;
		}

		PlatformUpdatePosition();
	}

	#region PlayerListener implementation method stubs

	public void OnAudioAttributesChanged(AudioAttributes? audioAttributes)
	{
	}

	public void OnAudioSessionIdChanged(int audioSessionId)
	{
	}

	public void OnAvailableCommandsChanged(PlayerCommands? player)
	{
	}

	public void OnCues(CueGroup? cues)
	{
	}

	public void OnDeviceInfoChanged(DeviceInfo? deviceInfo)
	{
	}

	public void OnDeviceVolumeChanged(int volume, bool muted)
	{
	}

	public void OnEvents(IPlayer? player, PlayerEvents? playerEvents)
	{
	}

	public void OnIsLoadingChanged(bool isLoading)
	{
	}

	public void OnLoadingChanged(bool isLoading)
	{
	}

	public void OnMaxSeekToPreviousPositionChanged(long maxSeekToPreviousPositionMs)
	{
	}

	public void OnMediaItemTransition(MediaItem? mediaItem, int reason)
	{
		if (Player is not null && MediaElement.Source is HttpListMediaSource httplist)
		{
			httplist.Index = Player.CurrentMediaItemIndex;
			UpdateNotifications();
		}
	}

	public void OnMediaMetadataChanged(MediaMetadata? mediaMetadata)
	{
		// The artwork of an element that is not playing can arrive late: it must not take the notification from another element. The tags of
		// media that loads still do: they arrive before the media plays, and another element can have connected to the service since.
		if (isApplyingArtworkChange && Player?.IsPlaying is not true && session is not null && connection?.Binder?.Service.IsShowingAnotherSession(session) is true)
		{
			return;
		}

		// The notification carries the title and artist (MediaControlsService.UpdateNotifications), so it must follow every later change of the metadata
		UpdateNotifications();
	}

	public void OnMetadata(Metadata? metadata)
	{
	}

	public void OnPlayWhenReadyChanged(bool playWhenReady, int reason)
	{
		// Pausing a video that buffers leaves CurrentState at Buffering, and a paused video must not enter picture-in-picture by itself
		if (MediaElement.Handler?.PlatformView is MauiMediaElement platformView)
		{
			platformView.RefreshPictureInPicture();
		}
	}

	public void OnPlaybackSuppressionReasonChanged(int playbackSuppressionReason)
	{
	}

	public void OnPlayerErrorChanged(PlaybackException? error)
	{
	}

	public void OnPlaylistMetadataChanged(MediaMetadata? mediaMetadata)
	{
	}

	public void OnRenderedFirstFrame()
	{
	}

	public void OnRepeatModeChanged(int repeatMode)
	{
	}

	public void OnSeekBackIncrementChanged(long seekBackIncrementMs)
	{
	}

	public void OnSeekForwardIncrementChanged(long seekForwardIncrementMs)
	{
	}

	public void OnShuffleModeEnabledChanged(bool shuffleModeEnabled)
	{
	}

	public void OnSkipSilenceEnabledChanged(bool skipSilenceEnabled)
	{
	}

	public void OnSurfaceSizeChanged(int width, int height)
	{
	}

	public void OnTimelineChanged(Timeline? timeline, int reason)
	{
	}

	public void OnTrackSelectionParametersChanged(TrackSelectionParameters? trackSelectionParameters)
	{
	}

	public void OnTracksChanged(Tracks? tracks)
	{
	}

	protected virtual partial void PlatformPlay()
	{
		if (Player is null || MediaElement.Source is null)
		{
			return;
		}

		// The player has no media: prepared, it would end at once and report MediaEnded for a media that never played
		if (Player.MediaItemCount is 0)
		{
			// A source that is still loading (its artwork downloads) plays once it is loaded. A source without data, or one that could not be
			// applied, has nothing to play, like a null Source.
			if (MediaElement.CurrentState is MediaElementState.Opening)
			{
				Player.PlayWhenReady = true;
			}

			return;
		}

		// Media that played to its end stays there on play() (ExoPlayer's ended state). Like the play button of Media3's own controls
		// (Util.handlePlayButtonAction), Play() first seeks to the default position: the start of the media, or the live edge of a live stream
		if (Player.PlaybackState is endedState)
		{
			Player.SeekToDefaultPosition();
		}

		Player.Prepare();
		Player.Play();
	}

	protected virtual partial void PlatformPause()
	{
		if (Player is null || MediaElement.Source is null)
		{
			return;
		}

		Player.Pause();
	}

	[MemberNotNull(nameof(Player))]
	protected virtual async partial Task PlatformSeek(TimeSpan position, CancellationToken token)
	{
		if (Player is null)
		{
			throw new InvalidOperationException($"{nameof(IExoPlayer)} is not yet initialized");
		}

		await seekToSemaphoreSlim.WaitAsync(token);

		seekToTaskCompletionSource = new();
		try
		{
			Player.SeekTo((long)position.TotalMilliseconds);

			// Here, we don't want to throw an exception
			// and to keep the execution on the thread that called this method
			await seekToTaskCompletionSource.Task.WaitAsync(TimeSpan.FromMinutes(2), token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);

			MediaElement.SeekCompleted();
		}
		finally
		{
			seekToSemaphoreSlim.Release();
		}
	}

	protected virtual partial void PlatformStop()
	{
		if (Player is null || MediaElement.Source is null)
		{
			return;
		}

		// The player stops before it goes back to the start: the seek of a ready player buffers, so seeking first reported Buffering on the way
		// to Stopped. The idle player keeps the position of the seek, from which Play() prepares it again
		Player.Stop();

		// Stop() raises Stopped before it returns, and a handler of StateChanged can disconnect the MediaElement, which releases and disposes
		// the player and this manager. Dispose has ended a pending seek already
		if (isDisposed)
		{
			return;
		}

		Player.SeekTo(0);
		MediaElement.Position = TimeSpan.Zero;

		// The stopped player is idle: it reports no ready state for a seek that Stop() interrupted, which has ended all the same. SeekTo completes
		// and raises SeekCompleted (IMediaElement.SeekTo), once the player has stopped, instead of waiting for its two minute timeout
		seekToTaskCompletionSource?.TrySetResult();
	}

	protected virtual async partial ValueTask PlatformUpdateSource()
	{
		if (Player is null)
		{
			return;
		}

		if (connection is null && isAndroidForegroundServiceEnabled)
		{
			StartService();
		}

		// This source replaces one that may still be loading (its artwork can take a while to download): that load must not finish
		cancellationTokenSource?.Cancel();
		cancellationTokenSource?.Dispose();
		cancellationTokenSource = null;
		isSourceLoaded = false;

		// The media of the previous source no longer opens. The player is emptied once Opening is raised, before that media can become ready, so
		// this only guards against that order changing
		isWaitingForMediaToOpen = false;
		isMediaOpenWaitingForPlayWhenReady = false;

		if (MediaElement.Source is null)
		{
			Player.ClearMediaItems();
			MediaElement.Duration = TimeSpan.Zero;
			MediaElement.Position = TimeSpan.Zero;
			MediaElement.CurrentStateChanged(MediaElementState.None);

			currentStreamDataSourceFactory?.Dispose();
			currentStreamDataSourceFactory = null;

			return;
		}

		// Clear previous stream data source if switching sources
		if (MediaElement.Source is not StreamMediaSource)
		{
			currentStreamDataSourceFactory?.Dispose();
			currentStreamDataSourceFactory = null;
		}

		// The load has its token before Opening is raised: a StateChanged handler can set another Source then, whose update replaces this one
		cancellationTokenSource = new();
		var token = cancellationTokenSource.Token;
		MediaElement.CurrentStateChanged(MediaElementState.Opening);
		if (token.IsCancellationRequested)
		{
			return;
		}

		// Once the MediaElement is Opening the previous media is gone: it must not keep playing while this source loads (its artwork can take a
		// while to download), nor report states of its own, such as Paused when ShouldAutoPlay is applied to it while it is ready, or MediaEnded.
		// The player idles (Opening stays Opening, see OnPlayerStateChanged) before the playlist is emptied: emptying the playlist of a prepared
		// player would end the previous media. A Play() while this source loads then waits for it (PlatformPlay)
		Player.Stop();
		Player.ClearMediaItems();

		Player.PlayWhenReady = MediaElement.ShouldAutoPlay;

		// The playlist hands the player a list of media sources, not a single media item: the flow below is for a single item, and the
		// null media item SetPlayerData gets for a playlist would take its no-data path and stop the player, so the list is taken here
		if (MediaElement.Source is HttpListMediaSource httpListMediaSource)
		{
			var sources = httpListMediaSource.Sources;
			if (sources is null)
			{
				return;
			}

			var mediaList = new List<IMediaSource>();
			var httpDataSourceFactory = new DefaultHttpDataSource.Factory();
			httpDataSourceFactory.SetAllowCrossProtocolRedirects(true);

			// Only a failure to build the list or to hand it to the player is a failure of the source: an exception of an event handler
			// the player raises while it takes the list is reported once by UpdateSource, as in the single-item flow below
			var isListTakingTheSource = false;
			try
			{
				foreach (var meta in sources)
				{
					if (meta is null || meta.Uri is null)
					{
						break;
					}

					var uri = meta.Uri;
					var headers = meta.HttpHeaders ?? httpListMediaSource.DefaultHttpHeaders;
					var mediaitem = MediaItem.FromUri(uri.AbsoluteUri);
					if (mediaitem is null)
					{
						break;
					}

					// An item without its own headers and no default headers sets none: the Java factory rejects a null map
					if (headers is not null)
					{
						httpDataSourceFactory.SetDefaultRequestProperties(headers);
					}

					var mediaSourceFactory = new DefaultMediaSourceFactory(httpDataSourceFactory);
					var mediaSource = mediaSourceFactory.CreateMediaSource(mediaitem);
					if (mediaSource is null)
					{
						break;
					}

					MediaMetadata.Builder mediaMetaData = new();
					mediaMetaData.SetArtist(meta.Artist);
					mediaMetaData.SetTitle(meta.Title);
					if (meta.ArtworkUrl is not null)
					{
						mediaMetaData.SetArtworkUri(Android.Net.Uri.Parse(meta.ArtworkUrl.AbsoluteUri));
					}

					mediaitem.MediaId = uri.AbsoluteUri;
					mediaitem.MediaMetadata = mediaMetaData.Build();
					mediaList.Add(mediaSource);
				}

				// The player raises its events synchronously while it takes the sources: from here on, only an exception of the
				// player itself, a Java exception, is a failure of the source
				isListTakingTheSource = true;
				Player.SetMediaSources(mediaList, httpListMediaSource.Index, 0);
			}
			catch (Exception exception) when (!isListTakingTheSource || exception is Java.Lang.Throwable)
			{
				// A newer source, or the disconnection of the handler, replaced this source while the list was built: the failure is
				// that of a source the MediaElement no longer has
				if (token.IsCancellationRequested)
				{
					return;
				}

				Player.Stop();
				Player.ClearMediaItems();

				currentStreamDataSourceFactory?.Dispose();
				currentStreamDataSourceFactory = null;

				MediaElement.MediaFailed(new MediaFailedEventArgs(exception.Message));
				Logger.LogError(exception, "{LogMessage}", exception.Message);

				return;
			}

			// A StateChanged handler the player raised while it took the sources can set another Source, whose update replaces this one
			if (token.IsCancellationRequested)
			{
				return;
			}

			if (Player.PlayerError is null)
			{
				MediaElement.MediaOpened();
			}

			if (isAndroidForegroundServiceEnabled)
			{
				UpdateNotifications();
			}

			return;
		}

		// Only a failure to apply the source (to create its media item or media source, or to hand it to the player) is a failure of the source.
		// An exception of an event handler is not, whether the handler is that of an event raised after this part (None for a source without
		// data) or that of an event the player raises while it takes the source: the MediaElement catches it and reports it once
		// the update has ended (UpdateSource), so it does not stop the update
		MediaItem? item;
		var isPlayerTakingTheSource = false;
		try
		{
			// ConfigureAwait(true) is required to prevent crash on startup
			var result = await SetPlayerData(token).ConfigureAwait(true);

			// A newer source, or the disconnection of the handler, replaced this source while it was loading
			if (token.IsCancellationRequested)
			{
				return;
			}

			item = result?.Build();
			if (item?.MediaMetadata is not null)
			{
				IMediaSource? mediaSource = null;

				// If we have a custom stream data source, we need to set the media source differently
				if (currentStreamDataSourceFactory is not null && MediaElement.Source is StreamMediaSource)
				{
					mediaSource = new AndroidX.Media3.ExoPlayer.Source.ProgressiveMediaSource.Factory(currentStreamDataSourceFactory)
						.CreateMediaSource(item);
				}
				else if (MediaElement.Source is UriMediaSource uriMediaSource && uriMediaSource.HttpHeaders.Count > 0)
				{
					var httpDataSourceFactory = new DefaultHttpDataSource.Factory();
					httpDataSourceFactory.SetAllowCrossProtocolRedirects(true);
					httpDataSourceFactory.SetDefaultRequestProperties(uriMediaSource.HttpHeaders);

					var mediaSourceFactory = new DefaultMediaSourceFactory(httpDataSourceFactory);
					mediaSource = mediaSourceFactory.CreateMediaSource(item);
				}
				else if (MediaElement.Source is MetaMediaSource metaMediaSource)
				{
					// A MetaMediaSource is not a UriMediaSource, so the branch above never takes it: without this one, its headers would
					// never reach the request of a bearer-protected URL
					var headers = metaMediaSource.HttpHeaders;
					if (headers is not null && headers.Count > 0)
					{
						var httpDataSourceFactory = new DefaultHttpDataSource.Factory();
						httpDataSourceFactory.SetAllowCrossProtocolRedirects(true);
						httpDataSourceFactory.SetDefaultRequestProperties(headers);

						var mediaSourceFactory = new DefaultMediaSourceFactory(httpDataSourceFactory);
						mediaSource = mediaSourceFactory.CreateMediaSource(item);
					}
				}

				// The player raises its events synchronously while it takes the source (StateChanged for Buffering, for example): from here on, only
				// an exception of the player itself, a Java exception, is a failure of the source
				isPlayerTakingTheSource = true;
				isWaitingForMediaToOpen = true;
				isMediaOpenWaitingForPlayWhenReady = false;
				if (mediaSource is not null)
				{
					Player.SetMediaSource(mediaSource);
				}
				else
				{
					Player.SetMediaItem(item);
				}

				Player.Prepare();
			}
		}
		catch (Exception exception) when (!isPlayerTakingTheSource || exception is Java.Lang.Throwable)
		{
			// A newer source, or the disconnection of the handler, replaced this source while it was loading: the failure is that of a source the
			// MediaElement no longer has
			if (token.IsCancellationRequested)
			{
				return;
			}

			// Like a source that cannot be played, a source that cannot be applied replaced the previous media, which must not keep playing nor
			// report its end for this source. It is reported through MediaFailed, which also resets the duration.
			isWaitingForMediaToOpen = false;
			isMediaOpenWaitingForPlayWhenReady = false;
			Player.Stop();
			Player.ClearMediaItems();

			currentStreamDataSourceFactory?.Dispose();
			currentStreamDataSourceFactory = null;

			MediaElement.MediaFailed(new MediaFailedEventArgs(exception.Message));
			Logger.LogError(exception, "{LogMessage}", exception.Message);

			return;
		}

		// A StateChanged handler that the player raised while it took the source can set another Source, whose update replaces this one, or
		// disconnect the handler: this source then reports nothing more
		if (token.IsCancellationRequested)
		{
			return;
		}

		if (item?.MediaMetadata is null)
		{
			// A source without data (a Uri, File, Resource or Stream source with nothing in it) loads nothing, like a null Source. The player
			// has been idle and empty since Opening
			MediaElement.Duration = TimeSpan.Zero;
			MediaElement.Position = TimeSpan.Zero;
			MediaElement.CurrentStateChanged(MediaElementState.None);

			currentStreamDataSourceFactory?.Dispose();
			currentStreamDataSourceFactory = null;

			return;
		}

		if (isAndroidForegroundServiceEnabled)
		{
			UpdateNotifications();
		}

		// A MediaOpened handler can set another Source, whose update replaces this one
		if (token.IsCancellationRequested)
		{
			return;
		}

		isSourceLoaded = true;

		// Once the player has the new media: a handler that seeks on this report seeks that media
		PlatformUpdatePosition();

		if (hasUnreadMetadataArtworkChange)
		{
			await UpdateMetadataArtwork().ConfigureAwait(true);
		}
	}

	protected virtual partial void PlatformUpdateAspect()
	{
		if (PlayerView is null)
		{
			return;
		}

		PlayerView.ResizeMode = MediaElement.Aspect switch
		{
			Aspect.AspectFill => AspectRatioFrameLayout.ResizeModeZoom,
			Aspect.Fill => AspectRatioFrameLayout.ResizeModeFill,
			Aspect.Center or Aspect.AspectFit => AspectRatioFrameLayout.ResizeModeFit,
			_ => throw new NotSupportedException($"{nameof(Aspect)}: {MediaElement.Aspect} is not yet supported")
		};
	}

	protected virtual partial void PlatformUpdateSpeed()
	{
		if (Player is null)
		{
			return;
		}

		// First time we're getting a playback speed, set initial value
		previousSpeed ??= MediaElement.Speed;

		if (MediaElement.Speed > 0)
		{
			Player.SetPlaybackSpeed((float)MediaElement.Speed);

			if (previousSpeed is 0)
			{
				Player.Play();
			}

			previousSpeed = MediaElement.Speed;
		}
		else
		{
			previousSpeed = 0;
			Player.Pause();
		}
	}

	protected virtual partial void PlatformUpdateShouldAllowPictureInPicture()
	{
		// The platform view follows the setting itself (MauiMediaElement.RefreshPictureInPicture), with the video size and the playback state
	}

	protected virtual partial void PlatformUpdateShouldShowPlaybackControls()
	{
		if (PlayerView is null)
		{
			return;
		}

		PlayerView.UseController = MediaElement.ShouldShowPlaybackControls;
	}

	protected virtual partial void PlatformUpdatePosition()
	{
		if (Player is null)
		{
			return;
		}

		if (MediaElement.Duration != TimeSpan.Zero)
		{
			MediaElement.Position = TimeSpan.FromMilliseconds(Player.CurrentPosition);
		}
	}

	protected virtual partial void PlatformUpdateVolume()
	{
		if (Player is null)
		{
			return;
		}

		// While muted, the player stays silent: unmuting applies the MediaElement's volume (PlatformUpdateShouldMute)
		if (MediaElement.ShouldMute)
		{
			return;
		}

		Player.Volume = (float)MediaElement.Volume;
	}

	protected virtual partial void PlatformUpdateShouldKeepScreenOn()
	{
		if (PlayerView is null)
		{
			return;
		}

		PlayerView.KeepScreenOn = MediaElement.ShouldKeepScreenOn;
	}

	protected virtual partial void PlatformUpdateShouldMute()
	{
		if (Player is null)
		{
			return;
		}

		// Unmuting restores the MediaElement's volume. It is the volume to restore, also a volume of 0: the player's volume changes reach it
		// only while unmuted (OnVolumeChanged), and a volume set while muted is stored in it without reaching the player (PlatformUpdateVolume)
		Player.Volume = MediaElement.ShouldMute ? 0 : (float)MediaElement.Volume;
	}

	protected virtual partial void PlatformUpdateShouldLoopPlayback()
	{
		if (Player is null)
		{
			return;
		}

		Player.RepeatMode = MediaElement.ShouldLoopPlayback ? RepeatModeUtil.RepeatToggleModeOne : RepeatModeUtil.RepeatToggleModeNone;
	}

	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);

		if (disposing)
		{
			isDisposed = true;

			StopPositionUpdates();
			positionUpdateHandler?.Dispose();
			positionUpdateHandler = null;

			// A seek that waits for the ready state of the released player would only end after its two minute timeout. It ends like a cancelled
			// seek, once the handler has finished disconnecting: no continuation of SeekTo may run in the middle of the disconnection
			if (seekToTaskCompletionSource is { Task.IsCompleted: false } pendingSeek)
			{
				Dispatcher.Dispatch(() => pendingSeek.TrySetCanceled());
			}

			// The service keeps running while another MediaElement is bound to it: its notification must forget this session and player
			if (session is not null && Player is not null)
			{
				connection?.Binder?.Service.ForgetSession(session, Player);
			}

			session?.Release();
			session?.Dispose();
			session = null;

			// A source that is still loading must not finish loading into the released player
			cancellationTokenSource?.Cancel();
			cancellationTokenSource?.Dispose();
			cancellationTokenSource = null;
			CancelMetadataArtworkUpdate();
			isSourceLoaded = false;
			isWaitingForMediaToOpen = false;
			isMediaOpenWaitingForPlayWhenReady = false;

			if (connection is not null)
			{
				StopService(connection);
				connection = null;
			}

			currentStreamDataSourceFactory?.Dispose();
			currentStreamDataSourceFactory = null;

			client.Dispose();
		}
	}

	static void StopAndUnbind(BoundServiceConnection boundServiceConnection)
	{
		var isLastManagerOfTheService = Interlocked.Decrement(ref managersBoundToTheService) == 0;
		if (isLastManagerOfTheService && OperatingSystem.IsAndroidVersionAtLeast(30) && !OperatingSystem.IsAndroidVersionAtLeast(31))
		{
			boundServiceConnection.Binder?.Service.LeaveForegroundBeforeStopping();
		}

		var context = ServiceContext;
		var serviceIntent = new Intent(context, typeof(MediaControlsService));
		context.StopService(serviceIntent);
		context.UnbindService(boundServiceConnection);
		boundServiceConnection.Dispose();
	}

	// The state, the duration and the position are first taken from the player, so that an app can rely on them in its MediaOpened handler: a
	// SeekCompleted handler that paused or played the player changed PlayWhenReady, which ExoPlayer reports only after this callback, and in the
	// order ExoPlayer uses the other two are set already.
	// Each of these notifications runs handlers, which can set another source, clear it or disconnect the handler (each cancels the token of
	// the source), or stop the player, which keeps its source: the media is then not ready any more, and opens at the next ready state, once
	// Play() has prepared the player again. A handler that pauses or plays the player changes PlayWhenReady after the state was applied: the
	// media then opens when OnPlayerStateChanged reports that change, in the state it opens in.
	// The player raises the ready state from its looper, once the change of the source has ended, so MediaOpened is not part of that change (see
	// MediaElement.Source): the exception of a handler is not caught by the change, and thrown here it would unwind through ExoPlayer and end
	// the app. Like iOS and Mac Catalyst, the manager logs it.
	void OpenMedia(CancellationTokenSource sourceTokenSource)
	{
		isMediaOpenWaitingForPlayWhenReady = false;
		if (!IsMediaStillOpening(sourceTokenSource))
		{
			return;
		}

		var playWhenReady = Player.PlayWhenReady;
		MediaElement.CurrentStateChanged(playWhenReady ? MediaElementState.Playing : MediaElementState.Paused);
		if (!IsMediaStillOpening(sourceTokenSource))
		{
			return;
		}

		MediaElement.Duration = TimeSpan.FromMilliseconds(Player.Duration < 0 ? 0 : Player.Duration);
		if (!IsMediaStillOpening(sourceTokenSource))
		{
			return;
		}

		MediaElement.Position = TimeSpan.FromMilliseconds(Player.CurrentPosition < 0 ? 0 : Player.CurrentPosition);
		if (!IsMediaStillOpening(sourceTokenSource))
		{
			return;
		}

		if (Player.PlayWhenReady != playWhenReady)
		{
			isMediaOpenWaitingForPlayWhenReady = true;
			return;
		}

		isWaitingForMediaToOpen = false;
		try
		{
			MediaElement.MediaOpened();
		}
		catch (Exception exception)
		{
			Logger.LogError(exception.UnwrapHandlerException(), "{LogMessage}", mediaOpenedHandlerFailure);
		}
	}

	void StartPositionUpdates()
	{
		if (isDisposed || positionUpdate is not null)
		{
			return;
		}

		positionUpdateHandler ??= new(global::Android.OS.Looper.MainLooper ?? throw new InvalidOperationException($"{nameof(global::Android.OS.Looper.MainLooper)} cannot be null"));
		positionUpdate = new(UpdatePositionWhilePlaying);
		positionUpdateHandler.PostDelayed(positionUpdate, positionUpdateIntervalMilliseconds);
	}

	void StopPositionUpdates()
	{
		if (positionUpdate is null)
		{
			return;
		}

		positionUpdateHandler?.RemoveCallbacks(positionUpdate);
		positionUpdate.Dispose();
		positionUpdate = null;
	}

	void UpdatePositionWhilePlaying()
	{
		PlatformUpdatePosition();

		// A PositionChanged handler can pause or stop the media, or disconnect the handler, which stops the updates
		if (positionUpdate is Java.Lang.Runnable update && positionUpdateHandler is global::Android.OS.Handler handler)
		{
			handler.PostDelayed(update, positionUpdateIntervalMilliseconds);
		}
	}

	[MemberNotNullWhen(true, nameof(Player))]
	bool IsMediaStillOpening(CancellationTokenSource sourceTokenSource) =>
		!sourceTokenSource.IsCancellationRequested && isWaitingForMediaToOpen && Player?.PlaybackState is readyState;

	void StartService()
	{
		if (!isAndroidForegroundServiceEnabled)
		{
			return;
		}

		var context = ServiceContext;
		var intent = new Intent(context, typeof(MediaControlsService));
		var newConnection = new BoundServiceConnection(this);
		var isBindAttempted = false;
		var isBound = false;

		try
		{
			context.StartForegroundService(intent);
			isBindAttempted = true;
			isBound = context.BindService(intent, newConnection, Bind.AutoCreate);
		}
		// Android 12+ refuses a foreground service to an app in the background. Thrown, it would end the update and, from XAML, leave MAUI's
		// SourceProperty unable to change again. With no source there is no media to report on, and the next source retries
		catch (Exception exception)
		{
			if (MediaElement.Source is not null)
			{
				MediaElement.ReportSourceUpdateException(exception, serviceStartFailure, Logger);
			}
			else
			{
				Trace.WriteLine($"Unable to start {nameof(MediaControlsService)} with no source: {exception.GetType().FullName}: {(exception as Java.Lang.Throwable)?.Message ?? exception.Message}");
			}

			return;
		}
		finally
		{
			if (!isBound)
			{
				// Android keeps a connection registered from the bind call on, even when the bind fails, until it is unbound
				if (isBindAttempted)
				{
					context.UnbindService(newConnection);
				}

				newConnection.Dispose();
			}
		}

		if (!isBound)
		{
			Trace.WriteLine($"Unable to bind {nameof(MediaControlsService)}: the media notification is not shown.");
			return;
		}

		connection = newConnection;
		connection.MediaControlsServiceTaskRemoved += HandleMediaControlsServiceTaskRemoved;
		Interlocked.Increment(ref managersBoundToTheService);
	}

	void StopService(BoundServiceConnection boundServiceConnection)
	{
		if (!isAndroidForegroundServiceEnabled)
		{
			return;
		}

		boundServiceConnection.MediaControlsServiceTaskRemoved -= HandleMediaControlsServiceTaskRemoved;

		// Until its connection lands the service may not have called startForeground yet: bringing it down then makes Android kill the app.
		if (boundServiceConnection.IsConnected)
		{
			StopAndUnbind(boundServiceConnection);
		}
		else
		{
			boundServiceConnection.StopWhenConnected(StopAndUnbind);
		}
	}

	void HandleMediaControlsServiceTaskRemoved(object? sender, EventArgs e) => Player?.Stop();

	async Task<MediaItem.Builder?> SetPlayerData(CancellationToken cancellationToken = default)
	{
		if (MediaElement.Source is null)
		{
			return null;
		}

		switch (MediaElement.Source)
		{
			case UriMediaSource uriMediaSource:
				{
					var uri = uriMediaSource.Uri;
					if (!string.IsNullOrWhiteSpace(uri?.AbsoluteUri))
					{
						return await CreateMediaItem(uri.AbsoluteUri, cancellationToken).ConfigureAwait(false);
					}

					break;
				}
			case FileMediaSource fileMediaSource:
				{
					var filePath = fileMediaSource.Path;
					if (!string.IsNullOrWhiteSpace(filePath))
					{
						return await CreateMediaItem(filePath, cancellationToken).ConfigureAwait(false);
					}

					break;
				}
			case ResourceMediaSource resourceMediaSource:
				{
					var package = PlayerView?.Context?.PackageName ?? "";
					var path = resourceMediaSource.Path;
					if (!string.IsNullOrWhiteSpace(path))
					{
						var assetFilePath = $"asset://{package}{Path.PathSeparator}{path}";
						return await CreateMediaItem(assetFilePath, cancellationToken).ConfigureAwait(false);
					}

					break;
				}
			case StreamMediaSource streamMediaSource:
				{
					if (streamMediaSource.Stream is not null)
					{
						return await CreateMediaItemFromStream(streamMediaSource.Stream, cancellationToken).ConfigureAwait(false);
					}

					break;
				}
			case MetaMediaSource metaMediaSource:
				{
					var uri = metaMediaSource.Uri;
					if (!string.IsNullOrWhiteSpace(uri?.AbsoluteUri))
					{
						UpdateMeidaElementMetaData(metaMediaSource.Title, metaMediaSource.Artist, metaMediaSource.ArtworkUrl);
						return await CreateMediaItem(uri.AbsoluteUri, cancellationToken).ConfigureAwait(false);
					}

					break;
				}
			case HttpListMediaSource httpListMediaSource:
				{
					//Special type.
					return null;
				}
			default:
				throw new NotSupportedException($"{MediaElement.Source.GetType().FullName} is not yet supported for {nameof(MediaElement.Source)}");
		}

		return null;
	}

	async Task<MediaItem.Builder> CreateMediaItem(string url, CancellationToken cancellationToken = default)
	{
		MediaMetadata.Builder mediaMetaData = new();
		mediaMetaData.SetArtist(MediaElement.MetadataArtist);
		mediaMetaData.SetTitle(MediaElement.MetadataTitle);
		var data = await GetMetadataArtworkBytes(cancellationToken).ConfigureAwait(true);
		if (data is not null && data.Length > 0)
		{
			mediaMetaData.SetArtworkData(data, (Java.Lang.Integer)MediaMetadata.PictureTypeFrontCover);
		}

		var mediaItem = new MediaItem.Builder();
		mediaItem.SetUri(url);
		mediaItem.SetMediaId(url);
		mediaItem.SetMediaMetadata(mediaMetaData.Build());

		return mediaItem;
	}

	async Task<MediaItem.Builder> CreateMediaItemFromStream(Stream stream, CancellationToken cancellationToken)
	{
		MediaMetadata.Builder mediaMetaData = new();
		mediaMetaData.SetArtist(MediaElement.MetadataArtist);
		mediaMetaData.SetTitle(MediaElement.MetadataTitle);
		var data = await GetMetadataArtworkBytes(cancellationToken).ConfigureAwait(true);
		if (data is not null && data.Length > 0)
		{
			mediaMetaData.SetArtworkData(data, (Java.Lang.Integer)MediaMetadata.PictureTypeFrontCover);
		}

		// Create MediaItem with metadata
		// The stream will be handled via custom data source factory when needed
		var mediaItem = new MediaItem.Builder();
		mediaItem.SetUri("stream://media");
		mediaItem.SetMediaId("stream://media");
		mediaItem.SetMediaMetadata(mediaMetaData.Build());

		// A source that was replaced while its artwork loaded is not played: its stream must not replace the data source of the current media
		if (!cancellationToken.IsCancellationRequested)
		{
			currentStreamDataSourceFactory?.Dispose();
			currentStreamDataSourceFactory = null;

			// Store the stream for later use with custom MediaSource
			currentStreamDataSourceFactory = new StreamDataSourceFactory(stream);
		}

		return mediaItem;
	}

	#endregion

	static class PlaybackState
	{
		public const int StateBuffering = 6;
		public const int StateConnecting = 8;
		public const int StateFailed = 7;
		public const int StateFastForwarding = 4;
		public const int StateNone = 0;
		public const int StatePaused = 2;
		public const int StatePlaying = 3;
		public const int StateRewinding = 5;
		public const int StateSkippingToNext = 10;
		public const int StateSkippingToPrevious = 9;
		public const int StateSkippingToQueueItem = 11;
		public const int StateStopped = 1;
		public const int StateError = 7;
	}
}