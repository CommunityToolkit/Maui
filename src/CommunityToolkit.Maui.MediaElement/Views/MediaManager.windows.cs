using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using CommunityToolkit.Maui.Core.Extensions;
using CommunityToolkit.Maui.Core.Primitives;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Media.Streaming.Adaptive;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.System.Display;
using HttpClient = Windows.Web.Http.HttpClient;
using HttpMethod = Windows.Web.Http.HttpMethod;
using HttpRequestMessage = Windows.Web.Http.HttpRequestMessage;
using ParentWindow = CommunityToolkit.Maui.Extensions.PageExtensions.ParentWindow;
using WindowsMediaElement = Windows.Media.Playback.MediaPlayer;
using WinMediaSource = Windows.Media.Core.MediaSource;

namespace CommunityToolkit.Maui.Core.Views;

partial class MediaManager : IDisposable
{
	// States that allow changing position
	readonly IReadOnlyList<MediaElementState> allowUpdatePositionStates =
	[
		MediaElementState.Playing,
		MediaElementState.Paused,
		MediaElementState.Stopped,
	];

	// Every source update, and Dispose, changes sourceUpdateVersion: an update that awaits (a file, a header source) applies its source only
	// while it is still the latest one. The lock keeps the version and the adaptive source of the latest update together across threads.
	readonly Lock sourceUpdateLock = new();

	Metadata? metadata;
	SystemMediaTransportControls? systemMediaControls;
	HttpClient? headerHttpClient;
	AdaptiveMediaSource? adaptiveMediaSource;

	// Player.MediaPlayer is a XAML property that only the UI thread can read; the player it returns, kept here until Dispose, can be used on any
	// thread. The updates that player events queue also use this one: the player goes on raising events while the app closes its last window, and
	// reading a XAML object once WinUI has shut down throws, which ends the app with an error. Dispose clears it before the platform view closes
	// the player, so an update that runs later finds no player.
	WindowsMediaElement? mediaPlayer;
	int sourceUpdateVersion;

	// The source update that gave the player its media. It differs from sourceUpdateVersion while a newer update still loads its source (a file, a
	// header source): until then the player has the previous media, whose end or failure must not be reported for the new source.
	int playerMediaVersion;

	// MediaPlayer.Source stays null for File, Uri and Resource sources, so it cannot tell whether the player was given media
	bool playerWasGivenMedia;

	// Whether a Play() that came after the latest source update started still stands (a pause, a stop or the close of picture-in-picture withdraws
	// it). It is meant for the new source, but the player comes to rest when a source replaces its media, and forgets a Play() that came before
	// that: the Play() is repeated once the new media has opened. UI thread only.
	bool isPlayRequested;

	// The requests to keep display active are cumulative, this bool makes sure it only gets requested once
	bool displayActiveRequested;

	// After Stopped is reported (Stop() or the end of the media) the native player pauses, and can buffer (a network source loading the
	// position Stop() rewound to, for example), before it settles: those state changes must not overwrite Stopped. Like Play(), a native
	// Playing once the stop has settled clears it: that play did not go through Play() (the play button of the transport controls, for
	// example, plays the native player directly).
	bool keepReportingStopped;

	// The Playing state of a playback that Stop() interrupted can still be reported after Stopped: PlaybackStateChanged carries no state, so
	// its handler reads the live state of the player, which stays Playing until the pause of Stop() has taken effect. Until the player reports
	// that pause (Paused), a Playing is stale and does not overwrite Stopped either. A Play() that the player has not started yet when Stop()
	// reads its state (still Paused, as right after Play() in the same UI-thread turn) does not set it: the pause of Stop() cancels that play,
	// and the player then reports no state at all (Windows 11 26200), so there is no pause to wait for. Should a player start such a play
	// anyway after Stop() read Paused, its Playing is reported as a new play.
	bool isStopSettling;

	// A failed source update took the previous media out of the player: the states that the player reports while it closes that media must
	// not overwrite Failed.
	bool keepReportingFailed;

	/// <summary>
	/// The <see cref="DisplayRequest"/> is used to enable the <see cref="MediaElement.ShouldKeepScreenOn"/> functionality.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Calls to <see cref="DisplayRequest.RequestActive"/> and <see cref="DisplayRequest.RequestRelease"/> should be in balance.
	/// Not doing so will result in the screen staying on and negatively impacting the environment :(
	/// </para>
	/// <para>
	/// Play() makes the request while <see cref="MediaElement.ShouldKeepScreenOn"/> is set, as does turning it on while the media is playing, paused
	/// or stopped. Pause(), Stop(), turning it off, disposing the manager, a new source while <see cref="MediaElement.ShouldAutoPlay"/> is off, and a
	/// source update that takes the media out of the player (a <see langword="null"/> source, a source without data, or a source that cannot be
	/// applied) end the request.
	/// </para>
	/// </remarks>
	protected DisplayRequest DisplayRequest { get; } = new();

