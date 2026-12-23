#pragma warning disable CS0618 // These tests pin the obsolete MetadataArtworkUrl, which keeps working
using Android.Media.Session;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using PlayerConsts = AndroidX.Media3.Common.BasePlayer.InterfaceConsts;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerPlaybackAndroidTests : MediaElementAndroidTestBase
{
	const int playerStateReady = 3;

	[Fact]
	public async Task ShouldLoopPlaybackKeepsPlayingPastTheEndOfTheMedia()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldLoopPlayback = true;
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromResource(shortToneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			long highestPosition = 0;
			var wrapped = false;

			await WaitUntilAsync(() =>
			{
				var position = player.CurrentPosition;
				wrapped |= position < highestPosition - 100;
				highestPosition = Math.Max(highestPosition, position);
				return wrapped;
			}, "The position never went back to the start of the clip.", 15000);

			Assert.Equal(0, recorder.EndedCount);
			Assert.NotEqual(PlayerConsts.StateEnded, player.PlaybackState);
			Assert.True(player.PlayWhenReady);
		});
	}

	[Fact]
	public async Task WithoutShouldLoopPlaybackTheMediaEndsAndStaysEnded()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromResource(shortToneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);

			await WaitUntilAsync(() => recorder.EndedCount > 0, "The clip never ended.");

			Assert.Equal(PlayerConsts.StateEnded, player.PlaybackState);
			Assert.Equal(MediaElementState.Stopped, mediaElement.CurrentState);
		});
	}

	// ExoPlayer stays at the end of the media on play(): leaving its ended state takes a seek, so Play() starts the media again from its
	// start, like the play button of Media3's own controls.
	[Fact]
	public async Task PlayAfterTheMediaEndedPlaysItAgainFromTheStart()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromResource(shortToneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			await WaitUntilAsync(() => recorder.EndedCount > 0, "The clip never ended.");
			Assert.Equal(PlayerConsts.StateEnded, player.PlaybackState);
			var statesBeforePlay = recorder.States.Count;
			var hasGoneBackToTheStart = false;

			mediaElement.Play();

			await WaitUntilAsync(() =>
			{
				hasGoneBackToTheStart |= player.CurrentPosition < shortToneDuration.TotalMilliseconds / 2;
				return recorder.EndedCount > 1;
			}, "The clip did not play to its end again after Play().");
			Assert.True(hasGoneBackToTheStart, "The clip did not play again from its start.");
			AotSafeAssert.Contains(MediaElementState.Playing, recorder.States.Skip(statesBeforePlay));
		});
	}

	// The media notification and the lock screen show the state of the platform media session: while the media plays, its playback speed is the
	// Speed of the MediaElement, the rate at which they advance the position they show.
	[Fact]
	public async Task TheMediaSessionPublishesTheSpeedWhileTheMediaPlays()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.ShouldLoopPlayback = true;
			element.Speed = 1.5;
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await HostAsync(mediaElement, async handler =>
		{
			var controller = CreateSystemMediaController(handler.Manager!);
			await WaitUntilAsync(() => controller.PlaybackState is { State: PlaybackStateCode.Playing, PlaybackSpeed: 1.5f }, "The media session never showed the media as playing at a speed of 1.5.");

			mediaElement.Speed = 2;

			await WaitUntilAsync(() => controller.PlaybackState is { State: PlaybackStateCode.Playing, PlaybackSpeed: 2f }, "The media session never showed the new speed.");
		});
	}

	// While the media is paused, the media session is paused at the position of the player, with a playback speed of 0: the position that the
	// media notification and the lock screen show does not advance.
	[Fact]
	public async Task PauseShowsTheMediaAsPausedInTheMediaSession()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.ShouldLoopPlayback = true;
			element.Speed = 1.5;
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await HostAsync(mediaElement, async handler =>
		{
			var controller = CreateSystemMediaController(handler.Manager!);
			await WaitUntilAsync(() => controller.PlaybackState?.State is PlaybackStateCode.Playing, "The media session never showed the media as playing.");

			mediaElement.Pause();

			await WaitUntilAsync(() => controller.PlaybackState?.State is PlaybackStateCode.Paused, "The media session never showed the media as paused.");
			var state = controller.PlaybackState!;
			Assert.Equal(0f, state.PlaybackSpeed);
			Assert.Equal(GetPlayer(mediaElement).CurrentPosition, state.Position);
		});
	}

	// ExoPlayer clamps a position outside of the media (the last millisecond is the end), so these seeks complete and raise SeekCompleted
	// instead of waiting for a ready state that never comes.
	[Fact]
	public async Task SeekBeyondTheEndMovesToTheEndOfTheMedia()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);

			await mediaElement.SeekTo(TimeSpan.FromSeconds(10)).WaitAsync(TimeSpan.FromSeconds(5));

			Assert.InRange(player.CurrentPosition, toneDuration.TotalMilliseconds - 50, toneDuration.TotalMilliseconds);
			Assert.Equal(1, recorder.SeekCompletedCount);
		});
	}

	[Fact]
	public async Task SeekToTheDurationMovesToTheEndOfTheMedia()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			Assert.Equal(toneDuration, mediaElement.Duration);

			await mediaElement.SeekTo(mediaElement.Duration).WaitAsync(TimeSpan.FromSeconds(5));

			Assert.InRange(player.CurrentPosition, toneDuration.TotalMilliseconds - 50, toneDuration.TotalMilliseconds);
			Assert.Equal(1, recorder.SeekCompletedCount);
		});
	}

	[Fact]
	public async Task SeekBeforeTheStartMovesToTheStart()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);
			await mediaElement.SeekTo(TimeSpan.FromSeconds(1));
			Assert.Equal(1000, player.CurrentPosition);

			await mediaElement.SeekTo(TimeSpan.FromSeconds(-1)).WaitAsync(TimeSpan.FromSeconds(5));

			Assert.Equal(0, player.CurrentPosition);
			Assert.Equal(2, recorder.SeekCompletedCount);
		});
	}

	[Fact]
	public async Task SeekWithACancelledTokenThrowsWithoutMovingThePlayer()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => handler.Manager!.Seek(TimeSpan.FromSeconds(1), new CancellationToken(canceled: true)));

			Assert.Equal(0, player.CurrentPosition);
			Assert.Equal(0, recorder.SeekCompletedCount);
		});
	}

	[Fact]
	public async Task SeekThatDoesNotCompleteEndsQuietlyWhenItsTokenIsCancelled()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, async handler =>
		{
			using var cancellation = new CancellationTokenSource();
			var seek = handler.Manager!.Seek(TimeSpan.FromSeconds(1), cancellation.Token);
			Assert.False(seek.IsCompleted);
			Assert.Equal(0, recorder.SeekCompletedCount);

			cancellation.Cancel();

			// "Here, we don't want to throw an exception" (SuppressThrowing): cancelling stops the wait without an error, and the code after the wait
			// still runs, so the seek is reported as completed.
			await seek.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.True(seek.IsCompletedSuccessfully);
			Assert.Equal(1, recorder.SeekCompletedCount);
		});
	}

	[Fact]
	public async Task SeekWaitsForTheSeekInProgressAndCanBeCancelledWhileWaiting()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, async handler =>
		{
			var manager = handler.Manager!;
			var first = manager.Seek(TimeSpan.FromSeconds(1));
			Assert.False(first.IsCompleted);

			using var cancellation = new CancellationTokenSource();
			var second = manager.Seek(TimeSpan.FromSeconds(2), cancellation.Token);
			Assert.False(second.IsCompleted);

			cancellation.Cancel();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
			Assert.False(first.IsCompleted);

			manager.OnPlaybackStateChanged(playerStateReady);
			await first.WaitAsync(TimeSpan.FromSeconds(5));
		});
	}

	[Fact]
	public async Task SeekCanStartAgainAfterAnEarlierSeekWasCancelled()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, async handler =>
		{
			var manager = handler.Manager!;
			using (var cancellation = new CancellationTokenSource())
			{
				var cancelled = manager.Seek(TimeSpan.FromSeconds(1), cancellation.Token);
				cancellation.Cancel();
				await cancelled.WaitAsync(TimeSpan.FromSeconds(5));
			}

			var next = manager.Seek(TimeSpan.FromSeconds(2));
			// The cancelled seek released the semaphore: this one is in progress, not waiting for it.
			Assert.False(next.IsCompleted);
			var seeksCompletedBefore = recorder.SeekCompletedCount;

			manager.OnPlaybackStateChanged(playerStateReady);

			await next.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.Equal(seeksCompletedBefore + 1, recorder.SeekCompletedCount);
		});
	}

	// Stop() goes from Playing or Paused to Stopped and nothing else: it used to seek back to the start before it stopped the player, and the
	// seek of a ready player buffers, so the MediaElement reported Buffering on its way to Stopped. The player still starts again from the start.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task StopRaisesOnlyStoppedAndKeepsTheStartPosition(bool shouldAutoPlay)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = shouldAutoPlay;
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, shouldAutoPlay ? MediaElementState.Playing : MediaElementState.Paused);
			var player = GetPlayer(mediaElement);
			player.SeekTo(1500);
			await WaitUntilAsync(() => player.PlaybackState == PlayerConsts.StateReady, "The seek never ended.");
			using var recorder = new MediaElementRecorder(mediaElement);

			mediaElement.Stop();

			AotSafeAssert.SequenceEqual(new[] { MediaElementState.Stopped }, recorder.States);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);
			Assert.Equal(0, player.CurrentPosition);
			Assert.Equal(TimeSpan.Zero, mediaElement.Position);

			mediaElement.Play();

			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			AotSafeAssert.SequenceEqual(new[] { MediaElementState.Stopped, MediaElementState.Buffering, MediaElementState.Playing }, recorder.States);
			Assert.True(player.CurrentPosition < 1500, $"Play() after Stop() resumed at {player.CurrentPosition} ms instead of the start.");
		});
	}

	// The stopped player still holds the old position when it reports that it no longer plays: a handler that calls Stop() at a position would run twice.
	[Fact]
	public async Task StopReportsOnlyTheStartOfTheMedia()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.ShouldLoopPlayback = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayingPositionPassesAsync(mediaElement, TimeSpan.FromSeconds(0.3));
			var player = GetPlayer(mediaElement);
			// Only a player that moved on since the last report has an old position to report. Stop() runs in the same UI turn as the check.
			await WaitUntilAsync(() => TimeSpan.FromMilliseconds(player.CurrentPosition) != mediaElement.Position, "The player never moved past MediaElement.Position.");
			List<TimeSpan> positions = [];
			mediaElement.PositionChanged += (_, e) => positions.Add(e.Position);

			// Act
			mediaElement.Stop();
			await WaitForStateAsync(mediaElement, MediaElementState.Stopped);

			// Assert
			AotSafeAssert.SequenceEqual(new[] { TimeSpan.Zero }, positions);
		});
	}

	// Stop() raises Stopped before it returns, and an app can disconnect the MediaElement from that handler (it leaves the page once playback
	// stops). The disconnection releases the player and disposes the manager, so Stop() must not touch the player after that.
	// Catches: PlatformStop seeking the disposed player after Player.Stop().
	[Fact]
	public async Task DisconnectingFromTheStoppedHandlerLetsStopReturn()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			var hasDisconnected = false;
			mediaElement.StateChanged += (_, e) =>
			{
				if (e.NewState is MediaElementState.Stopped && !hasDisconnected)
				{
					hasDisconnected = true;
					mediaElement.Handler?.DisconnectHandler();
				}
			};

			// Act
			var exception = Record.Exception(mediaElement.Stop);
			// A position update that the disconnection left on the main Looper would now run on the released player and end the app in this test.
			await Task.Delay(300);

			// Assert
			Assert.True(hasDisconnected, "Stop() returned before it raised Stopped.");
			Assert.Null(exception);
		});
	}

	// Stop() idles the player, which then never reports the ready state that the interrupted seek waits for. The seek has ended all the same
	// (IMediaElement.SeekTo), as on iOS and Mac Catalyst, so it must not wait for its two minute timeout.
	[Fact]
	public async Task SeekToInterruptedByStopCompletesAndRaisesSeekCompleted()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.Source = MediaSource.FromResource(toneAsset));
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilLoadedAsync(mediaElement, recorder);
			var player = GetPlayer(mediaElement);

			// Same main-thread turn: the seek still waits for the ready state when Stop() idles the player.
			var seek = mediaElement.SeekTo(TimeSpan.FromSeconds(2));
			Assert.False(seek.IsCompleted);
			mediaElement.Stop();

			await seek.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.Equal(1, recorder.SeekCompletedCount);
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);
			Assert.Equal(0, player.CurrentPosition);
			await WaitForStateAsync(mediaElement, MediaElementState.Stopped);
		});
	}

	// Only disposing the manager ends the wait when the handler disconnects (ready never comes, MapSeekRequested passes CancellationToken.None,
	// the timeout is two minutes), so a SeekTo that is pending then ends like a cancelled seek.
	[Fact]
	public async Task SeekPendingWhenTheHandlerDisconnectsDoesNotHangTheCaller()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();
		Task? seek = null;

		await WithHandlerAsync(mediaElement, handler =>
		{
			seek = mediaElement.SeekTo(TimeSpan.FromSeconds(1));
			Assert.False(seek.IsCompleted);
		});

		// Completing or being cancelled are both fine; staying pending is not.
		Assert.True(await AssertHelpers.Wait(() => seek!.IsCompleted, timeout: 5000), "The SeekTo that was pending when the handler disconnected is still pending.");
	}

	// What waits for the pending seek (MapSeekRequested, the code after the app's await SeekTo) must not run in the middle of the
	// disconnection, while the handler is half disconnected.
	// Catches: Dispose cancelling the pending seek inline instead of on a later turn of the main thread.
	[Fact]
	public async Task SeekPendingWhenTheHandlerDisconnectsEndsOnlyAfterTheDisconnection()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();
		var hasDisconnected = false;
		var hadDisconnectedWhenTheSeekEnded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		await WithHandlerAsync(mediaElement, handler =>
		{
			var seek = mediaElement.SeekTo(TimeSpan.FromSeconds(1));
			_ = seek.ContinueWith(_ => hadDisconnectedWhenTheSeekEnded.TrySetResult(hasDisconnected), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
			Assert.False(seek.IsCompleted);

			((IElementHandler)handler).DisconnectHandler();
			hasDisconnected = true;
		});

		Assert.True(await hadDisconnectedWhenTheSeekEnded.Task.WaitAsync(TimeSpan.FromSeconds(5)), "The SeekTo that was pending when the handler disconnected ended while DisconnectHandler was still running.");
	}

	[Fact]
	public async Task SeekWithoutAPlayerThrowsInvalidOperation()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			using var manager = new AndroidMediaManagerProbe(MauiContext, mediaElement, TestDispatcher.Current);

			var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => manager.Seek(TimeSpan.FromSeconds(1)));

			Assert.Contains("not yet initialized", exception.Message);
		});
	}

	[Fact]
	public async Task StatusUpdateKeepsThePositionWhileTheDurationIsUnknown()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			((IMediaElement)mediaElement).Position = TimeSpan.FromSeconds(3);
			Assert.Equal(TimeSpan.Zero, mediaElement.Duration);

			// Act
			mediaElement.Handler!.Invoke("StatusUpdated");

			// Assert
			// Duration zero means nothing is loaded: the player's position (0) must not overwrite the position.
			Assert.Equal(TimeSpan.FromSeconds(3), mediaElement.Position);
		});
	}

	// The toolkit no longer invokes this command, but custom handlers and apps that do still rely on it.
	[Fact]
	public async Task StatusUpdateCopiesThePlayersPosition()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			((IMediaElement)mediaElement).Position = TimeSpan.FromSeconds(3);
			((IMediaElement)mediaElement).Duration = TimeSpan.FromSeconds(5);

			// Act
			mediaElement.Handler!.Invoke("StatusUpdated");

			// Assert
			Assert.Equal(TimeSpan.Zero, mediaElement.Position);
		});
	}

	[Fact]
	public async Task UpdatingNotificationsWithoutTheForegroundServiceDoesNothing()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			Assert.False(mediaElement.IsAndroidForegroundServiceEnabled);

			var exception = Record.Exception(() => handler.Manager!.UpdateNotifications());

			Assert.Null(exception);
		});
	}

	// An empty player that is prepared ends at once, which would report MediaEnded (and Stopped) for a media that never existed.
	[Fact]
	public async Task PlayOfASourceWithoutDataDoesNothing()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateQuietMediaElementAsync();
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			Assert.Equal(MediaElementState.None, mediaElement.CurrentState);

			mediaElement.Play();

			var isReported = await AssertHelpers.Wait(() => recorder.EndedCount > 0 || mediaElement.CurrentState is not MediaElementState.None, timeout: 2000);
			Assert.False(isReported, $"Play() of a source without data: MediaEnded raised {recorder.EndedCount} time(s), state {mediaElement.CurrentState}.");
			Assert.Equal(PlayerConsts.StateIdle, player.PlaybackState);
		});
	}

	// Holding the artwork response keeps the source loading, so the player has no media yet when Play() is called.
	[Fact]
	public async Task PlayWhileTheSourceIsLoadingStartsPlaybackOnceItIsLoaded()
	{
		// Arrange
		var artwork = await ReadAssetAsync(artworkAsset);
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/art.png"] = (artwork, "image/png") });
		var heldArtworkResponse = server.HoldResponses("/art.png");
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.MetadataArtworkUrl = server.GetUri("/art.png").ToString();
			element.Source = MediaSource.FromResource(toneAsset);
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitUntilAsync(() => server.HasRequest("GET", "/art.png"), "The artwork of the source was never requested.");
			Assert.False(server.HasRequest("HEAD", "/art.png"));
			Assert.Equal(MediaElementState.Opening, mediaElement.CurrentState);

			// Act
			mediaElement.Play();

			// Assert
			Assert.Equal(0, recorder.EndedCount);
			Assert.Equal(MediaElementState.Opening, mediaElement.CurrentState);

			// Act
			heldArtworkResponse.SetResult();

			// Assert
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			Assert.Equal(0, recorder.EndedCount);
		});
	}

	// A Source without data loads nothing, so ExoPlayer never reports "ready" by itself: a seek stays pending until the test calls
	// OnPlaybackStateChanged(ready).
	static Task<MediaElement> CreateQuietMediaElementAsync() =>
		CreateMediaElementAsync(element => element.Source = new UriMediaSource());

	// Reads the platform media session of the Media3 session, as the media notification and the lock screen do.
	MediaController CreateSystemMediaController(MediaManager manager) =>
		new(MauiContext.Context!, GetMediaSession(manager)!.PlatformToken!);
}