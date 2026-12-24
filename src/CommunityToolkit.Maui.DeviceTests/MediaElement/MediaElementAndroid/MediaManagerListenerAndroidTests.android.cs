using AndroidX.Media3.Common;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.DeviceTests;

// ExoPlayer would deliver the callbacks itself, asynchronously and only for real media, so most tests call the public listener methods
// directly on the handler's MediaManager. The quiet MediaElement (CreateQuietMediaElementAsync) has a Source, which the listener methods
// require, but it is a UriMediaSource without a Uri: nothing is loaded, so the player stays idle and sends no callbacks of its own. The
// tests put the MediaElement into a baseline state themselves: Opening, which no mapping produces, so that every assertion of a mapped
// state shows that the mapping ran. They do not rely on the state that the source mapping leaves behind for a source without data (see
// MediaManagerSourceAndroidTests.SourceWithoutDataReportsStateNone).
[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerListenerAndroidTests : MediaElementAndroidTestBase
{
	// ExoPlayer's Player.STATE_* values are 1 to 4; the manager's OnPlayerStateChanged switch reads them as Media3 states and keeps
	// android.media.session.PlaybackState arms for the other values.
	const int playerStateIdle = 1, playerStateBuffering = 2, playerStateReady = 3, playerStateEnded = 4;

	// Idle (1), buffering (2) and ended (4) have tests of their own below. ExoPlayer itself only sends 1 to 4: rows 0 and 5 to 12 (and -1)
	// reach the PlaybackState arms that only another caller of this public method can reach.
	[Theory]
	[InlineData(true, 3, MediaElementState.Playing)]       // PlaybackState.StatePlaying (Media3 STATE_READY)
	[InlineData(false, 3, MediaElementState.Paused)]
	[InlineData(true, 5, MediaElementState.Playing)]       // StateRewinding
	[InlineData(false, 5, MediaElementState.Paused)]
	[InlineData(true, 9, MediaElementState.Playing)]       // StateSkippingToPrevious
	[InlineData(false, 9, MediaElementState.Paused)]
	[InlineData(true, 10, MediaElementState.Playing)]      // StateSkippingToNext
	[InlineData(false, 10, MediaElementState.Paused)]
	[InlineData(true, 11, MediaElementState.Playing)]      // StateSkippingToQueueItem
	[InlineData(false, 11, MediaElementState.Paused)]
	[InlineData(true, 6, MediaElementState.Buffering)]     // StateBuffering
	[InlineData(false, 6, MediaElementState.Buffering)]
	[InlineData(true, 8, MediaElementState.Buffering)]     // StateConnecting
	[InlineData(false, 8, MediaElementState.Buffering)]
	[InlineData(true, 0, MediaElementState.None)]          // StateNone
	[InlineData(false, 0, MediaElementState.None)]
	[InlineData(true, 7, MediaElementState.Failed)]        // StateError
	[InlineData(false, 7, MediaElementState.Failed)]
	[InlineData(true, 12, MediaElementState.None)]         // anything else
	[InlineData(false, -1, MediaElementState.None)]
	public async Task PlayerStateChangeMapsToTheMediaElementState(bool playWhenReady, int playbackState, MediaElementState expected)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			SetCurrentState(mediaElement, MediaElementState.Opening);

			handler.Manager!.OnPlayerStateChanged(playWhenReady, playbackState);

			Assert.Equal(expected, mediaElement.CurrentState);
		});
	}

	// The rows start from Playing and Paused, not from Opening: ExoPlayer also reports idle while a source opens, and that must not become
	// Stopped (see OpeningASourceRaisesNoSpuriousStoppedOrPausedState).
	[Theory]
	[InlineData(true, MediaElementState.Playing)]
	[InlineData(false, MediaElementState.Paused)]
	public async Task PlayerThatGoesIdleAfterPlaybackStopsTheMediaElement(bool playWhenReady, MediaElementState stateBefore)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			SetCurrentState(mediaElement, stateBefore);

			handler.Manager!.OnPlayerStateChanged(playWhenReady, playerStateIdle);

			Assert.Equal(MediaElementState.Stopped, mediaElement.CurrentState);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PlayerThatIsIdleWhileTheSourceOpensKeepsOpening(bool playWhenReady)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			SetCurrentState(mediaElement, MediaElementState.Opening);

			handler.Manager!.OnPlayerStateChanged(playWhenReady, playerStateIdle);

			Assert.Equal(MediaElementState.Opening, mediaElement.CurrentState);
		});
	}

	// ExoPlayer calls OnPlayerStateChanged with Media3's Player.STATE_* values, not with android.media.session.PlaybackState values
	// (where 2 is paused and 4 is fast-forwarding).
	[Theory]
	[InlineData(true, playerStateBuffering, MediaElementState.Buffering)]
	[InlineData(false, playerStateBuffering, MediaElementState.Buffering)]
	[InlineData(true, playerStateEnded, MediaElementState.Stopped)]
	[InlineData(false, playerStateEnded, MediaElementState.Stopped)]
	public async Task Media3PlayerStateMapsToTheMediaElementState(bool playWhenReady, int playbackState, MediaElementState expected)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			SetCurrentState(mediaElement, MediaElementState.Opening);

			handler.Manager!.OnPlayerStateChanged(playWhenReady, playbackState);

			Assert.Equal(expected, mediaElement.CurrentState);
		});
	}

	// The same mapping, seen through a real load: ExoPlayer reports idle (with playWhenReady set) and then buffering through OnPlayerStateChanged
	// before OnPlaybackStateChanged reports buffering.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task OpeningASourceRaisesNoSpuriousStoppedOrPausedState(bool shouldAutoPlay)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = shouldAutoPlay;
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			await WaitForStateAsync(mediaElement, shouldAutoPlay ? MediaElementState.Playing : MediaElementState.Paused);

			var states = recorder.States.ToList();
			var opening = states.IndexOf(MediaElementState.Opening);
			var buffering = states.IndexOf(MediaElementState.Buffering);
			Assert.True(opening >= 0 && buffering > opening, $"Expected Opening, then Buffering: {string.Join(" > ", states)}");
			Assert.DoesNotContain(states[(opening + 1)..buffering], state => state is MediaElementState.Stopped or MediaElementState.Paused);
		});
	}

	// The second tap in the app of #3079: a new source replaces media that is still playing. Once the MediaElement is Opening, the previous media
	// reports nothing more: applying ShouldAutoPlay to the player while that media was still ready showed it as Paused, before the new media buffered.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReplacingPlayingMediaRaisesOnlyTheStatesOfTheNewSource(bool shouldAutoPlay)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			var expected = shouldAutoPlay ? MediaElementState.Playing : MediaElementState.Paused;
			using var recorder = new MediaElementRecorder(mediaElement);

			mediaElement.ShouldAutoPlay = shouldAutoPlay;
			mediaElement.Source = MediaSource.FromResource(toneAsset);

			await WaitUntilAsync(() => recorder.States.Contains(expected), $"The new source never became {expected}: {string.Join(" > ", recorder.States)}");
			AotSafeAssert.SequenceEqual(new[] { MediaElementState.Opening, MediaElementState.Buffering, expected }, recorder.States);
			Assert.Equal(0, recorder.EndedCount);
		});
	}

	// An app that resumes where the user left off seeks on the first PositionChanged of its new source, so no position may come from the replaced
	// media or from the emptied player.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReplacingThePlayingSourceReportsNoPositionBeforeThePlayerHasTheNewMedia(bool isReplacedSourcePaused)
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreatePlayingMediaElementAsync();

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayingPositionPassesAsync(mediaElement, TimeSpan.FromSeconds(0.3));
			if (isReplacedSourcePaused)
			{
				mediaElement.Pause();
			}

			var player = GetPlayer(mediaElement);
			List<(TimeSpan Position, int MediaItemCount)> reports = [];
			mediaElement.PositionChanged += (_, e) => reports.Add((e.Position, player.MediaItemCount));
			using var recorder = new MediaElementRecorder(mediaElement);

			// Act
			mediaElement.ShouldAutoPlay = false;
			mediaElement.Source = MediaSource.FromResource(toneAsset);

			// Assert
			AotSafeAssert.SequenceEqual(new[] { (TimeSpan.Zero, 1) }, reports);

			// Act
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			AotSafeAssert.All(reports, report => AotSafeAssert.Equal((TimeSpan.Zero, 1), report));
		});
	}

	// A playlist advances from MediaEnded. While the next item's artwork downloads, the player is empty, and the callbacks of emptying it arrive
	// only after the handler returned, when the ended state has already replaced Opening.
	[Fact]
	public async Task SourceWithArtworkSetByAMediaEndedHandlerReportsNoPositionUntilThePlayerHasItsMedia()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		var heldArtworkResponse = server.HoldResponses("/art.png");
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(shortToneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			List<(TimeSpan Position, int MediaItemCount)> reports = [];
			var hasSetTheNextSource = false;
			mediaElement.MediaEnded += (_, _) =>
			{
				if (hasSetTheNextSource)
				{
					return;
				}

				hasSetTheNextSource = true;
				mediaElement.PositionChanged += (_, e) => reports.Add((e.Position, player.MediaItemCount));
				mediaElement.MetadataArtworkSource = MediaSource.FromUri(server.GetUri("/art.png"));
				mediaElement.Source = MediaSource.FromResource(toneAsset);
			};

			// Act
			mediaElement.Play();
			await WaitUntilAsync(() => server.HasRequest("GET", "/art.png"), "The artwork of the next source was never requested.");

			// Assert
			AotSafeAssert.Empty(reports);

			// Act
			heldArtworkResponse.SetResult();
			await WaitUntilAsync(() => recorder.OpenedCount > 1, "The source that the MediaEnded handler set never opened.");

			// Assert
			AotSafeAssert.NotEmpty(reports);
			AotSafeAssert.Equal((TimeSpan.Zero, 1), reports[0]);
			AotSafeAssert.All(reports, report => Assert.Equal(1, report.MediaItemCount));
		});
	}

	[Fact]
	public async Task SeekFromTheFirstPositionChangedOfAReplacingSourceOpensItAtThatPosition()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreatePlayingMediaElementAsync();

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayingPositionPassesAsync(mediaElement, TimeSpan.FromSeconds(0.3));
			var resumePosition = TimeSpan.FromSeconds(1);
			Task? seekTask = null;
			var hasSought = false;
			mediaElement.PositionChanged += (_, _) =>
			{
				if (!hasSought)
				{
					hasSought = true;
					seekTask = mediaElement.SeekTo(resumePosition);
				}
			};
			using var recorder = new MediaElementRecorder(mediaElement);

			// Act
			mediaElement.ShouldAutoPlay = false;
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			Assert.NotNull(seekTask);
			await seekTask.WaitAsync(TimeSpan.FromSeconds(5));
			var openedPosition = TimeSpan.FromMilliseconds(GetPlayer(mediaElement).CurrentPosition);
			Assert.True(openedPosition >= resumePosition, FormattableString.Invariant($"The new media is at {openedPosition}."));
		});
	}

	[Fact]
	public async Task PositionFollowsTheNewSourceThatReplacesPlayingMedia()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreatePlayingMediaElementAsync();

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayingPositionPassesAsync(mediaElement, TimeSpan.FromSeconds(0.3));
			using var recorder = new MediaElementRecorder(mediaElement);

			// Act
			mediaElement.Source = MediaSource.FromResource(toneAsset);
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			await WaitUntilPlayingPositionPassesAsync(mediaElement, TimeSpan.FromSeconds(0.3));
		});
	}

	// The same for media that has ended (ExoPlayer's ended state) or was stopped (its idle state): the new source opens, buffers and is ready.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReplacingEndedOrStoppedMediaRaisesOnlyTheStatesOfTheNewSource(bool hasEnded)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = hasEnded;
			element.Source = MediaSource.FromResource(hasEnded ? shortToneAsset : toneAsset);
		});
		using var endRecorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			if (hasEnded)
			{
				await WaitUntilAsync(() => endRecorder.EndedCount > 0, "The clip never ended.");
			}
			else
			{
				await WaitForStateAsync(mediaElement, MediaElementState.Paused);
				mediaElement.Stop();
			}

			await WaitForStateAsync(mediaElement, MediaElementState.Stopped);
			using var recorder = new MediaElementRecorder(mediaElement);

			mediaElement.ShouldAutoPlay = true;
			mediaElement.Source = MediaSource.FromResource(toneAsset);

			await WaitUntilAsync(() => recorder.States.Contains(MediaElementState.Playing), $"The new source never played: {string.Join(" > ", recorder.States)}");
			AotSafeAssert.SequenceEqual(new[] { MediaElementState.Opening, MediaElementState.Buffering, MediaElementState.Playing }, recorder.States);
			Assert.Equal(0, recorder.EndedCount);
		});
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[InlineData(7)]
	[InlineData(8)]
	[InlineData(9)]
	[InlineData(10)]
	[InlineData(11)]
	[InlineData(12)]
	public async Task PlayerStateOtherThanReadyKeepsTheDurationAndPosition(int playbackState)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			((IMediaElement)mediaElement).Duration = TimeSpan.FromSeconds(10);
			((IMediaElement)mediaElement).Position = TimeSpan.FromSeconds(4);

			handler.Manager!.OnPlayerStateChanged(true, playbackState);

			AotSafeAssert.Equal((TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(4)), (mediaElement.Duration, mediaElement.Position));
		});
	}

	[Fact]
	public async Task PlayerStateChangeStoppedKeepsAFailedMediaElementFailed()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnPlayerError(new PlaybackException("boom", null, PlaybackException.ErrorCodeIoUnspecified));
			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);

			handler.Manager.OnPlayerStateChanged(true, 1);

			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
		});
	}

	[Fact]
	public async Task PlayerStateChangeIsIgnoredWithoutASource()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnPlayerStateChanged(true, playerStateReady);

			Assert.Equal(MediaElementState.None, mediaElement.CurrentState);
		});
	}

	[Fact]
	public async Task PlayerStateChangeIsIgnoredWithoutAPlayer()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();
		DisposeWhenTheTestEnds(mediaElement);

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = new AndroidMediaManagerProbe(MauiContext, mediaElement, TestDispatcher.Current);
			Assert.Null(manager.ExposedPlayer);

			manager.OnPlayerStateChanged(true, playerStateReady);

			Assert.Equal(MediaElementState.None, mediaElement.CurrentState);
		});
	}

	// An idle player has no duration (a negative sentinel).
	[Fact]
	public async Task ReadyPlayerWithoutMediaReportsZeroDurationAndPosition()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			((IMediaElement)mediaElement).Duration = TimeSpan.FromSeconds(10);
			((IMediaElement)mediaElement).Position = TimeSpan.FromSeconds(4);
			Assert.True(GetPlayer(mediaElement).Duration < 0);

			handler.Manager!.OnPlayerStateChanged(false, playerStateReady);

			Assert.Equal(TimeSpan.Zero, mediaElement.Duration);
			Assert.Equal(TimeSpan.Zero, mediaElement.Position);
		});
	}

	// With nothing loaded (an empty timeline) ExoPlayer keeps a seek position as it is given (ExoPlayerImpl's masking position) and reports it as
	// its current position, a negative one too.
	[Fact]
	public async Task ReadyPlayerWithANegativePositionReportsPositionZero()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			var player = GetPlayer(mediaElement);
			player.SeekTo(-1500);
			Assert.Equal(-1500, player.CurrentPosition);
			((IMediaElement)mediaElement).Position = TimeSpan.FromSeconds(4);

			handler.Manager!.OnPlayerStateChanged(false, playerStateReady);

			Assert.Equal(TimeSpan.Zero, mediaElement.Position);
		});
	}

	[Fact]
	public async Task ReadyPlayerWithMediaReportsItsDurationAndPosition()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			player.SeekTo(1200);
			((IMediaElement)mediaElement).Duration = TimeSpan.FromSeconds(10);
			((IMediaElement)mediaElement).Position = TimeSpan.FromSeconds(4);

			handler.Manager!.OnPlayerStateChanged(false, playerStateReady);

			Assert.Equal(TimeSpan.FromMilliseconds(player.Duration), mediaElement.Duration);
			Assert.Equal(TimeSpan.FromMilliseconds(player.CurrentPosition), mediaElement.Position);
			Assert.Equal(toneDuration, mediaElement.Duration);
		});
	}

	[Fact]
	public async Task PlaybackStateChangeIsIgnoredWithoutASource()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnPlaybackStateChanged(playerStateEnded);

			Assert.Equal(MediaElementState.None, mediaElement.CurrentState);
			Assert.Equal(0, recorder.EndedCount);
		});
	}

	[Fact]
	public async Task BufferingPlaybackStateMapsToBuffering()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnPlaybackStateChanged(playerStateBuffering);

			Assert.Equal(MediaElementState.Buffering, mediaElement.CurrentState);
		});
	}

	[Fact]
	public async Task EndedPlaybackStateStopsTheMediaElementAndRaisesMediaEndedOnce()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnPlaybackStateChanged(playerStateEnded);

			Assert.Equal(MediaElementState.Stopped, mediaElement.CurrentState);
			Assert.Equal(1, recorder.EndedCount);
		});
	}

	[Theory]
	[InlineData(playerStateIdle)]
	[InlineData(0)]
	[InlineData(5)]
	public async Task OtherPlaybackStatesLeaveTheMediaElementStateUnchanged(int playbackState)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, handler =>
		{
			SetCurrentState(mediaElement, MediaElementState.Opening);

			handler.Manager!.OnPlaybackStateChanged(playbackState);

			Assert.Equal(MediaElementState.Opening, mediaElement.CurrentState);
			Assert.Equal(0, recorder.EndedCount);
		});
	}

	[Fact]
	public async Task ReadyPlaybackStateCompletesAPendingSeek()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, async handler =>
		{
			var seek = mediaElement.SeekTo(TimeSpan.FromSeconds(1));
			// Nothing is loaded, so ExoPlayer never reports ready: the seek waits for it.
			Assert.False(seek.IsCompleted);

			handler.Manager!.OnPlaybackStateChanged(playerStateReady);

			await seek.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.Equal(1, recorder.SeekCompletedCount);
		});
	}

	[Fact]
	public async Task ReadyPlaybackStateWithoutAPendingSeekDoesNothing()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, handler =>
		{
			SetCurrentState(mediaElement, MediaElementState.Opening);

			var exception = Record.Exception(() => handler.Manager!.OnPlaybackStateChanged(playerStateReady));

			Assert.Null(exception);
			Assert.Equal(MediaElementState.Opening, mediaElement.CurrentState);
			Assert.Equal(0, recorder.SeekCompletedCount);
		});
	}

	[Theory]
	[InlineData("boom", PlaybackException.ErrorCodeIoUnspecified, "Error codename: ERROR_CODE_IO_UNSPECIFIED, Error code: 2000, Error message: boom")]
	[InlineData("   ", PlaybackException.ErrorCodeUnspecified, "Error codename: ERROR_CODE_UNSPECIFIED, Error code: 1000")]
	[InlineData("custom", 1234567, "Error codename: custom error code, Error code: 1234567, Error message: custom")]
	public async Task PlayerErrorRaisesMediaFailedWithTheDescriptionOfTheError(string message, int errorCode, string expectedMessage)
	{
		var logger = new CapturingLoggerFactory();
		SetupProbeBuilder(configureBuilder: builder => builder.Services.AddSingleton<ILoggerFactory>(logger));
		var mediaElement = await CreateQuietMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnPlayerError(new PlaybackException(message, null, errorCode));

			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
			Assert.Equal(new[] { expectedMessage }, recorder.FailureMessages);
			AotSafeAssert.SequenceEqual(new[] { (LogLevel.Error, "MediaManager", expectedMessage) }, logger.Entries);
		});
	}

	[Fact]
	public async Task PlayerErrorWithoutAMessageOmitsTheMessagePart()
	{
		var logger = new CapturingLoggerFactory();
		SetupProbeBuilder(configureBuilder: builder => builder.Services.AddSingleton<ILoggerFactory>(logger));
		var mediaElement = await CreateQuietMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnPlayerError(new PlaybackException(null, null, PlaybackException.ErrorCodeTimeout));

			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
			Assert.Equal(new[] { "Error codename: ERROR_CODE_TIMEOUT, Error code: 1003" }, recorder.FailureMessages);
		});
	}

	[Fact]
	public async Task PlayerErrorWithoutDetailsRaisesMediaFailedWithAnEmptyMessage()
	{
		var logger = new CapturingLoggerFactory();
		SetupProbeBuilder(configureBuilder: builder => builder.Services.AddSingleton<ILoggerFactory>(logger));
		var mediaElement = await CreateQuietMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnPlayerError(null);

			Assert.Equal(MediaElementState.Failed, mediaElement.CurrentState);
			Assert.Equal(new[] { string.Empty }, recorder.FailureMessages);
			AotSafeAssert.SequenceEqual(new[] { (LogLevel.Error, "MediaManager", string.Empty) }, logger.Entries);
		});
	}

	[Fact]
	public async Task VideoSizeChangeUpdatesMediaWidthAndHeight()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnVideoSizeChanged(new VideoSize(320, 200));

			AotSafeAssert.Equal((320, 200), (mediaElement.MediaWidth, mediaElement.MediaHeight));
		});
	}

	[Fact]
	public async Task UnknownVideoSizeResetsMediaWidthAndHeightToZero()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnVideoSizeChanged(new VideoSize(320, 200));

			handler.Manager.OnVideoSizeChanged(null);

			AotSafeAssert.Equal((0, 0), (mediaElement.MediaWidth, mediaElement.MediaHeight));
		});
	}

	[Fact]
	public async Task VolumeChangeOfThePlayerUpdatesTheMediaElementVolume()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnVolumeChanged(0.25f);

			Assert.Equal(0.25, mediaElement.Volume);
		});
	}

	[Fact]
	public async Task VolumeChangeOfThePlayerIsIgnoredWhileMuted()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.ShouldMute = true);

		await WithHandlerAsync(mediaElement, handler =>
		{
			Assert.Equal(1, mediaElement.Volume);

			// A muted player reports volume 0: that must not overwrite the volume the user chose.
			handler.Manager!.OnVolumeChanged(0f);

			Assert.Equal(1, mediaElement.Volume);
		});
	}

	[Fact]
	public async Task VolumeChangeIsIgnoredWithoutAPlayer()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = new AndroidMediaManagerProbe(MauiContext, mediaElement, TestDispatcher.Current);

			manager.OnVolumeChanged(0.25f);

			Assert.Equal(1, mediaElement.Volume);
		});
	}

	[Fact]
	public async Task PlaybackParametersChangeWithoutParametersDoesNothing()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Speed = 1.5);

		await WithHandlerAsync(mediaElement, handler =>
		{
			var exception = Record.Exception(() => handler.Manager!.OnPlaybackParametersChanged(null));

			Assert.Null(exception);
			Assert.Equal(1.5, mediaElement.Speed);
			Assert.Equal(1.5f, GetPlayer(mediaElement).PlaybackParameters!.Speed);
		});
	}

	[Fact]
	public async Task PlaybackParametersChangeToTheCurrentSpeedKeepsTheSpeed()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Speed = 1.5);

		await WithHandlerAsync(mediaElement, handler =>
		{
			handler.Manager!.OnPlaybackParametersChanged(new PlaybackParameters(1.5f));

			Assert.Equal(1.5, mediaElement.Speed);
		});
	}

	// OnPlaybackParametersChanged ignores a speed that AreFloatingPointNumbersEqual calls equal to MediaElement.Speed: while that helper returned
	// true for numbers that differ, no speed that the player reported got through.
	[Fact]
	public async Task PlaybackParametersChangedByThePlayerUpdateTheMediaElementSpeed()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Speed = 2);

		await WithHandlerAsync(mediaElement, async handler =>
		{
			var player = GetPlayer(mediaElement);

			// What a media-session controller does: it changes the speed of the player, not of the MediaElement.
			player.SetPlaybackSpeed(0.5f);
			await WaitUntilAsync(() => Math.Abs(mediaElement.Speed - 0.5) < 0.01, "MediaElement.Speed never followed the player's speed.", 2000);
		});
	}

	[Fact]
	public async Task UnusedPlayerListenerCallbacksDoNothing()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			var manager = handler.Manager!;
			var player = GetPlayer(mediaElement);
			var before = Snapshot();

			manager.OnAudioAttributesChanged(null);
			manager.OnAudioSessionIdChanged(7);
			manager.OnAvailableCommandsChanged(null);
			manager.OnCues(null);
			manager.OnDeviceInfoChanged(null);
			manager.OnDeviceVolumeChanged(3, true);
			manager.OnEvents(player, null);
			manager.OnIsLoadingChanged(true);
			manager.OnLoadingChanged(true);
			manager.OnMaxSeekToPreviousPositionChanged(3000);
			manager.OnMediaItemTransition(null, 1);
			manager.OnMediaMetadataChanged(null);
			manager.OnMetadata(null);
			manager.OnPlayWhenReadyChanged(true, 1);
			manager.OnPlaybackSuppressionReasonChanged(1);
			manager.OnPlayerErrorChanged(null);
			manager.OnPlaylistMetadataChanged(null);
			manager.OnRenderedFirstFrame();
			manager.OnRepeatModeChanged(1);
			manager.OnSeekBackIncrementChanged(5000);
			manager.OnSeekForwardIncrementChanged(15000);
			manager.OnShuffleModeEnabledChanged(true);
			manager.OnSkipSilenceEnabledChanged(true);
			manager.OnSurfaceSizeChanged(10, 20);
			manager.OnTimelineChanged(null, 1);
			manager.OnTrackSelectionParametersChanged(null);
			manager.OnTracksChanged(null);

			AotSafeAssert.Equal(before, Snapshot());

			(MediaElementState, double, double, TimeSpan, TimeSpan, int, int, float, bool, int, int) Snapshot() =>
				(mediaElement.CurrentState, mediaElement.Volume, mediaElement.Speed, mediaElement.Position, mediaElement.Duration, mediaElement.MediaWidth, mediaElement.MediaHeight,
					player.Volume, player.PlayWhenReady, player.PlaybackState, player.RepeatMode);
		});
	}

	static Task<MediaElement> CreatePlayingMediaElementAsync() =>
		CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.ShouldLoopPlayback = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});

	static Task<MediaElement> CreateQuietMediaElementAsync() =>
		CreateMediaElementAsync(element => element.Source = new UriMediaSource());
}