	/// <summary>
	/// Creates the corresponding platform view of <see cref="MediaElement"/> on Windows.
	/// </summary>
	/// <returns>The platform native counterpart of <see cref="MediaElement"/>.</returns>
	public PlatformMediaElement CreatePlatformView()
	{
		Player = new();
		mediaPlayer = new();
		mediaPlayer.MediaOpened += OnMediaElementMediaOpened;

		Player.SetMediaPlayer(mediaPlayer);
		Player.MediaPlayer.PlaybackSession.NaturalVideoSizeChanged += OnNaturalVideoSizeChanged;
		Player.MediaPlayer.PlaybackSession.PlaybackRateChanged += OnPlaybackSessionPlaybackRateChanged;
		Player.MediaPlayer.PlaybackSession.PlaybackStateChanged += OnPlaybackSessionPlaybackStateChanged;
		Player.MediaPlayer.PlaybackSession.PositionChanged += OnPlaybackSessionPositionChanged;
		Player.MediaPlayer.PlaybackSession.SeekCompleted += OnPlaybackSessionSeekCompleted;
		Player.MediaPlayer.MediaFailed += OnMediaElementMediaFailed;
		Player.MediaPlayer.MediaEnded += OnMediaElementMediaEnded;
		Player.MediaPlayer.VolumeChanged += OnMediaElementVolumeChanged;
		Player.MediaPlayer.IsMutedChanged += OnMediaElementIsMutedChanged;

		// Off until media with metadata opens (Metadata.SetMetadata): a MediaPlayer whose system media transport controls are on is a system
		// media session, which the system media overlay shows and the media keys control, whatever it plays
		Player.MediaPlayer.SystemMediaTransportControls.IsEnabled = false;
		systemMediaControls = Player.MediaPlayer.SystemMediaTransportControls;

		return Player;
	}

	/// <summary>
	/// Releases the managed and unmanaged resources used by the <see cref="MediaManager"/>.
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	// For the close of picture-in-picture, where the view pauses the native player itself. Not PlatformPause(): it ends the request to keep the
	// screen on, which the play button of the controls does not make again
	internal void WithdrawPlayRequest() => isPlayRequested = false;

	protected virtual partial void PlatformPlay()
	{
		// The native states of the playback that starts (Buffering first, for a network source) are reported as they come
		keepReportingStopped = isStopSettling = false;

		isPlayRequested = true;
		Player?.MediaPlayer.Play();

		if (MediaElement.ShouldKeepScreenOn
			&& !displayActiveRequested)
		{
			DisplayRequest.RequestActive();
			displayActiveRequested = true;
		}
	}

	protected virtual partial void PlatformPause()
	{
		isPlayRequested = false;
		Player?.MediaPlayer.Pause();

		if (displayActiveRequested)
		{
			DisplayRequest.RequestRelease();
			displayActiveRequested = false;
		}
	}

	protected virtual async partial Task PlatformSeek(TimeSpan position, CancellationToken token)
	{
		// Seek can be called on any thread, so whether the media can seek, and its duration, are read from the MediaPlayer itself (once: Dispose
		// can clear the field meanwhile) before the update is dispatched.
		if (Player is not null && mediaPlayer is WindowsMediaElement seekablePlayer && CanSeekMedia(seekablePlayer))
		{
			// A cancelled seek must not queue its update: WaitAsync(token) stops the wait for a queued update, not the update
			token.ThrowIfCancellationRequested();

			position = ClampToTheMedia(position, seekablePlayer.PlaybackSession.NaturalDuration);

			if (Dispatcher.IsDispatchRequired)
			{
				await Dispatcher.DispatchAsync(() =>
				{
					// The seek can have been cancelled while the update waited in the queue
					if (!token.IsCancellationRequested)
					{
						UpdatePosition(Player, position);
					}
				}).WaitAsync(token);
			}
			else
			{
				UpdatePosition(Player, position);
			}
		}

		void UpdatePosition(in MediaPlayerElement? mediaPlayerElement, in TimeSpan position)
		{
			// A queued update can run after the platform view was disposed, which detached the player (SetMediaPlayer(null))
			if (mediaPlayerElement?.MediaPlayer is WindowsMediaElement player)
			{
				player.Position = position;
				MediaElement.Position = position;
			}
		}
	}

	protected virtual partial void PlatformStop()
	{
		if (Player is null)
		{
			return;
		}

		var nativeState = Player.MediaPlayer.PlaybackSession.PlaybackState;

		// The PlaybackStateChanged(Paused) that the pause below raises is handled after Stopped was reported
		keepReportingStopped = true;
		isStopSettling = nativeState is MediaPlaybackState.Opening or MediaPlaybackState.Buffering or MediaPlaybackState.Playing;
		isPlayRequested = false;

		// There's no Stop method so pause the video and reset its position
		Player.MediaPlayer.Pause();

		// Without media that can seek there is no position to reset, and the platform may refuse to set one
		var canSeek = CanSeekMedia(Player.MediaPlayer);
		if (canSeek)
		{
			Player.MediaPlayer.Position = TimeSpan.Zero;
		}

		MediaElement.CurrentStateChanged(MediaElementState.Stopped);

		if (canSeek)
		{
			// The session may raise no PositionChanged for the reset of the paused player. Set after Stopped, whose handlers read where the media stopped.
			MediaElement.Position = TimeSpan.Zero;
		}

		if (displayActiveRequested)
		{
			DisplayRequest.RequestRelease();
			displayActiveRequested = false;
		}
	}

