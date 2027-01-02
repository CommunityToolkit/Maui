#pragma warning disable CS0618 // These tests pin the obsolete MetadataArtworkUrl, which keeps working
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Primitives;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Media;
using Windows.Media.Control;
using Windows.Media.Playback;

namespace CommunityToolkit.Maui.DeviceTests;

// The artwork is served by a loopback server because RandomAccessStreamReference.CreateFromUri accepts http, https, ms-appx and ms-appdata only.
[Category(TestCategory.MediaMetadataWindows)]
[Collection(TestCollections.DisableParallelization)]
public class MediaMetadataWindowsTests : WinMediaTestBase
{
	const string title = "A Title";
	const string artist = "An Artist";
	const string artworkTokenHeader = "X-Artwork-Token";
	const string replacementArtworkServerPath = "replacement.png";

	[Fact]
	public async Task SetMetadataPublishesMusicWithBothTextsToTheDisplayUpdater()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtist = artist;
		});

		await InvokeOnMainThreadAsync(() =>
		{
			// Act
			PublishMetadata(fixture);

			// Assert
			var updater = fixture.Player!.SystemMediaTransportControls.DisplayUpdater;
			Assert.Equal(MediaPlaybackType.Music, updater.Type);
			// Which property holds which text is the next test. Both sides are sorted the same way, so the comparison holds for either assignment
			// and for no other pair of texts.
			Assert.Equal(new[] { title, artist }.Order(StringComparer.Ordinal), new[] { updater.MusicProperties.Title, updater.MusicProperties.Artist }.Order(StringComparer.Ordinal));
		});
	}

	[Fact]
	public async Task SetMetadataMapsTheTitleToTheTitleAndTheArtistToTheArtist()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtist = artist;
		});

		await InvokeOnMainThreadAsync(() =>
		{
			// Act
			PublishMetadata(fixture);

			// Assert
			var music = fixture.Player!.SystemMediaTransportControls.DisplayUpdater.MusicProperties;
			Assert.Equal(title, music.Title);
			Assert.Equal(artist, music.Artist);
		});
	}

	[Fact]
	public async Task SetMetadataWithAnAbsoluteArtworkUrlSetsTheThumbnail()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkUrl = ArtworkUri(server).AbsoluteUri);

		// Act
		await InvokeOnMainThreadAsync(() => PublishMetadata(fixture));

		// Assert
		await AssertThumbnailIsTheArtworkAsync(fixture, server);
	}

	[Fact]
	public async Task SetMetadataWithoutArtworkHasNoThumbnail()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync();

		// Act & Assert
		await InvokeOnMainThreadAsync(() =>
		{
			PublishMetadata(fixture);

			Assert.Null(fixture.Player!.SystemMediaTransportControls.DisplayUpdater.Thumbnail);
		});
	}

	// RandomAccessStreamReference.CreateFromUri accepts http, https, ms-appx and ms-appdata only, and the Android MediaElement takes a file path as
	// the artwork. An exception of SetMetadata would end the update of the metadata.
	[Theory]
	[InlineData(@"C:\Users\Public\Pictures\cover.png")]
	[InlineData("file:///C:/Users/Public/Pictures/cover.png")]
	[InlineData("ftp://localhost/cover.png")]
	public async Task SetMetadataWithAnArtworkUrlOfAnUnsupportedSchemeHasNoThumbnail(string artworkUrl)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtworkUrl = artworkUrl;
		});

		// Act & Assert
		await InvokeOnMainThreadAsync(() =>
		{
			var exception = Record.Exception(() => PublishMetadata(fixture));

			Assert.Null(exception);
			var updater = fixture.Player!.SystemMediaTransportControls.DisplayUpdater;
			Assert.Null(updater.Thumbnail);
			Assert.Equal(title, updater.MusicProperties.Title);
		});
	}

	// The constructor only stores the MediaElement (it dereferences the controls, never the element), so a Metadata built with a null element
	// reaches the element guards of SetMetadata and of the media-key handler. The manager always passes its own element; this is the only way in.
	[Fact]
	public async Task MetadataWithoutAMediaElementPublishesNothingAndIgnoresTheMediaKeys()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtist = artist;
		});

		await InvokeOnMainThreadAsync(() =>
		{
			var controls = fixture.Player!.SystemMediaTransportControls;
			Assert.Equal(MediaPlaybackType.Unknown, controls.DisplayUpdater.Type);
			var metadata = new Metadata(controls, null!, TestDispatcher.Current);

			// Act
			// The element passed to SetMetadata has texts to publish; the guard on the stored element must stop it first.
			metadata.SetMetadata(fixture.View, artworkSource: null, loadedThumbnail: null);

			// Assert
			Assert.Equal(MediaPlaybackType.Unknown, controls.DisplayUpdater.Type);
			Assert.Null(controls.DisplayUpdater.Thumbnail);
			Assert.False(controls.IsEnabled);

			// Act & Assert
			// The handler returns before it reads its arguments: without the guard, args.Button would throw NullReferenceException.
			Assert.Null(Record.Exception(() => WinMediaReflection.Invoke(metadata, "OnSystemMediaControlsButtonPressed", controls, null)));
		});
	}

	[Theory]
	[InlineData("images/cover.png")]
	[InlineData("not a uri at all")]
	public async Task UpdateMetadataWithAnUnusableArtworkUrlIsIgnoredWithoutThrowing(string artworkUrl)
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkUrl = artworkUrl);

		var exception = await Record.ExceptionAsync(() => UpdateMetadataAsync(fixture));

		Assert.Null(exception);
	}

	[Fact]
	public async Task UpdateMetadataPublishesToTheDisplayAndSetsThePosterOnTheUiThread()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtist = artist;
			view.MetadataArtworkUrl = ArtworkUri(server).AbsoluteUri;
		}, recordDispatches: true);

		await UpdateMetadataAsync(fixture);

		Assert.Equal(0, fixture.Dispatcher!.DispatchCount);
		var metadata = WinMediaReflection.GetField<object?>(fixture.Manager, "metadata");
		Assert.NotNull(metadata);
		Assert.Equal(MediaPlaybackType.Music, fixture.Player!.SystemMediaTransportControls.DisplayUpdater.Type);
		await AssertThumbnailIsTheArtworkAsync(fixture, server);
		await InvokeOnMainThreadAsync(() =>
		{
			var poster = Assert.IsType<BitmapImage>(fixture.Element!.PosterSource);
			Assert.Equal(ArtworkUri(server).AbsoluteUri, poster.UriSource.AbsoluteUri, ignoreCase: true);
		});

		await UpdateMetadataAsync(fixture);
		Assert.Same(metadata, WinMediaReflection.GetField<object?>(fixture.Manager, "metadata"));
	}

	// BitmapImage is a XAML object, so only the queued update can create it
	[Fact]
	public async Task MediaOpenedOnAWorkerThreadQueuesOneUpdateThatSetsThePoster()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkUrl = ArtworkUri(server).AbsoluteUri, recordDispatches: true);
		var element = fixture.Element ?? throw new InvalidOperationException("The manager created no platform view.");
		var dispatcher = fixture.Dispatcher ?? throw new InvalidOperationException("The fixture records no dispatches.");
		var dispatchesBefore = dispatcher.DispatchCount;
		var playerEventsBefore = dispatcher.PlayerEventDispatchCount;

		// Act
		await Task.Run(() => WinMediaReflection.Invoke(fixture.Manager, "OnMediaElementMediaOpened", fixture.Player, null));

		// Assert
		await WaitUntilOnUiAsync(() => element.PosterSource is BitmapImage { UriSource: not null }, "The poster was never set for the opened media.");
		await InvokeOnMainThreadAsync(() => Assert.Equal(ArtworkUri(server).AbsoluteUri, ((BitmapImage)element.PosterSource).UriSource.AbsoluteUri, ignoreCase: true));
		Assert.Equal(playerEventsBefore + 1, dispatcher.PlayerEventDispatchCount);
		Assert.Equal(dispatchesBefore, dispatcher.DispatchCount);
	}

	// The dispatcher reports a worker thread, as for the native MediaOpened, and hands the queued work to the test. The title that is set before the
	// queue runs is published only when the manager reads the MediaElement in that queued work: on the UI thread, where the app changes it.
	[Fact]
	public async Task MetadataOfOpenedMediaIsReadOnTheUiThread()
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireDisplayUpdaterAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			view.MetadataTitle = "set before the media opened";
			WinMediaReflection.Invoke(manager, "OnMediaElementMediaOpened", player, null);

			// Act
			view.MetadataTitle = title;
			RunQueued(dispatcher);

			// Assert
			Assert.Equal(title, player.SystemMediaTransportControls.DisplayUpdater.MusicProperties.Title);
			Assert.DoesNotContain(loggerFactory.Entries, static entry => entry.Level >= LogLevel.Warning);
		});
	}

	[Fact]
	public async Task QueuedMetadataUpdateThatRunsAfterANewerSourceStartedPublishesNothing()
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireDisplayUpdaterAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(async () =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			view.MetadataTitle = title;
			WinMediaReflection.Invoke(manager, "OnMediaElementMediaOpened", player, null);
			var queuedUpdates = dispatcher.TakeQueued();
			var newerSourceUpdateTask = manager.UpdateSource();

			// Act
			foreach (var runQueuedUpdate in queuedUpdates)
			{
				runQueuedUpdate();
			}

			// Assert
			Assert.DoesNotContain(loggerFactory.Entries, static entry => entry.Level >= LogLevel.Warning);
			Assert.Null(WinMediaReflection.GetField<object?>(manager, "metadata"));
			Assert.NotEqual(MediaPlaybackType.Music, player.SystemMediaTransportControls.DisplayUpdater.Type);

			RunQueued(dispatcher);
			await newerSourceUpdateTask;
		});
	}

	// A playlist app can skip to its next media in a MediaOpened handler. The metadata of the media that it leaves must not appear for the next one.
	[Fact]
	public async Task MediaOpenedHandlerThatStartsANewerSourceKeepsTheMetadataFromBeingPublished()
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireDisplayUpdaterAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(async () =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			view.MetadataTitle = title;
			Task? newerSourceUpdateTask = null;
			view.MediaOpened += (_, _) => newerSourceUpdateTask = manager.UpdateSource().AsTask();
			WinMediaReflection.Invoke(manager, "OnMediaElementMediaOpened", player, null);

			// Act
			RunQueued(dispatcher);

			// Assert
			Assert.DoesNotContain(loggerFactory.Entries, static entry => entry.Level >= LogLevel.Warning);
			Assert.Null(WinMediaReflection.GetField<object?>(manager, "metadata"));
			Assert.NotEqual(MediaPlaybackType.Music, player.SystemMediaTransportControls.DisplayUpdater.Type);

			RunQueued(dispatcher);
			await (newerSourceUpdateTask ?? throw new InvalidOperationException("MediaOpened was not raised."));
		});
	}

	// As on Android, iOS and Mac Catalyst, the exception of the app's handler neither ends the app nor leaves the metadata out
	[Fact]
	public async Task ExceptionOfAMediaOpenedHandlerIsLoggedAndTheMetadataIsPublished()
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireDisplayUpdaterAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			view.MetadataTitle = title;
			var failures = RecordFailures(view);
			var handlerException = new InvalidOperationException("The MediaOpened handler failed.");
			EventHandler throwHandlerException = (_, _) => throw handlerException;
			view.MediaOpened += throwHandlerException;
			WinMediaReflection.Invoke(manager, "OnMediaElementMediaOpened", player, null);

			// Act
			var exception = Record.Exception(() => RunQueued(dispatcher));

			// Assert
			Assert.Null(exception);
			var error = Assert.Single(loggerFactory.Entries, static entry => entry.Level is LogLevel.Error);
			Assert.Same(handlerException, error.Exception);
			Assert.Empty(failures);
			Assert.Equal(title, player.SystemMediaTransportControls.DisplayUpdater.MusicProperties.Title);
			GC.KeepAlive(throwHandlerException);
		});
	}

	[Fact]
	public async Task UpdateMetadataWithoutArtworkLeavesThePoster()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtist = artist;
		});

		await UpdateMetadataAsync(fixture);

		await InvokeOnMainThreadAsync(() => Assert.Null(fixture.Element!.PosterSource));
		Assert.Equal(MediaPlaybackType.Music, fixture.Player!.SystemMediaTransportControls.DisplayUpdater.Type);
	}

	[Fact]
	public async Task UpdateMetadataWithoutPlatformViewDoesNothing()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync(view => view.MetadataTitle = title, createPlatformView: false);

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		Assert.Null(WinMediaReflection.GetField<object?>(fixture.Manager, "metadata"));
	}

	// A MediaOpened handler can navigate away, which disconnects the MediaElement's handler and disposes the manager before
	// UpdateMetadataOfTheOpenedSource runs. A new Metadata helper would subscribe to the system media controls of the disposed player again, and they
	// would keep the MediaElement reachable.
	[Fact]
	public async Task UpdateMetadataAfterDisposeCreatesNoNewMetadataHelper()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync(view => view.MetadataTitle = title);
		await UpdateMetadataAsync(fixture);
		Assert.NotNull(WinMediaReflection.GetField<object?>(fixture.Manager, "metadata"));

		await InvokeOnMainThreadAsync(() => fixture.Manager.Dispose());
		Assert.Null(WinMediaReflection.GetField<object?>(fixture.Manager, "metadata"));

		await UpdateMetadataAsync(fixture);

		Assert.Null(WinMediaReflection.GetField<object?>(fixture.Manager, "metadata"));
	}

	[Fact]
	public async Task UpdateMetadataWithAUriArtworkSourceSetsTheThumbnailAndThePoster()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = MediaSource.FromUri(ArtworkUri(server)));

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsTheArtworkAsync(fixture, server);
		await InvokeOnMainThreadAsync(() =>
		{
			var poster = Assert.IsType<BitmapImage>(fixture.Element!.PosterSource);
			Assert.Equal(ArtworkUri(server).AbsoluteUri, poster.UriSource.AbsoluteUri, ignoreCase: true);
		});
	}

	[Theory]
	[InlineData(@"\")]
	[InlineData("/")]
	public async Task UpdateMetadataWithAFileArtworkSourceSetsTheThumbnailAndThePoster(string separator)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var path = CopyArtworkToCacheFolder().Replace(@"\", separator, StringComparison.Ordinal);
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = MediaSource.FromFile(path));

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsAsync(fixture, WinMediaAssets.ReadArtworkBytes());
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
	}

	[Theory]
	[InlineData("a Uri source")]
	[InlineData("a File source")]
	public async Task UpdateMetadataWithAFileUriArtworkSourceSetsTheThumbnail(string sourceType)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fileUri = new Uri(CopyArtworkToCacheFolder());
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = sourceType switch
		{
			"a Uri source" => MediaSource.FromUri(fileUri),
			"a File source" => MediaSource.FromFile(fileUri.AbsoluteUri),
			_ => throw new ArgumentOutOfRangeException(nameof(sourceType), sourceType, null),
		});

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsAsync(fixture, WinMediaAssets.ReadArtworkBytes());
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
	}

	[Fact]
	public async Task UpdateMetadataWithAResourceArtworkSourceSetsTheThumbnailAndThePoster()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = MediaSource.FromResource(WinMediaAssets.ArtworkRelativePath));

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsAsync(fixture, WinMediaAssets.ReadArtworkBytes());
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
	}

	// Artwork that cannot be loaded must not end the update of the metadata.
	[Theory]
	[InlineData("a missing file")]
	[InlineData("a missing resource")]
	[InlineData("a download with headers that the server refuses")]
	public async Task UpdateMetadataWithAMissingArtworkSourceWarnsOnceAndHasNoArtwork(string missing)
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var missingFile = Path.Combine(FileSystem.CacheDirectory, $"missing_{Guid.NewGuid():N}.png");
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = missing switch
		{
			"a missing file" => MediaSource.FromFile(missingFile),
			"a missing resource" => MediaSource.FromResource("mediaplayer/missing.png"),
			"a download with headers that the server refuses" => CreateArtworkWithHeaders(server.UriFor("missing.png?token=SECRET")),
			_ => throw new ArgumentOutOfRangeException(nameof(missing), missing, null),
		});

		// Act
		var exception = await Record.ExceptionAsync(() => UpdateMetadataAsync(fixture));

		// Assert
		Assert.Null(exception);
		await AssertNoArtworkAsync(fixture);
		await InvokeOnMainThreadAsync(() => Assert.True(fixture.Player!.SystemMediaTransportControls.IsEnabled, "An artwork source counts as metadata, loaded or not."));
		var warning = Assert.Single(GetArtworkWarnings(loggerFactory));
		Assert.DoesNotContain("SECRET", $"{warning.Message} {warning.Exception}", StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("a Uri source without a Uri")]
	[InlineData("a File source with an empty path")]
	[InlineData("a Resource source with an empty path")]
	[InlineData("a Stream source without a stream")]
	public async Task UpdateMetadataWithAnEmptyArtworkSourceWarnsNothingAndLeavesTheControlsOff(string emptySource)
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = emptySource switch
		{
			"a Uri source without a Uri" => new UriMediaSource(),
			"a File source with an empty path" => new FileMediaSource { Path = string.Empty },
			"a Resource source with an empty path" => new ResourceMediaSource { Path = string.Empty },
			"a Stream source without a stream" => new StreamMediaSource(),
			_ => throw new ArgumentOutOfRangeException(nameof(emptySource), emptySource, null),
		});

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertNoArtworkAsync(fixture);
		await InvokeOnMainThreadAsync(() => Assert.False(fixture.Player!.SystemMediaTransportControls.IsEnabled));
		Assert.Empty(GetArtworkWarnings(loggerFactory));
	}

	[Fact]
	public async Task UpdateMetadataWithAStreamArtworkSourceSetsTheThumbnailAndThePosterAndKeepsThePositionOfTheStream()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var artwork = WinMediaAssets.ReadArtworkBytes();
		using var stream = new MemoryStream(artwork) { Position = 3 };
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = MediaSource.FromStream(stream));

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsAsync(fixture, artwork);
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
		Assert.Equal(3, stream.Position);
		Assert.True(stream.CanRead, "The stream belongs to the app: the artwork does not dispose it.");
	}

	[Fact]
	public async Task UpdateMetadataLeavesOutAnArtworkSourceWithTheStreamOfTheSource()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		using var stream = new MemoryStream(WinMediaAssets.ReadArtworkBytes());
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = MediaSource.FromStream(stream));
		await InvokeOnMainThreadAsync(() => fixture.View.Source = MediaSource.FromStream(stream));

		// Act
		var exception = await Record.ExceptionAsync(() => UpdateMetadataAsync(fixture));

		// Assert
		Assert.Null(exception);
		await InvokeOnMainThreadAsync(() => Assert.Null(fixture.Player!.SystemMediaTransportControls.DisplayUpdater.Thumbnail));
	}

	// The system media controls and BitmapImage cannot send headers: the artwork is downloaded with them, like a Source with headers
	[Fact]
	public async Task UpdateMetadataDownloadsAUriArtworkSourceWithItsHttpHeaders()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var artworkSource = (UriMediaSource)MediaSource.FromUri(ArtworkUri(server));
		artworkSource.HttpHeaders["X-Artwork-Token"] = "7";
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = artworkSource);

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsAsync(fixture, WinMediaAssets.ReadArtworkBytes());
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
		Assert.NotEmpty(server.Requests);
		Assert.All(server.Requests, request => Assert.Equal("7", request.Header("X-Artwork-Token")));
	}

	[Fact]
	public async Task UpdateMetadataArtworkReplacesTheThumbnailAndThePosterOfTheOpenedMedia()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var path = CopyArtworkToCacheFolder();
		byte[] newArtwork = [.. WinMediaAssets.ReadArtworkBytes(), 0];
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtworkSource = MediaSource.FromFile(path);
		});
		await UpdateMetadataAsync(fixture);
		await AssertThumbnailIsAsync(fixture, WinMediaAssets.ReadArtworkBytes());

		// Act
		await InvokeOnMainThreadAsync(async () =>
		{
			fixture.View.MetadataArtworkSource = MediaSource.FromStream(new MemoryStream(newArtwork));
			await fixture.Manager.UpdateMetadataArtwork();
		});

		// Assert
		await AssertThumbnailIsAsync(fixture, newArtwork);
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
		await InvokeOnMainThreadAsync(() => Assert.Equal(title, fixture.Player!.SystemMediaTransportControls.DisplayUpdater.MusicProperties.Title));
	}

	[Fact]
	public async Task UpdateMetadataArtworkWithoutArtworkClearsTheThumbnailAndThePosterOfTheOpenedMedia()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var path = CopyArtworkToCacheFolder();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtworkSource = MediaSource.FromFile(path);
		});
		await UpdateMetadataAsync(fixture);
		await AssertPosterIsTheDecodedArtworkAsync(fixture);

		// Act
		await InvokeOnMainThreadAsync(async () =>
		{
			fixture.View.MetadataArtworkSource = null;
			await fixture.Manager.UpdateMetadataArtwork();
		});

		// Assert
		await InvokeOnMainThreadAsync(() => Assert.Null(fixture.Player!.SystemMediaTransportControls.DisplayUpdater.Thumbnail));
		await WaitUntilOnUiAsync(() => fixture.Element!.PosterSource is BitmapImage { PixelWidth: 0, UriSource: null }, "The poster kept the artwork that was cleared.");
	}

	// Media that has not opened reads its artwork when it opens (MediaOpened): a change before then has nothing to update
	[Fact]
	public async Task UpdateMetadataArtworkBeforeTheMediaOpensDoesNothing()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var path = CopyArtworkToCacheFolder();
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = MediaSource.FromFile(path));

		// Act
		await InvokeOnMainThreadAsync(async () => await fixture.Manager.UpdateMetadataArtwork());

		// Assert
		Assert.Null(WinMediaReflection.GetField<object?>(fixture.Manager, "metadata"));
		await InvokeOnMainThreadAsync(() => Assert.Null(fixture.Element!.PosterSource));
	}

	// The artwork source wins over MetadataArtworkUrl even when the file is the only one of the two that loads: the url is never read.
	[Fact]
	public async Task ArtworkSourceReplacesMetadataArtworkUrl()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var path = CopyArtworkToCacheFolder();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataArtworkUrl = ArtworkUri(server).AbsoluteUri;
			view.MetadataArtworkSource = MediaSource.FromFile(path);
		});

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsAsync(fixture, WinMediaAssets.ReadArtworkBytes());
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
		await InvokeOnMainThreadAsync(() => Assert.Null(((BitmapImage)fixture.Element!.PosterSource).UriSource));
		Assert.Empty(server.Requests);
	}

	// The system media controls belong to the player and outlive the media: the thumbnail of the previous media must not stay behind.
	[Theory]
	[InlineData("a MetadataArtworkUrl")]
	[InlineData("a MetadataArtworkSource")]
	public async Task MediaWithoutArtworkAfterMediaWithArtworkClearsTheThumbnail(string firstArtwork)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var path = CopyArtworkToCacheFolder();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			switch (firstArtwork)
			{
				case "a MetadataArtworkUrl":
					view.MetadataArtworkUrl = ArtworkUri(server).AbsoluteUri;
					break;
				case "a MetadataArtworkSource":
					view.MetadataArtworkSource = MediaSource.FromFile(path);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(firstArtwork), firstArtwork, null);
			}
		});
		await UpdateMetadataAsync(fixture);
		await InvokeOnMainThreadAsync(() => Assert.NotNull(fixture.Player!.SystemMediaTransportControls.DisplayUpdater.Thumbnail));

		// Act
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.View.MetadataArtworkUrl = string.Empty;
			fixture.View.MetadataArtworkSource = null;
		});
		await UpdateMetadataAsync(fixture);

		// Assert
		await InvokeOnMainThreadAsync(() =>
		{
			var updater = fixture.Player!.SystemMediaTransportControls.DisplayUpdater;
			Assert.Null(updater.Thumbnail);
			Assert.Equal(title, updater.MusicProperties.Title);
		});
	}

	[Fact]
	public async Task AnArtworkReplacedWhileItDownloadsIsNotApplied()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var downloadReleaseSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		await using var server = StartServerThatHoldsDownloadsWithHeaders(downloadReleaseSource.Task);
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = CreateArtworkWithHeaders(ArtworkUri(server)));
		object? replacementPoster = null;

		// Act
		var updateTask = UpdateMetadataAsync(fixture);
		try
		{
			await WaitForDownloadAsync(server);

			// Assert
			await InvokeOnMainThreadAsync(() => Assert.True(fixture.Player!.SystemMediaTransportControls.IsEnabled, "Media with artwork alone has its controls while the artwork downloads."));

			// Act
			// Artwork from an http URI without headers is applied at once, so the replaced download ends after it
			await ChangeArtworkAsync(fixture, MediaSource.FromUri(server.UriFor(replacementArtworkServerPath)));
			replacementPoster = await InvokeOnMainThreadAsync(() => fixture.Element!.PosterSource);
		}
		finally
		{
			downloadReleaseSource.TrySetResult();
			await updateTask;
		}

		// Assert
		await AssertThumbnailIsAsync(fixture, ReadReplacementArtworkBytes());
		await InvokeOnMainThreadAsync(() => Assert.Same(replacementPoster, fixture.Element!.PosterSource));
	}

	[Fact]
	public async Task ArtworkThatDownloadsWhileANewerSourceStartsIsNotApplied()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var downloadReleaseSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		await using var server = StartServerThatHoldsDownloadsWithHeaders(downloadReleaseSource.Task);
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtworkSource = CreateArtworkWithHeaders(ArtworkUri(server));
		});
		var updateTask = UpdateMetadataAsync(fixture);
		try
		{
			await WaitForDownloadAsync(server);

			// Act
			// Without the cancellation of UpdateSource, as when MediaOpened starts its update just after it: only the source version tells then
			await InvokeOnMainThreadAsync(async () => await fixture.Manager.CallPlatformUpdateSource());
		}
		finally
		{
			downloadReleaseSource.TrySetResult();
			await updateTask;
		}

		// Assert
		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Null(fixture.Player!.SystemMediaTransportControls.DisplayUpdater.Thumbnail);
			var poster = Assert.IsType<BitmapImage>(fixture.Element!.PosterSource);
			Assert.Equal(0, poster.PixelWidth);
		});
	}

	// The artwork can take long to load, and the media must not look like the previous one meanwhile
	[Fact]
	public async Task NewMediaShowsItsTitleWithoutThePreviousThumbnailWhileItsArtworkDownloads()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var downloadReleaseSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		await using var server = StartServerThatHoldsDownloadsWithHeaders(downloadReleaseSource.Task);
		var path = CopyArtworkToCacheFolder();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtworkSource = MediaSource.FromFile(path);
		});
		await UpdateMetadataAsync(fixture);
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.View.MetadataTitle = "Another Title";
			fixture.View.MetadataArtworkSource = CreateArtworkWithHeaders(server.UriFor(replacementArtworkServerPath));
		});

		// Act
		var updateTask = UpdateMetadataAsync(fixture);
		try
		{
			await WaitForDownloadAsync(server);

			// Assert
			await InvokeOnMainThreadAsync(() =>
			{
				var updater = fixture.Player!.SystemMediaTransportControls.DisplayUpdater;
				Assert.Equal("Another Title", updater.MusicProperties.Title);
				Assert.Null(updater.Thumbnail);
			});
		}
		finally
		{
			downloadReleaseSource.TrySetResult();
			await updateTask;
		}

		// Assert
		await AssertThumbnailIsAsync(fixture, ReadReplacementArtworkBytes());
	}

	[Fact]
	public async Task ArtworkThatIsNotAnImageEmptiesThePosterAndWarns()
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var path = CopyArtworkToCacheFolder();
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = MediaSource.FromFile(path));
		await UpdateMetadataAsync(fixture);
		await AssertPosterIsTheDecodedArtworkAsync(fixture);

		// Act
		await ChangeArtworkAsync(fixture, MediaSource.FromStream(new MemoryStream("not an image"u8.ToArray())));

		// Assert
		await InvokeOnMainThreadAsync(() =>
		{
			var poster = Assert.IsType<BitmapImage>(fixture.Element!.PosterSource);
			Assert.Equal(0, poster.PixelWidth);
		});
		var warning = Assert.Single(GetArtworkWarnings(loggerFactory));
		Assert.StartsWith("Unable to set the poster", warning.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task DisposingWhileTheArtworkDownloadsEndsTheDownloadWithoutAWarning()
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireMediaPlayerAsync();
		var downloadReleaseSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		await using var server = StartServerThatHoldsDownloadsWithHeaders(downloadReleaseSource.Task);
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkSource = CreateArtworkWithHeaders(ArtworkUri(server)));
		var updateTask = UpdateMetadataAsync(fixture);
		try
		{
			await WaitForDownloadAsync(server);

			// Act
			await InvokeOnMainThreadAsync(() => fixture.Manager.Dispose());

			// Assert
			await updateTask.WaitAsync(TimeSpan.FromSeconds(15));
			Assert.Empty(GetArtworkWarnings(loggerFactory));
		}
		finally
		{
			downloadReleaseSource.TrySetResult();
			await updateTask;
		}
	}

	[Fact]
	public async Task ChangingTheArtworkSourceOfTheElementUpdatesTheSystemMediaControls()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		await RequireDisplayUpdaterAsync();
		var path = CopyArtworkToCacheFolder();
		var view = NewMediaElement(view => view.MetadataTitle = title);
		var player = await GetPlayerAsync(await ConnectAsync(view));
		await OpenAsync(view, MediaSource.FromFile(WinMediaAssets.VideoPath));
		await WaitUntilOnUiAsync(() => player.SystemMediaTransportControls.DisplayUpdater is { Type: MediaPlaybackType.Music, MusicProperties.Title: title }, "The opened media never published its title.");

		// Act
		await InvokeOnMainThreadAsync(() =>
		{
			view.MetadataArtworkSource = MediaSource.FromFile(path);
		});

		// Assert
		await WaitUntilOnUiAsync(() => player.SystemMediaTransportControls.DisplayUpdater.Thumbnail is not null, "The system media controls never got the new artwork.");
		await AssertThumbnailIsAsync(player, WinMediaAssets.ReadArtworkBytes());
	}

	// The stream gives its image only once: the media it was set for, and the next media with the same artwork source, must both show it
	[Fact]
	public async Task AStreamThatCannotSeekIsTheArtworkOfTheMediaItWasSetForAndOfTheNextOne()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		await RequireDisplayUpdaterAsync();
		using var stream = new WinMediaNonSeekableStream(WinMediaAssets.ReadArtworkBytes());
		var view = NewMediaElement(view => view.MetadataTitle = title);
		var player = await GetPlayerAsync(await ConnectAsync(view));
		await OpenAsync(view, MediaSource.FromFile(WinMediaAssets.VideoPath));
		await WaitUntilOnUiAsync(() => player.SystemMediaTransportControls.DisplayUpdater is { Type: MediaPlaybackType.Music, MusicProperties.Title: title }, "The opened media never published its title.");

		// Act
		await InvokeOnMainThreadAsync(() =>
		{
			view.MetadataTitle = "Second Title";
			view.MetadataArtworkSource = MediaSource.FromStream(stream);
			view.Source = MediaSource.FromFile(WinMediaAssets.VideoPath);
		});

		// Assert
		await WaitForArtworkOfAsync("Second Title");
		await AssertThumbnailIsAsync(player, WinMediaAssets.ReadArtworkBytes());

		// Act
		await InvokeOnMainThreadAsync(() =>
		{
			view.MetadataTitle = "Third Title";
			view.Source = MediaSource.FromFile(WinMediaAssets.VideoPath);
		});

		// Assert
		await WaitForArtworkOfAsync("Third Title");
		await AssertThumbnailIsAsync(player, WinMediaAssets.ReadArtworkBytes());

		// New media publishes its title before its artwork, without the thumbnail of the previous media. Before that, Windows sets the type of the
		// new media to Video for a moment, and reading MusicProperties then throws.
		Task WaitForArtworkOfAsync(string mediaTitle) => WaitUntilOnUiAsync(() =>
		{
			var updater = player.SystemMediaTransportControls.DisplayUpdater;
			return updater.Type is MediaPlaybackType.Music && updater.MusicProperties.Title == mediaTitle && updater.Thumbnail is not null;
		}, $"The system media controls never showed artwork for \"{mediaTitle}\".");
	}

	[Fact]
	public async Task UpdateMetadataWithAnArtworkSourceAfterDisposeDoesNothing()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var path = CopyArtworkToCacheFolder();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtworkSource = MediaSource.FromFile(path);
		});
		await InvokeOnMainThreadAsync(() => fixture.Manager.Dispose());

		// Act
		var exception = await Record.ExceptionAsync(() => UpdateMetadataAsync(fixture));

		// Assert
		Assert.Null(exception);
		Assert.Null(WinMediaReflection.GetField<object?>(fixture.Manager, "metadata"));
		await InvokeOnMainThreadAsync(() => Assert.Null(fixture.Element!.PosterSource));
	}

	// Earlier releases showed a poster for a local file but no thumbnail: the same artwork now reaches the system media controls too
	[Theory]
	[InlineData("a path")]
	[InlineData("a path with forward slashes")]
	[InlineData("a file URI")]
	[InlineData("a path with a parent folder segment")]
	[InlineData("a path with a doubled separator")]
	public async Task UpdateMetadataWithAMetadataArtworkUrlFilePathSetsTheThumbnailAndThePoster(string form)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var path = CopyArtworkToCacheFolder();
		var artworkUrl = form switch
		{
			"a path" => path,
			"a path with forward slashes" => path.Replace('\\', '/'),
			"a file URI" => new Uri(path).AbsoluteUri,
			"a path with a parent folder segment" => Path.Combine(Path.GetDirectoryName(path)!, "..", Path.GetFileName(Path.GetDirectoryName(path)!), Path.GetFileName(path)),
			"a path with a doubled separator" => Path.GetDirectoryName(path) + @"\\" + Path.GetFileName(path),
			_ => throw new ArgumentOutOfRangeException(nameof(form), form, null),
		};
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkUrl = artworkUrl);

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsAsync(fixture, WinMediaAssets.ReadArtworkBytes());
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
	}

	// Earlier releases trimmed the string with Uri.TryCreate before it built the poster, so a padded path or file URI kept its poster
	[Theory]
	[InlineData("a path")]
	[InlineData("a file URI")]
	public async Task UpdateMetadataWithAWhitespacePaddedMetadataArtworkUrlFileKeepsThe17Poster(string form)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var path = CopyArtworkToCacheFolder();
		var artworkUrl = form switch
		{
			"a path" => $"  {path}",
			"a file URI" => $" {new Uri(path).AbsoluteUri}",
			_ => throw new ArgumentOutOfRangeException(nameof(form), form, null),
		};
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkUrl = artworkUrl);

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
	}

	[Theory]
	[InlineData("mediaplayer/artwork.png")]
	[InlineData(@"mediaplayer\artwork.png")]
	public async Task UpdateMetadataWithARelativeMetadataArtworkUrlLoadsTheAppPackageFile(string artworkUrl)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkUrl = artworkUrl);

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsAsync(fixture, WinMediaAssets.ReadArtworkBytes());
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
	}

	// Path.Combine returns a rooted second path alone: "/mediaplayer/artwork.png" would be read from the root of the drive, not from the app package.
	[Theory]
	[InlineData("url", "/mediaplayer/artwork.png")]
	[InlineData("url", @"\mediaplayer\artwork.png")]
	[InlineData("resource", "/mediaplayer/artwork.png")]
	public async Task UpdateMetadataWithAnArtworkPathThatStartsWithASeparatorLoadsTheAppPackageFile(string kind, string artworkPath)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			if (kind is "url")
			{
				view.MetadataArtworkUrl = artworkPath;
			}
			else
			{
				view.MetadataArtworkSource = MediaSource.FromResource(artworkPath);
			}
		});

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsAsync(fixture, WinMediaAssets.ReadArtworkBytes());
		await AssertPosterIsTheDecodedArtworkAsync(fixture);
	}

	[Fact]
	public async Task UpdateMetadataWithAnMsAppxMetadataArtworkUrlKeepsThe17ThumbnailAndPoster()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var artworkUri = new Uri($"ms-appx:///{WinMediaAssets.ArtworkRelativePath}");
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkUrl = artworkUri.AbsoluteUri);

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await InvokeOnMainThreadAsync(() =>
		{
			Assert.NotNull(fixture.Player!.SystemMediaTransportControls.DisplayUpdater.Thumbnail);
			var poster = Assert.IsType<BitmapImage>(fixture.Element!.PosterSource);
			Assert.Equal(artworkUri.AbsoluteUri, poster.UriSource.AbsoluteUri, ignoreCase: true);
		});
	}

	// The system media controls take only http, https, ms-appx and ms-appdata, but earlier releases set the poster from any absolute URI, best effort
	[Theory]
	[InlineData("a data URI in MetadataArtworkUrl")]
	[InlineData("an ftp URI in MetadataArtworkUrl")]
	[InlineData("a data URI in MetadataArtworkSource")]
	public async Task UpdateMetadataWithAnArtworkOfAnotherSchemeSetsOnlyThePoster(string form)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var dataUri = new Uri($"data:image/png;base64,{Convert.ToBase64String(WinMediaAssets.ReadArtworkBytes())}");
		var ftpUri = new Uri("ftp://localhost/cover.png");
		var fixture = await CreateManagerAsync(view =>
		{
			switch (form)
			{
				case "a data URI in MetadataArtworkUrl":
					view.MetadataArtworkUrl = dataUri.OriginalString;
					break;
				case "an ftp URI in MetadataArtworkUrl":
					view.MetadataArtworkUrl = ftpUri.OriginalString;
					break;
				case "a data URI in MetadataArtworkSource":
					view.MetadataArtworkSource = MediaSource.FromUri(dataUri);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(form), form, null);
			}
		});
		var expectedUri = form.StartsWith("an ftp", StringComparison.Ordinal) ? ftpUri : dataUri;

		// Act
		var exception = await Record.ExceptionAsync(() => UpdateMetadataAsync(fixture));

		// Assert
		Assert.Null(exception);
		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Null(fixture.Player!.SystemMediaTransportControls.DisplayUpdater.Thumbnail);
			// BitmapImage may refuse a scheme it cannot load: the empty poster then stays, as when the load fails
			if (fixture.Element!.PosterSource is BitmapImage { UriSource: not null } poster)
			{
				Assert.Equal(expectedUri.AbsoluteUri, poster.UriSource.AbsoluteUri, ignoreCase: true);
			}
		});
	}

	[Theory]
	[InlineData("a missing path")]
	[InlineData("a missing app package path")]
	public async Task UpdateMetadataWithAMissingMetadataArtworkUrlFileHasNoThumbnailWithoutThrowing(string form)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var artworkUrl = form switch
		{
			"a missing path" => Path.Combine(FileSystem.CacheDirectory, $"missing_{Guid.NewGuid():N}.png"),
			"a missing app package path" => "images/missing.png",
			_ => throw new ArgumentOutOfRangeException(nameof(form), form, null),
		};
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkUrl = artworkUrl);

		// Act
		var exception = await Record.ExceptionAsync(() => UpdateMetadataAsync(fixture));

		// Assert
		Assert.Null(exception);
		await AssertNoArtworkAsync(fixture);
	}

	[Fact]
	public async Task UpdateMetadataWithAMetadataArtworkUrlThatIsNeitherAUrlNorAPathWarnsOnceWithoutTheString()
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view => view.MetadataArtworkUrl = "https://my host/cover.png?token=SECRET");

		// Act
		var exception = await Record.ExceptionAsync(() => UpdateMetadataAsync(fixture));

		// Assert
		Assert.Null(exception);
		await AssertNoArtworkAsync(fixture);
		var warning = Assert.Single(GetArtworkWarnings(loggerFactory));
		Assert.DoesNotContain("SECRET", $"{warning.Message} {warning.Exception}", StringComparison.Ordinal);
	}

	[Fact]
	public async Task ClearingTheArtworkSourceFallsBackToMetadataArtworkUrl()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var path = CopyArtworkToCacheFolder();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataArtworkSource = MediaSource.FromFile(path);
			view.MetadataArtworkUrl = ArtworkUri(server).AbsoluteUri;
			view.MetadataArtworkSource = null;
		});

		// Act
		await UpdateMetadataAsync(fixture);

		// Assert
		await AssertThumbnailIsTheArtworkAsync(fixture, server);
	}

	// UpdateMetadataOfTheOpenedSource resolves the artwork once and hands it to SetMetadata, so the thumbnail and the poster cannot come from two artworks
	[Fact]
	public async Task SetMetadataWithAnArtworkSourceUsesThatSourceForTheThumbnail()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayUpdaterAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var fixture = await CreateManagerAsync();

		// Act
		await InvokeOnMainThreadAsync(() => CreateMetadata(fixture).SetMetadata(fixture.View, MediaSource.FromUri(ArtworkUri(server)), loadedThumbnail: null));

		// Assert
		await AssertThumbnailIsTheArtworkAsync(fixture, server);
	}

	[Fact]
	public async Task OpeningMediaPublishesTheMetadata()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = title;
			view.MetadataArtist = artist;
		});

		// Act
		await OpenAsync(fixture.View, MediaSource.FromFile(WinMediaAssets.VideoPath), fixture.Manager);

		// Assert
		// The manager publishes the metadata after MediaOpened
		var controls = fixture.Player?.SystemMediaTransportControls ?? throw new InvalidOperationException("The manager created no player.");
		await WaitUntilAsync(() => controls.DisplayUpdater.Type is MediaPlaybackType.Music, "MediaOpened never published the metadata.");
	}

	// What users get: a playing MediaElement with metadata, in the configuration the toolkit leaves its player in (nothing reconfigured here).
	// The system media overlay, the media keys and the lock screen find an app through its system media session.
	[Fact]
	public async Task OpenedMediaWithMetadataAppearsAsASystemMediaSession()
	{
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		await RequireMediaSessionAsync();
		var token = $"test-{Guid.NewGuid():N}";
		var view = NewMediaElement(view =>
		{
			view.ShouldLoopPlayback = true;
			view.MetadataTitle = token;
			view.MetadataArtist = token;
		});
		await ConnectAsync(view);
		await OpenAsync(view, MediaSource.FromFile(WinMediaAssets.VideoPath));

		await InvokeOnMainThreadAsync(view.Play);

		var session = await WinMediaMediaSessions.FindAsync(token, timeoutMilliseconds: 10000);
		var sessions = session is null ? await WinMediaMediaSessions.DescribeSessionsAsync() : null;

		// RequireMediaSessionAsync saw the session of a plain MediaPlayer on this machine: a missing session is the toolkit's.
		Assert.True(session is not null, $"This machine shows the system media session of a plain MediaPlayer, but none for the playing MediaElement whose metadata the toolkit published. A new session manager lists: {sessions}.");
		Assert.Equal(token, (await WinMediaMediaSessions.Bounded(session.TryGetMediaPropertiesAsync())).Title);
	}

	// While the media plays, its system media session plays at the Speed of the MediaElement, the rate at which the system media overlay advances
	// the position it shows. Playing takes a machine that renders the video.
	[Fact]
	public async Task TheSystemMediaSessionPublishesTheSpeedWhileTheMediaPlays()
	{
		SetupWindowsBuilder();
		await RequireVideoRenderingAsync();
		var playback = await PlayInASystemMediaSessionAsync(speed: 1.5);
		await WaitForSystemMediaSessionAsync(playback, info => IsPlayingAt(info, 1.5), "The system media session never showed the media as playing at a speed of 1.5.");

		await InvokeOnMainThreadAsync(() => playback.View.Speed = 2);

		await WaitForSystemMediaSessionAsync(playback, info => IsPlayingAt(info, 2), "The system media session never showed the new speed.");
	}

	// While the media is paused, its system media session is paused: the system media overlay and the lock screen show the media as paused, at a
	// position that does not advance. The session keeps the playback rate of the player, which a pause doesn't change on Windows. Where the video
	// doesn't render (the Windows CI jobs), Play() leaves the player paused, and the session shows the paused media the same way.
	[Fact]
	public async Task PauseShowsTheMediaAsPausedInTheSystemMediaSession()
	{
		SetupWindowsBuilder();
		var playback = await PlayInASystemMediaSessionAsync(speed: 1.5);

		await InvokeOnMainThreadAsync(playback.View.Pause);

		await WaitForSystemMediaSessionAsync(playback,
			info => info.PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused && info.PlaybackRate is double rate && Math.Abs(rate - 1.5) < 0.001,
			"The system media session never showed the media as paused at the playback rate of the player.");
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task OpeningMediaSwitchesTheSystemMediaControlsOnOnlyForMediaWithMetadata(bool hasMetadata)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		await RequireDisplayUpdaterAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			if (hasMetadata)
			{
				view.MetadataTitle = title;
				view.MetadataArtist = artist;
			}
		});

		// Act
		await OpenAsync(fixture.View, MediaSource.FromFile(WinMediaAssets.VideoPath), fixture.Manager);

		// Assert
		// The manager publishes the metadata after MediaOpened, and SetMetadata sets the display type after the state of the controls.
		var controls = fixture.Player!.SystemMediaTransportControls;
		await WaitUntilAsync(() => controls.DisplayUpdater.Type is MediaPlaybackType.Music, "MediaOpened never published the metadata.");
		Assert.Equal(hasMetadata, controls.IsEnabled);
	}

	[Theory]
	[InlineData(nameof(MediaElement.MetadataTitle))]
	[InlineData(nameof(MediaElement.MetadataArtist))]
	[InlineData(nameof(MediaElement.MetadataArtworkUrl))]
	[InlineData(nameof(MediaElement.MetadataArtworkSource))]
	public async Task SetMetadataWithMetadataSwitchesTheSystemMediaControlsOn(string metadata)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await using var server = WinMediaAssets.StartArtworkServer();
		var fixture = await CreateManagerAsync(view =>
		{
			switch (metadata)
			{
				case nameof(MediaElement.MetadataTitle):
					view.MetadataTitle = title;
					break;
				case nameof(MediaElement.MetadataArtist):
					view.MetadataArtist = artist;
					break;
				case nameof(MediaElement.MetadataArtworkUrl):
					view.MetadataArtworkUrl = ArtworkUri(server).AbsoluteUri;
					break;
				case nameof(MediaElement.MetadataArtworkSource):
					view.MetadataArtworkSource = MediaSource.FromFile(WinMediaAssets.ArtworkPath);
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(metadata), metadata, null);
			}
		});

		// Act & Assert
		await InvokeOnMainThreadAsync(() =>
		{
			var controls = fixture.Player!.SystemMediaTransportControls;
			Assert.False(controls.IsEnabled);

			PublishMetadata(fixture);

			Assert.True(controls.IsEnabled);
		});
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public async Task SetMetadataWithoutMetadataSwitchesTheSystemMediaControlsOff(string blank)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = blank;
			view.MetadataArtist = blank;
			view.MetadataArtworkUrl = blank;
		});

		await InvokeOnMainThreadAsync(() =>
		{
			var controls = fixture.Player!.SystemMediaTransportControls;
			controls.IsEnabled = true;

			// Act
			PublishMetadata(fixture);

			// Assert
			Assert.False(controls.IsEnabled);
		});
	}

	[Theory]
	[InlineData("no source")]
	[InlineData("a source that cannot be applied")]
	public async Task RemovingTheMediaSwitchesTheSystemMediaControlsOff(string replacement)
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync(view => view.MetadataTitle = title);
		await UpdateMetadataAsync(fixture);
		var controls = fixture.Player!.SystemMediaTransportControls;
		Assert.True(controls.IsEnabled);

		switch (replacement)
		{
			case "no source":
				await SetSourceAsync(fixture.View, null, fixture.Manager);
				break;
			case "a source that cannot be applied":
				var missing = Path.Combine(Path.GetDirectoryName(WinMediaAssets.VideoPath)!, "missing.mp4");
				await SetSourceAsync(fixture.View, MediaSource.FromFile(missing), fixture.Manager);
				Assert.Equal(MediaElementState.Failed, fixture.View.CurrentState);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(replacement), replacement, null);
		}

		Assert.False(controls.IsEnabled);
	}

	// The hardware media keys (and the system media overlay) raise SystemMediaTransportControls.ButtonPressed on a background thread. The app cannot
	// raise it itself, but the system media sessions can: asking this app's own session to pause, play or skip is what a key press does. The
	// session is found by a title that the test publishes itself, so no other app is touched; the tests skip, visibly, on a machine that shows
	// no session for the app.
	[Fact]
	public async Task SystemPlayAndPauseCommandsRaiseThePlayAndPauseRequestsOnTheUiThread()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var token = $"test-{Guid.NewGuid():N}";
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = token;
			view.MetadataArtist = token;
		});
		var session = await PublishSystemMediaSessionAsync(fixture, token);
		var uiThread = await InvokeOnMainThreadAsync(() => Environment.CurrentManagedThreadId);
		var played = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		var paused = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.PlayRequested += (_, _) => played.TrySetResult(Environment.CurrentManagedThreadId);
		fixture.View.PauseRequested += (_, _) => paused.TrySetResult(Environment.CurrentManagedThreadId);

		Assert.True(await WinMediaMediaSessions.Bounded(session.TryPauseAsync()), "The system refused the pause command.");
		Assert.Equal(uiThread, await paused.Task.WaitAsync(TimeSpan.FromSeconds(15)));
		Assert.False(played.Task.IsCompleted);

		// What an app does when it paused: tell the system, so that Play is a meaningful request.
		fixture.Player!.SystemMediaTransportControls.PlaybackStatus = MediaPlaybackStatus.Paused;
		Assert.True(await WinMediaMediaSessions.Bounded(session.TryPlayAsync()), "The system refused the play command.");
		Assert.Equal(uiThread, await played.Task.WaitAsync(TimeSpan.FromSeconds(15)));
	}

	[Fact]
	public async Task SystemPlayAndPauseCommandsRunInlineWhenNoDispatchIsRequired()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var token = $"test-{Guid.NewGuid():N}";

		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = token;
			view.MetadataArtist = token;
		}, dispatchRequired: false);
		var session = await PublishSystemMediaSessionAsync(fixture, token);
		var uiThread = await InvokeOnMainThreadAsync(() => Environment.CurrentManagedThreadId);
		var played = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		var paused = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.PlayRequested += (_, _) => played.TrySetResult(Environment.CurrentManagedThreadId);
		fixture.View.PauseRequested += (_, _) => paused.TrySetResult(Environment.CurrentManagedThreadId);

		Assert.True(await WinMediaMediaSessions.Bounded(session.TryPauseAsync()), "The system refused the pause command.");
		Assert.NotEqual(uiThread, await paused.Task.WaitAsync(TimeSpan.FromSeconds(15)));
		fixture.Player!.SystemMediaTransportControls.PlaybackStatus = MediaPlaybackStatus.Paused;
		Assert.True(await WinMediaMediaSessions.Bounded(session.TryPlayAsync()), "The system refused the play command.");
		Assert.NotEqual(uiThread, await played.Task.WaitAsync(TimeSpan.FromSeconds(15)));
		Assert.Equal(0, fixture.Dispatcher!.DispatchCount);
	}

	[Fact]
	public async Task SystemNextCommandRaisesNeitherPlayNorPauseRequest()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var token = $"test-{Guid.NewGuid():N}";
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = token;
			view.MetadataArtist = token;
		});
		var session = await PublishSystemMediaSessionAsync(fixture, token);
		var playRequests = 0;
		var pauseRequests = 0;
		var played = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.PlayRequested += (_, _) =>
		{
			Interlocked.Increment(ref playRequests);
			played.TrySetResult();
		};
		fixture.View.PauseRequested += (_, _) => Interlocked.Increment(ref pauseRequests);

		// The play command that follows is the fence: ButtonPressed events are raised in order, so once the play request arrived, a request caused by
		// Next would have arrived before it.
		Assert.True(await WinMediaMediaSessions.Bounded(session.TrySkipNextAsync()), "The system refused the next-track command.");
		fixture.Player!.SystemMediaTransportControls.PlaybackStatus = MediaPlaybackStatus.Paused;
		Assert.True(await WinMediaMediaSessions.Bounded(session.TryPlayAsync()), "The system refused the play command.");
		await played.Task.WaitAsync(TimeSpan.FromSeconds(15));
		await FlushDispatcherAsync();

		Assert.Equal(1, playRequests);
		Assert.Equal(0, pauseRequests);
	}

	// PublishSystemMediaSessionAsync publishes the session again while it waits (CTM#3519): a title that the toolkit did not publish must still fail it.
	[Fact]
	public async Task PublishingTheSystemMediaSessionFailsForATitleThatTheToolkitDidNotPublish()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireMediaSessionAsync();
		var published = $"test-{Guid.NewGuid():N}";
		var unpublished = $"test-{Guid.NewGuid():N}";
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = published;
			view.MetadataArtist = published;
		});

		var failure = await Assert.ThrowsAsync<Xunit.Sdk.TrueException>(() => PublishSystemMediaSessionAsync(fixture, unpublished, timeoutMilliseconds: 6000));

		Assert.StartsWith($"No system media session showed the title {unpublished} within 6000 ms", failure.Message, StringComparison.Ordinal);
		Assert.Contains($"title: \"{published}\"", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Category(TestCategory.RequiresUserInteraction)]
	public async Task PressingThePauseMediaKeyPausesTheMediaElement()
	{
		var (view, player) = await StartPlaybackForButtonTestAsync();
		await PlayAndPublishAsync(view, player);
		var pauseRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		view.PauseRequested += (_, _) => pauseRequested.TrySetResult();
		TestRunnerLogger?.LogWarning("MANUAL STEP: press the Pause (or Play/Pause) media key or use the system media overlay within 60 seconds.");

		await pauseRequested.Task.WaitAsync(TimeSpan.FromSeconds(60));

		await WaitUntilAsync(() => view.CurrentState is MediaElementState.Paused, "ButtonPressed(Pause) requested a pause, but the MediaElement did not pause.");
	}

	[Fact]
	[Category(TestCategory.RequiresUserInteraction)]
	public async Task PressingThePlayMediaKeyPlaysTheMediaElement()
	{
		var (view, player) = await StartPlaybackForButtonTestAsync();
		await PlayAndPublishAsync(view, player);
		await InvokeOnMainThreadAsync(() =>
		{
			view.Pause();
			player.SystemMediaTransportControls.PlaybackStatus = MediaPlaybackStatus.Paused;
		});
		await WaitUntilAsync(() => player.PlaybackSession.PlaybackState is MediaPlaybackState.Paused, "The media never paused.");
		var playRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		view.PlayRequested += (_, _) => playRequested.TrySetResult();
		TestRunnerLogger?.LogWarning("MANUAL STEP: press the Play (or Play/Pause) media key or use the system media overlay within 60 seconds.");

		await playRequested.Task.WaitAsync(TimeSpan.FromSeconds(60));

		await WaitUntilAsync(() => view.CurrentState is MediaElementState.Playing, "ButtonPressed(Play) requested playback, but the MediaElement did not play.");
	}

	[Fact]
	[Category(TestCategory.RequiresUserInteraction)]
	public async Task PressingAnyOtherMediaKeyLeavesThePlaybackAlone()
	{
		var (view, player) = await StartPlaybackForButtonTestAsync();
		await PlayAndPublishAsync(view, player);
		var requests = 0;
		view.PlayRequested += (_, _) => Interlocked.Increment(ref requests);
		view.PauseRequested += (_, _) => Interlocked.Increment(ref requests);

		// Registered after the toolkit's handler (the Metadata helper subscribed when the media opened): when it runs, the toolkit's ran.
		var buttonPressed = new TaskCompletionSource<SystemMediaTransportControlsButton>(TaskCreationOptions.RunContinuationsAsynchronously);
		player.SystemMediaTransportControls.ButtonPressed += (_, args) => buttonPressed.TrySetResult(args.Button);
		TestRunnerLogger?.LogWarning("MANUAL STEP: press the Next track or Stop media key within 60 seconds (not Play, Pause or Play/Pause).");

		var button = await buttonPressed.Task.WaitAsync(TimeSpan.FromSeconds(60));
		await FlushDispatcherAsync();

		Assert.True(button is not (SystemMediaTransportControlsButton.Play or SystemMediaTransportControlsButton.Pause), $"A {button} press arrived; press another key.");
		Assert.Equal(0, requests);
		Assert.Equal(MediaElementState.Playing, view.CurrentState);
	}

	static Task UpdateMetadataAsync(WinMediaManagerFixture fixture) =>
		InvokeOnMainThreadAsync(async () => await WinMediaReflection.UpdateMetadataOfTheOpenedSource(fixture.Manager));

	static Metadata CreateMetadata(WinMediaManagerFixture fixture) =>
		new(fixture.Player!.SystemMediaTransportControls, fixture.View, TestDispatcher.Current);

	static void PublishMetadata(WinMediaManagerFixture fixture) =>
		CreateMetadata(fixture).SetMetadata(fixture.View, MetadataArtworkResolver.Resolve(fixture.View).Source, loadedThumbnail: null);

	static Uri ArtworkUri(WinMediaHttpServer server) => server.UriFor(WinMediaAssets.ArtworkServerPath);

	static async Task AssertThumbnailIsTheArtworkAsync(WinMediaManagerFixture fixture, WinMediaHttpServer server)
	{
		await AssertThumbnailIsAsync(fixture, WinMediaAssets.ReadArtworkBytes());
		Assert.Contains(server.Requests, request => request.Method is "GET" && request.Path == "/" + WinMediaAssets.ArtworkServerPath);
	}

	static Task AssertThumbnailIsAsync(WinMediaManagerFixture fixture, byte[] expectedBytes) => AssertThumbnailIsAsync(fixture.Player!, expectedBytes);

	static async Task AssertThumbnailIsAsync(MediaPlayer player, byte[] expectedBytes)
	{
		byte[] bytes;
		try
		{
			bytes = await WinMediaAssets.ReadThumbnailAsync(() => ReadThumbnailOnceAsync(player));
		}
		catch (Exception ex) when (WinMediaAssets.IsOutOfProcessServerGone(ex))
		{
			// That process can stay gone for the rest of the app run (CI runs 38089989724 and 38096555799): what fails is the machine's media
			// overlay, not the thumbnail the toolkit published. A FileNotFoundException that persists still fails, as it would for a wrong address.
			throw new SkipException($"The system process that serves this machine's media overlay thumbnails went away (HRESULT 0x{ex.HResult:X8}), so the thumbnail the toolkit published cannot be read back.");
		}

		AotSafeAssert.SequenceEqual(expectedBytes, bytes);

		static async Task<byte[]> ReadThumbnailOnceAsync(MediaPlayer player)
		{
			var thumbnail = await InvokeOnMainThreadAsync(() => player.SystemMediaTransportControls.DisplayUpdater.Thumbnail);
			Assert.NotNull(thumbnail);
			return await WinMediaAssets.ReadThumbnailOnceAsync(thumbnail);
		}
	}

	static UriMediaSource CreateArtworkWithHeaders(Uri artworkUri)
	{
		var artworkSource = (UriMediaSource)MediaSource.FromUri(artworkUri);
		artworkSource.HttpHeaders[artworkTokenHeader] = "7";
		return artworkSource;
	}

	static byte[] ReadReplacementArtworkBytes() => [.. WinMediaAssets.ReadArtworkBytes(), 0];

	// Only the toolkit's own download sends the header: the system reads the artwork of a URI without headers itself, and is not held
	static WinMediaHttpServer StartServerThatHoldsDownloadsWithHeaders(Task releaseTask)
	{
		var artwork = WinMediaAssets.ReadArtworkBytes();
		var replacementArtwork = ReadReplacementArtworkBytes();
		return new WinMediaHttpServer
		{
			Handler = request => new WinMediaResponse
			{
				Headers = [("Content-Type", "image/png")],
				Body = request.Path == "/" + replacementArtworkServerPath ? replacementArtwork : artwork,
				ReleaseTask = request.Header(artworkTokenHeader) is null ? null : releaseTask,
			},
		}.Start();
	}

	static Task WaitForDownloadAsync(WinMediaHttpServer server) => WaitUntilAsync(() => server.Requests.Count > 0, "The artwork was never requested.");

	static Task ChangeArtworkAsync(WinMediaManagerFixture fixture, MediaSource? artworkSource) =>
		InvokeOnMainThreadAsync(async () =>
		{
			fixture.View.MetadataArtworkSource = artworkSource;
			await fixture.Manager.UpdateMetadataArtwork();
		});

	static (LogLevel Level, string Message, Exception? Exception)[] GetArtworkWarnings(WinMediaLoggerFactory loggerFactory) =>
		[.. loggerFactory.Entries.Where(entry => entry.Level is LogLevel.Warning && entry.Message.Contains("artwork", StringComparison.OrdinalIgnoreCase))];

	static Task AssertPosterIsTheDecodedArtworkAsync(WinMediaManagerFixture fixture) =>
		WaitUntilOnUiAsync(() => fixture.Element!.PosterSource is BitmapImage { PixelWidth: 16, PixelHeight: 16 }, "The poster never showed the 16 by 16 artwork.");

	static async Task AssertNoArtworkAsync(WinMediaManagerFixture fixture)
	{
		await InvokeOnMainThreadAsync(() =>
		{
			Assert.Null(fixture.Player!.SystemMediaTransportControls.DisplayUpdater.Thumbnail);
			Assert.Null(fixture.Element!.PosterSource);
		});
	}

	static bool IsPlayingAt(GlobalSystemMediaTransportControlsSessionPlaybackInfo info, double speed) =>
		info.PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing && info.PlaybackRate is double rate && Math.Abs(rate - speed) < 0.001;

	// A failure reports what the session showed, also through the session found again, and what the player told its system media transport controls.
	static async Task WaitForSystemMediaSessionAsync(SystemMediaSessionPlayback playback, Func<GlobalSystemMediaTransportControlsSessionPlaybackInfo, bool> condition, string message)
	{
		var deadline = DateTime.UtcNow.AddSeconds(15);
		GlobalSystemMediaTransportControlsSessionPlaybackInfo info;
		while (!condition(info = playback.Session.GetPlaybackInfo()))
		{
			if (DateTime.UtcNow > deadline)
			{
				var foundAgain = (await WinMediaMediaSessions.FindAsync(playback.Token))?.GetPlaybackInfo();
				var player = await InvokeOnMainThreadAsync(() =>
				{
					var controls = playback.Player.SystemMediaTransportControls;
					return $"{playback.View.CurrentState}, its player {playback.Player.PlaybackSession.PlaybackState} at a rate of {playback.Player.PlaybackSession.PlaybackRate}, "
						+ $"its system media transport controls {controls.PlaybackStatus} at a rate of {controls.PlaybackRate} (enabled: {controls.IsEnabled}, command manager enabled: {playback.Player.CommandManager.IsEnabled})";
				});
				Assert.Fail($"{message} The session showed {Describe(info)}, and {(foundAgain is null ? "was not found again" : $"{Describe(foundAgain)} when found again")}. The MediaElement was {player}.");
			}

			await Task.Delay(100);
		}

		static string Describe(GlobalSystemMediaTransportControlsSessionPlaybackInfo info) => $"{info.PlaybackStatus} at a rate of {info.PlaybackRate?.ToString() ?? "none"}";
	}

	static async Task PlayAndPublishAsync(MediaElement view, MediaPlayer player)
	{
		await InvokeOnMainThreadAsync(() =>
		{
			view.Play();
			player.SystemMediaTransportControls.PlaybackStatus = MediaPlaybackStatus.Playing;
		});
		await WaitUntilAsync(() => player.PlaybackSession.PlaybackState is MediaPlaybackState.Playing, "The media never started playing.");
	}

	// The artwork file lives in the cache folder, as a file the user picked would: not in the app package, where the resource source reads.
	string CopyArtworkToCacheFolder(string fileName = "artwork.png")
	{
		var folder = Directory.CreateDirectory(Path.Combine(FileSystem.CacheDirectory, $"artwork_{Guid.NewGuid():N}")).FullName;
		RegisterCleanup(() => Directory.Delete(folder, recursive: true));
		var path = Path.Combine(folder, fileName);
		File.WriteAllBytes(path, WinMediaAssets.ReadArtworkBytes());
		return path;
	}

	// A MediaElement with metadata that plays in the configuration the toolkit leaves its player in, as in OpenedMediaWithMetadataAppearsAsASystemMediaSession.
	async Task<SystemMediaSessionPlayback> PlayInASystemMediaSessionAsync(double speed)
	{
		await RequireDecoderAsync();
		await RequireMediaSessionAsync();
		var token = $"test-{Guid.NewGuid():N}";
		var view = NewMediaElement(view =>
		{
			view.ShouldLoopPlayback = true;
			view.MetadataTitle = token;
			view.MetadataArtist = token;
		});
		var handler = await ConnectAsync(view);
		await OpenAsync(view, MediaSource.FromFile(WinMediaAssets.VideoPath));

		await InvokeOnMainThreadAsync(() =>
		{
			view.Speed = speed;
			view.Play();
		});

		var session = await WinMediaMediaSessions.FindAsync(token, timeoutMilliseconds: 10000);
		var sessions = session is null ? await WinMediaMediaSessions.DescribeSessionsAsync() : null;
		Assert.True(session is not null, $"This machine shows the system media session of a plain MediaPlayer, but none for the playing MediaElement whose metadata the toolkit published. A new session manager lists: {sessions}.");
		return new(view, await GetPlayerAsync(handler), session, token);
	}

	// The same handlers with the real keys: nothing in the app can press them, so the tests below wait for a person. They run only when the app
	// is started without arguments (visual runner). The player's command manager is switched off: otherwise it would act on the keys itself and
	// the tests would pass without the toolkit's handler.
	async Task<(MediaElement View, MediaPlayer Player)> StartPlaybackForButtonTestAsync()
	{
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		var view = NewMediaElement(view =>
		{
			view.ShouldLoopPlayback = true;
			view.MetadataTitle = title;
			view.MetadataArtist = artist;
		});
		var handler = await ConnectAsync(view);
		await OpenAsync(view, MediaSource.FromFile(WinMediaAssets.VideoPath));
		var player = await GetPlayerAsync(handler);
		await InvokeOnMainThreadAsync(() =>
		{
			player.CommandManager.IsEnabled = false;
			var controls = player.SystemMediaTransportControls;
			controls.IsEnabled = true;
			controls.IsPlayEnabled = true;
			controls.IsPauseEnabled = true;
			controls.IsNextEnabled = true;
			controls.IsStopEnabled = true;
		});
		return (view, player);
	}

	sealed record SystemMediaSessionPlayback(MediaElement View, MediaPlayer Player, GlobalSystemMediaTransportControlsSession Session, string Token);
}