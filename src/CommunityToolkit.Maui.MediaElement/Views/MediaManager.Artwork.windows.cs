using CommunityToolkit.Maui.Core.Primitives;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Dispatching;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace CommunityToolkit.Maui.Core.Views;

partial class MediaManager
{
	// The source update whose media has opened: a change of the artwork before then needs no update, the opening media reads its artwork itself
	int openedSourceUpdateVersion = -1;

	// The thumbnail goes to the system media controls from any thread; the poster is a XAML object, so it is created by the caller of CreatePoster
	// on the UI thread.
	sealed record MetadataArtwork(RandomAccessStreamReference? Thumbnail, Func<CancellationToken, Task<BitmapImage>> CreatePoster);

	private protected virtual async partial ValueTask PlatformUpdateMetadataArtwork()
	{
		var version = Volatile.Read(ref sourceUpdateVersion);
		if (Player is null || Volatile.Read(ref openedSourceUpdateVersion) != version)
		{
			return;
		}

		await UpdateMetadataOfTheOpenedMedia(version, isArtworkChange: true);
	}

	// The token alone is not enough: MediaOpened can start its update on the player's thread just after a newer source cancelled the previous one
	bool IsCurrentMetadataUpdate(int version, CancellationToken token) => IsCurrentSourceUpdate(version) && !token.IsCancellationRequested;