	protected virtual partial void PlatformUpdateAspect()
	{
		if (Player is null)
		{
			return;
		}

		Player.Stretch = MediaElement.Aspect switch
		{
			Aspect.Fill => Microsoft.UI.Xaml.Media.Stretch.Fill,
			Aspect.AspectFill => Microsoft.UI.Xaml.Media.Stretch.UniformToFill,
			_ => Microsoft.UI.Xaml.Media.Stretch.Uniform,
		};
	}

	protected virtual partial void PlatformUpdateSpeed()
	{
		if (Player is null)
		{
			return;
		}

		var previousSpeed = Player.MediaPlayer.PlaybackRate;
		Player.MediaPlayer.PlaybackRate = MediaElement.Speed;

		// Only trigger once when going to the paused state
		if (IsZero<double>(MediaElement.Speed) && previousSpeed > 0)
		{
			isPlayRequested = false;
			Player.MediaPlayer.Pause();
		}
		// Only trigger once when we move from the paused state
		else if (MediaElement.Speed > 0 && IsZero<double>(previousSpeed))
		{
			MediaElement.Play();
		}
	}

	protected virtual partial void PlatformUpdateShouldAllowPictureInPicture()
	{
		// The platform view follows the setting itself (MauiMediaElement.RefreshPictureInPictureButton), with the video size
	}

	protected virtual partial void PlatformUpdateShouldShowPlaybackControls()
	{
		if (Player is null)
		{
			return;
		}

		Player.AreTransportControlsEnabled =
			MediaElement.ShouldShowPlaybackControls;
	}

	// UI thread only. PositionChanged keeps firing for media that plays on while the app closes its window (#2067).
	protected virtual partial void PlatformUpdatePosition()
	{
		if (Application.Current?.Windows is null || Application.Current.Windows.Count == 0)
		{
			return;
		}

		if (!ParentWindow.Exists)
		{
			return;
		}

		if (Player is not null
			&& mediaPlayer is WindowsMediaElement player
			&& allowUpdatePositionStates.Contains(MediaElement.CurrentState))
		{
			MediaElement.Position = player.Position;
		}
	}

	protected virtual partial void PlatformUpdateVolume()
	{
		if (Player is null)
		{
			return;
		}

		// If currently muted, ignore
		if (MediaElement.ShouldMute)
		{
			return;
		}

		if (Dispatcher.IsDispatchRequired)
		{
			Dispatcher.Dispatch(() => UpdateVolume(Player, MediaElement.Volume));
		}
		else
		{
			UpdateVolume(Player, MediaElement.Volume);
		}

		static void UpdateVolume(in MediaPlayerElement? mediaPlayerElement, in double volume)
		{
			// A queued update can run after the platform view was disposed, which detached the player (SetMediaPlayer(null))
			if (mediaPlayerElement?.MediaPlayer is WindowsMediaElement mediaPlayer)
			{
				mediaPlayer.Volume = volume;
			}
		}
	}

	protected virtual partial void PlatformUpdateShouldKeepScreenOn()
	{
		if (MediaElement.ShouldKeepScreenOn)
		{
			if (allowUpdatePositionStates.Contains(MediaElement.CurrentState)
				&& !displayActiveRequested)
			{
				DisplayRequest.RequestActive();
				displayActiveRequested = true;
			}
		}
		else
		{
			if (displayActiveRequested)
			{
				DisplayRequest.RequestRelease();
				displayActiveRequested = false;
			}
		}
	}

	protected virtual partial void PlatformUpdateShouldMute()
	{
		if (Player is null)
		{
			return;
		}
		// Always queued, so it can run after the platform view was disposed, which detached the player (SetMediaPlayer(null))
		Dispatcher.Dispatch(() =>
		{
			if (Player?.MediaPlayer is WindowsMediaElement mediaPlayer)
			{
				// PlatformUpdateVolume ignores Volume while muted: unmuting applies the current one
				if (!MediaElement.ShouldMute)
				{
					mediaPlayer.Volume = MediaElement.Volume;
				}

				mediaPlayer.IsMuted = MediaElement.ShouldMute;
			}
		});
	}

