using AVFoundation;
using CommunityToolkit.Maui.Views;
using CoreMedia;
using Foundation;
using MediaPlayer;
using Microsoft.Extensions.Logging;
using UIKit;

namespace CommunityToolkit.Maui.Core;

/// <summary>
/// What the image of an artwork is loaded from: a URL, or the bytes of a stream or of a download with the <see cref="UriMediaSource.HttpHeaders"/>
/// of its source.
/// </summary>
sealed record ResolvedArtwork(NSUrl? Url, Func<CancellationToken, Task<byte[]?>>? GetBytesAsync, string Description)
{
	int hasLoggedFailure;

	// Now Playing and the poster both load the image, and Now Playing loads it again at later playback changes
	public bool TryClaimFailureLog() => Interlocked.Exchange(ref hasLoggedFailure, 1) is 0;
}

sealed class Metadata : IDisposable
{
	static readonly UIImage defaultUIImage = new();
	static readonly MPNowPlayingInfo nowPlayingInfoDefault = new()
	{
		AlbumTitle = string.Empty,
		Title = string.Empty,
		Artist = string.Empty,
		PlaybackDuration = 0,
		IsLiveStream = false,
		PlaybackRate = 0,
		ElapsedPlaybackTime = 0,
		Artwork = new(boundsSize: new(0, 0), requestHandler: _ => defaultUIImage)
	};

	static Metadata? nowPlayingInfoPublisher;

	readonly PlatformMediaElement player;
	readonly Action play;
	readonly ILogger? logger;
	readonly List<(MPRemoteCommand Command, NSObject Target)> remoteCommandTargets = [];

	// SetMetadata runs at every change of the playback status: resolved once for the media, an artwork that cannot be loaded is logged once
	(object ConfiguredArtwork, ResolvedArtwork? Artwork)? resolvedArtwork;

	/// <summary>
	/// Initializes a new instance of the <see cref="Metadata"/> class.
	/// </summary>
	/// <param name="player"></param>
	/// <param name="play">Starts playback at the requested speed (<see cref="AVPlayer.Play"/> starts at <see cref="AVPlayer.DefaultRate"/>, which only exists from iOS 16 and Mac Catalyst 16).</param>
	/// <param name="logger">Logs artwork that cannot be loaded.</param>
	public Metadata(PlatformMediaElement player, Action play, ILogger? logger = null)
	{
		this.player = player;
		this.play = play;
		this.logger = logger;
		MPNowPlayingInfoCenter.DefaultCenter.NowPlaying = nowPlayingInfoDefault;

		var commandCenter = MPRemoteCommandCenter.Shared;

		commandCenter.TogglePlayPauseCommand.Enabled = true;
		AddTarget(commandCenter.TogglePlayPauseCommand, ToggleCommand);

		commandCenter.PlayCommand.Enabled = true;
		AddTarget(commandCenter.PlayCommand, PlayCommand);

		commandCenter.PauseCommand.Enabled = true;
		AddTarget(commandCenter.PauseCommand, PauseCommand);

		commandCenter.ChangePlaybackPositionCommand.Enabled = true;
		AddTarget(commandCenter.ChangePlaybackPositionCommand, SeekCommand);

		commandCenter.SeekBackwardCommand.Enabled = true;
		AddTarget(commandCenter.SeekBackwardCommand, SeekBackwardCommand);

		commandCenter.SeekForwardCommand.Enabled = false;
		AddTarget(commandCenter.SeekForwardCommand, SeekForwardCommand);
	}

	/// <summary>
	/// The metadata for the currently playing media.
	/// </summary>
	public MPNowPlayingInfo NowPlayingInfo { get; } = new();


	/// <summary>
	/// Clears the metadata for the currently playing media.
	/// </summary>
	public static void ClearNowPlaying()
	{
		nowPlayingInfoPublisher = null;
		MPNowPlayingInfoCenter.DefaultCenter.NowPlaying = nowPlayingInfoDefault;
	}

	/// <summary>
	/// Sets the data for the currently playing media from the media element.
	/// </summary>
	/// <param name="playerItem"></param>
	/// <param name="mediaElement"></param>
	public void SetMetadata(AVPlayerItem? playerItem, IMediaElement? mediaElement)
	{
		if (mediaElement is null)
		{
			Metadata.ClearNowPlaying();
			return;
		}

		RefreshNowPlayingInfo(playerItem, mediaElement);
		PublishNowPlayingInfo();
	}

	/// <summary>
	/// Sets the data of loaded media whose artwork has changed, and shows it unless Now Playing belongs to another media element.
	/// </summary>
	public void SetMetadataOfChangedArtwork(AVPlayerItem playerItem, IMediaElement mediaElement)
	{
		ForgetResolvedArtwork();
		RefreshNowPlayingInfo(playerItem, mediaElement);

		// Every MediaElement shares Now Playing: a change to one that the user is not listening to must not take it over
		if (player.TimeControlStatus is AVPlayerTimeControlStatus.Playing
			|| nowPlayingInfoPublisher is null
			|| ReferenceEquals(nowPlayingInfoPublisher, this))
		{
			PublishNowPlayingInfo();
		}
	}