	// Runs inside the async void MediaOpened handler, where an exception would end the app: every failure is logged and means "no artwork".
	async Task<MetadataArtwork?> LoadMetadataArtwork(MediaSource artworkSource, CancellationToken token)
	{
		try
		{
			switch (artworkSource)
			{
				case UriMediaSource uriSource when uriSource.Uri is Uri artworkUri && artworkUri.IsAbsoluteUri && artworkUri.IsFile:
					return await LoadMetadataArtworkFromFile(artworkUri.LocalPath, token);

				// The system media controls and BitmapImage cannot send headers: the artwork is downloaded with them, as the player downloads Source
				case UriMediaSource { HttpHeaders.Count: > 0 } uriSource when uriSource.Uri is Uri artworkUri && MetadataArtworkPaths.IsHttpUri(artworkUri):
					return await LoadMetadataArtworkFromBytes(
						await MetadataArtworkLoader.DownloadAsync(artworkUri, uriSource.HttpHeaders, token), artworkSource, token);

				case UriMediaSource uriSource when uriSource.Uri is Uri artworkUri && Metadata.IsSupportedThumbnailUri(artworkUri):
					return new MetadataArtwork(RandomAccessStreamReference.CreateFromUri(artworkUri), _ => Task.FromResult(CreatePosterFromUri(artworkUri, artworkSource)));

				case FileMediaSource fileSource when MetadataArtworkPaths.GetLocalFilePath(fileSource.Path) is string localFilePath:
					return await LoadMetadataArtworkFromFile(localFilePath, token);

				// A resource is in the app package, also when its path starts with a separator ("/art.png", which MetadataArtworkUrl gives on Windows):
				// Path.Combine would return such a rooted path alone, a file at the root of the drive
				case ResourceMediaSource resourceSource when !string.IsNullOrWhiteSpace(resourceSource.Path):
					return await LoadMetadataArtworkFromFile(GetFullAppPackageFilePath(resourceSource.Path.TrimStart('/', '\\')), token);

				case StreamMediaSource { Stream: Stream artworkStream } when MetadataArtworkLoader.IsStreamOfTheSource(artworkStream, MediaElement.Source):
					Logger.LogWarning("{ArtworkSource} is not used: its stream is that of {Source}, which the player reads", nameof(MediaElement.MetadataArtworkSource), nameof(MediaElement.Source));
					return null;

				case StreamMediaSource { Stream: not null } streamSource:
					return await LoadMetadataArtworkFromBytes(await MetadataArtworkLoader.GetStreamBytesAsync(streamSource, token), artworkSource, token);

				// Earlier releases set the poster from any absolute MetadataArtworkUrl; the system media controls take only the schemes above
				case UriMediaSource uriSource when uriSource.Uri is Uri artworkUri && artworkUri.IsAbsoluteUri:
					return new MetadataArtwork(null, _ => Task.FromResult(CreatePosterFromUri(artworkUri, artworkSource)));

				default:
					return null;
			}
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			// A newer source or artwork, or Dispose, replaced this one: there is nothing to report
			return null;
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "Unable to load the metadata artwork {ArtworkSource}", MetadataArtworkResolver.GetLogName(artworkSource));
			return null;
		}
	}

	static async Task<MetadataArtwork> LoadMetadataArtworkFromFile(string path, CancellationToken token)
	{
		// StorageFile refuses forward slashes, and may refuse "..", which the Uri of earlier releases resolved
		var file = await StorageFile.GetFileFromPathAsync(Path.IsPathFullyQualified(path) ? Path.GetFullPath(path) : path).AsTask(token);
		return new MetadataArtwork(RandomAccessStreamReference.CreateFromFile(file), posterToken => CreatePosterFromFile(file, posterToken));
	}

	async Task<MetadataArtwork?> LoadMetadataArtworkFromBytes(byte[] data, MediaSource artworkSource, CancellationToken token)
	{
		if (data.Length is 0)
		{
			Logger.LogWarning("Unable to load the metadata artwork {ArtworkSource}: it has no data", MetadataArtworkResolver.GetLogName(artworkSource));
			return null;
		}

		// The system media controls read the thumbnail when they show it, so its stream stays with them
		var thumbnailStream = await CreateRandomAccessStream(data, token);
		return new MetadataArtwork(RandomAccessStreamReference.CreateFromStream(thumbnailStream), posterToken => CreatePosterFromBytes(data, posterToken));
	}

	static async Task<InMemoryRandomAccessStream> CreateRandomAccessStream(byte[] data, CancellationToken token)
	{
		var stream = new InMemoryRandomAccessStream();
		using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
		{
			writer.WriteBytes(data);
			await writer.StoreAsync().AsTask(token);
			await writer.FlushAsync().AsTask(token);

			// The stream outlives the writer, which would close it
			writer.DetachStream();
		}

		stream.Seek(0);
		return stream;
	}

	// BitmapImage downloads and decodes the image of a URI after it becomes the poster, so a failure (a 404, data that is not an image) only shows
	// in ImageFailed
	BitmapImage CreatePosterFromUri(Uri artworkUri, MediaSource artworkSource)
	{
		var poster = new BitmapImage(artworkUri);
		poster.ImageFailed += (_, e) => Logger.LogWarning("Unable to load the metadata artwork {ArtworkSource}: {ErrorMessage}", MetadataArtworkResolver.GetLogName(artworkSource), e.ErrorMessage);
		return poster;
	}

	static async Task<BitmapImage> CreatePosterFromBytes(byte[] data, CancellationToken token)
	{
		var poster = new BitmapImage();
		using var stream = await CreateRandomAccessStream(data, token);
		await poster.SetSourceAsync(stream).AsTask(token);
		return poster;
	}

	static async Task<BitmapImage> CreatePosterFromFile(StorageFile file, CancellationToken token)
	{
		var poster = new BitmapImage();
		using var stream = await file.OpenReadAsync().AsTask(token);
		await poster.SetSourceAsync(stream).AsTask(token);
		return poster;
	}

	async Task SetPoster(MetadataArtwork? artwork, int version, CancellationToken token)
	{
		if (Dispatcher.IsDispatchRequired)
		{
			await Dispatcher.DispatchAsync(() => SetPosterOnUiThread(artwork, version, token));
		}
		else
		{
			await SetPosterOnUiThread(artwork, version, token);
		}
	}

	async Task SetPosterOnUiThread(MetadataArtwork? artwork, int version, CancellationToken token)
	{
		try
		{
			// Without artwork the poster is empty, as PlatformUpdateSource leaves it for new media
			var poster = artwork is null ? new BitmapImage() : await artwork.CreatePoster(token);

			// Loading the poster awaits: a newer source update has reset the poster meanwhile, or a newer artwork set it, and this one would bring
			// the previous one back.
			if (IsCurrentMetadataUpdate(version, token) && Player is not null)
			{
				Player.PosterSource = poster;
			}
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			// The update that replaced this one sets the poster
		}
		catch (Exception ex)
		{
			Logger.LogWarning(ex, "Unable to set the poster from the metadata artwork");

			// The artwork that replaced the shown one cannot be decoded: the previous artwork must not stay as if it were this one, as a missing
			// replacement file leaves an empty poster too
			if (IsCurrentMetadataUpdate(version, token) && Player is not null)
			{
				Player.PosterSource = new BitmapImage();
			}
		}
	}
}