	protected virtual async partial ValueTask PlatformUpdateSource()
	{
		if (Player is null)
		{
			return;
		}

		// A player that was told to play while it had no media would start this source without ShouldAutoPlay. It is paused before the first await,
		// because a Play() that directly follows the new Source is meant for that source
		if (!MediaElement.ShouldAutoPlay)
		{
			PlatformPause();
		}

		isPlayRequested = false;

		// The native states of a new source are reported as they come
		keepReportingStopped = isStopSettling = false;
		keepReportingFailed = false;

		int version;
		lock (sourceUpdateLock)
		{
			version = ++sourceUpdateVersion;
			adaptiveMediaSource?.DownloadRequested -= OnAdaptiveMediaSourceDownloadRequested;
			adaptiveMediaSource = null;
		}

		await Dispatcher.DispatchAsync(() => Player.PosterSource = new BitmapImage());

		// A newer source update (or Dispose) started while this one awaited: that one applies its source
		if (!IsCurrentSourceUpdate(version))
		{
			return;
		}

		if (MediaElement.Source is not MediaSource source)
		{
			ClearSource(Player);

			MediaElement.CurrentStateChanged(MediaElementState.None);

			return;
		}

		MediaElement.Position = TimeSpan.Zero;
		MediaElement.Duration = TimeSpan.Zero;
		Player.AutoPlay = MediaElement.ShouldAutoPlay;

		// A handler of the events of these resets can set another Source, whose update replaces this one
		if (!IsCurrentSourceUpdate(version))
		{
			return;
		}

		// Only giving the source to the player is guarded: an exception of the app's own event handlers (those of the resets above, for example) is
		// not a failure of the source. The MediaElement catches it and reports it once the update has ended (UpdateSource), so it neither stops the
		// update nor takes the media out of the player
		bool hasMedia;
		try
		{
			hasMedia = await SetPlayerSource(Player, source, version);
		}
		catch (Exception) when (!IsCurrentSourceUpdate(version))
		{
			// Superseded while it was opening its source: the failure concerns a source the MediaElement no longer has
			return;
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			// A source that cannot be applied replaces the previous media: that media leaves the player, so that it neither keeps playing nor
			// reports a state over Failed. The awaits above resume on the UI thread, which the player requires.
			keepReportingFailed = true;
			ClearSource(Player);
			MediaElement.MediaFailed(new MediaFailedEventArgs(ex.Message));
			Logger.LogError(ex, "{LogMessage}", ex.Message);

			return;
		}

		// A source without data behaves like a null Source: the previous media leaves the player
		if (!hasMedia && IsCurrentSourceUpdate(version))
		{
			ClearSource(Player);

			MediaElement.CurrentStateChanged(MediaElementState.None);
		}
	}

	protected virtual partial void PlatformUpdateShouldLoopPlayback()
	{
		if (Player is null)
		{
			return;
		}

		Player.MediaPlayer.IsLoopingEnabled = MediaElement.ShouldLoopPlayback;
	}