	/// <summary>
	/// Makes the next use of the artwork resolve it again, for new media or a change of the artwork.
	/// </summary>
	public void ForgetResolvedArtwork() => resolvedArtwork = null;

	void RefreshNowPlayingInfo(AVPlayerItem? playerItem, IMediaElement mediaElement)
	{
		NowPlayingInfo.Title = mediaElement.MetadataTitle;
		NowPlayingInfo.Artist = mediaElement.MetadataArtist;
		NowPlayingInfo.PlaybackDuration = playerItem?.Duration.Seconds ?? 0;
		NowPlayingInfo.IsLiveStream = false;
		NowPlayingInfo.PlaybackRate = GetPlaybackRate(mediaElement.Speed);
		NowPlayingInfo.ElapsedPlaybackTime = playerItem?.CurrentTime.Seconds ?? 0;

		NowPlayingInfo.Artwork = CreateArtwork(ResolveArtwork(mediaElement), logger);
	}

	public void PublishNowPlayingInfo()
	{
		nowPlayingInfoPublisher = this;
		MPNowPlayingInfoCenter.DefaultCenter.NowPlaying = NowPlayingInfo;
	}

	public void PublishPlaybackRate(double speed)
	{
		NowPlayingInfo.PlaybackRate = GetPlaybackRate(speed);
		PublishNowPlayingInfo();
	}

	// A rate of 0 is how Now Playing shows paused media: the system advances the elapsed time on the lock screen and in Control Center at this rate
	double GetPlaybackRate(double speed) => player.TimeControlStatus is AVPlayerTimeControlStatus.Playing ? speed : 0;

	/// <summary>
	/// Unregisters from the shared <see cref="MPRemoteCommandCenter"/>, which would otherwise keep this instance alive and keep
	/// sending it commands for a player that is gone.
	/// </summary>
	public void Dispose()
	{
		// The command center is shared by every player of the app: only this instance's targets are removed
		foreach (var (command, target) in remoteCommandTargets)
		{
			command.RemoveTarget(target);
			target.Dispose();
		}

		remoteCommandTargets.Clear();

		// The lock screen and Control Center must not keep showing the media of a player that is gone; another player's media stays
		if (ReferenceEquals(nowPlayingInfoPublisher, this))
		{
			ClearNowPlaying();
		}
	}

	/// <summary>
	/// Resolves the location of the artwork a media element shows: <see cref="IMediaElement.MetadataArtworkSource"/> when it is set, else
	/// <see cref="IMediaElement.MetadataArtworkUrl"/>.
	/// </summary>
	/// <returns>The URL, or <see langword="null"/> when there is no artwork to load.</returns>
	internal static NSUrl? ResolveArtworkUrl(IMediaElement mediaElement)
	{
		var (artworkSource, metadataArtworkUrl) = MetadataArtworkResolver.Resolve(mediaElement);
		if (GetArtworkUrl(artworkSource) is NSUrl artworkUrl)
		{
			return artworkUrl;
		}

		// Earlier releases gave MetadataArtworkUrl to NSURL as written, and their poster showed any URL that NSData reads (a data: URL, for example)
		return string.IsNullOrWhiteSpace(metadataArtworkUrl) ? null : NSUrl.FromString(metadataArtworkUrl);
	}

	/// <summary>
	/// Resolves the location of the artwork a <see cref="MediaSource"/> points to.
	/// </summary>
	/// <returns>The URL, or <see langword="null"/> for a source that cannot be an artwork (such as a stream) or that points to nothing.</returns>
	internal static NSUrl? GetArtworkUrl(MediaSource? artworkSource)
	{
		switch (artworkSource)
		{
			case UriMediaSource { Uri: Uri uri } when MetadataArtworkPaths.IsHttpUri(uri) || (uri.IsAbsoluteUri && uri.IsFile):
				return NSUrl.FromString(uri.AbsoluteUri);

			case FileMediaSource fileMediaSource:
				return MetadataArtworkPaths.GetLocalFilePath(fileMediaSource.Path) is string localFilePath
					? NSUrl.CreateFileUrl(localFilePath)
					: null;

			case ResourceMediaSource { Path: string path } when !string.IsNullOrWhiteSpace(path) && Path.HasExtension(path):
				// Same split as MediaManager.CreateAsset, so a resource resolves to the file the player would open
				return NSBundle.MainBundle.GetUrlForResource(
					Path.GetFileNameWithoutExtension(path),
					Path.GetExtension(path)[1..],
					Path.GetDirectoryName(path) ?? string.Empty);

			default:
				return null;
		}
	}

