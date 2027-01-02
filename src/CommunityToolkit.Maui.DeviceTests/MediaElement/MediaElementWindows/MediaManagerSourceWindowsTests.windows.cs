using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Media.Playback;
using Windows.Storage;
using AppBarButton = Microsoft.UI.Xaml.Controls.AppBarButton;
using DependencyObject = Microsoft.UI.Xaml.DependencyObject;
using FrameworkElementAutomationPeer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer;
using IInvokeProvider = Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider;
using MenuFlyoutItem = Microsoft.UI.Xaml.Controls.MenuFlyoutItem;
using PatternInterface = Microsoft.UI.Xaml.Automation.Peers.PatternInterface;
using TextBlock = Microsoft.UI.Xaml.Controls.TextBlock;
using VisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;
using WinMediaSource = Windows.Media.Core.MediaSource;

namespace CommunityToolkit.Maui.DeviceTests;

public sealed class WinMediaUnknownMediaSource : MediaSource;

[Category(TestCategory.MediaManagerSourceWindows)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerSourceWindowsTests : WinMediaTestBase
{
	// The shared [InlineData] takes non-null objects, so a null path is spelled with this marker.
	const string nullPath = "<null>";

	[Fact]
	public async Task UpdatingAMediaElementWithoutASourceNeverAssignsThePlayerSource()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync();
		var sourceChanges = 0;
		await InvokeOnMainThreadAsync(() => fixture.Player!.SourceChanged += (_, _) => Interlocked.Increment(ref sourceChanges));

		await UpdateSourceAsync(fixture);
		await Task.Delay(500);

		Assert.Equal(0, Volatile.Read(ref sourceChanges));
	}

	[Fact]
	public async Task UriSourceWithoutHeadersHandsTheAbsoluteUriToThePlayer()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await using var server = new WinMediaHttpServer().Start();
		var fixture = await CreateManagerAsync(view => view.Source = new UriMediaSource { Uri = server.UriFor("clip.mp4?token=abc") });

		await UpdateSourceAsync(fixture);

		await WaitUntilAsync(() => server.Requests.Any(request => request.Path == "/clip.mp4?token=abc"), "The native player never requested the URI of the source.");
		Assert.Null(WinMediaReflection.GetField<object?>(fixture.Manager, "headerHttpClient"));
		Assert.Null(WinMediaReflection.GetField<object?>(fixture.Manager, "adaptiveMediaSource"));
	}

	[Fact]
	public async Task UriSourceWithoutHeadersOpensAFileUri()
	{
		SetupWindowsBuilder();
		await RequireVideoRenderingAsync();

		var fixture = await CreateManagerAsync();

		await OpenAsync(fixture.View, new UriMediaSource { Uri = WinMediaAssets.VideoUri }, fixture.Manager);

		await WaitUntilAsync(() => fixture.View.MediaWidth == WinMediaAssets.VideoWidth, "The opened URI never reported its natural width.");
	}

	[Fact]
	public async Task UriSourceWithoutUriSetsNoNativeSource()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateManagerAsync(view => view.Source = new UriMediaSource());

		await UpdateSourceAsync(fixture);

		Assert.Null(fixture.Player!.Source);
	}

	[Fact]
	public async Task FileSourceOpensTheFile()
	{
		SetupWindowsBuilder();
		await RequireVideoRenderingAsync();

		var fixture = await CreateManagerAsync();

		await OpenAsync(fixture.View, MediaSource.FromFile(WinMediaAssets.VideoPath), fixture.Manager);

		await WaitUntilAsync(() => fixture.View.MediaWidth == WinMediaAssets.VideoWidth, "The opened file never reported its natural width.");
		Assert.True(fixture.Player!.PlaybackSession.NaturalDuration > TimeSpan.Zero);
	}

	[Theory]
	[InlineData(nullPath)]
	[InlineData("")]
	[InlineData("   ")]
	public async Task FileSourceWithBlankPathSetsNoNativeSource(string path)
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateManagerAsync(view => view.Source = new FileMediaSource { Path = ToPath(path) });

		await UpdateSourceAsync(fixture);

		Assert.Null(fixture.Player!.Source);
	}

	[Fact]
	public async Task FileSourceWithMissingFileRaisesMediaFailedWithTheMessageOfTheFileNotFoundException()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var missing = Path.Combine(Path.GetDirectoryName(WinMediaAssets.VideoPath)!, "missing.mp4");
		var expected = Assert.IsType<FileNotFoundException>(await Record.ExceptionAsync(() => StorageFile.GetFileFromPathAsync(missing).AsTask()), exactMatch: false);
		var fixture = await CreateManagerAsync(view => view.Source = new FileMediaSource { Path = missing });
		var failures = RecordFailures(fixture.View);

		await UpdateSourceAsync(fixture);

		Assert.Equal(expected.Message, Assert.Single(failures).ErrorMessage);
		Assert.Equal(MediaElementState.Failed, fixture.View.CurrentState);
		Assert.Null(fixture.Player!.Source);
	}

	[Theory]
	[InlineData("a missing file")]
	[InlineData("a kind of source the platform does not know")]
	public async Task SourceThatCannotBeAppliedRaisesMediaFailedAndTakesThePlayingMediaOutOfThePlayer(string source)
	{
		SetupWindowsBuilder();

		var fixture = await OpenAndPlayStreamAsync();
		var failures = RecordFailures(fixture.View);

		await SetSourceAsync(fixture.View, source switch
		{
			"a missing file" => MediaSource.FromFile(Path.Combine(Path.GetDirectoryName(WinMediaAssets.VideoPath)!, "missing.mp4")),
			"a kind of source the platform does not know" => new WinMediaUnknownMediaSource(),
			_ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
		}, fixture.Manager);

		Assert.Single(failures);
		Assert.Equal(MediaElementState.Failed, fixture.View.CurrentState);
		await InvokeOnMainThreadAsync(() => Assert.Null(fixture.Element!.Source));
		Assert.Null(fixture.Player!.Source);
		Assert.Equal(0, fixture.View.MediaWidth);
		Assert.Equal(0, fixture.View.MediaHeight);
		await WaitUntilAsync(() => fixture.Player.PlaybackSession.PlaybackState is not MediaPlaybackState.Playing && fixture.Player.PlaybackSession.NaturalDuration == TimeSpan.Zero,
			"The previous media is still in the player after MediaFailed.");
	}

	// The player reports the closing of the media that a failed source update took out of it on its own thread, so these states can arrive after the
	// source mapping reported Failed. The manager's handler gets the real session of a player without media.
	[Fact]
	public async Task NativeStatesAfterAFailedSourceUpdateDoNotOverwriteFailedUntilTheNextSourceUpdate()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDecoderAsync();
		var (plain, failure) = await WinMediaPlainPlayer.OpenAsync(WinMediaAssets.VideoUri, TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await using var plainPlayer = plain;
		Assert.True(failure is null, $"A plain MediaPlayer did not open the clip: {failure}");
		await WaitUntilAsync(() => plainPlayer.Player.PlaybackSession.PlaybackState is MediaPlaybackState.Paused, "The plain player did not come to rest in Paused.");

		var missing = Path.Combine(Path.GetDirectoryName(WinMediaAssets.VideoPath)!, "missing.mp4");
		var fixture = await CreateManagerAsync(view => view.Source = new FileMediaSource { Path = missing });

		// Act
		await UpdateSourceAsync(fixture);

		// Assert
		Assert.Equal(MediaElementState.Failed, fixture.View.CurrentState);

		await InvokeOnMainThreadAsync(async () =>
		{
			var session = fixture.Player!.PlaybackSession;
			Assert.Equal(MediaPlaybackState.None, session.PlaybackState);

			// Act
			WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackStateChanged", session, null);

			// Assert
			Assert.Equal(MediaElementState.Failed, fixture.View.CurrentState);

			// Act
			// A closing player can also report Paused, which only the manager's own failure state keeps out
			WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackStateChanged", plainPlayer.Player.PlaybackSession, null);

			// Assert
			Assert.Equal(MediaElementState.Failed, fixture.View.CurrentState);

			// Arrange
			// A source without a path is enough to run the update, which gives the player no media (it reports None itself).
			fixture.View.Source = new FileMediaSource { Path = string.Empty };
			await fixture.Manager.UpdateSource();

			// Another state first, so that only the handler can bring back None, the native state.
			((IMediaElement)fixture.View).CurrentStateChanged(MediaElementState.Opening);

			// Act
			WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackStateChanged", session, null);

			// Assert
			Assert.Equal(MediaElementState.None, fixture.View.CurrentState);
		});
	}

	[Fact]
	public async Task ResourceSourceHandsThePlayerAFileInThePackageFolder()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync(view => view.Source = new ResourceMediaSource { Path = "mediaplayer/missing_resource.mp4" });
		var failed = new TaskCompletionSource<MediaFailedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaFailed += (_, e) => failed.TrySetResult(e);

		await UpdateSourceAsync(fixture);

		// The resource does not exist, so the platform's attempt to open the path it was given ends in MediaFailed: the player got a source.
		var failure = await failed.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		Assert.False(string.IsNullOrWhiteSpace(failure.ErrorMessage));
	}

	[Theory]
	[InlineData("mediaplayer/video.mp4")]
	[InlineData("mediaplayer\\video.mp4")]
	[InlineData("mediaplayer/sub\\video.mp4")]
	public void PackagePathResolutionCombinesTheNormalisedPathWithThePackageFolder(string path)
	{
		SetupWindowsBuilder();

		var resolved = (string)WinMediaReflection.InvokeStatic(typeof(CommunityToolkit.Maui.Core.Views.MediaManager), "GetFullAppPackageFilePath", path)!;

		Assert.Equal(Path.Combine([WinMediaPackaging.ExpectedPackageFilePath, .. path.Split('/', '\\')]), resolved, ignoreCase: true);
	}

	[Theory]
	[InlineData(nullPath)]
	[InlineData("")]
	[InlineData("   ")]
	public async Task ResourceSourceWithBlankPathLogsAndSetsNoNativeSource(string path)
	{
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireMediaPlayerAsync();

		var fixture = await CreateManagerAsync(view => view.Source = new ResourceMediaSource { Path = ToPath(path) });

		await UpdateSourceAsync(fixture);

		Assert.Null(fixture.Player!.Source);
		Assert.Contains(loggerFactory.Entries, entry => entry.Level is LogLevel.Information && entry.Message == "ResourceMediaSource Path is null or empty");
	}

	[Fact]
	public void PackagePathResolutionRejectsANullFileName()
	{
		SetupWindowsBuilder();

		// Private static helper (ResourceMediaSource never passes null: the blank check comes first), reached by reflection.
		var exception = Assert.Throws<ArgumentNullException>(() =>
			WinMediaReflection.InvokeStatic(typeof(CommunityToolkit.Maui.Core.Views.MediaManager), "GetFullAppPackageFilePath", new object?[] { null }));

		Assert.Equal("filename", exception.ParamName);
	}

	[Theory]
	[InlineData("mediaplayer/video.mp4")]
	[InlineData("mediaplayer\\video.mp4")]
	public async Task ResourceSourceOpensThePackagedAsset(string path)
	{
		SetupWindowsBuilder();
		await RequireDecoderAsync();

		var fixture = await CreateManagerAsync();

		await OpenAsync(fixture.View, MediaSource.FromResource(path), fixture.Manager);

		await WaitUntilAsync(() => fixture.View.Duration > TimeSpan.Zero, "The opened resource never reported its duration.");
		Assert.True(fixture.Player!.PlaybackSession.NaturalDuration > TimeSpan.Zero);
	}

	[Fact]
	public async Task CaptionTrackPickedInTheCaptionsMenuShowsItsText()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireVideoRenderingAsync();
		await RequireHlsAsync();
		await using var server = WinMediaHls.StartServer(WinMediaHls.VodPlaylist, ServeCaptions);
		var fixture = await CreateManagerAsync(view => view.ShouldLoopPlayback = true);
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Element!.Width = 640;
			fixture.Element.Height = 360;
			fixture.Element.AreTransportControlsEnabled = true;
			fixture.Manager.UpdateShouldLoopPlayback();
		});

		await HostAsync(fixture.Element!, async _ =>
		{
			await OpenAsync(fixture.View, MediaSource.FromUri(server.UriFor("hls/master.m3u8")), fixture.Manager);
			fixture.Manager.Play();
			await WaitUntilOnUiAsync(() => FindCaptionsButton()?.Visibility is Microsoft.UI.Xaml.Visibility.Visible, "The captions button never appeared.");

			// Act
			Invoke(Assert.IsType<AppBarButton>(FindCaptionsButton()));
			await WaitUntilOnUiAsync(() => FindMenuItem("French") is not null, "The captions menu never listed the French track.");
			Invoke(Assert.IsType<MenuFlyoutItem>(FindMenuItem("French")));

			// Assert
			await WaitUntilOnUiAsync(
				() => Descendants(fixture.Element!).OfType<TextBlock>().Any(text => text.Text.Contains("Bonjour", StringComparison.Ordinal)),
				"The text of the chosen caption track never appeared.");
		});

		AppBarButton? FindCaptionsButton() => Descendants(fixture.Element!).OfType<AppBarButton>().FirstOrDefault(button => button.Name == "CCSelectionButton");

		MenuFlyoutItem? FindMenuItem(string text) => VisualTreeHelper.GetOpenPopupsForXamlRoot(fixture.Element!.XamlRoot)
			.SelectMany(popup => Descendants(popup.Child))
			.OfType<MenuFlyoutItem>()
			.FirstOrDefault(item => item.Text == text);
	}

	// The transport controls show the text of a caption track only for media that the player got through a Source (see the test above).
	[Theory]
	[InlineData("Uri")]
	[InlineData("File")]
	[InlineData("Resource")]
	public async Task SourceReachesThePlayerAsAMediaPlaybackItem(string kind)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		var fixture = await CreateManagerAsync();
		MediaSource source = kind switch
		{
			"Uri" => new UriMediaSource { Uri = WinMediaAssets.VideoUri },
			"File" => new FileMediaSource { Path = WinMediaAssets.VideoPath },
			"Resource" => new ResourceMediaSource { Path = "mediaplayer/video.mp4" },
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
		};

		// Act
		await OpenAsync(fixture.View, source, fixture.Manager);

		// Assert
		Assert.IsType<MediaPlaybackItem>(fixture.Player!.Source);
	}

	[Fact]
	public async Task StreamSourceOpensTheStream()
	{
		SetupWindowsBuilder();
		await RequireVideoRenderingAsync();

		var fixture = await CreateManagerAsync();
		using var stream = new MemoryStream(WinMediaAssets.ReadVideoBytes());

		await OpenAsync(fixture.View, MediaSource.FromStream(stream), fixture.Manager);

		var native = Assert.IsType<WinMediaSource>(fixture.Player!.Source);
		Assert.Null(native.Uri);
		await WaitUntilAsync(() => fixture.View.MediaHeight == WinMediaAssets.VideoHeight, "The opened stream never reported its natural height.");
	}

	[Fact]
	public async Task StreamSourceThatCannotSeekRaisesMediaFailedWithTheMessageOfTheNotSupportedException()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		// A network or pipe stream: AsRandomAccessStream cannot wrap a stream that cannot seek (CsWinRT WindowsRuntimeStreamExtensions).
		var expected = Assert.IsType<NotSupportedException>(Record.Exception(() => new WinMediaNonSeekableStream(WinMediaAssets.ReadVideoBytes()).AsRandomAccessStream()));
		var fixture = await CreateManagerAsync(view => view.Source = MediaSource.FromStream(new WinMediaNonSeekableStream(WinMediaAssets.ReadVideoBytes())));
		var failures = RecordFailures(fixture.View);

		await UpdateSourceAsync(fixture);

		Assert.Equal(expected.Message, Assert.Single(failures).ErrorMessage);
		Assert.Equal(MediaElementState.Failed, fixture.View.CurrentState);
		Assert.Null(fixture.Player!.Source);
	}

	[Fact]
	public async Task StreamSourceWithoutStreamSetsNoNativeSource()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateManagerAsync(view => view.Source = new StreamMediaSource());

		await UpdateSourceAsync(fixture);

		Assert.Null(fixture.Player!.Source);
	}

	[Fact]
	public async Task UnknownSourceTypeRaisesMediaFailedAndSetsNoNativeSource()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateManagerAsync(view => view.Source = new WinMediaUnknownMediaSource());
		var failures = RecordFailures(fixture.View);

		await UpdateSourceAsync(fixture);

		Assert.Equal($"{typeof(WinMediaUnknownMediaSource).FullName} is not yet supported for {nameof(MediaElement.Source)}", Assert.Single(failures).ErrorMessage);
		Assert.Equal(MediaElementState.Failed, fixture.View.CurrentState);
		Assert.Null(fixture.Player!.Source);
	}

	[Fact]
	public async Task EndOfTheMediaThatACancelledSourceUpdateLeavesInThePlayerIsReported()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		using var cancelledStream = new CancelledStream();
		var fixture = await CreateManagerAsync(view => view.Source = MediaSource.FromStream(cancelledStream));
		var endedCount = 0;
		fixture.View.MediaEnded += (_, _) => endedCount++;
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => UpdateSourceAsync(fixture));

		// Act
		await InvokeOnMainThreadAsync(() => WinMediaReflection.Invoke(fixture.Manager, "OnMediaElementMediaEnded", fixture.Player, null));

		// Assert
		Assert.Equal(1, endedCount);
	}

	// The exception is logged with the error, as the Android manager does, so that the stack trace of a missing file or a refused header is not lost.
	[Fact]
	public async Task SourceThatCannotBeAppliedIsLoggedAsAnErrorWithItsException()
	{
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireMediaPlayerAsync();

		var missing = Path.Combine(Path.GetDirectoryName(WinMediaAssets.VideoPath)!, "missing.mp4");
		var fixture = await CreateManagerAsync(view => view.Source = new FileMediaSource { Path = missing });
		var failures = RecordFailures(fixture.View);

		await UpdateSourceAsync(fixture);

		var failure = Assert.Single(failures);
		var entry = Assert.Single(loggerFactory.Entries, logged => logged.Level is LogLevel.Error);
		Assert.Equal(failure.ErrorMessage, entry.Message);
		Assert.IsType<FileNotFoundException>(entry.Exception, exactMatch: false);
	}

	[Theory]
	[InlineData("no source")]
	[InlineData("a source without data")]
	[InlineData("a source that cannot be applied")]
	public async Task SourceUpdateThatTakesTheMediaOutOfThePlayerReleasesTheDisplayRequest(string source)
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		await RequireDisplayRequestCountingAsync();

		var fixture = await CreateManagerAsync(view => view.ShouldKeepScreenOn = true);
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.Play();
			AssertDisplayRequest(fixture.Manager, active: true);
		});

		await SetSourceAsync(fixture.View, source switch
		{
			"no source" => null,
			"a source without data" => new FileMediaSource { Path = string.Empty },
			"a source that cannot be applied" => MediaSource.FromFile(Path.Combine(Path.GetDirectoryName(WinMediaAssets.VideoPath)!, "missing.mp4")),
			_ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
		}, fixture.Manager);

		await InvokeOnMainThreadAsync(() => AssertDisplayRequest(fixture.Manager, active: false));
	}

	[Theory]
	[InlineData("a Uri source without a Uri")]
	[InlineData("a File source with a blank path")]
	[InlineData("a Resource source with a blank path")]
	[InlineData("a Stream source without a stream")]
	public async Task SourceWithoutDataAfterAPlayingSourceEmptiesThePlayerAndReportsNone(string source)
	{
		SetupWindowsBuilder();

		var fixture = await OpenAndPlayStreamAsync();
		var failures = RecordFailures(fixture.View);

		await SetSourceAsync(fixture.View, SourceWithoutData(source), fixture.Manager);

		await InvokeOnMainThreadAsync(() => Assert.Null(fixture.Element!.Source));
		Assert.Null(fixture.Player!.Source);
		Assert.Equal(0, fixture.View.MediaWidth);
		Assert.Equal(0, fixture.View.MediaHeight);
		await WaitUntilAsync(() => fixture.Player.PlaybackSession.PlaybackState is not MediaPlaybackState.Playing && fixture.Player.PlaybackSession.NaturalDuration == TimeSpan.Zero,
			"The previous media is still in the player after a source without data.");

		// The player reports the closing of the media on its own thread, so the state is read once the media has left the player.
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.None, "The state did not become None.");
		Assert.Empty(failures);
	}

	// The update resets Duration after an await, where only the dispatcher would receive the exception of a handler, and that ends the app. The
	// Duration of the opened media shows that the set whose handler threw has ended: MAUI applies no later change of a property whose setting threw.
	[Fact]
	public async Task ExceptionOfAnAppEventHandlerDuringTheSourceUpdateIsReportedThroughMediaFailedAndTheSourceIsApplied()
	{
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);

		// The player opens the media after the update: a machine that cannot decode it would report a second MediaFailed.
		await RequireDecoderAsync();
		var fixture = await CreateManagerAsync(view => ((IMediaElement)view).Duration = TimeSpan.FromSeconds(5));
		var failures = RecordFailures(fixture.View);
		var appException = new InvalidOperationException("Thrown by an app handler.");
		var hasThrown = false;
		fixture.View.PropertyChanged += (_, e) =>
		{
			// Only for the reset of the update: the Duration of the opened media is set outside any source update.
			if (e.PropertyName == nameof(MediaElement.Duration) && !hasThrown)
			{
				hasThrown = true;
				throw appException;
			}
		};

		var thrown = await Record.ExceptionAsync(() => SetSourceAsync(fixture.View, MediaSource.FromFile(WinMediaAssets.VideoPath), fixture.Manager));

		Assert.Null(thrown);
		Assert.True(hasThrown);
		AssertReportsTheExceptionOfTheHandler(failures, loggerFactory, appException);
		Assert.NotEqual(MediaElementState.Failed, fixture.View.CurrentState);
		await WaitUntilAsync(() => fixture.View.Duration > TimeSpan.Zero, "The Duration of the opened media was never set.");
		Assert.Single(failures);
	}

	// MAUI raises PropertyChanging before it stores the value. The Duration of the opened media shows that the set whose handler threw has ended:
	// MAUI applies no later change of a property whose setting threw.
	[Fact]
	public async Task ExceptionOfAPropertyChangingHandlerDuringTheSourceUpdateIsReportedThroughMediaFailedAndTheSourceIsApplied()
	{
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);

		// The player opens the media after the update: a machine that cannot decode it would report a second MediaFailed.
		await RequireDecoderAsync();
		var fixture = await CreateManagerAsync(view => ((IMediaElement)view).Duration = TimeSpan.FromSeconds(5));
		var failures = RecordFailures(fixture.View);
		var handlerException = new InvalidOperationException("The PropertyChanging handler of the app failed.");
		var hasThrown = false;
		fixture.View.PropertyChanging += (_, e) =>
		{
			// Only for the reset of the update: the Duration of the opened media is set outside any source update.
			if (e.PropertyName == nameof(MediaElement.Duration) && !hasThrown)
			{
				hasThrown = true;
				throw handlerException;
			}
		};

		var thrown = await Record.ExceptionAsync(() => SetSourceAsync(fixture.View, MediaSource.FromFile(WinMediaAssets.VideoPath), fixture.Manager));

		Assert.Null(thrown);
		Assert.True(hasThrown);
		AssertReportsTheExceptionOfTheHandler(failures, loggerFactory, handlerException);
		Assert.NotEqual(MediaElementState.Failed, fixture.View.CurrentState);
		await WaitUntilAsync(() => fixture.View.Duration > TimeSpan.Zero, "The Duration of the opened media was never set.");
		Assert.Single(failures);
	}

	// A handler of the events that the update raises before it gives the player its source (here PropertyChanged of the Duration it resets) can set
	// another Source. That source's update replaces this one, which then gives the player nothing: the stream of the replaced source never reaches
	// MediaPlayerElement.Source, where the media of a stream source shows.
	[Fact]
	public async Task SourceSetByAHandlerOfTheResetsReplacesTheSourceOfTheUpdate()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		using var stream = new MemoryStream(WinMediaAssets.ReadVideoBytes());
		var fixture = await CreateManagerAsync(view =>
		{
			((IMediaElement)view).Duration = TimeSpan.FromSeconds(5);
			view.Source = MediaSource.FromStream(stream);
		});
		var opens = new WinMediaOpenWatcher(fixture.Player!);
		Task? newerUpdate = null;
		fixture.View.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(MediaElement.Duration) && newerUpdate is null)
			{
				fixture.View.Source = new UriMediaSource { Uri = new Uri("http://127.0.0.1:1/never.mp4") };
				newerUpdate = fixture.Manager.UpdateSource().AsTask();
			}
		};

		await UpdateSourceAsync(fixture);
		Assert.NotNull(newerUpdate);
		await newerUpdate.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));

		// The player tries to open the newer source (nothing listens on port 1); that open must end before the test does.
		await opens.UntilOpensEndedAsync(1, refusedConnectionTimeoutMilliseconds);
		await InvokeOnMainThreadAsync(() =>
		{
			var newerSource = Assert.IsType<MediaPlaybackItem>(fixture.Element!.Source);
			Assert.Equal(new Uri("http://127.0.0.1:1/never.mp4"), newerSource.Source.Uri);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task NewSourceResetsPositionDurationAndAutoPlay(bool shouldAutoPlay)
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateManagerAsync(view =>
		{
			view.ShouldAutoPlay = shouldAutoPlay;
			((IMediaElement)view).Duration = TimeSpan.FromSeconds(5);
			((IMediaElement)view).Position = TimeSpan.FromSeconds(3);
			view.Source = new FileMediaSource { Path = string.Empty };
		});
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Element!.Width = 160;
			fixture.Element.Height = 120;
		});

		// MediaPlayerElement passes AutoPlay on to its MediaPlayer only while it is in a live visual tree, so the element is on screen. The opposite
		// value is set first, through the element, so that each row needs the manager's update to reach the native player.
		await HostAsync(fixture.Element!, async _ =>
		{
			fixture.Element!.AutoPlay = !shouldAutoPlay;
			Assert.Equal(!shouldAutoPlay, fixture.Player!.AutoPlay);

			await fixture.Manager.UpdateSource();

			Assert.Equal(shouldAutoPlay, fixture.Player.AutoPlay);
		});

		Assert.Equal(TimeSpan.Zero, fixture.View.Duration);
		Assert.Equal(TimeSpan.Zero, fixture.View.Position);
	}

	[Fact]
	public async Task NullSourceClearsTheNativeSourceAndResetsSizeAndState()
	{
		SetupWindowsBuilder();
		await RequireVideoRenderingAsync();

		var fixture = await CreateManagerAsync();
		using var stream = new MemoryStream(WinMediaAssets.ReadVideoBytes());
		await OpenAsync(fixture.View, MediaSource.FromStream(stream), fixture.Manager);
		await WaitUntilAsync(() => fixture.View.MediaWidth == WinMediaAssets.VideoWidth && fixture.View.MediaHeight == WinMediaAssets.VideoHeight, "The natural size was never reported.");
		Assert.NotNull(fixture.Player!.Source);

		await SetSourceAsync(fixture.View, null, fixture.Manager);

		// A stream source is set through MediaPlayerElement.Source, so clearing it is a property change that the element forwards to its player.
		Assert.Null(fixture.Player.Source);
		await WaitUntilAsync(() => fixture.View.MediaWidth == 0 && fixture.View.MediaHeight == 0, "The size was not reset when the source was cleared.");
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.None, "The state did not become None when the source was cleared.");
	}

	[Fact]
	public async Task NullSourceReleasesTheMediaThatWasOpenedFromAFile()
	{
		SetupWindowsBuilder();
		await RequireDecoderAsync();

		var fixture = await CreateManagerAsync();
		await OpenAsync(fixture.View, MediaSource.FromFile(WinMediaAssets.VideoPath), fixture.Manager);
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.NaturalDuration > TimeSpan.Zero, "The opened file never reported its duration.");

		await SetSourceAsync(fixture.View, null, fixture.Manager);

		await AssertHelpers.Wait(() => fixture.Player!.PlaybackSession.NaturalDuration == TimeSpan.Zero, timeout: 5000, interval: 50);

		Assert.Equal(TimeSpan.Zero, fixture.Player!.PlaybackSession.NaturalDuration);
	}

	[Fact]
	public async Task EverySourceChangeResetsThePoster()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateManagerAsync(view => view.Source = new FileMediaSource { Path = string.Empty });
		BitmapImage? posterBefore = null;
		await InvokeOnMainThreadAsync(() =>
		{
			posterBefore = new BitmapImage(WinMediaAssets.ArtworkUri);
			fixture.Element!.PosterSource = posterBefore;
		});

		await UpdateSourceAsync(fixture);

		await InvokeOnMainThreadAsync(() =>
		{
			var poster = Assert.IsType<BitmapImage>(fixture.Element!.PosterSource);
			Assert.NotSame(posterBefore, poster);
			Assert.Null(poster.UriSource);
		});
	}

	static WinMediaResponse? ServeCaptions(WinMediaRequest request) => request.Path switch
	{
		"/hls/master.m3u8" => WinMediaResponse.Text(
			"#EXTM3U\n"
			+ "#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"subs\",NAME=\"English\",LANGUAGE=\"en\",AUTOSELECT=YES,DEFAULT=NO,URI=\"en.m3u8\"\n"
			+ "#EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID=\"subs\",NAME=\"French\",LANGUAGE=\"fr\",AUTOSELECT=YES,DEFAULT=NO,URI=\"fr.m3u8\"\n"
			+ "#EXT-X-STREAM-INF:BANDWIDTH=800000,SUBTITLES=\"subs\"\nplaylist.m3u8\n",
			"application/vnd.apple.mpegurl"),
		"/hls/en.m3u8" => CaptionPlaylist("en.vtt"),
		"/hls/fr.m3u8" => CaptionPlaylist("fr.vtt"),
		"/hls/en.vtt" => WinMediaResponse.Text("WEBVTT\n\n00:00:00.000 --> 00:00:02.000\nHello\n", "text/vtt"),
		"/hls/fr.vtt" => WinMediaResponse.Text("WEBVTT\n\n00:00:00.000 --> 00:00:02.000\nBonjour\n", "text/vtt"),
		_ => null,
	};

	static WinMediaResponse CaptionPlaylist(string segment) => WinMediaResponse.Text(
		$"#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:2\n#EXT-X-MEDIA-SEQUENCE:0\n#EXTINF:2.0,\n{segment}\n#EXT-X-ENDLIST\n",
		"application/vnd.apple.mpegurl");

	static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
	{
		for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
		{
			var child = VisualTreeHelper.GetChild(parent, index);
			yield return child;

			foreach (var descendant in Descendants(child))
			{
				yield return descendant;
			}
		}
	}

	// As a click does, without needing the pointer
	static void Invoke(Microsoft.UI.Xaml.UIElement element) =>
		((IInvokeProvider)FrameworkElementAutomationPeer.CreatePeerForElement(element).GetPattern(PatternInterface.Invoke)).Invoke();

	static string? ToPath(string marker) => marker == nullPath ? null : marker;

	static Task UpdateSourceAsync(WinMediaManagerFixture fixture) => InvokeOnMainThreadAsync(async () => await fixture.Manager.UpdateSource());

	static MediaSource SourceWithoutData(string source) => source switch
	{
		"a Uri source without a Uri" => new UriMediaSource(),
		"a File source with a blank path" => new FileMediaSource { Path = " " },
		"a Resource source with a blank path" => new ResourceMediaSource { Path = string.Empty },
		"a Stream source without a stream" => new StreamMediaSource(),
		_ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
	};

	async Task<WinMediaManagerFixture> OpenAndPlayStreamAsync()
	{
		await RequireVideoRenderingAsync();

		// Registered before the cleanup of the manager, so that the stream is disposed after the player that reads it was released (the cleanups
		// run last registered first).
		var stream = new MemoryStream(WinMediaAssets.ReadVideoBytes());
		RegisterCleanup(stream.Dispose);
		var fixture = await CreateManagerAsync(view => view.ShouldLoopPlayback = true);
		await InvokeOnMainThreadAsync(() => fixture.Manager.UpdateShouldLoopPlayback());
		await OpenAsync(fixture.View, MediaSource.FromStream(stream), fixture.Manager);
		await WaitUntilAsync(() => fixture.View.MediaWidth == WinMediaAssets.VideoWidth && fixture.View.MediaHeight == WinMediaAssets.VideoHeight, "The natural size was never reported.");
		await InvokeOnMainThreadAsync(() => Assert.NotNull(fixture.Element!.Source));

		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.PlaybackState is MediaPlaybackState.Playing, "The previous media never played.");
		return fixture;
	}

	// The manager asks a stream whether it can seek when it converts it, before it gives the player anything
	sealed class CancelledStream : MemoryStream
	{
		public override bool CanSeek => throw new OperationCanceledException();
	}
}