#pragma warning disable CS0618 // These tests pin that the obsolete MetadataArtworkUrl keeps working when MetadataArtworkSource is not set
using System.Reflection;
using AVFoundation;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using CoreGraphics;
using Foundation;
using MediaPlayer;
using Microsoft.Extensions.Logging;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

// Files live in FileSystem.CacheDirectory, so no test asks for a permission.
[Category(TestCategory.MediaElementApple)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerArtworkSourceAppleTests : AppleMediaElementTestBase
{
	const string posterResource = "avplayer/poster.png";
	const string longAudioResource = "avplayer/long.m4a";

	static readonly CGSize posterSize = new(40, 30);

	static UIImage DefaultImage => (UIImage)typeof(Metadata).GetField("defaultUIImage", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

	// A changed artwork is applied on the next dispatcher turn, and the poster loads its image off the main thread: the overlay is read once both have ended
	static async Task<UIView> GetOverlayAsync(AppleMediaElementHandler handler)
	{
		await DrainMainQueueAsync();
		await handler.Manager!.PosterUpdateTask;
		return handler.Manager.NativePlayerViewController!.ContentOverlayView!;
	}

	static string CopyToCache(string fileName, byte[] content)
	{
		var path = Path.Combine(FileSystem.CacheDirectory, $"{Guid.NewGuid():N}_{fileName}");
		File.WriteAllBytes(path, content);
		return path;
	}

	static string CopyPosterToCache() => CopyToCache("poster.png", File.ReadAllBytes(BundlePath("poster", "png")));

	static void AssertIsTheDefaultImage(UIImage? image)
	{
		// The artwork handler hands back the zero-sized default image, which the system may return as nothing
		Assert.True(image is null || image.Size == CGSize.Empty, $"Expected the default image but got {image?.Size}.");
	}

	Task<UIImage?> ReadNowPlayingArtworkAsync(MediaElement mediaElement) =>
		InvokeOnMainThreadAsync(() =>
		{
			using var player = new AVPlayer();
			using var metadata = new Metadata(player, player.Play, Logs.CreateLogger(nameof(MediaManager)));

			metadata.SetMetadata(null, mediaElement);

			return MPNowPlayingInfoCenter.DefaultCenter.NowPlaying!.Artwork!.ImageWithSize(new CGSize(320, 240));
		});

	string[] GetArtworkWarnings() =>
		[.. Logs.Entries.Where(entry => entry.Level is LogLevel.Warning && entry.Message.Contains("artwork", StringComparison.Ordinal)).Select(entry => entry.Message)];

	static UIImage GetPosterImage(UIView overlay) => Assert.IsType<UIImageView>(Assert.Single(overlay.Subviews)).Image!;

	static CGSize GetNowPlayingArtworkSize() => MPNowPlayingInfoCenter.DefaultCenter.NowPlaying!.Artwork!.ImageWithSize(new CGSize(320, 240))!.Size;

	static Task WaitForRequestAsync(AppleLoopbackHttpServer server, string path) =>
		WaitUntilAsync(() => server.Requests.Any(request => request.Path == path), $"The server got no request for {path}.");

	static string CreateDataUrl(byte[] image) => $"data:image/png;base64,{Convert.ToBase64String(image)}";

	// Noise does not compress, so the PNG (and its base64 form) is long enough to pass the 65,519 characters that mark a long data URL
	static byte[] CreateNoisePng(int side)
	{
		var pixels = new byte[side * side * 4];
		new Random(1).NextBytes(pixels);
		using var colorSpace = CGColorSpace.CreateDeviceRGB();
		using var context = new CGBitmapContext(pixels, side, side, 8, side * 4, colorSpace, CGImageAlphaInfo.NoneSkipLast);
		using var cgImage = context.ToImage()!;
		using var image = UIImage.FromImage(cgImage);
		return image.AsPNG()!.ToArray();
	}

	static AppleLoopbackHttpServer CreateServerWithPoster()
	{
		var server = new AppleLoopbackHttpServer();
		server.Add("/art.png", File.ReadAllBytes(BundlePath("poster", "png")), "image/png");
		return server;
	}

	[Fact]
	public async Task NowPlayingArtworkIsLoadedFromAUriArtworkSource()
	{
		// Arrange
		SetupApple();
		using var server = CreateServerWithPoster();
		var mediaElement = new MediaElement { MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/art.png")) };

		// Act
		var image = await ReadNowPlayingArtworkAsync(mediaElement);

		// Assert
		Assert.Equal(posterSize, image!.Size);
		Assert.Contains(server.Requests, request => request.Method is "GET" && request.Path == "/art.png");
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NowPlayingArtworkIsLoadedFromAFileArtworkSource(bool givenAsFileUri)
	{
		// Arrange
		SetupApple();
		var path = CopyPosterToCache();
		try
		{
			var mediaElement = new MediaElement { MetadataArtworkSource = MediaSource.FromFile(givenAsFileUri ? new Uri(path).AbsoluteUri : path) };

			// Act
			var image = await ReadNowPlayingArtworkAsync(mediaElement);

			// Assert
			Assert.Equal(posterSize, image!.Size);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public async Task NowPlayingArtworkIsLoadedFromAResourceArtworkSource()
	{
		// Arrange
		SetupApple();
		var mediaElement = new MediaElement { MetadataArtworkSource = MediaSource.FromResource(posterResource) };

		// Act
		var image = await ReadNowPlayingArtworkAsync(mediaElement);

		// Assert
		Assert.Equal(posterSize, image!.Size);
	}

	public enum UnusableArtwork
	{
		MissingFile,
		MissingResource,
		UndecodableData
	}

	[Theory]
	[InlineData(UnusableArtwork.MissingFile)]
	[InlineData(UnusableArtwork.MissingResource)]
	[InlineData(UnusableArtwork.UndecodableData)]
	public async Task NowPlayingArtworkFallsBackToTheDefaultImageForAMissingFileResourceOrUndecodableData(UnusableArtwork unusableArtwork)
	{
		// Arrange
		SetupApple();
		var undecodablePath = CopyToCache("not_an_image.png", "This is not an image."u8.ToArray());
		try
		{
			MediaSource artworkSource = unusableArtwork switch
			{
				UnusableArtwork.MissingFile => MediaSource.FromFile(Path.Combine(FileSystem.CacheDirectory, $"missing_{Guid.NewGuid():N}.png")),
				UnusableArtwork.MissingResource => MediaSource.FromResource("avplayer/does_not_exist.png"),
				_ => MediaSource.FromFile(undecodablePath)
			};
			var mediaElement = new MediaElement { MetadataArtworkSource = artworkSource };

			// Act
			var image = await ReadNowPlayingArtworkAsync(mediaElement);
			var loaded = await InvokeOnMainThreadAsync(() => LoadArtworkImage(mediaElement) ?? DefaultImage);

			// Assert
			AssertIsTheDefaultImage(image);
			Assert.Same(DefaultImage, loaded);
		}
		finally
		{
			File.Delete(undecodablePath);
		}
	}

	[Fact]
	public async Task NowPlayingArtworkIsLoadedFromAStreamArtworkSourceWhichKeepsItsPosition()
	{
		// Arrange
		SetupApple();
		using var stream = new MemoryStream(File.ReadAllBytes(BundlePath("poster", "png"))) { Position = 7 };
		var mediaElement = new MediaElement { MetadataArtworkSource = MediaSource.FromStream(stream) };

		// Act
		var image = await ReadNowPlayingArtworkAsync(mediaElement);

		// Assert
		Assert.Equal(posterSize, image!.Size);
		Assert.Equal(7, stream.Position);
		Assert.True(stream.CanRead, "The stream belongs to the app: the artwork does not dispose it.");
	}

	[Fact]
	public async Task NowPlayingArtworkWithTheStreamOfTheSourceIsTheDefaultImage()
	{
		// Arrange
		SetupApple();
		using var stream = new MemoryStream(File.ReadAllBytes(BundlePath("poster", "png")));
		var mediaElement = new MediaElement { Source = MediaSource.FromStream(stream), MetadataArtworkSource = MediaSource.FromStream(stream) };

		// Act
		var image = await ReadNowPlayingArtworkAsync(mediaElement);

		// Assert
		AssertIsTheDefaultImage(image);
		Assert.Equal(0, stream.Position);
		Assert.Contains("its stream is that of Source", Assert.Single(GetArtworkWarnings()), StringComparison.Ordinal);
	}

	[Fact]
	public async Task NowPlayingArtworkIsDownloadedWithTheHttpHeadersOfAUriArtworkSource()
	{
		// Arrange
		SetupApple();
		using var server = CreateServerWithPoster();
		var artworkSource = (UriMediaSource)MediaSource.FromUri(server.GetUri("/art.png"));
		artworkSource.HttpHeaders["X-Artwork-Token"] = "7";
		var mediaElement = new MediaElement { MetadataArtworkSource = artworkSource };

		// Act
		var image = await ReadNowPlayingArtworkAsync(mediaElement);

		// Assert
		Assert.Equal(posterSize, image!.Size);
		// The system can ask Now Playing for the image too, so the artwork can be downloaded more than once
		var artworkRequests = server.Requests.Where(request => request.Method is "GET" && request.Path == "/art.png").ToList();
		Assert.NotEmpty(artworkRequests);
		Assert.All(artworkRequests, request => Assert.Equal("7", request.Headers["X-Artwork-Token"]));
	}

	[Fact]
	public async Task ArtworkSourceReplacesMetadataArtworkUrlInNowPlaying()
	{
		// Arrange
		SetupApple();
		using var server = CreateServerWithPoster();
		var path = CopyPosterToCache();
		try
		{
			var mediaElement = new MediaElement
			{
				MetadataArtworkUrl = server.GetUri("/art.png").AbsoluteUri,
				MetadataArtworkSource = MediaSource.FromFile(path)
			};

			// Act
			var image = await ReadNowPlayingArtworkAsync(mediaElement);

			// Assert
			Assert.Equal(posterSize, image!.Size);
			Assert.DoesNotContain(server.Requests, request => request.Path == "/art.png");

			// Arrange
			// Without a source the URL is read through the same rules, so a file URL loads too
			var legacyFileUrl = new MediaElement { MetadataArtworkUrl = new Uri(path).AbsoluteUri };

			// Act & Assert
			Assert.Equal(posterSize, (await ReadNowPlayingArtworkAsync(legacyFileUrl))!.Size);

			// Arrange
			var legacyHttpUrl = new MediaElement { MetadataArtworkUrl = server.GetUri("/art.png").AbsoluteUri };

			// Act & Assert
			Assert.Equal(posterSize, (await ReadNowPlayingArtworkAsync(legacyHttpUrl))!.Size);
			Assert.Contains(server.Requests, request => request.Path == "/art.png");
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public async Task GetArtworkUrlResolvesEachArtworkSourceType()
	{
		// Arrange
		SetupApple();
		var path = CopyPosterToCache();
		try
		{
			// Act & Assert
			await InvokeOnMainThreadAsync(() =>
			{
				var fileUrl = Metadata.GetArtworkUrl(MediaSource.FromFile(path));
				Assert.True(fileUrl!.IsFileUrl);
				Assert.Equal(path, fileUrl.Path);

				var fileUriUrl = Metadata.GetArtworkUrl(MediaSource.FromFile(new Uri(path).AbsoluteUri));
				Assert.True(fileUriUrl!.IsFileUrl);
				Assert.Equal(path, fileUriUrl.Path);

				var uriFileUrl = Metadata.GetArtworkUrl(MediaSource.FromUri(new Uri(path)));
				Assert.True(uriFileUrl!.IsFileUrl);
				Assert.Equal(path, uriFileUrl.Path);

				var httpUrl = Metadata.GetArtworkUrl(MediaSource.FromUri(new Uri("http://127.0.0.1:1/art.png")));
				Assert.Equal("http://127.0.0.1:1/art.png", httpUrl!.AbsoluteString);

				var resourceUrl = Metadata.GetArtworkUrl(MediaSource.FromResource(posterResource));
				Assert.True(File.Exists(resourceUrl!.Path), $"{resourceUrl.Path} is not in the app bundle.");
				Assert.Equal(BundlePath("poster", "png"), resourceUrl.Path);

				Assert.Null(Metadata.GetArtworkUrl(MediaSource.FromFile(string.Empty)));
				Assert.Null(Metadata.GetArtworkUrl(MediaSource.FromFile("   ")));
				Assert.Null(Metadata.GetArtworkUrl(MediaSource.FromResource("avplayer/poster")));
				Assert.Null(Metadata.GetArtworkUrl(MediaSource.FromUri(new Uri("ftp://127.0.0.1/art.png"))));
				Assert.Null(Metadata.GetArtworkUrl(MediaSource.FromStream(new MemoryStream())));
				Assert.Null(Metadata.GetArtworkUrl(null));
			});
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public async Task ResolveArtworkUrlKeepsThe17RulesForEachMetadataArtworkUrlForm()
	{
		// Arrange
		SetupApple();
		var path = CopyPosterToCache();
		var posterDataUrl = CreateDataUrl(File.ReadAllBytes(BundlePath("poster", "png")));
		var longDataUrl = $"data:image/png;base64,{new string('A', 70_000)}";
		const string unparseableUrl = "http://[not a host/art.png";
		try
		{
			// Act & Assert
			await InvokeOnMainThreadAsync(() =>
			{
				static NSUrl? Resolve(string? url) => Metadata.ResolveArtworkUrl(new MediaElement { MetadataArtworkUrl = url! });

				const string httpUrl = "http://127.0.0.1:1/Art.png?size=2";
				Assert.Equal(new Uri(httpUrl).AbsoluteUri, Resolve(httpUrl)!.AbsoluteString);
				Assert.Equal("http", Resolve("HTTP://127.0.0.1:1/art.png")!.Scheme);

				var fileUrl = Resolve(new Uri(path).AbsoluteUri)!;
				Assert.True(fileUrl.IsFileUrl);
				Assert.Equal(path, fileUrl.Path);

				var absolutePathUrl = Resolve(path)!;
				Assert.True(absolutePathUrl.IsFileUrl);
				Assert.Equal(path, absolutePathUrl.Path);

				Assert.Equal(
					NSBundle.MainBundle.GetUrlForResource("poster", "png", "avplayer")!.AbsoluteString,
					Resolve(posterResource)!.AbsoluteString);

				Assert.Equal(posterDataUrl, Resolve(posterDataUrl)!.AbsoluteString);
				Assert.Equal(longDataUrl, Resolve(longDataUrl)!.AbsoluteString);
				Assert.Equal("ftp://127.0.0.1/art.png", Resolve("ftp://127.0.0.1/art.png")!.AbsoluteString);
				Assert.Equal(NSUrl.FromString(unparseableUrl)?.AbsoluteString, Resolve(unparseableUrl)?.AbsoluteString);

				Assert.Null(Resolve(null));
				Assert.Null(Resolve(string.Empty));
				Assert.Null(Resolve("   "));

				using var stream = new MemoryStream();
				var sourceWins = new MediaElement { MetadataArtworkUrl = new Uri(path).AbsoluteUri, MetadataArtworkSource = MediaSource.FromStream(stream) };
				Assert.Null(Metadata.ResolveArtworkUrl(sourceWins));
			});
		}
		finally
		{
			File.Delete(path);
		}
	}

	public enum MetadataArtworkUrlForm
	{
		FileUrl,
		AbsolutePath,
		AppPackagePath
	}

	[Theory]
	[InlineData(MetadataArtworkUrlForm.FileUrl)]
	[InlineData(MetadataArtworkUrlForm.AbsolutePath)]
	[InlineData(MetadataArtworkUrlForm.AppPackagePath)]
	public async Task NowPlayingArtworkIsLoadedFromAMetadataArtworkUrlFilePathOrResource(MetadataArtworkUrlForm form)
	{
		// Arrange
		SetupApple();
		var path = CopyPosterToCache();
		try
		{
			var url = form switch
			{
				MetadataArtworkUrlForm.FileUrl => new Uri(path).AbsoluteUri,
				MetadataArtworkUrlForm.AbsolutePath => path,
				_ => posterResource
			};
			var mediaElement = new MediaElement { MetadataArtworkUrl = url };

			// Act
			var image = await ReadNowPlayingArtworkAsync(mediaElement);

			// Assert
			Assert.Equal(posterSize, image!.Size);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public async Task NowPlayingArtworkIsLoadedFromAMetadataArtworkUrlDataUrl()
	{
		// Arrange
		SetupApple();
		var mediaElement = new MediaElement { MetadataArtworkUrl = CreateDataUrl(File.ReadAllBytes(BundlePath("poster", "png"))) };

		// Act
		var image = await ReadNowPlayingArtworkAsync(mediaElement);

		// Assert
		Assert.Equal(posterSize, image!.Size);
	}

	public enum PosterUrlForm
	{
		AbsolutePath,
		AppPackagePath,
		DataUrl,
		LongDataUrl,
		SingleSlashFileUrl
	}

	// Earlier releases showed the poster of any URL that NSData reads, so each form that worked then has to keep working
	[Theory]
	[InlineData(PosterUrlForm.AbsolutePath)]
	[InlineData(PosterUrlForm.AppPackagePath)]
	[InlineData(PosterUrlForm.DataUrl)]
	[InlineData(PosterUrlForm.LongDataUrl)]
	[InlineData(PosterUrlForm.SingleSlashFileUrl)]
	public async Task AudioShowsAPosterFromEachMetadataArtworkUrlForm(PosterUrlForm form)
	{
		// Arrange
		SetupApple();
		var path = CopyPosterToCache();
		var noisePng = CreateNoisePng(200);
		var expectedSize = form is PosterUrlForm.LongDataUrl ? new CGSize(200, 200) : posterSize;
		try
		{
			var url = form switch
			{
				PosterUrlForm.AbsolutePath => path,
				PosterUrlForm.AppPackagePath => posterResource,
				PosterUrlForm.DataUrl => CreateDataUrl(File.ReadAllBytes(BundlePath("poster", "png"))),
				PosterUrlForm.LongDataUrl => CreateDataUrl(noisePng),
				// .NET reads "file:/path" as a relative path, so only the raw string handed to NSURL finds the file
				_ => $"file:{BundlePath("poster", "png")}"
			};
			var mediaElement = CreateMediaElement();
			mediaElement.MetadataArtworkUrl = url;

			await HostAsync(mediaElement, async handler =>
			{
				// Act
				await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));

				// Assert
				Assert.True(form is not PosterUrlForm.LongDataUrl || url.Length > 65_519, $"The data URL has {url.Length} characters.");
				var poster = Assert.IsType<UIImageView>(Assert.Single((await GetOverlayAsync(handler)).Subviews));
				Assert.Equal(expectedSize, poster.Image!.Size);
			});
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public async Task ClearingTheArtworkSourceFallsBackToMetadataArtworkUrlInNowPlaying()
	{
		// Arrange
		SetupApple();
		using var server = CreateServerWithPoster();
		server.Add("/source.png", File.ReadAllBytes(BundlePath("poster", "png")), "image/png");
		server.Add("/legacy.png", File.ReadAllBytes(BundlePath("poster", "png")), "image/png");
		var mediaElement = new MediaElement
		{
			MetadataArtworkUrl = server.GetUri("/legacy.png").AbsoluteUri,
			MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/source.png"))
		};
		mediaElement.MetadataArtworkSource = null;

		// Act
		var image = await ReadNowPlayingArtworkAsync(mediaElement);

		// Assert
		Assert.Equal(posterSize, image!.Size);
		Assert.Contains(server.Requests, request => request.Path == "/legacy.png");
		Assert.DoesNotContain(server.Requests, request => request.Path == "/source.png");
	}

	[Fact]
	public async Task AudioWithAFileArtworkSourceShowsAPoster()
	{
		// Arrange
		SetupApple();
		var path = CopyPosterToCache();
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = MediaSource.FromFile(path);
		try
		{
			await HostAsync(mediaElement, async handler =>
			{
				// Act
				await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));

				// Assert
				var poster = Assert.IsType<UIImageView>(Assert.Single((await GetOverlayAsync(handler)).Subviews));
				Assert.Equal(posterSize, poster.Image!.Size);
			});
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public async Task AudioWithAResourceArtworkSourceShowsAPoster()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = MediaSource.FromResource(posterResource);

		await HostAsync(mediaElement, async handler =>
		{
			// Act
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));

			// Assert
			var poster = Assert.IsType<UIImageView>(Assert.Single((await GetOverlayAsync(handler)).Subviews));
			Assert.Equal(posterSize, poster.Image!.Size);
		});
	}

	[Fact]
	public async Task AudioWithAUriArtworkSourceShowsAPoster()
	{
		// Arrange
		SetupApple();
		using var server = CreateServerWithPoster();
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/art.png"));

		await HostAsync(mediaElement, async handler =>
		{
			// Act
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));

			// Assert
			var poster = Assert.IsType<UIImageView>(Assert.Single((await GetOverlayAsync(handler)).Subviews));
			Assert.Equal(posterSize, poster.Image!.Size);
			Assert.Contains(server.Requests, request => request.Method is "GET" && request.Path == "/art.png");
		});
	}

	[Fact]
	public async Task AudioWithAStreamArtworkSourceShowsAPoster()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(File.ReadAllBytes(BundlePath("poster", "png"))));

		await HostAsync(mediaElement, async handler =>
		{
			// Act
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));

			// Assert
			var poster = Assert.IsType<UIImageView>(Assert.Single((await GetOverlayAsync(handler)).Subviews));
			Assert.Equal(posterSize, poster.Image!.Size);
		});
	}

	[Fact]
	public async Task ChangingTheArtworkSourceOfLoadedAudioReplacesItsPosterAndItsNowPlayingArtwork()
	{
		// Arrange
		SetupApple();
		var newArtwork = CreateNoisePng(50);
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = MediaSource.FromResource(posterResource);

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));
			Assert.Equal(posterSize, GetPosterImage(await GetOverlayAsync(handler)).Size);

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(newArtwork));
			var overlay = await GetOverlayAsync(handler);

			// Assert
			Assert.Equal(new CGSize(50, 50), GetPosterImage(overlay).Size);
			Assert.Equal(new CGSize(50, 50), GetNowPlayingArtworkSize());
		});
	}

	// The image stays with its StreamMediaSource, so a new source around the same stream shows what the stream holds now, as on Android and Windows
	[Fact]
	public async Task SettingTheArtworkSourceAgainWithAStreamWhoseContentsChangedShowsTheNewImage()
	{
		// Arrange
		SetupApple();
		using var stream = new MemoryStream();
		stream.Write(File.ReadAllBytes(BundlePath("poster", "png")));
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = MediaSource.FromStream(stream);

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));
			Assert.Equal(posterSize, GetPosterImage(await GetOverlayAsync(handler)).Size);

			// Act
			stream.SetLength(0);
			stream.Write(CreateNoisePng(50));
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(stream);
			var overlay = await GetOverlayAsync(handler);

			// Assert
			Assert.Equal(new CGSize(50, 50), GetPosterImage(overlay).Size);
			Assert.Equal(new CGSize(50, 50), GetNowPlayingArtworkSize());
		});
	}

	// The poster loads its image off the main thread: an artwork that a newer one replaced while it downloaded must not come back
	[Fact]
	public async Task AnArtworkReplacedWhileItsPosterLoadsIsNotShown()
	{
		// Arrange
		SetupApple();
		using var server = CreateServerWithPoster();
		var heldResponseSource = server.HoldResponses("/art.png");
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));

			// Without HttpHeaders the download cannot be canceled, so it ends after the newer artwork is shown
			mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/art.png"));
			await DrainMainQueueAsync();
			var replacedPosterUpdateTask = handler.Manager!.PosterUpdateTask;
			await WaitForRequestAsync(server, "/art.png");

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(CreateNoisePng(50)));
			var overlay = await GetOverlayAsync(handler);
			heldResponseSource.SetResult();
			await replacedPosterUpdateTask.WaitAsync(TimeSpan.FromSeconds(30));

			// Assert
			Assert.Equal(new CGSize(50, 50), GetPosterImage(overlay).Size);
		});
	}

	public enum ArtworkLoadEnd
	{
		NewerArtwork,
		NewerSource,
		Disconnect
	}

	[Theory]
	[InlineData(ArtworkLoadEnd.NewerArtwork)]
	[InlineData(ArtworkLoadEnd.NewerSource)]
	[InlineData(ArtworkLoadEnd.Disconnect)]
	public async Task AnArtworkDownloadThatIsNoLongerNeededIsCanceledWithoutAWarning(ArtworkLoadEnd end)
	{
		// Arrange
		SetupApple();
		using var server = CreateServerWithPoster();
		server.HoldResponses("/art.png");
		var artworkSource = (UriMediaSource)MediaSource.FromUri(server.GetUri("/art.png"));
		artworkSource.HttpHeaders["X-Artwork-Token"] = "7";
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));
			mediaElement.MetadataArtworkSource = artworkSource;
			await DrainMainQueueAsync();
			var posterUpdateTask = handler.Manager!.PosterUpdateTask;
			await WaitForRequestAsync(server, "/art.png");

			// Act
			switch (end)
			{
				case ArtworkLoadEnd.NewerArtwork:
					mediaElement.MetadataArtworkSource = MediaSource.FromResource(posterResource);
					break;

				case ArtworkLoadEnd.NewerSource:
					// Video shows no poster, so only the change of the source can end the load
					mediaElement.Source = ResourceSource(VideoResource);
					break;

				default:
					handler.Disconnect();
					break;
			}

			// The response is still held, so only a canceled download lets the update end
			await posterUpdateTask.WaitAsync(TimeSpan.FromSeconds(10));

			// Assert
			Assert.Empty(GetArtworkWarnings());
		});
	}

	[Fact]
	public async Task AStreamThatCannotSeekIsTheArtworkOfEveryMediaThatFollows()
	{
		// Arrange
		SetupApple();
		using var stream = new AppleRecordingStream(new MemoryStream(CreateNoisePng(50)), canSeek: false);
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(stream);
			await LoadAsync(mediaElement, handler, ResourceSource(RootAudioResource));
			var overlay = await GetOverlayAsync(handler);

			// Assert
			Assert.Equal(new CGSize(50, 50), GetPosterImage(overlay).Size);
			Assert.Equal(new CGSize(50, 50), GetNowPlayingArtworkSize());

			// Act
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));
			overlay = await GetOverlayAsync(handler);

			// Assert
			Assert.Equal(new CGSize(50, 50), GetPosterImage(overlay).Size);
			Assert.Equal(new CGSize(50, 50), GetNowPlayingArtworkSize());
		});
	}

	[Fact]
	public async Task AStreamArtworkThatCannotBeReadIsLoggedOnceWhileTheMediaPlaysAndPauses()
	{
		// Arrange
		SetupApple();
		using var stream = new AppleRecordingStream(new MemoryStream(File.ReadAllBytes(BundlePath("poster", "png")))) { ThrowOnRead = true };
		var mediaElement = CreateMediaElement();
		mediaElement.ShouldAutoPlay = false;
		mediaElement.ShouldMute = true;

		await HostAsync(mediaElement, async handler =>
		{
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(stream);
			await LoadAsync(mediaElement, handler, ResourceSource(longAudioResource));
			await GetOverlayAsync(handler);

			// Act
			mediaElement.Play();
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "The MediaElement did not start playing.");
			mediaElement.Pause();
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The MediaElement did not pause.");
			await DrainMainQueueAsync();

			// Assert
			Assert.Single(GetArtworkWarnings());
		});
	}

	[Fact]
	public async Task AMissingArtworkIsLoggedOnceWhenANewSourceReplacesPlayingMediaWithoutAutoPlay()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.ShouldAutoPlay = false;
		mediaElement.ShouldMute = true;

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(longAudioResource));
			mediaElement.Play();
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "The MediaElement did not start playing.");

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromResource("avplayer/does_not_exist.png");
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));
			await GetOverlayAsync(handler);

			// Assert
			Assert.Single(GetArtworkWarnings());
		});
	}

	[Fact]
	public async Task AStreamArtworkThatCouldNotBeReadIsReadAgainForTheNextMedia()
	{
		// Arrange
		SetupApple();
		using var stream = new AppleRecordingStream(new MemoryStream(File.ReadAllBytes(BundlePath("poster", "png")))) { ThrowOnRead = true };
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			mediaElement.MetadataArtworkSource = MediaSource.FromStream(stream);
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));
			Assert.Empty((await GetOverlayAsync(handler)).Subviews);
			stream.ThrowOnRead = false;

			// Act
			await LoadAsync(mediaElement, handler, ResourceSource(RootAudioResource));
			var overlay = await GetOverlayAsync(handler);

			// Assert
			Assert.Equal(posterSize, GetPosterImage(overlay).Size);
		});
	}

	public enum ArtworkProperty
	{
		MetadataArtworkSource,
		MetadataArtworkUrl
	}

	[Theory]
	[InlineData(ArtworkProperty.MetadataArtworkSource)]
	[InlineData(ArtworkProperty.MetadataArtworkUrl)]
	public async Task ArtworkThatCannotBeLoadedIsLoggedOnceHoweverOftenItsImageIsAskedFor(ArtworkProperty artworkProperty)
	{
		// Arrange
		SetupApple();
		var missingPath = Path.Combine(FileSystem.CacheDirectory, $"missing_{Guid.NewGuid():N}.png");
		var mediaElement = new MediaElement();
		if (artworkProperty is ArtworkProperty.MetadataArtworkUrl)
		{
			mediaElement.MetadataArtworkUrl = missingPath;
		}
		else
		{
			mediaElement.MetadataArtworkSource = MediaSource.FromFile(missingPath);
		}

		await InvokeOnMainThreadAsync(() =>
		{
			using var player = new AVPlayer();
			using var metadata = new Metadata(player, player.Play, Logs.CreateLogger(nameof(MediaManager)));

			// Act
			var firstImage = metadata.LoadImage(metadata.ResolveArtwork(mediaElement)!);
			var secondImage = metadata.LoadImage(metadata.ResolveArtwork(mediaElement)!);

			// Assert
			Assert.Null(firstImage);
			Assert.Null(secondImage);
			Assert.Single(GetArtworkWarnings());
		});
	}

	[Fact]
	public async Task AMetadataArtworkUrlThatIsNeitherAUrlNorAPathIsLoggedOnceWithoutItsQuery()
	{
		// Arrange
		SetupApple();
		var mediaElement = new MediaElement { MetadataArtworkUrl = "https://my host/cover.png?token=SECRET" };

		await InvokeOnMainThreadAsync(() =>
		{
			using var player = new AVPlayer();
			using var metadata = new Metadata(player, player.Play, Logs.CreateLogger(nameof(MediaManager)));

			// Act
			var firstArtwork = metadata.ResolveArtwork(mediaElement);
			var secondArtwork = metadata.ResolveArtwork(mediaElement);

			// Assert
			Assert.Null(firstArtwork);
			Assert.Null(secondArtwork);
			Assert.DoesNotContain("SECRET", Assert.Single(GetArtworkWarnings()), StringComparison.Ordinal);
		});
	}

	[Fact]
	public async Task ABlankMetadataArtworkUrlIsNotLogged()
	{
		// Arrange
		SetupApple();
		var mediaElement = new MediaElement { MetadataArtworkUrl = "   " };

		await InvokeOnMainThreadAsync(() =>
		{
			using var player = new AVPlayer();
			using var metadata = new Metadata(player, player.Play, Logs.CreateLogger(nameof(MediaManager)));

			// Act
			var artwork = metadata.ResolveArtwork(mediaElement);

			// Assert
			Assert.Null(artwork);
			Assert.Empty(GetArtworkWarnings());
		});
	}

	public enum ArtworkUrlWithSecret
	{
		ArtworkSource,
		ArtworkSourceWithHttpHeaders,
		MetadataArtworkUrl
	}

	[Theory]
	[InlineData(ArtworkUrlWithSecret.ArtworkSource)]
	[InlineData(ArtworkUrlWithSecret.ArtworkSourceWithHttpHeaders)]
	[InlineData(ArtworkUrlWithSecret.MetadataArtworkUrl)]
	public async Task TheWarningOfAFailedArtworkDownloadLeavesOutTheQueryOfItsUrl(ArtworkUrlWithSecret form)
	{
		// Arrange
		SetupApple();
		using var server = new AppleLoopbackHttpServer();
		var url = new Uri($"{server.GetUri("/art.png")}?token=SECRET");
		var mediaElement = new MediaElement();
		if (form is ArtworkUrlWithSecret.MetadataArtworkUrl)
		{
			mediaElement.MetadataArtworkUrl = url.AbsoluteUri;
		}
		else
		{
			var artworkSource = (UriMediaSource)MediaSource.FromUri(url);
			if (form is ArtworkUrlWithSecret.ArtworkSourceWithHttpHeaders)
			{
				artworkSource.HttpHeaders["X-Artwork-Token"] = "7";
			}

			mediaElement.MetadataArtworkSource = artworkSource;
		}

		// Act
		await ReadNowPlayingArtworkAsync(mediaElement);

		// Assert
		var warning = Assert.Single(GetArtworkWarnings());
		Assert.Contains("/art.png", warning, StringComparison.Ordinal);
		Assert.DoesNotContain("SECRET", warning, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ChangingTheArtworkOfAnIdleMediaElementLeavesNowPlayingToThePlayingOne()
	{
		// Arrange
		SetupApple();
		var idle = CreateSilentMediaElement("Idle");
		var listening = CreateSilentMediaElement("Listening");

		await HostTwoAsync(idle, listening, async (idleHandler, listeningHandler) =>
		{
			await LoadAsync(idle, idleHandler, ResourceSource(longAudioResource));
			await LoadAsync(listening, listeningHandler, ResourceSource(longAudioResource));
			await PlayAsync(listening);

			// Act
			idle.MetadataArtworkSource = MediaSource.FromResource(posterResource);
			await DrainMainQueueAsync();

			// Assert
			var nowPlaying = MPNowPlayingInfoCenter.DefaultCenter.NowPlaying!;
			Assert.Equal("Listening", nowPlaying.Title);
			Assert.True(nowPlaying.PlaybackRate > 0, $"Now Playing shows a rate of {nowPlaying.PlaybackRate} while the media plays.");

			// Act
			await PlayAsync(idle);

			// Assert
			Assert.Equal("Idle", MPNowPlayingInfoCenter.DefaultCenter.NowPlaying!.Title);
			Assert.Equal(posterSize, GetNowPlayingArtworkSize());
		});
	}

	[Fact]
	public async Task ChangingTheArtworkOfThePausedMediaElementThatNowPlayingShowsUpdatesIt()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateSilentMediaElement("Paused");

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(longAudioResource));

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromResource(posterResource);
			await DrainMainQueueAsync();

			// Assert
			Assert.Equal(posterSize, GetNowPlayingArtworkSize());
		});
	}

	[Fact]
	public async Task ChangingTheArtworkOfThePlayingMediaElementShowsItInNowPlayingAfterAnotherOneLoaded()
	{
		// Arrange
		SetupApple();
		var listening = CreateSilentMediaElement("Listening");
		var idle = CreateSilentMediaElement("Idle");

		await HostTwoAsync(listening, idle, async (listeningHandler, idleHandler) =>
		{
			await LoadAsync(listening, listeningHandler, ResourceSource(longAudioResource));
			await PlayAsync(listening);
			await LoadAsync(idle, idleHandler, ResourceSource(longAudioResource));
			Assert.Equal("Idle", MPNowPlayingInfoCenter.DefaultCenter.NowPlaying!.Title);

			// Act
			listening.MetadataArtworkSource = MediaSource.FromResource(posterResource);
			await DrainMainQueueAsync();

			// Assert
			Assert.Equal("Listening", MPNowPlayingInfoCenter.DefaultCenter.NowPlaying!.Title);
			Assert.Equal(posterSize, GetNowPlayingArtworkSize());
		});
	}

	static MediaElement CreateSilentMediaElement(string title)
	{
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataTitle = title;
		mediaElement.ShouldAutoPlay = false;
		mediaElement.ShouldMute = true;
		return mediaElement;
	}

	static async Task PlayAsync(MediaElement mediaElement)
	{
		mediaElement.Play();
		await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Playing, $"The MediaElement '{mediaElement.MetadataTitle}' did not start playing.");
		await DrainMainQueueAsync();
	}

	async Task HostTwoAsync(MediaElement first, MediaElement second, Func<AppleMediaElementHandler, AppleMediaElementHandler, Task> action)
	{
		var page = new ContentPage { Content = new VerticalStackLayout { first, second } };
		try
		{
			await AttachAndRun(page, async _ =>
			{
				await page.OnLoadedAsync();
				await action((AppleMediaElementHandler)first.Handler!, (AppleMediaElementHandler)second.Handler!);
			});
		}
		finally
		{
			await InvokeOnMainThreadAsync(() =>
			{
				first.Handler?.DisconnectHandler();
				second.Handler?.DisconnectHandler();
				page.Handler?.DisconnectHandler();
				first.Dispose();
				second.Dispose();
			});
		}
	}

	[Fact]
	public async Task ChangingAPropertyOfTheArtworkSourceOfLoadedAudioReplacesItsPoster()
	{
		// Arrange
		SetupApple();
		var path = CopyToCache("noise.png", CreateNoisePng(50));
		var posterPath = CopyPosterToCache();
		var artworkSource = new FileMediaSource { Path = posterPath };
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = artworkSource;
		try
		{
			await HostAsync(mediaElement, async handler =>
			{
				await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));
				Assert.Equal(posterSize, GetPosterImage(await GetOverlayAsync(handler)).Size);

				// Act
				artworkSource.Path = path;
				var overlay = await GetOverlayAsync(handler);

				// Assert
				Assert.Equal(new CGSize(50, 50), GetPosterImage(overlay).Size);
			});
		}
		finally
		{
			File.Delete(path);
			File.Delete(posterPath);
		}
	}

	[Fact]
	public async Task ClearingTheArtworkSourceOfLoadedAudioRemovesItsPoster()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = MediaSource.FromResource(posterResource);

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));
			Assert.Single((await GetOverlayAsync(handler)).Subviews);

			// Act
			mediaElement.MetadataArtworkSource = null;
			var overlay = await GetOverlayAsync(handler);

			// Assert
			Assert.Empty(overlay.Subviews);
			AssertIsTheDefaultImage(MPNowPlayingInfoCenter.DefaultCenter.NowPlaying!.Artwork!.ImageWithSize(new CGSize(320, 240)));
		});
	}

	[Fact]
	public async Task ChangingTheArtworkSourceOfLoadedVideoShowsNoPoster()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));

			// Act
			mediaElement.MetadataArtworkSource = MediaSource.FromResource(posterResource);
			var overlay = await GetOverlayAsync(handler);

			// Assert
			Assert.Empty(overlay.Subviews);
		});
	}

	public enum MissingArtwork
	{
		File,
		MisspelledResource
	}

	[Theory]
	[InlineData(MissingArtwork.File)]
	[InlineData(MissingArtwork.MisspelledResource)]
	public async Task AudioWithAMissingArtworkSourceShowsNoPoster(MissingArtwork missingArtwork)
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		MediaSource artworkSource = missingArtwork is MissingArtwork.File
			? MediaSource.FromFile(Path.Combine(FileSystem.CacheDirectory, $"missing_{Guid.NewGuid():N}.png"))
			: MediaSource.FromResource("avplayer/postre.png");

		await HostAsync(mediaElement, async handler =>
		{
			// Act
			mediaElement.MetadataArtworkSource = artworkSource;
			var exception = await SetSourceAsync(mediaElement, handler, ResourceSource(AudioResource));
			var overlay = await GetOverlayAsync(handler);

			// Assert
			Assert.Null(exception);
			Assert.NotNull(handler.Manager!.NativePlayerItem);
			Assert.Empty(overlay.Subviews);
			Assert.Single(GetArtworkWarnings());
			Assert.DoesNotContain(Logs.Entries, entry => entry.Level is LogLevel.Error);
		});
	}

	[Fact]
	public async Task AudioWithAnEmptyArtworkSourceShowsNoPosterWithoutAWarning()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = MediaSource.FromFile(string.Empty);

		await HostAsync(mediaElement, async handler =>
		{
			// Act
			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));
			var overlay = await GetOverlayAsync(handler);

			// Assert
			Assert.Empty(overlay.Subviews);
			Assert.Empty(GetArtworkWarnings());
		});
	}

	[Fact]
	public async Task VideoWithAnArtworkSourceShowsNoPoster()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = MediaSource.FromResource(posterResource);

		await HostAsync(mediaElement, async handler =>
		{
			// Act
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			var overlay = await GetOverlayAsync(handler);

			// Assert
			Assert.Empty(overlay.Subviews);
		});
	}

	[Fact]
	public async Task QuickSourceChangesWithAnArtworkSourceLeaveNoStalePoster()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.MetadataArtworkSource = MediaSource.FromResource(posterResource);

		await HostAsync(mediaElement, async handler =>
		{
			await handler.Manager!.TakeSourceUpdates();

			// Act
			// Two audio sources in one main-thread turn: the first update is still loading the tracks when the second one starts.
			var opened = WhenOpenedOrFailedAsync(mediaElement);
			mediaElement.Source = ResourceSource(AudioResource);
			mediaElement.Source = ResourceSource(RootAudioResource);
			await handler.Manager.TakeSourceUpdates();
			await WaitAsync(opened, "MediaOpened was not raised.");
			await DrainMainQueueAsync();

			// Assert
			Assert.Single((await GetOverlayAsync(handler)).Subviews);

			// Act
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));

			// Assert
			Assert.Empty((await GetOverlayAsync(handler)).Subviews);
		});
	}
}