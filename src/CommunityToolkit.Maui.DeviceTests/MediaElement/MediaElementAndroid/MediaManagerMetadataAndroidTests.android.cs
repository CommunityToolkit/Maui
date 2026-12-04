#pragma warning disable CS0618 // These tests pin the obsolete MetadataArtworkUrl, which keeps working
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerMetadataAndroidTests : MediaElementAndroidTestBase
{
	[Fact]
	public async Task TitleAndArtistReachTheMediaItemOfAResourceSource()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataTitle = "A title";
			element.MetadataArtist = "An artist";
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			var metadata = GetPlayer(mediaElement).CurrentMediaItem!.MediaMetadata!;
			Assert.Equal("A title", metadata.Title?.ToString());
			Assert.Equal("An artist", metadata.Artist?.ToString());
		});
	}

	[Fact]
	public async Task TitleAndArtistReachTheMediaItemOfAStreamSource()
	{
		var tone = await ReadAssetAsync(toneAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataTitle = "A stream title";
			element.MetadataArtist = "A stream artist";
			element.Source = MediaSource.FromStream(new MemoryStream(tone));
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			var metadata = GetPlayer(mediaElement).CurrentMediaItem!.MediaMetadata!;
			Assert.Equal("A stream title", metadata.Title?.ToString());
			Assert.Equal("A stream artist", metadata.Artist?.ToString());
			AotSafeAssert.Empty(GetArtwork(mediaElement));
		});
	}

	[Fact]
	public async Task ArtworkIsDownloadedFromAnHttpUrl()
	{
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = server.GetUri("/art.png").ToString();
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
			Assert.True(server.HasRequest("HEAD", "/art.png"), "The content length is asked with a HEAD request first.");
			Assert.True(server.HasRequest("GET", "/art.png"));
		});
	}

	[Fact]
	public async Task ArtworkThatTheServerAnswersWithAnErrorStatusIsLeftOutAndLogged()
	{
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)>());
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = server.GetUri("/missing.png").ToString();
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.True(server.HasRequest("GET", "/missing.png"));
			// The media loads without the artwork, and the failure is logged as a warning, as for artwork that cannot be loaded for any other reason
			Assert.Contains(log.Entries, entry => entry.Level is LogLevel.Warning && entry.Message.Contains("Unable to retrieve", StringComparison.Ordinal));
			Assert.Empty(recorder.FailureMessages);
		});
	}

	[Fact]
	public async Task ArtworkFromAServerThatSendsNoContentLengthIsDownloaded()
	{
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") }, new HashSet<string> { "/art.png" });
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = server.GetUri("/art.png").ToString();
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			Assert.True(server.HasRequest("GET", "/art.png"));
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	[Fact]
	public async Task EmptyArtworkFromAServerThatSendsNoContentLengthIsLeftOutAndLogged()
	{
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/empty.png"] = ([], "image/png") }, new HashSet<string> { "/empty.png" });
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = server.GetUri("/empty.png").ToString();
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			Assert.True(server.HasRequest("HEAD", "/empty.png"));
			Assert.True(server.HasRequest("GET", "/empty.png"));
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Contains(log.Entries, entry => entry.Level is LogLevel.Warning && entry.Message.Contains("Unable to retrieve", StringComparison.Ordinal));
			Assert.Empty(recorder.FailureMessages);
		});
	}

	[Fact]
	public async Task ArtworkFromAnHttpsUrlThatCannotBeReachedIsLeftOutAndLogged()
	{
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		const string url = "https://127.0.0.1:1/art.png";
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = url;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Contains($"Unable to retrieve {nameof(MediaElement.MetadataArtworkUrl)} for {url}", log.Messages);
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	[Fact]
	public async Task ArtworkWithAnUnsupportedSchemeIsLeftOutWithoutAnError()
	{
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = "ftp://127.0.0.1/art.png";
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.DoesNotContain(log.Messages, message => message.Contains("Unable to retrieve"));
			Assert.Empty(recorder.FailureMessages);
		});
	}

	[Fact]
	public async Task ArtworkIsReadFromAnAbsoluteFilePath()
	{
		var artwork = await ReadAssetAsync(artworkAsset);
		var path = await CopyAssetToCacheAsync(artworkAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = path;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
			// The finally block closes the file again: no file descriptor of the process still points to it.
			Assert.DoesNotContain(GetOpenFileTargets(), target => target.EndsWith(Path.GetFileName(path), StringComparison.Ordinal));
		});
	}

	[Fact]
	public async Task ArtworkFromAFileUriIsReadFromTheFile()
	{
		var artwork = await ReadAssetAsync(artworkAsset);
		var fileUri = new Uri(await CopyAssetToCacheAsync(artworkAsset)).AbsoluteUri;
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = fileUri;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			Assert.StartsWith("file:///", fileUri);
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	[Fact]
	public async Task ArtworkFromAMissingFileIsLeftOutAndLogged()
	{
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		var path = Path.Combine(FileSystem.CacheDirectory, $"missing_{Guid.NewGuid():N}.png");
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = path;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Contains($"Unable to retrieve {nameof(MediaElement.MetadataArtworkUrl)} for {path}", log.Messages);
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	// NormalizeFilePath turns the backslashes into the platform's separator, so both spellings find the asset.
	[Theory]
	[InlineData("exoplayer/art.png")]
	[InlineData("exoplayer\\art.png")]
	public async Task ArtworkFromAnAssetPathHasTheSizeOfTheAsset(string assetPath)
	{
		var artwork = await ReadAssetAsync(artworkAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = assetPath;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			Assert.Equal(artwork.Length, GetArtwork(mediaElement).Length);
		});
	}

	// An asset stream cannot seek, so its length is only known once it has been read: it is copied into a buffer that grows with it, not
	// counted first (which would leave nothing to copy).
	[Fact]
	public async Task ArtworkFromAnAssetPathHasTheContentOfTheAsset()
	{
		var artwork = await ReadAssetAsync(artworkAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = "exoplayer/art.png";
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	[Fact]
	public async Task ArtworkFromAnEmptyAssetIsLeftOutWithoutAnError()
	{
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = "exoplayer/empty.png";
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.DoesNotContain(log.Messages, message => message.Contains("Unable to retrieve"));
		});
	}

	[Fact]
	public async Task ArtworkFromAMissingAssetIsLeftOutAndLogged()
	{
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = "exoplayer/no_such_artwork.png";
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Contains($"Unable to retrieve {nameof(MediaElement.MetadataArtworkUrl)} for exoplayer/no_such_artwork.png", log.Messages);
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public async Task BlankArtworkUrlMeansNoArtworkAndNothingIsLogged(string url)
	{
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = url;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.DoesNotContain(log.Messages, message => message.Contains("Unable to retrieve"));
		});
	}

	[Fact]
	public async Task ArtworkOfAStreamSourceIsLoadedToo()
	{
		var artwork = await ReadAssetAsync(artworkAsset);
		var tone = await ReadAssetAsync(toneAsset);
		var path = await CopyAssetToCacheAsync(artworkAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = path;
			element.Source = MediaSource.FromStream(new MemoryStream(tone));
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}
}