	/// <summary>
	/// Resolves what the artwork a media element shows is loaded from: <see cref="IMediaElement.MetadataArtworkSource"/> when it is set, else
	/// <see cref="IMediaElement.MetadataArtworkUrl"/>.
	/// </summary>
	/// <returns>The artwork, or <see langword="null"/> when there is none to load.</returns>
	/// <param name="mediaElement">The media element.</param>
	internal ResolvedArtwork? ResolveArtwork(IMediaElement mediaElement)
	{
		var (artworkSource, metadataArtworkUrl) = MetadataArtworkResolver.Resolve(mediaElement);

		// Nothing tells of a change of MetadataArtworkUrl, which earlier releases also read at each playback change: its value is compared
		if ((metadataArtworkUrl ?? (object?)artworkSource) is not object configuredArtwork)
		{
			return null;
		}

		if (!Equals(resolvedArtwork?.ConfiguredArtwork, configuredArtwork))
		{
			resolvedArtwork = (configuredArtwork, artworkSource is null || metadataArtworkUrl is not null
				? ResolveMetadataArtworkUrl(mediaElement, artworkSource, metadataArtworkUrl)
				: ResolveArtworkSource(artworkSource, mediaElement.Source));
		}

		return resolvedArtwork?.Artwork;
	}

	ResolvedArtwork? ResolveMetadataArtworkUrl(IMediaElement mediaElement, MediaSource? artworkSource, string? metadataArtworkUrl)
	{
		var description = artworkSource is null ? "of MetadataArtworkUrl" : MetadataArtworkResolver.GetLogName(artworkSource);
		if (ResolveArtworkUrl(mediaElement) is NSUrl artworkUrl)
		{
			return new ResolvedArtwork(artworkUrl, null, description);
		}

		// The string is left out, because it can hold a secret
		if (!string.IsNullOrWhiteSpace(metadataArtworkUrl))
		{
			LogUnresolvedArtwork(description, artworkSource is null ? "it is neither a URL nor a path" : "it cannot be found");
		}

		return null;
	}

	ResolvedArtwork? ResolveArtworkSource(MediaSource artworkSource, MediaSource? mediaSource)
	{
		switch (artworkSource)
		{
			// NSData cannot send headers: the artwork is downloaded with them, as AVURLAsset downloads Source with them
			case UriMediaSource { Uri: Uri uri, HttpHeaders.Count: > 0 } uriSource when MetadataArtworkPaths.IsHttpUri(uri):
				KeyValuePair<string, string>[] httpHeaders = [.. uriSource.HttpHeaders];
				// LoadImage blocks its thread, which can be the main thread: no part of the download may need that thread
				return new ResolvedArtwork(null, token => Task.Run(async () => (byte[]?)await MetadataArtworkLoader.DownloadAsync(uri, httpHeaders, token).ConfigureAwait(false), token), MetadataArtworkResolver.GetLogName(artworkSource));

			case StreamMediaSource { Stream: Stream stream } when MetadataArtworkLoader.IsStreamOfTheSource(stream, mediaSource):
				LogUnresolvedArtwork(MetadataArtworkResolver.GetLogName(artworkSource), $"its stream is that of {nameof(IMediaElement.Source)}, which the player reads");
				return null;

			case StreamMediaSource { Stream: not null } streamSource:
				// The read is captured, not the source: Now Playing outlives the media element and the view model that the source is bound to.
				// Nothing may ask for the image, so the read reports its own failure
				var bytesTask = MetadataArtworkLoader.GetStreamBytesOrLogFailureAsync(streamSource, logger);
				return new ResolvedArtwork(null, bytesTask.WaitAsync, "from a stream");

			default:
				if (GetArtworkUrl(artworkSource) is NSUrl artworkUrl)
				{
					return new ResolvedArtwork(artworkUrl, null, MetadataArtworkResolver.GetLogName(artworkSource));
				}

				LogUnresolvedArtwork(MetadataArtworkResolver.GetLogName(artworkSource), "it cannot be found");
				return null;
		}
	}

	// No artwork is silent; artwork that points to nothing (a misspelled resource, for example) is logged, as on the other platforms
	void LogUnresolvedArtwork(string description, string reason) =>
		logger?.LogWarning("Unable to load the metadata artwork {ArtworkSource}: {Reason}", description, reason);

