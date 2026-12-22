using AndroidX.Media3.Common;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using MediaMetadata = AndroidX.Media3.Common.MediaMetadata;

namespace CommunityToolkit.Maui.Core.Views;

public partial class MediaManager
{
	// A source reads its artwork when its load starts: a change that comes while it loads is applied once it has loaded (PlatformUpdateSource)
	bool isSourceLoaded;

	// Media3 calls OnMediaMetadataChanged before ReplaceMediaItem returns
	bool isApplyingArtworkChange;

	private protected virtual partial ValueTask PlatformUpdateMetadataArtwork()
	{
		if (isSourceLoaded)
		{
			return new ValueTask(UpdateArtworkOfTheLoadedMedia());
		}

		hasUnreadMetadataArtworkChange = true;
		return ValueTask.CompletedTask;
	}

	async Task UpdateArtworkOfTheLoadedMedia()
	{
		var token = ReplaceMetadataArtworkUpdate();

		// The player is used on the main thread only
		var data = await GetMetadataArtworkBytes(token).ConfigureAwait(true);
		if (token.IsCancellationRequested || Player?.CurrentMediaItem is not MediaItem currentMediaItem)
		{
			return;
		}

		var hasArtwork = data.Length > 0;
		var mediaMetadata = currentMediaItem.MediaMetadata?.BuildUpon() ?? new MediaMetadata.Builder();
		mediaMetadata.SetTitle(MediaElement.MetadataTitle);
		mediaMetadata.SetArtist(MediaElement.MetadataArtist);
		mediaMetadata.SetArtworkData(hasArtwork ? data : null, hasArtwork ? (Java.Lang.Integer)MediaMetadata.PictureTypeFrontCover : null);

		var mediaItem = currentMediaItem.BuildUpon() ?? throw new InvalidOperationException("The media item builder cannot be null");
		mediaItem.SetMediaMetadata(mediaMetadata.Build());

		// The new item has the URI and the configuration of the current one: Media3 updates it in place (MediaSource.canUpdateMediaItem), so the
		// media goes on playing, and onMediaMetadataChanged updates the media notification
		isApplyingArtworkChange = true;
		try
		{
			Player.ReplaceMediaItem(Player.CurrentMediaItemIndex, mediaItem.Build());
		}
		finally
		{
			isApplyingArtworkChange = false;
		}

		RedrawPoster();
	}

	// PlayerView reads the artwork only when the tracks change, which updating the item in place does not do
	void RedrawPoster()
	{
		if (PlayerView is null)
		{
			return;
		}

		var artworkDisplayMode = PlayerView.ArtworkDisplayMode;
		PlayerView.ArtworkDisplayMode = AndroidX.Media3.UI.PlayerView.ArtworkDisplayModeOff;
		PlayerView.ArtworkDisplayMode = artworkDisplayMode;
	}

	Task<byte[]> GetMetadataArtworkBytes(CancellationToken token)
	{
		// The artwork is captured now: a change before this point is in what is read, so only a later change makes the loading source read it
		// again once it has loaded.
		hasUnreadMetadataArtworkChange = false;

		var (artworkSource, metadataArtworkUrl) = MetadataArtworkResolver.Resolve(MediaElement);
		switch (artworkSource)
		{
			case null:
				// A MetadataArtworkUrl that names nothing is reported, unlike no artwork. The string can hold a secret, so it is not logged.
				if (!string.IsNullOrWhiteSpace(metadataArtworkUrl))
				{
#pragma warning disable CS0618 // MetadataArtworkUrl stays supported: the log names it
					Logger.LogWarning("Unable to load the metadata artwork {ArtworkSource}: it is neither a URL nor a path", nameof(MediaElement.MetadataArtworkUrl));
#pragma warning restore CS0618
				}

				return Task.FromResult<byte[]>([]);

			case StreamMediaSource { Stream: Stream artworkStream } when MetadataArtworkLoader.IsStreamOfTheSource(artworkStream, MediaElement.Source):
				Logger.LogWarning("{ArtworkSource} is not used: its stream is that of {Source}, which the player reads", nameof(MediaElement.MetadataArtworkSource), nameof(MediaElement.Source));
				return Task.FromResult<byte[]>([]);

			default:
				return GetBytesFromMetadataArtworkSource(artworkSource, token);
		}
	}

	async Task<byte[]> GetBytesFromMetadataArtworkSource(MediaSource artworkSource, CancellationToken token)
	{
		try
		{
			var data = await ReadMetadataArtworkSource(artworkSource, token).ConfigureAwait(false);

			// The player and the notification still get bytes that Android cannot decode
			if (!token.IsCancellationRequested && !IsImage(data))
			{
				Logger.LogWarning("Unable to load the metadata artwork {ArtworkSource}: it is not an image", MetadataArtworkResolver.GetLogName(artworkSource));
			}

			return data;
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			// A newer source or artwork replaced this one: there is nothing to report
			return [];
		}
		catch (Exception e)
		{
			Logger.LogWarning(e, "Unable to load the metadata artwork {ArtworkSource}", MetadataArtworkResolver.GetLogName(artworkSource));
			return [];
		}
	}

	async Task<byte[]> ReadMetadataArtworkSource(MediaSource artworkSource, CancellationToken token)
	{
		switch (artworkSource)
		{
			case UriMediaSource { Uri: Uri uri } uriSource when MetadataArtworkPaths.IsHttpUri(uri):
				return await MetadataArtworkLoader.DownloadAsync(client, uri, uriSource.HttpHeaders, token).ConfigureAwait(false);

			case UriMediaSource { Uri: Uri uri } when uri.IsAbsoluteUri && uri.IsFile:
				return await File.ReadAllBytesAsync(uri.LocalPath, token).ConfigureAwait(false);

			case FileMediaSource fileSource when MetadataArtworkPaths.GetLocalFilePath(fileSource.Path) is string localFilePath:
				return await File.ReadAllBytesAsync(localFilePath, token).ConfigureAwait(false);

			case ResourceMediaSource resourceSource when MetadataArtworkPaths.GetAndroidAssetPath(resourceSource.Path) is string assetPath:
				// An asset stream cannot seek, so its length is only known once it has been read
				using (var assetStream = Platform.AppContext.Assets?.Open(assetPath) ?? throw new InvalidOperationException("Assets cannot be null"))
				{
					using var memoryStream = new MemoryStream();
					await assetStream.CopyToAsync(memoryStream, token).ConfigureAwait(false);
					return memoryStream.ToArray();
				}

			case StreamMediaSource streamSource:
				return await MetadataArtworkLoader.GetStreamBytesAsync(streamSource, token).ConfigureAwait(false);

			default:
				throw new NotSupportedException("Android loads artwork from http, https and file URIs, files, assets and streams.");
		}
	}

	static bool IsImage(byte[] data)
	{
		using var boundsOptions = new global::Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
		global::Android.Graphics.BitmapFactory.DecodeByteArray(data, 0, data.Length, boundsOptions);
		return boundsOptions is { OutWidth: > 0, OutHeight: > 0 };
	}
}