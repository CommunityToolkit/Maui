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
		// Arrange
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
			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
			Assert.False(server.HasRequest("HEAD", "/art.png"));
			Assert.True(server.HasRequest("GET", "/art.png"));
		});
	}

	[Fact]
	public async Task ArtworkThatTheServerAnswersWithAnErrorStatusIsLeftOutAndLogged()
	{
		// Arrange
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
			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.True(server.HasRequest("GET", "/missing.png"));
			// The media loads without the artwork, and the failure is logged as a warning, as for artwork that cannot be loaded for any other reason
			Assert.Equal($"{unableToLoadArtwork} Uri: {server.GetUri("/missing.png")}", Assert.Single(GetArtworkWarnings(log)));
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
		// Arrange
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
			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			Assert.False(server.HasRequest("HEAD", "/empty.png"));
			Assert.True(server.HasRequest("GET", "/empty.png"));
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} Uri: {server.GetUri("/empty.png")}", Assert.Single(GetArtworkWarnings(log)));
			Assert.Empty(recorder.FailureMessages);
		});
	}

	[Fact]
	public async Task ArtworkFromAnHttpsUrlThatCannotBeReachedIsLeftOutAndLogged()
	{
		// Arrange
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
			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} Uri: {url}", Assert.Single(GetArtworkWarnings(log)));
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	[Fact]
	public async Task ArtworkWithAnUnsupportedSchemeIsLeftOutWithOneWarning()
	{
		// Arrange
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
			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} Uri: ftp://127.0.0.1/art.png", Assert.Single(GetArtworkWarnings(log)));
			Assert.Empty(recorder.FailureMessages);
		});
	}

	[Fact]
	public async Task ArtworkIsReadFromAnAbsoluteFilePath()
	{
		// Arrange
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
			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
			// An open file would show up as a file descriptor of the process.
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
		// Arrange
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
			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} File: {path}", Assert.Single(GetArtworkWarnings(log)));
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
	public async Task ArtworkFromAnEmptyAssetIsLeftOutWithOneWarning()
	{
		// Arrange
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
			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} Resource: Assets/exoplayer/empty.png: it is not an image", Assert.Single(GetArtworkWarnings(log)));
		});
	}

	[Fact]
	public async Task ArtworkFromAMissingAssetIsLeftOutAndLogged()
	{
		// Arrange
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
			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} Resource: Assets/exoplayer/no_such_artwork.png", Assert.Single(GetArtworkWarnings(log)));
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public async Task BlankArtworkUrlMeansNoArtworkAndNothingIsLogged(string url)
	{
		// Arrange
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
			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Empty(GetArtworkWarnings(log));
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