	/// <summary>
	/// Loads the image of an artwork. It reads files and downloads on the calling thread, so the poster calls it off the main thread.
	/// </summary>
	/// <returns>The image, or <see langword="null"/> when the load was canceled, or when the artwork cannot be read or is not an image, which is logged.</returns>
	internal static UIImage? LoadImage(ResolvedArtwork artwork, ILogger? logger, CancellationToken token)
	{
		try
		{
			NSData? data;
			if (artwork.GetBytesAsync is Func<CancellationToken, Task<byte[]?>> getBytesAsync)
			{
				// Now Playing takes the image itself from its request handler, so this waits, as NSData.FromUrl does
				if (getBytesAsync(token).GetAwaiter().GetResult() is not byte[] bytes)
				{
					return null;
				}

				data = NSData.FromArray(bytes);
			}
			else
			{
				// NSData.FromUrl cannot be canceled: a replaced load runs to its end, and its result is dropped
				data = artwork.Url is NSUrl url ? NSData.FromUrl(url) : null;
			}

			var image = data is null ? null : UIImage.LoadFromData(data);

			// An image without a size has no aspect ratio, which Now Playing and the poster need to scale it
			if (image is null || image.Size.Width <= 0 || image.Size.Height <= 0)
			{
				LogFailure("it cannot be read or is not an image");
				return null;
			}

			return image;
		}
		catch (Exception ex)
		{
			// On Apple the inner exception of a failed download holds the full URL, secrets in its query included
			LogFailure(ex.Message);
			return null;
		}

		// A load that was canceled has nothing to report
		void LogFailure(string errorMessage)
		{
			if (!token.IsCancellationRequested && artwork.TryClaimFailureLog())
			{
				logger?.LogWarning("Unable to load the metadata artwork {ArtworkUrl}: {ErrorMessage}", artwork.Description, errorMessage);
			}
		}
	}

	/// <summary>
	/// Loads the image of an artwork, logging to the logger of this instance when it cannot be loaded.
	/// </summary>
	internal UIImage? LoadImage(ResolvedArtwork artwork, CancellationToken token = default) => LoadImage(artwork, logger, token);

	// The artwork is resolved on the calling thread and captured alone: Now Playing outlives the media element, so the handler must not hold it
	static MPMediaItemArtwork CreateArtwork(ResolvedArtwork? artwork, ILogger? logger) =>
		new(boundsSize: new(320, 240), requestHandler: _ => (artwork is null ? null : LoadImage(artwork, logger, CancellationToken.None)) ?? defaultUIImage);

	void AddTarget(MPRemoteCommand command, Func<MPRemoteCommandEvent, MPRemoteCommandHandlerStatus> handler) =>
		remoteCommandTargets.Add((command, command.AddTarget(handler)));

	MPRemoteCommandHandlerStatus SeekCommand(MPRemoteCommandEvent? commandEvent)
	{
		if (commandEvent is not MPChangePlaybackPositionCommandEvent eventArgs)
		{
			return MPRemoteCommandHandlerStatus.CommandFailed;
		}

		// A time scale of 1000 keeps the milliseconds of the requested position (a time scale of 1 rounds it to whole seconds)
		var seekTime = CMTime.FromSeconds(eventArgs.PositionTime, 1000);
		player.Seek(seekTime);
		return MPRemoteCommandHandlerStatus.Success;
	}

	MPRemoteCommandHandlerStatus SeekBackwardCommand(MPRemoteCommandEvent? commandEvent)
	{
		if (commandEvent is null)
		{
			return MPRemoteCommandHandlerStatus.CommandFailed;
		}

		var seekTime = player.CurrentTime - CMTime.FromSeconds(10, 1);
		player.Seek(seekTime);
		return MPRemoteCommandHandlerStatus.Success;
	}

	MPRemoteCommandHandlerStatus SeekForwardCommand(MPRemoteCommandEvent? commandEvent)
	{
		if (commandEvent is null)
		{
			return MPRemoteCommandHandlerStatus.CommandFailed;
		}

		var seekTime = player.CurrentTime + CMTime.FromSeconds(10, 1);
		player.Seek(seekTime);
		return MPRemoteCommandHandlerStatus.Success;
	}

	MPRemoteCommandHandlerStatus PlayCommand(MPRemoteCommandEvent? commandEvent)
	{
		if (commandEvent is null)
		{
			return MPRemoteCommandHandlerStatus.CommandFailed;
		}

		play();
		return MPRemoteCommandHandlerStatus.Success;
	}

	MPRemoteCommandHandlerStatus PauseCommand(MPRemoteCommandEvent? commandEvent)
	{
		if (commandEvent is null)
		{
			return MPRemoteCommandHandlerStatus.CommandFailed;
		}

		player.Pause();
		return MPRemoteCommandHandlerStatus.Success;
	}

	MPRemoteCommandHandlerStatus ToggleCommand(MPRemoteCommandEvent? commandEvent)
	{
		if (commandEvent is null)
		{
			return MPRemoteCommandHandlerStatus.CommandFailed;
		}

		if (player.Rate is 0)
		{
			play();
		}
		else
		{
			player.Pause();
		}

		return MPRemoteCommandHandlerStatus.Success;
	}
}