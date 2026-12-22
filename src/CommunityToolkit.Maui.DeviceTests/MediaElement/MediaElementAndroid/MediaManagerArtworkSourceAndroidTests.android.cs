#pragma warning disable CS0618 // These tests pin the obsolete MetadataArtworkUrl, which keeps working
using System.Diagnostics;
using System.Reflection;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerArtworkSourceAndroidTests : MediaElementAndroidTestBase
{
	[Fact]
	public async Task ArtworkSourceIsDownloadedFromAnHttpUri()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/art.png")), mediaElement =>
		{
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
			Assert.True(server.HasRequest("GET", "/art.png"));
			Assert.False(server.HasRequest("HEAD", "/art.png"));
		});
	}

	// The media loads without the artwork, and the failure is logged, as for artwork that cannot be loaded for any other reason
	[Fact]
	public async Task ArtworkSourceThatTheServerAnswersWithAnErrorStatusIsLeftOutAndLogged()
	{
		// Arrange
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)>());
		var log = new CapturingLoggerFactory();

		// Act & Assert
		await AssertLoadedAsync(log, element => element.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/missing.png")), mediaElement =>
		{
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.True(server.HasRequest("GET", "/missing.png"));
			Assert.Equal($"{unableToLoadArtwork} Uri: {server.GetUri("/missing.png")}", Assert.Single(GetArtworkWarnings(log)));
		});
	}

	[Fact]
	public async Task ArtworkSourceFromAServerThatSendsNoContentLengthIsDownloaded()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") }, new HashSet<string> { "/art.png" });

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/art.png")), mediaElement =>
		{
			Assert.True(server.HasRequest("GET", "/art.png"));
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	[Fact]
	public async Task ArtworkSourceIsReadFromAFile()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		var path = await CopyAssetToCacheAsync(artworkAsset);

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkSource = MediaSource.FromFile(path), mediaElement =>
		{
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
			// The finally block closes the file again: no file descriptor of the process still points to it.
			Assert.DoesNotContain(GetOpenFileTargets(), target => target.EndsWith(Path.GetFileName(path), StringComparison.Ordinal));
		});
	}

	[Fact]
	public async Task ArtworkSourceIsReadFromAFileGivenAsAFileUri()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		var fileUri = new Uri(await CopyAssetToCacheAsync(artworkAsset)).AbsoluteUri;

		// Act & Assert
		// The implicit conversion of a "file:" string creates a FileMediaSource whose path is the URI.
		await AssertLoadedAsync(element => element.MetadataArtworkSource = fileUri, mediaElement =>
		{
			Assert.StartsWith("file:///", fileUri, StringComparison.Ordinal);
			Assert.IsType<FileMediaSource>(mediaElement.MetadataArtworkSource);
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	[Fact]
	public async Task ArtworkSourceFromAMissingFileIsLeftOutAndLogged()
	{
		// Arrange
		var log = new CapturingLoggerFactory();
		var path = Path.Combine(FileSystem.CacheDirectory, $"missing_{Guid.NewGuid():N}.png");

		// Act & Assert
		await AssertLoadedAsync(log, element => element.MetadataArtworkSource = MediaSource.FromFile(path), mediaElement =>
		{
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} File: {path}", Assert.Single(GetArtworkWarnings(log)));
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	[Fact]
	public async Task ArtworkSourceIsReadFromAResourceCreatedByFromResource()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkSource = MediaSource.FromResource(artworkAsset), mediaElement =>
		{
			Assert.Equal($"Assets/{artworkAsset}", ((ResourceMediaSource)mediaElement.MetadataArtworkSource!).Path);
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	[Theory]
	[InlineData("exoplayer/art.png")]
	[InlineData("exoplayer\\art.png")]
	public async Task ArtworkSourceIsReadFromAResourcePathWithoutTheAssetsPrefix(string resourcePath)
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkSource = new ResourceMediaSource { Path = resourcePath }, mediaElement =>
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement)));
	}

	[Fact]
	public async Task ArtworkSourceFromAMissingResourceIsLeftOutAndLogged()
	{
		// Arrange
		var log = new CapturingLoggerFactory();

		// Act & Assert
		await AssertLoadedAsync(log, element => element.MetadataArtworkSource = MediaSource.FromResource("exoplayer/no_such_artwork.png"), mediaElement =>
		{
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} Resource: Assets/exoplayer/no_such_artwork.png", Assert.Single(GetArtworkWarnings(log)));
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	[Theory]
	[InlineData("ftp://127.0.0.1/art.png")]
	[InlineData("content://media/external/images/media/1")]
	// The prefix is for XAML: from C# it is the scheme of a URI
	[InlineData("embed://exoplayer/art.png")]
	public async Task ArtworkSourceWithAnUnsupportedSchemeIsLeftOutWithOneWarning(string uri)
	{
		// Arrange
		var log = new CapturingLoggerFactory();
		MediaSource artworkSource = uri;
		var expectedWarning = $"{unableToLoadArtwork} {MetadataArtworkResolver.GetLogName(artworkSource)}";

		// Act & Assert
		await AssertLoadedAsync(log, element => element.MetadataArtworkSource = artworkSource, mediaElement =>
		{
			Assert.IsType<UriMediaSource>(artworkSource);
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal(expectedWarning, Assert.Single(GetArtworkWarnings(log)));
			Assert.IsType<NotSupportedException>(Assert.Single(log.Exceptions.OfType<Exception>()));
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	[Fact]
	public async Task ArtworkSourceWithABlankFilePathIsLeftOutWithoutAWarning()
	{
		// Arrange
		var log = new CapturingLoggerFactory();

		// Act & Assert
		await AssertLoadedAsync(log, element => element.MetadataArtworkSource = MediaSource.FromFile("   "), mediaElement =>
		{
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Empty(GetArtworkWarnings(log));
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	[Fact]
	public async Task ArtworkSourceFromAnEmptyResourceIsLeftOutWithOneWarning()
	{
		// Arrange
		var log = new CapturingLoggerFactory();

		// Act & Assert
		await AssertLoadedAsync(log, element => element.MetadataArtworkSource = MediaSource.FromResource("exoplayer/empty.png"), mediaElement =>
		{
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} Resource: Assets/exoplayer/empty.png: it is not an image", Assert.Single(GetArtworkWarnings(log)));
		});
	}

	[Fact]
	public async Task ArtworkDataThatIsNotAnImageIsKeptWithOneWarning()
	{
		// Arrange
		var log = new CapturingLoggerFactory();
		byte[] data = [1, 2, 3, 4];

		// Act & Assert
		await AssertLoadedAsync(log, element => element.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(data)), mediaElement =>
		{
			AotSafeAssert.SequenceEqual(data, GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} Stream: {nameof(MemoryStream)}: it is not an image", Assert.Single(GetArtworkWarnings(log)));
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ASecretInTheQueryOfAnArtworkUrlStaysOutOfTheLog(bool isArtworkSource)
	{
		// Arrange
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)>());
		var url = $"{server.GetUri("/missing.png")}?token=SECRET";
		var log = new CapturingLoggerFactory();

		// Act & Assert
		await AssertLoadedAsync(log, element =>
		{
			if (isArtworkSource)
			{
				element.MetadataArtworkSource = MediaSource.FromUri(url);
			}
			else
			{
				element.MetadataArtworkUrl = url;
			}
		}, _ =>
		{
			Assert.True(server.HasRequest("GET", "/missing.png?token=SECRET"));
			Assert.Single(GetArtworkWarnings(log));
			Assert.DoesNotContain(log.Messages, message => message.Contains("SECRET", StringComparison.Ordinal));
			Assert.DoesNotContain(log.Exceptions.OfType<Exception>(), exception => exception.ToString().Contains("SECRET", StringComparison.Ordinal));
		});
	}

	[Fact]
	public async Task ArtworkSourceReplacesMetadataArtworkUrl()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		byte[] otherArtwork = [.. artwork, 0];
		var path = await CopyAssetToCacheAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/other.png"] = (otherArtwork, "image/png") });

		// Act & Assert
		await AssertLoadedAsync(element =>
		{
			element.MetadataArtworkSource = MediaSource.FromFile(path);
			element.MetadataArtworkUrl = server.GetUri("/other.png").ToString();
		}, mediaElement =>
		{
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
			Assert.False(server.HasRequest("GET", "/other.png"), "The legacy URL is not read when a source is set.");
		});
	}

	[Fact]
	public async Task WithoutArtworkSourceMetadataArtworkUrlIsStillUsed()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		var path = await CopyAssetToCacheAsync(artworkAsset);

		// Act & Assert
		await AssertLoadedAsync(element =>
		{
			element.MetadataArtworkUrl = path;
		}, mediaElement =>
		{
			Assert.Null(mediaElement.MetadataArtworkSource);
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	[Fact]
	public async Task ArtworkSourceOfAStreamSourceIsLoadedToo()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		var tone = await ReadAssetAsync(toneAsset);
		var path = await CopyAssetToCacheAsync(artworkAsset);

		// Act & Assert
		await AssertLoadedAsync(element =>
		{
			element.MetadataArtworkSource = MediaSource.FromFile(path);
			element.Source = MediaSource.FromStream(new MemoryStream(tone));
		}, mediaElement => AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement)));
	}

	// Every load has a token source of its own, which the next source cancels, and a load that was replaced applies nothing: a source that
	// waits for a slow artwork cannot replace the source that replaced it.
	[Fact]
	public async Task ChangingTheSourceWhileTheArtworkSourceDownloadsKeepsTheNewSource()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		var heldArtworkResponse = server.HoldResponses("/art.png");
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/art.png"));
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			// Arrange
			await WaitUntilAsync(() => server.HasRequest("GET", "/art.png"), "The artwork of the first source was never requested.");
			Assert.Equal(0, recorder.OpenedCount);
			var firstSourceUpdateTask = handler.Manager!.SourceUpdateTask;

			// Act
			// The second source has no artwork, so it loads at once.
			mediaElement.MetadataArtworkSource = null;
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			Assert.EndsWith(shortToneAsset, GetPlayer(mediaElement).CurrentMediaItem!.MediaId, StringComparison.Ordinal);

			// Act
			// The update of the first source has ended once this returns: a delay would not tell whether it applied its media late
			heldArtworkResponse.SetResult();
			await firstSourceUpdateTask.WaitAsync(TimeSpan.FromSeconds(30));

			// Assert
			Assert.EndsWith(shortToneAsset, GetPlayer(mediaElement).CurrentMediaItem!.MediaId, StringComparison.Ordinal);
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	[Theory]
	[InlineData("exoplayer/art.png", "exoplayer/art.png")]
	[InlineData("exoplayer\\art.png", "exoplayer/art.png")]
	[InlineData("Assets/art.png", "Assets/art.png")]
	[InlineData("Assets\\art.png", "Assets/art.png")]
	[InlineData("art.png", "art.png")]
	public void MetadataArtworkUrlOpensTheAssetPathThat17Opened(string metadataArtworkUrl, string expectedAssetPath)
	{
		// Act
		var artworkSource = MetadataArtworkResolver.FromMetadataArtworkUrl(metadataArtworkUrl);

		// Assert
		var resourceSource = Assert.IsType<ResourceMediaSource>(artworkSource);
		Assert.Equal(expectedAssetPath, MetadataArtworkPaths.GetAndroidAssetPath(resourceSource.Path));
	}

	// 17.0.0 asked the asset manager for "/exoplayer/art.png" and found nothing: only the shared loader trims the slash
	[Fact]
	public async Task MetadataArtworkUrlWithALeadingBackslashOpensTheAsset()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkUrl = "\\exoplayer\\art.png", mediaElement =>
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement)));
	}

	[Fact]
	public async Task MetadataArtworkUrlWithAHashInAnAbsolutePathReadsThatFile()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		var path = await CopyAssetToCacheAsync(artworkAsset, $"art#1_{Guid.NewGuid():N}");

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkUrl = path, mediaElement =>
		{
			AotSafeAssert.Contains('#', Path.GetFileName(path));
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	[Fact]
	public async Task MetadataArtworkUrlFileUriWithAnEscapedHashReadsThatFile()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		var path = await CopyAssetToCacheAsync(artworkAsset, $"art#1_{Guid.NewGuid():N}");
		var fileUri = new Uri(path).AbsoluteUri;

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkUrl = fileUri, mediaElement =>
		{
			Assert.Contains("%23", fileUri, StringComparison.Ordinal);
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	[Fact]
	public async Task MetadataArtworkUrlWithABackslashInAnAbsolutePathIsNormalized()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		var path = await CopyAssetToCacheAsync(artworkAsset);
		var pathWithBackslash = $"{Path.GetDirectoryName(path)}\\{Path.GetFileName(path)}";

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkUrl = pathWithBackslash, mediaElement =>
		{
			AotSafeAssert.Contains('\\', pathWithBackslash);
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	[Theory]
	[InlineData("content://media/external/images/media/1")]
	[InlineData("data")]
	[InlineData("ms-appx:///art.png")]
	public async Task MetadataArtworkUrlOfAnotherSchemeIsLeftOutWithOneWarning(string metadataArtworkUrl)
	{
		// Arrange
		var log = new CapturingLoggerFactory();
		var artwork = await ReadAssetAsync(artworkAsset);
		var url = metadataArtworkUrl is "data" ? $"data:image/png;base64,{Convert.ToBase64String(artwork)}" : metadataArtworkUrl;

		// Act & Assert
		await AssertLoadedAsync(log, element => element.MetadataArtworkUrl = url, mediaElement =>
		{
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} {MetadataArtworkResolver.GetLogName(MetadataArtworkResolver.FromMetadataArtworkUrl(url)!)}", Assert.Single(GetArtworkWarnings(log)));
		});
	}

	[Theory]
	[InlineData("http://")]
	[InlineData("http://[not a host/art.png")]
	public async Task MetadataArtworkUrlThatIsNeitherAbsoluteNorRelativeIsLeftOutWithOneWarning(string metadataArtworkUrl)
	{
		// Arrange
		var log = new CapturingLoggerFactory();

		// Act & Assert
		await AssertLoadedAsync(log, element => element.MetadataArtworkUrl = metadataArtworkUrl, mediaElement =>
		{
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} {nameof(MediaElement.MetadataArtworkUrl)}: it is neither a URL nor a path", Assert.Single(GetArtworkWarnings(log)));
		});
	}

	[Fact]
	public async Task ClearingTheArtworkSourceFallsBackToMetadataArtworkUrl()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		byte[] legacyArtwork = [.. artwork, 0];
		var path = await CopyAssetToCacheAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/legacy.png"] = (legacyArtwork, "image/png") });

		// Act & Assert
		await AssertLoadedAsync(element =>
		{
			element.MetadataArtworkSource = MediaSource.FromFile(path);
			element.MetadataArtworkUrl = server.GetUri("/legacy.png").ToString();
			element.MetadataArtworkSource = null;
		}, mediaElement =>
		{
			AotSafeAssert.SequenceEqual(legacyArtwork, GetArtwork(mediaElement));
			Assert.True(server.HasRequest("GET", "/legacy.png"));
		});
	}

	// 17.0.0 read the whole body inside HttpClient.Timeout and opened the media without artwork when the server stalled halfway
	[Fact]
	public async Task ArtworkThatStallsHalfwayIsGivenUpOnAfterTheTimeoutAndTheMediaOpens()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/stalled.png"] = (artwork, "image/png") });
		server.HoldBody("/stalled.png");
		var log = new CapturingLoggerFactory();
		SetupProbeBuilder(log);
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			var client = (HttpClient)typeof(MediaManager).GetField("client", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(handler.Manager)!;
			client.Timeout = TimeSpan.FromSeconds(2);
			var stopwatch = Stopwatch.StartNew();

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/stalled.png"));
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			await WaitUntilLoadedAsync(mediaElement, recorder, 10_000);

			// Assert
			Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"The media opened after {stopwatch.Elapsed}.");
			Assert.True(server.HasRequest("GET", "/stalled.png"));
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Equal($"{unableToLoadArtwork} Uri: {server.GetUri("/stalled.png")}", Assert.Single(GetArtworkWarnings(log)));
		});
	}

	[Fact]
	public async Task ArtworkSourceIsReadFromAStreamWhichKeepsItsPositionAndStaysOpen()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		var stream = new MemoryStream(artwork) { Position = 5 };

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkSource = MediaSource.FromStream(stream), mediaElement =>
		{
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
			Assert.Equal(5, stream.Position);
			Assert.True(stream.CanRead, "The stream belongs to the app: the artwork does not dispose it.");
		});
	}

	[Fact]
	public async Task ArtworkSourceWithTheStreamOfTheSourceIsLeftOutAndLogged()
	{
		// Arrange
		var log = new CapturingLoggerFactory();
		var tone = new MemoryStream(await ReadAssetAsync(toneAsset));

		// Act & Assert
		await AssertLoadedAsync(log, element =>
		{
			element.Source = MediaSource.FromStream(tone);
			element.MetadataArtworkSource = MediaSource.FromStream(tone);
		}, mediaElement =>
		{
			AotSafeAssert.Empty(GetArtwork(mediaElement));
			Assert.Contains(log.Entries, entry => entry.Level is LogLevel.Warning && entry.Message.Contains("its stream is that of Source", StringComparison.Ordinal));
		});
	}

	[Fact]
	public async Task ArtworkSourceIsDownloadedWithTheHttpHeadersOfItsSource()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		var artworkSource = (UriMediaSource)MediaSource.FromUri(server.GetUri("/art.png"));
		artworkSource.HttpHeaders["Authorization"] = "Bearer artwork-token";
		artworkSource.HttpHeaders["X-Artwork"] = "1";

		// Act & Assert
		await AssertLoadedAsync(element => element.MetadataArtworkSource = artworkSource, mediaElement =>
		{
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
			Assert.Equal("Bearer artwork-token", server.GetRequestHeader("GET", "/art.png", "Authorization"));
			Assert.Equal("1", server.GetRequestHeader("GET", "/art.png", "X-Artwork"));
		});
	}

	[Fact]
	public async Task ChangingTheArtworkSourceUpdatesTheArtworkOfTheLoadedMediaWithoutReloadingIt()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		byte[] newArtwork = [.. artwork, 0];
		var path = await CopyAssetToCacheAsync(artworkAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataTitle = "A title";
			element.MetadataArtworkSource = MediaSource.FromFile(path);
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			var mediaId = player.CurrentMediaItem!.MediaId;

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(newArtwork));
			await WaitUntilAsync(() => GetArtwork(mediaElement).SequenceEqual(newArtwork), "The loaded media never showed the new artwork.");

			// Assert
			Assert.Equal(mediaId, player.CurrentMediaItem!.MediaId);
			Assert.Equal("A title", player.CurrentMediaItem.MediaMetadata!.Title?.ToString());
			Assert.Equal(1, recorder.OpenedCount);
			Assert.Empty(recorder.FailureMessages);
		});
	}

	[Fact]
	public async Task ChangingAPropertyOfTheArtworkSourceUpdatesTheArtworkOfTheLoadedMedia()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		byte[] newArtwork = [.. artwork, 0];
		var path = await CopyAssetToCacheAsync(artworkAsset);
		var newPath = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}_new_art.png");
		await File.WriteAllBytesAsync(newPath, newArtwork);
		var artworkSource = (FileMediaSource)MediaSource.FromFile(path);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkSource = artworkSource;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		try
		{
			await HostAsync(mediaElement, async _ =>
			{
				await WaitUntilLoadedAsync(mediaElement, recorder);
				AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));

				// Act
				artworkSource.Path = newPath;
				await WaitUntilAsync(() => GetArtwork(mediaElement).SequenceEqual(newArtwork), "The loaded media never showed the artwork of the new path.");

				// Assert
				Assert.Equal(1, recorder.OpenedCount);
			});
		}
		finally
		{
			File.Delete(newPath);
		}
	}

	[Fact]
	public async Task ClearingTheArtworkSourceOfTheLoadedMediaRemovesItsArtwork()
	{
		// Arrange
		var path = await CopyAssetToCacheAsync(artworkAsset);
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkSource = MediaSource.FromFile(path);
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			Assert.NotEmpty(GetArtwork(mediaElement));

			// Act
			mediaElement.MetadataArtworkSource = null;

			// Assert
			await WaitUntilAsync(() => GetArtwork(mediaElement).Length is 0, "The loaded media kept the artwork that was cleared.");
		});
	}

	// The load read the artwork when it started: a change while it downloads is applied once the media has loaded
	[Fact]
	public async Task ChangingTheArtworkSourceWhileTheMediaLoadsIsAppliedOnceItHasLoaded()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		byte[] newArtwork = [.. artwork, 0];
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		var heldArtworkResponse = server.HoldResponses("/art.png");
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/art.png"));
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilAsync(() => server.HasRequest("GET", "/art.png"), "The artwork of the source was never requested.");

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(newArtwork));
			heldArtworkResponse.SetResult();
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			await WaitUntilAsync(() => GetArtwork(mediaElement).SequenceEqual(newArtwork), "The artwork set while the media loaded was never applied.");
			Assert.Equal(1, recorder.OpenedCount);
		});
	}

	// 17.0.0 read MetadataArtworkUrl when the media loaded only, which it still does
	[Fact]
	public async Task ChangingMetadataArtworkUrlOfTheLoadedMediaKeepsItsArtwork()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		var path = await CopyAssetToCacheAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/other.png"] = ([.. artwork, 0], "image/png") });
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = path;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Act
			// The change starts no update of the artwork; one that it started anyway would run on the next dispatcher turn, which this waits for
			mediaElement.MetadataArtworkUrl = server.GetUri("/other.png").ToString();
			await mediaElement.Dispatcher.DispatchAsync(static () => { });
			await handler.Manager!.MetadataArtworkUpdateTask.WaitAsync(TimeSpan.FromSeconds(30));

			// Assert
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
			Assert.False(server.HasRequest("GET", "/other.png"));
		});
	}

	// A change of the artwork that is still loading when the next source loads must not give that source the artwork of the previous change
	[Fact]
	public async Task AnArtworkUpdateThatTheNextSourceReplacedAppliesNothing()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		byte[] staleArtwork = [.. artwork, 0];
		var path = await CopyAssetToCacheAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/stale.png"] = (staleArtwork, "image/png") });
		var heldStaleArtwork = server.HoldResponses("/stale.png");
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/stale.png"));
			await WaitUntilAsync(() => server.HasRequest("GET", "/stale.png"), "The artwork of the change was never requested.");
			var staleArtworkUpdateTask = handler.Manager!.MetadataArtworkUpdateTask;

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromFile(path);
			mediaElement.Source = MediaSource.FromResource(shortToneAsset);
			await WaitUntilAsync(() => recorder.OpenedCount >= 2, "The next source never loaded.");

			// Assert
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));

			// Act
			// The stale update has ended once this returns: a delay would not tell whether it applied its artwork late
			heldStaleArtwork.SetResult();
			await staleArtworkUpdateTask.WaitAsync(TimeSpan.FromSeconds(30));

			// Assert
			AotSafeAssert.SequenceEqual(artwork, GetArtwork(mediaElement));
		});
	}

	Task AssertLoadedAsync(Action<MediaElement> configure, Action<MediaElement> assertWhenLoaded) =>
		AssertLoadedAsync(new CapturingLoggerFactory(), configure, assertWhenLoaded);

	async Task AssertLoadedAsync(CapturingLoggerFactory log, Action<MediaElement> configure, Action<MediaElement> assertWhenLoaded)
	{
		SetupProbeBuilder(log);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.Source = MediaSource.FromResource(toneAsset);
			configure(element);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);

			assertWhenLoaded(mediaElement);
			Assert.Empty(recorder.FailureMessages);
		});
	}
}