	/// <summary>
	/// Releases the unmanaged resources used by the <see cref="MediaManager"/> and optionally releases the managed resources.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> to release both managed and unmanaged resources; <see langword="false"/> to release only unmanaged resources.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (disposing)
		{
			lock (sourceUpdateLock)
			{
				// A source update that is still opening its source must not apply it any more
				sourceUpdateVersion++;
				adaptiveMediaSource?.DownloadRequested -= OnAdaptiveMediaSourceDownloadRequested;
				adaptiveMediaSource = null;
			}

			headerHttpClient?.Dispose();
			headerHttpClient = null;

			CancelMetadataArtworkUpdate();

			metadata?.Dispose();
			metadata = null;
			systemMediaControls = null;

			mediaPlayer = null;

			if (Player?.MediaPlayer is not null)
			{
				if (displayActiveRequested)
				{
					DisplayRequest.RequestRelease();
					displayActiveRequested = false;
				}

				Player.MediaPlayer.MediaOpened -= OnMediaElementMediaOpened;
				Player.MediaPlayer.MediaFailed -= OnMediaElementMediaFailed;
				Player.MediaPlayer.MediaEnded -= OnMediaElementMediaEnded;
				Player.MediaPlayer.VolumeChanged -= OnMediaElementVolumeChanged;
				Player.MediaPlayer.IsMutedChanged -= OnMediaElementIsMutedChanged;

				if (Player.MediaPlayer.PlaybackSession is not null)
				{
					Player.MediaPlayer.PlaybackSession.NaturalVideoSizeChanged -= OnNaturalVideoSizeChanged;
					Player.MediaPlayer.PlaybackSession.PlaybackRateChanged -= OnPlaybackSessionPlaybackRateChanged;
					Player.MediaPlayer.PlaybackSession.PlaybackStateChanged -= OnPlaybackSessionPlaybackStateChanged;
					Player.MediaPlayer.PlaybackSession.PositionChanged -= OnPlaybackSessionPositionChanged;
					Player.MediaPlayer.PlaybackSession.SeekCompleted -= OnPlaybackSessionSeekCompleted;
				}
			}
		}
	}

	// Neither CanSeek nor the playback state alone tells whether the player has media (Windows 11 26200): a MediaPlayer without media reports
	// CanSeek, and takes a position, while its state is None (its state until media is set), and once Pause() has made such a player Paused,
	// reading its CanSeek throws COMException (E_FAIL). MediaPlayer.Source is no witness either: SetUriSource and SetFileSource, which the
	// source update uses, leave it null.
	static bool CanSeekMedia(MediaPlayer player)
	{
		if (player.PlaybackSession.PlaybackState is MediaPlaybackState.None)
		{
			return false;
		}

		try
		{
			return player.CanSeek;
		}
		catch (COMException)
		{
			return false;
		}
	}

	static string GetFullAppPackageFilePath(in string filename)
	{
		ArgumentNullException.ThrowIfNull(filename);

		var normalizedFilename = NormalizePath(filename);
		return Path.Combine(AppPackageService.FullAppPackageFilePath, normalizedFilename);

		static string NormalizePath(string filename) => filename.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
	}

	static bool IsZero<TValue>(TValue numericValue) where TValue : INumber<TValue>
	{
		return TValue.IsZero(numericValue);
	}

	// Neither a live stream (its NaturalDuration is TimeSpan.MaxValue) nor media whose duration the player does not know (zero) has an
	// end to clamp to.
	static TimeSpan ClampToTheMedia(TimeSpan position, TimeSpan naturalDuration)
	{
		if (position < TimeSpan.Zero)
		{
			return TimeSpan.Zero;
		}

		return naturalDuration > TimeSpan.Zero && position > naturalDuration ? naturalDuration : position;
	}

	async ValueTask<bool> SetPlayerSource(MediaPlayerElement player, MediaSource source, int version)
	{
		playerWasGivenMedia = true;

		if (source is UriMediaSource uriMediaSource)
		{
			var uri = uriMediaSource.Uri?.AbsoluteUri;
			if (string.IsNullOrWhiteSpace(uri))
			{
				return false;
			}

			var headers = uriMediaSource.HttpHeaders;
			if (headers.Count > 0)
			{
				await SetUriSourceWithHeaders(new Uri(uri), headers, version);
			}
			else
			{
				Volatile.Write(ref playerMediaVersion, version);
				player.MediaPlayer.SetUriSource(new Uri(uri));
			}

			return true;
		}

		if (source is FileMediaSource fileMediaSource)
		{
			var filename = fileMediaSource.Path;
			if (string.IsNullOrWhiteSpace(filename))
			{
				return false;
			}

			StorageFile storageFile = await StorageFile.GetFileFromPathAsync(filename);
			if (IsCurrentSourceUpdate(version))
			{
				Volatile.Write(ref playerMediaVersion, version);
				player.MediaPlayer.SetFileSource(storageFile);
			}

			return true;
		}

		if (source is ResourceMediaSource resourceMediaSource)
		{
			if (string.IsNullOrWhiteSpace(resourceMediaSource.Path))
			{
				Logger.LogInformation("ResourceMediaSource Path is null or empty");
				return false;
			}

			string path = GetFullAppPackageFilePath(resourceMediaSource.Path);
			if (string.IsNullOrWhiteSpace(path))
			{
				return false;
			}

			Volatile.Write(ref playerMediaVersion, version);
			player.MediaPlayer.SetUriSource(new Uri(path));
			return true;
		}

		if (source is StreamMediaSource streamMediaSource)
		{
			if (streamMediaSource.Stream is null)
			{
				return false;
			}

			var randomAccessStream = streamMediaSource.Stream.AsRandomAccessStream();
			Volatile.Write(ref playerMediaVersion, version);
			player.Source = WinMediaSource.CreateFromStream(randomAccessStream, streamMediaSource.Stream.GetMimeType());
			return true;
		}

		throw new NotSupportedException($"{source.GetType().FullName} is not yet supported for {nameof(MediaElement.Source)}");
	}

	async Task SetUriSourceWithHeaders(Uri uri, IDictionary<string, string> headers, int version)
	{
		// A newer update can already have started: the handlers of the PositionChanged and PropertyChanged events that PlatformUpdateSource
		// raises before this call run synchronously and can set Source again.
		if (Player is null || !IsCurrentSourceUpdate(version))
		{
			return;
		}

		var httpClient = headerHttpClient ??= new HttpClient();
		httpClient.DefaultRequestHeaders.Clear();

		foreach (var header in headers)
		{
			if (!httpClient.DefaultRequestHeaders.TryAppendWithoutValidation(header.Key, header.Value))
			{
				throw new InvalidOperationException($"Failed to append HTTP header '{header.Key}'. The header name may be empty or contain invalid characters.");
			}
		}

		var adaptiveResult = await AdaptiveMediaSource.CreateFromUriAsync(uri, httpClient).AsTask().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

		if (adaptiveResult.Status is AdaptiveMediaSourceCreationStatus.Success && adaptiveResult.MediaSource is not null)
		{
			var newAdaptiveMediaSource = adaptiveResult.MediaSource;
			bool isSuperseded;
			lock (sourceUpdateLock)
			{
				// Superseded while the manifest loaded: the newer update has already released the previous adaptive source
				isSuperseded = version != sourceUpdateVersion;
				if (!isSuperseded)
				{
					adaptiveMediaSource = newAdaptiveMediaSource;
				}
			}

			if (isSuperseded)
			{
				// Nothing uses the adaptive source this update created: it is closed, not left to the garbage collector
				newAdaptiveMediaSource.Dispose();
				return;
			}

			// Made on the UI thread, which releases it: the UI thread pumps messages when it releases a MediaSource made on the thread pool, and a pump
			// inside a XAML frame can end the app (0xC000027B). The subscription is added there too, where it is removed.
			await Dispatcher.DispatchAsync(() =>
			{
				// Checked again on the UI thread, where source updates start: a newer update has also released this adaptive source, so it is closed
				bool isStillCurrent;
				lock (sourceUpdateLock)
				{
					isStillCurrent = IsCurrentSourceUpdate(version);
					if (isStillCurrent)
					{
						newAdaptiveMediaSource.DownloadRequested += OnAdaptiveMediaSourceDownloadRequested;
					}
				}

				if (!isStillCurrent)
				{
					newAdaptiveMediaSource.Dispose();
					return;
				}

				Player.AutoPlay = MediaElement.ShouldAutoPlay;
				Volatile.Write(ref playerMediaVersion, version);
				Player.Source = WinMediaSource.CreateFromAdaptiveMediaSource(newAdaptiveMediaSource);
			});
		}
		else
		{
			// The response of the manifest request (here a media file, not a manifest) comes with its body unread, and it holds its connection
			// until its content is closed: left to the garbage collector, six of them use up the connections that this process may open to that
			// host (HttpBaseProtocolFilter.MaxConnectionsPerServer), and every later request to the host, the HEAD below included, waits for one
			// until it times out
			if (adaptiveResult.HttpResponseMessage is Windows.Web.Http.HttpResponseMessage manifestResponse)
			{
				manifestResponse.Content?.Dispose();
				manifestResponse.Dispose();
			}

			if (IsCurrentSourceUpdate(version))
			{
				var stream = await HttpRandomAccessStream.CreateAsync(httpClient, uri);
				await Dispatcher.DispatchAsync(() =>
				{
					if (IsCurrentSourceUpdate(version))
					{
						Player.AutoPlay = MediaElement.ShouldAutoPlay;
						Volatile.Write(ref playerMediaVersion, version);
						Player.Source = WinMediaSource.CreateFromStream(stream, string.Empty);
					}
				});
			}
		}
	}

	bool IsCurrentSourceUpdate(int version) => Volatile.Read(ref sourceUpdateVersion) == version;

	void ClearSource(MediaPlayerElement player)
	{
		player.Source = null;

		// Set*Source media bypasses player.Source, so the MediaPlayer is cleared itself; only when it had media, because a null assignment
		// to a sourceless player starts an engine load that can race a quick Dispose.
		if (playerWasGivenMedia)
		{
			player.MediaPlayer?.Source = null;
			playerWasGivenMedia = false;
		}

		MediaElement.MediaWidth = MediaElement.MediaHeight = 0;
		MediaElement.Position = TimeSpan.Zero;
		MediaElement.Duration = TimeSpan.Zero;

		// Without media there is no system media session (Metadata.SetMetadata switches the controls on again for media with metadata)
		systemMediaControls?.IsEnabled = false;

		// Without media nothing plays: the request to keep the screen on that Play() made ends, as Pause() and Stop() end it
		if (displayActiveRequested)
		{
			DisplayRequest.RequestRelease();
			displayActiveRequested = false;
		}
	}

	async void OnAdaptiveMediaSourceDownloadRequested(AdaptiveMediaSource sender, AdaptiveMediaSourceDownloadRequestedEventArgs args)
	{
		if (headerHttpClient is null)
		{
			return;
		}

		var deferral = args.GetDeferral();
		try
		{
			using var request = new HttpRequestMessage(HttpMethod.Get, args.ResourceUri);

			// A byte-range resource (an #EXT-X-BYTERANGE segment, for example) is a part of a larger file: fetch only that part
			if (args.ResourceByteRangeOffset is ulong offset)
			{
				request.Headers.TryAppendWithoutValidation("Range", args.ResourceByteRangeLength is ulong length and > 0
					? $"bytes={offset}-{offset + length - 1}"
					: $"bytes={offset}-");
			}

			using var response = await headerHttpClient.SendRequestAsync(request).AsTask().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
			response.EnsureSuccessStatusCode();
			args.Result.InputStream = await response.Content.ReadAsInputStreamAsync().AsTask();
		}
		catch (Exception ex)
		{
			Trace.WriteLine($"MediaElement [Windows]: DownloadRequested failed for {args.ResourceUri}: {ex.Message}");
		}
		finally
		{
			deferral.Complete();
		}
	}

	// MediaOpened arrives on a worker thread, and the metadata is read from the MediaElement (UpdateMediaElement says why that needs the UI thread)
	async ValueTask UpdateMetadataOfTheOpenedSource(int version)
	{
		if (Dispatcher.IsDispatchRequired)
		{
			await Dispatcher.DispatchAsync(() => UpdateMetadata());
		}
		else
		{
			await UpdateMetadata();
		}

		async Task UpdateMetadata()
		{
			// A MediaOpened handler can replace Source: the replacement is still opening, and its own MediaOpened updates its metadata. Marking it
			// as opened here would let a change of the artwork read the artwork of media that is still loading.
			if (!IsCurrentSourceUpdate(version))
			{
				return;
			}

			// From now on a change of the artwork updates this media (PlatformUpdateMetadataArtwork)
			openedSourceUpdateVersion = version;
			await UpdateMetadataOfTheOpenedMedia(version, isArtworkChange: false);
		}
	}

	// UI thread only
	async ValueTask UpdateMetadataOfTheOpenedMedia(int version, bool isArtworkChange)
	{
		if (Player is null)
		{
			return;
		}

		var token = ReplaceMetadataArtworkUpdate();
		hasUnreadMetadataArtworkChange = false;
		var (artworkSource, metadataArtworkUrl) = MetadataArtworkResolver.Resolve(MediaElement);
		if (artworkSource is null && !string.IsNullOrWhiteSpace(metadataArtworkUrl))
		{
			// The string is left out, because it can hold a secret
#pragma warning disable CS0618 // MetadataArtworkUrl stays supported: it is used while MetadataArtworkSource is null
			Logger.LogWarning("Unable to load the metadata artwork {ArtworkSource}: it is neither a URL nor a path", nameof(MediaElement.MetadataArtworkUrl));
#pragma warning restore CS0618
		}

		// New media shows its title, its artist and the state of the controls at once, without the thumbnail of the previous media: its artwork can
		// take long to load (a download, a slow stream), and it follows once loaded. A change of the artwork keeps the previous one until then.
		if (!isArtworkChange && artworkSource is not null && !TryPublishMetadata(version, artworkSource: null, thumbnail: null, token))
		{
			return;
		}

		var artwork = artworkSource is null ? null : await LoadMetadataArtwork(artworkSource, token);
		if (!TryPublishMetadata(version, artworkSource, artwork?.Thumbnail, token))
		{
			return;
		}

		// The poster of opening media starts empty (PlatformUpdateSource); a change of the artwork replaces the poster of the previous artwork
		if (artwork is not null || isArtworkChange)
		{
			await SetPoster(artwork, version, token);
		}
	}

	// Checked right before the metadata is published: an older update that was current before it awaited must not overwrite what a newer update
	// published meanwhile
	bool TryPublishMetadata(int version, MediaSource? artworkSource, RandomAccessStreamReference? thumbnail, CancellationToken token)
	{
		// No controls: there was no platform view, or the manager was disposed while a MediaOpened was still being handled
		if (systemMediaControls is null || !IsCurrentMetadataUpdate(version, token))
		{
			return false;
		}

		metadata ??= new(systemMediaControls, MediaElement, Dispatcher);
		metadata.SetMetadata(MediaElement, artworkSource, thumbnail);
		return true;
	}

	void RunOnUiThread(Action updateOnUiThread)
	{
		if (Dispatcher.IsDispatchRequired)
		{
			Dispatcher.Dispatch(updateOnUiThread);
		}
		else
		{
			updateOnUiThread();
		}
	}

	// The MediaPlayer raises its events on worker threads, and the properties of a MediaElement can only be used on the UI thread: MAUI keeps their
	// values in a Dictionary, which two threads that each set a property for the first time corrupt for good, and the next read of a property can
	// then end the app. An update that a newer source overtook in the queue concerns media that the player no longer has. Dispose, which comes before
	// the platform view closes the player, clears mediaPlayer: that also stops the update of an event that arrived while Dispose ran.
	void UpdateMediaElement(Action applyPlayerEvent) => UpdateMediaElement(Volatile.Read(ref sourceUpdateVersion), applyPlayerEvent);

	void UpdateMediaElement(int version, Action applyPlayerEvent)
	{
		RunOnUiThread(() =>
		{
			if (mediaPlayer is not null && IsCurrentSourceUpdate(version))
			{
				applyPlayerEvent();
			}
		});
	}

	async void OnMediaElementMediaOpened(WindowsMediaElement sender, object args)
	{
		if (Player is null)
		{
			return;
		}

		// Before MediaOpened is raised, so that a Pause() or Stop() in its handlers has the last word
		RunOnUiThread(ApplyOpenedMedia);

		// The version of the media that opened, read before its handlers run: they can replace Source
		var version = Volatile.Read(ref playerMediaVersion);

		MediaElement.MediaOpened();

		await UpdateMetadataOfTheOpenedSource(version);

		void ApplyOpenedMedia()
		{
			if (mediaPlayer is not WindowsMediaElement player)
			{
				return;
			}

			MediaElement.Duration = player.NaturalDuration == TimeSpan.MaxValue
				? TimeSpan.Zero
				: player.NaturalDuration;

			if (isPlayRequested)
			{
				player.Play();
			}
		}
	}

	void OnMediaElementMediaEnded(WindowsMediaElement sender, object args) => UpdateMediaElement(Volatile.Read(ref playerMediaVersion), () =>
	{
		// The player settles in Paused at the end of the media, which must not overwrite the Stopped state reported here. The media has played
		// to its end, so a Playing that follows comes from a new play (the transport controls) and is reported.
		keepReportingStopped = true;
		isStopSettling = false;

		MediaElement.MediaEnded();
	});

	void OnMediaElementMediaFailed(WindowsMediaElement sender, MediaPlayerFailedEventArgs args)
	{
		var version = Volatile.Read(ref playerMediaVersion);
		string errorMessage = string.Empty;
		string errorCode = string.Empty;
		string error = args.Error.ToString();

		if (!string.IsNullOrWhiteSpace(args.ErrorMessage))
		{
			errorMessage = $"Error message: {args.ErrorMessage}";
		}

		if (args.ExtendedErrorCode != null)
		{
			errorCode = $"Error code: {args.ExtendedErrorCode.Message}";
		}

		var message = string.Join(", ",
			new[] { error, errorCode, errorMessage }
			.Where(s => !string.IsNullOrEmpty(s)));

		UpdateMediaElement(version, () => MediaElement.MediaFailed(new MediaFailedEventArgs(message)));

		Logger?.LogError("{LogMessage}", message);
	}

	// The MediaPlayer raises IsMutedChanged and VolumeChanged on a worker thread, and the event of a change can arrive after the app made another
	// one: the event of the volume the manager applied when it connected the player can come after the app's next Volume. So the view gets the
	// player's state when the UI thread handles the event, not the state the event reports, and a late event cannot undo a newer ShouldMute or
	// Volume (both of which the app sets on the UI thread).
	void OnMediaElementIsMutedChanged(WindowsMediaElement sender, object args) => Dispatcher.Dispatch(() =>
	{
		if (mediaPlayer is WindowsMediaElement player)
		{
			MediaElement.ShouldMute = player.IsMuted;
		}
	});

	void OnMediaElementVolumeChanged(WindowsMediaElement sender, object args) => Dispatcher.Dispatch(() =>
	{
		if (mediaPlayer is WindowsMediaElement player)
		{
			MediaElement.Volume = player.Volume;
		}
	});

	void OnNaturalVideoSizeChanged(MediaPlaybackSession sender, object args) => UpdateMediaElement(() =>
	{
		MediaElement.MediaWidth = (int)sender.NaturalVideoWidth;
		MediaElement.MediaHeight = (int)sender.NaturalVideoHeight;
	});

	void OnPlaybackSessionPlaybackRateChanged(MediaPlaybackSession sender, object args)
	{
		// Read here: a queued update can run after the platform view was disposed, which closed the player and this session
		var playbackRate = sender.PlaybackRate;

		// The event of every write of the rate arrives on a worker thread, so the app may have applied a newer Speed by the time the update runs, which
		// the rate of an earlier write must not undo: only a rate that the open session still has is applied. That also covers a newer
		// source, so this needs no UpdateMediaElement.
		RunOnUiThread(() =>
		{
			if (mediaPlayer is not null
				&& AreFloatingPointNumbersEqual(sender.PlaybackRate, playbackRate)
				&& !AreFloatingPointNumbersEqual(MediaElement.Speed, playbackRate))
			{
				MediaElement.Speed = playbackRate;
			}
		});
	}

	void OnPlaybackSessionPlaybackStateChanged(MediaPlaybackSession sender, object args)
	{
		UpdateMediaElement(() =>
		{
			if (keepReportingFailed)
			{
				return;
			}

			// Read here, not when the event arrived: a Stop() or a Pause() can have come in between, and an older state must not overwrite theirs
			var newState = sender.PlaybackState switch
			{
				MediaPlaybackState.Buffering => MediaElementState.Buffering,
				MediaPlaybackState.Playing => MediaElementState.Playing,
				MediaPlaybackState.Paused => MediaElementState.Paused,
				MediaPlaybackState.Opening => MediaElementState.Opening,
				_ => MediaElementState.None,
			};

			if (IsNativeStateReported(newState))
			{
				MediaElement.CurrentStateChanged(newState);
			}
		});

		// An update that came while the media opened or buffered was dropped, and a player at rest raises no other
		Dispatcher.Dispatch(PlatformUpdatePosition);

		if (sender.PlaybackState == MediaPlaybackState.Playing && IsZero<double>(sender.PlaybackRate))
		{
			Dispatcher.Dispatch(() =>
			{
				// The queued write can run after the platform view was disposed, which closed the player and this session
				if (mediaPlayer is not null)
				{
					sender.PlaybackRate = 1;
				}
			});
		}
	}

	// Also changes keepReportingStopped and isStopSettling. UI thread only.
	bool IsNativeStateReported(MediaElementState newState)
	{
		if (!keepReportingStopped)
		{
			return true;
		}

		switch (newState)
		{
			case MediaElementState.Paused:
				// The pause of Stop() (or of the end of the media) has taken effect: a Playing from now on comes from a new play
				isStopSettling = false;
				return false;

			case MediaElementState.Buffering:
			case MediaElementState.Playing when isStopSettling:
				// After Stop() or the end of the media, the player buffers before it settles, and a play that came before Stop() is stale
				return false;

			default:
				// A play started after the stop settled without Play() (the transport controls), or the media changes (Opening) or closes (None)
				keepReportingStopped = isStopSettling = false;
				return true;
		}
	}

	// Raised on a worker thread, at a pace that Windows chooses and does not document. Not every seek of a paused player raises it, so SeekTo and
	// Stop set Position themselves.
	void OnPlaybackSessionPositionChanged(MediaPlaybackSession sender, object args) => Dispatcher.Dispatch(PlatformUpdatePosition);

	void OnPlaybackSessionSeekCompleted(MediaPlaybackSession sender, object args)
	{
		// SeekTo wrote the position it asked for, and the player can settle elsewhere
		Dispatcher.Dispatch(PlatformUpdatePosition);
		MediaElement?.SeekCompleted();
	}
}