using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using Windows.Media.Playback;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MediaManagerPlaybackWindows)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerPlaybackWindowsTests : WinMediaTestBase
{
	static MediaSource VideoSource => MediaSource.FromFile(WinMediaAssets.VideoPath);

	static (string Name, Func<WinMediaHttpServer, MediaSource> Create)[] UnusableSources =>
	[
		("a file that is not a media container", _ => new FileMediaSource { Path = WinMediaAssets.CorruptPath }),
		("a refused connection", _ => new UriMediaSource { Uri = new Uri("http://127.0.0.1:1/never.mp4") }),
		("an HTTP 404", server => new UriMediaSource { Uri = server.UriFor("missing.mp4") }),
		("an HTTP resource that is not a media container", server => new UriMediaSource { Uri = server.UriFor("corrupt.mp4") }),
	];

	[Fact]
	public async Task OpenedMediaReportsDurationNaturalSizeAndPausedState()
	{
		SetupWindowsBuilder();
		await RequireVideoRenderingAsync();

		var fixture = await OpenVideoAsync();

		await WaitUntilAsync(() => fixture.View.Duration > TimeSpan.Zero, "Duration was never set after MediaOpened.");
		Assert.True(IsNear(fixture.View.Duration, WinMediaAssets.VideoDuration.TotalSeconds, 0.25), $"Duration was {fixture.View.Duration}.");
		Assert.True(IsNear(fixture.Player!.PlaybackSession.NaturalDuration, WinMediaAssets.VideoDuration.TotalSeconds, 0.25));

		await WaitUntilAsync(() => fixture.View.MediaWidth == WinMediaAssets.VideoWidth && fixture.View.MediaHeight == WinMediaAssets.VideoHeight, "MediaWidth/MediaHeight did not follow the natural video size.");
		Assert.Equal((uint)WinMediaAssets.VideoWidth, fixture.Player.PlaybackSession.NaturalVideoWidth);
		Assert.Equal((uint)WinMediaAssets.VideoHeight, fixture.Player.PlaybackSession.NaturalVideoHeight);

		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "The state did not become Paused after the media opened without AutoPlay.");
	}

	[Fact]
	public async Task PlayAndPauseDriveTheNativePlayerAndReportTheState()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();

		await PlayAsync(fixture);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, "CurrentState never became Playing.");

		await InvokeOnMainThreadAsync(() => fixture.Manager.Pause());
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.PlaybackState is MediaPlaybackState.Paused, "The native player never paused.", decodeTimeoutMilliseconds);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "CurrentState never became Paused.");
	}

	[Fact]
	public async Task StateEventsFollowTheNativePlaybackStates()
	{
		SetupWindowsBuilder();
		await RequireDecoderAsync();

		var states = new ConcurrentQueue<MediaElementState>();
		var fixture = await CreateManagerAsync(view =>
		{
			view.ShouldLoopPlayback = true;
			view.StateChanged += (_, e) => states.Enqueue(e.NewState);
		});
		await InvokeOnMainThreadAsync(() => fixture.Manager.UpdateShouldLoopPlayback());

		await OpenAsync(fixture.View, VideoSource, fixture.Manager);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "Paused was never reported after opening.");
		await PlayAsync(fixture);
		// The manager reads the state when the UI thread handles the event, so a pause that follows at once can hide Playing
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, "CurrentState never became Playing.");
		await InvokeOnMainThreadAsync(() => fixture.Manager.Pause());
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused && states.Count(state => state is MediaElementState.Paused) >= 2, "Paused was not reported after pausing.");

		await SetSourceAsync(fixture.View, null, fixture.Manager);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.None, "None was not reported after the source was cleared.");

		// Opening is not in the sequence: the platform reports the Opening state of a local file so briefly that the manager may already read Paused
		// when it handles that event, so Opening has its own test with a source that stays in it
		// (MediaManagerNetworkWindowsTests.OpeningASourceThatNeverAnswersReportsTheOpeningState). The final None comes from PlatformUpdateSource itself,
		// so it does not prove the default arm of the native-state mapping (NativeNoneStateIsReportedAsNone does).
		AssertInOrder(states.ToArray(), MediaElementState.Paused, MediaElementState.Playing, MediaElementState.Paused, MediaElementState.None);
	}

	// The default arm of OnPlaybackSessionPlaybackStateChanged's mapping (MediaPlaybackState.None) cannot be shown by clearing the source through the
	// manager, because PlatformUpdateSource reports None on its own. So the manager's handler gets the real session of a player that has no media,
	// while the MediaElement still reports Playing.
	[Fact]
	public async Task NativeNoneStateIsReportedAsNone()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateManagerAsync();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = fixture.Player!.PlaybackSession;
			Assert.Equal(MediaPlaybackState.None, session.PlaybackState);
			((IMediaElement)fixture.View).CurrentStateChanged(MediaElementState.Playing);

			WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackStateChanged", session, null);

			Assert.Equal(MediaElementState.None, fixture.View.CurrentState);
		});
	}

	// The player closes media that failed to open. An app that shows an error while CurrentState is Failed must keep showing it.
	[Fact]
	public async Task NoneThatThePlayerReportsAfterAFailureDoesNotOverwriteFailed()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync();
		var session = fixture.Player?.PlaybackSession ?? throw new InvalidOperationException("The manager created no player.");

		await InvokeOnMainThreadAsync(() =>
		{
			((IMediaElement)fixture.View).MediaFailed(new MediaFailedEventArgs("The media could not be opened."));

			// Act
			WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackStateChanged", session, null);

			// Assert
			Assert.Equal(MediaElementState.Failed, fixture.View.CurrentState);

			// Arrange
			((IMediaElement)fixture.View).CurrentStateChanged(MediaElementState.Opening);

			// Act
			WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackStateChanged", session, null);

			// Assert
			Assert.Equal(MediaElementState.None, fixture.View.CurrentState);
		});
	}

	[Fact]
	public async Task StopRewindsAndPausesPlayingMediaAndReportsStopped()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await InvokeOnMainThreadAsync(async () => await fixture.Manager.Seek(TimeSpan.FromSeconds(1)));
		await PlayAsync(fixture);

		MediaElementState stateRightAfterStop = default;
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.Stop();
			stateRightAfterStop = fixture.View.CurrentState;
		});

		Assert.Equal(MediaElementState.Stopped, stateRightAfterStop);
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.PlaybackState is MediaPlaybackState.Paused, "Stop did not pause the native player.", decodeTimeoutMilliseconds);
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.Position < TimeSpan.FromSeconds(0.3), "Stop did not rewind the native player.", decodeTimeoutMilliseconds);
	}

	[Fact]
	public async Task StopKeepsReportingStoppedAfterTheNativePauseEventArrives()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync(isVideoFrameServerEnabled: true);
		await PlayAsync(fixture);

		// The manager reported the native Playing state, so its handler for that state change cannot run after Stop() any more. A Stop() that
		// comes before that handler ran is covered by StopRightAfterPlayKeepsReportingStoppedOnceTheNativePlayerSettles.
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, "CurrentState never became Playing.");

		// Subscribed after the manager's own handler: when this runs, the manager has already queued its update for the same native event.
		var nativePaused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.Player!.PlaybackSession.PlaybackStateChanged += (session, _) =>
		{
			if (session.PlaybackState is MediaPlaybackState.Paused)
			{
				nativePaused.TrySetResult();
			}
		};

		await InvokeOnMainThreadAsync(() => fixture.Manager.Stop());
		await nativePaused.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await FlushDispatcherAsync();

		Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);
	}

	// Play() and Stop() in one UI-thread turn, so Stop() reports Stopped before the manager handled any native state of that Play(). Which of two
	// things happens depends on timing: the pause of Stop() cancels a play that the player has not started yet and the player then reports no state
	// at all, or the player has started it and a handler that runs before that pause has taken effect reads a stale Playing (PlaybackStateChanged
	// carries no state). Neither that Playing nor the Paused that Stop() causes may overwrite Stopped.
	// PlayingReadAfterTheStopOfAPlayingPlayerIsStaleUntilThePlayerReportsThePause hits the second case every time.
	[Fact]
	public async Task StopRightAfterPlayKeepsReportingStoppedOnceTheNativePlayerSettles()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "Paused was never reported after opening.");
		var session = fixture.Player!.PlaybackSession;

		// Registered after the manager's handler: once it ran for an event, the manager has already queued its update for the same event.
		var pausedEventsHandled = 0;
		session.PlaybackStateChanged += (sender, _) =>
		{
			if (sender.PlaybackState is MediaPlaybackState.Paused)
			{
				Interlocked.Increment(ref pausedEventsHandled);
			}
		};

		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.Play();
			fixture.Manager.Stop();
		});

		// The player settles in Paused. The wait is not asserted: if 5 s pass without the manager handling that event, the player never left Paused,
		// and no late native state can overwrite Stopped either.
		await AssertHelpers.Wait(() => Volatile.Read(ref pausedEventsHandled) > 0 && session.PlaybackState is MediaPlaybackState.Paused, 5000, 50);
		await FlushDispatcherAsync();

		Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);
	}

	// The second case of the test above, every time: Stop() of a player that plays, before the manager handled the native states that follow. The
	// manager's handler gets them within the UI-thread turn of Stop(), as the sessions of two plain players (one playing, one paused). Its own player
	// plays the clip and pauses for real on Stop(), and its state changes would queue updates between those of this test, so the handler is detached
	// from it first.
	[Fact]
	public async Task PlayingReadAfterTheStopOfAPlayingPlayerIsStaleUntilThePlayerReportsThePause()
	{
		SetupWindowsBuilder();
		var fixture = await OpenVideoAsync(isVideoFrameServerEnabled: true);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "Paused was never reported after opening.");
		DetachNativeStateHandler(fixture);
		await PlayAsync(fixture);
		var timeout = TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds);
		var clip = new Uri(await FindClipThatPlaysAsync());
		var (playing, playingFailure) = await WinMediaPlainPlayer.OpenAsync(clip, timeout, static player => player.IsVideoFrameServerEnabled = true);
		await using (playing)
		{
			var (paused, pausedFailure) = await WinMediaPlainPlayer.OpenAsync(WinMediaAssets.VideoUri, timeout);
			await using (paused)
			{
				Assert.True(playingFailure is null && pausedFailure is null, $"A plain MediaPlayer did not open the clip: {playingFailure ?? pausedFailure}");
				playing.Player.IsLoopingEnabled = true;
				playing.Player.Play();
				await WaitUntilAsync(() => playing.Player.PlaybackSession.PlaybackState is MediaPlaybackState.Playing, "The first plain player did not start playing.");
				await WaitUntilAsync(() => paused.Player.PlaybackSession.PlaybackState is MediaPlaybackState.Paused, "The second plain player did not settle in Paused after it opened.");

				await InvokeOnMainThreadAsync(() =>
				{
					fixture.Manager.Stop();
					Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);

					// Run before the pause of Stop() has taken effect, so this Playing is stale.
					WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackStateChanged", playing.Player.PlaybackSession, null);
					Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);

					// The pause of Stop() has taken effect: Paused does not overwrite Stopped either.
					WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackStateChanged", paused.Player.PlaybackSession, null);
					Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);

					// The stop has settled: a Playing from now on is a play that did not go through Play() (the transport controls), and it is reported.
					WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackStateChanged", playing.Player.PlaybackSession, null);
					Assert.Equal(MediaElementState.Playing, fixture.View.CurrentState);
				});
			}
		}
	}

	// The pause cancels a play that the player has not started yet, and the player then reports no state at all. So there is no pause for the stop to
	// wait for: the next play that does not go through Play() is reported, also after a second Stop() of the paused player, or after a Stop() that
	// follows the Pause(). The native player is played directly, which is what the play button of the transport controls does.
	[Theory]
	[InlineData("Play() and Stop()")]
	[InlineData("Play() and Stop(), then Stop()")]
	[InlineData("Play() and Pause(), then Stop()")]
	public async Task NativePlayAfterPlayAndAPauseInOneTurnIsReported(string sequence)
	{
		SetupWindowsBuilder();
		// The native player has to play the clip, which a machine that renders no video does not do (it stays Paused at 0 s).
		await RequireVideoRenderingAsync();
		var fixture = await OpenVideoAsync();
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "Paused was never reported after opening.");

		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.Play();
			if (sequence.StartsWith("Play() and Stop()", StringComparison.Ordinal))
			{
				fixture.Manager.Stop();
			}
			else
			{
				fixture.Manager.Pause();
			}
		});
		await WaitUntilTheOwnPlayerRestsInPausedAsync(fixture);
		await FlushDispatcherAsync();

		if (sequence.EndsWith("then Stop()", StringComparison.Ordinal))
		{
			await InvokeOnMainThreadAsync(() => fixture.Manager.Stop());
		}

		Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);
		fixture.Player!.Play();

		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, $"A play that did not go through Play() was not reported after {sequence}.");
	}

	// Stop() of a paused player: nothing that came before can still report Playing, so the stop settles at once, and a Playing that follows is a new
	// play. The native player is played directly, which is what the play button of the transport controls does.
	[Fact]
	public async Task NativePlayAfterTheStopOfAPausedPlayerIsReported()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await PlayAsync(fixture);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, "CurrentState never became Playing.");
		await InvokeOnMainThreadAsync(() => fixture.Manager.Pause());
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "CurrentState never became Paused.");

		await InvokeOnMainThreadAsync(() => fixture.Manager.Stop());
		Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);
		fixture.Player!.Play();

		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, "A play that did not go through Play() was not reported after the Stop() of a paused player.");
	}

	// Stop() of a playing player settles when the player reports its pause. The native player is played directly, as the play button of the transport
	// controls does.
	[Fact]
	public async Task NativePlayAfterTheStopOfAPlayingPlayerHasSettledIsReported()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync(isVideoFrameServerEnabled: true);
		await PlayAsync(fixture);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, "CurrentState never became Playing.");
		var session = fixture.Player!.PlaybackSession;

		// Registered after the manager's handler: once it ran for an event, the manager has already queued its update for the same event.
		var pausedEventsHandled = 0;
		session.PlaybackStateChanged += (sender, _) =>
		{
			if (sender.PlaybackState is MediaPlaybackState.Paused)
			{
				Interlocked.Increment(ref pausedEventsHandled);
			}
		};

		await InvokeOnMainThreadAsync(() => fixture.Manager.Stop());
		await WaitUntilAsync(() => Volatile.Read(ref pausedEventsHandled) > 0, "The native player never reported the pause of Stop().");
		await FlushDispatcherAsync();
		Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);
		fixture.Player.Play();

		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, "A play that did not go through Play() was not reported after the stop settled.");
	}

	// The end of the media leaves nothing that can still report Playing: a play that did not go through Play() after it (the transport controls) is
	// reported. The clip does not loop, so the play is recorded as it is reported (it lasts until the clip ends again).
	[Fact]
	public async Task NativePlayAfterTheMediaEndedIsReported()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync(loop: false);
		var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaEnded += (_, _) => ended.TrySetResult();
		await PlayAsync(fixture);
		await ended.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.PlaybackState is not MediaPlaybackState.Playing, "The native player kept playing after the end of the media.");
		Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);
		var states = new ConcurrentQueue<MediaElementState>();
		fixture.View.StateChanged += (_, e) => states.Enqueue(e.NewState);

		// From the start, so that the play lasts as long as the clip.
		fixture.Player!.PlaybackSession.Position = TimeSpan.Zero;
		fixture.Player.Play();

		await WaitUntilAsync(() => states.Contains(MediaElementState.Playing), "A play that did not go through Play() was not reported after the end of the media.");
	}

	[Fact]
	public async Task MediaEndedRaisesTheEventWithTheStoppedState()
	{
		SetupWindowsBuilder();
		await RequireVideoRenderingAsync();

		var fixture = await OpenVideoAsync(loop: false);
		var stateWhenRaised = new TaskCompletionSource<MediaElementState>(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaEnded += (_, _) => stateWhenRaised.TrySetResult(fixture.View.CurrentState);

		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());

		Assert.Equal(MediaElementState.Stopped, await stateWhenRaised.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds)));
	}

	[Fact]
	public async Task MediaEndedStateStaysStoppedAfterTheNativePlayerSettles()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync(loop: false, isVideoFrameServerEnabled: true);
		var session = fixture.Player!.PlaybackSession;
		var pausedEventsHandled = 0;

		// Registered after the manager's handler: once it ran for an event, the manager has already queued its update for the same event.
		session.PlaybackStateChanged += (sender, _) =>
		{
			if (sender.PlaybackState is MediaPlaybackState.Paused)
			{
				Interlocked.Increment(ref pausedEventsHandled);
			}
		};
		var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaEnded += (_, _) => ended.TrySetResult();

		await PlayAsync(fixture);
		var pausedEventsBeforeTheEnd = Volatile.Read(ref pausedEventsHandled);
		await ended.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));

		// A player that reaches the end without looping settles in Paused. The wait is not asserted: if 5 s pass without the manager handling that
		// event, no late native state can overwrite Stopped either.
		await AssertHelpers.Wait(() => Volatile.Read(ref pausedEventsHandled) > pausedEventsBeforeTheEnd && session.PlaybackState is MediaPlaybackState.Paused, 5000, 50);
		await FlushDispatcherAsync();

		Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);
	}

	// A player that reaches the end without looping settles in Paused. Windows chooses whether that comes before or after MediaEnded, so this test
	// sets the order that the test above cannot force.
	[Fact]
	public async Task PausedThatThePlayerReportsAfterTheEndOfTheMediaDoesNotOverwriteStopped()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		var (paused, failure) = await WinMediaPlainPlayer.OpenAsync(WinMediaAssets.VideoUri, TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await using var pausedPlayer = paused;
		Assert.True(failure is null, $"A plain MediaPlayer did not open the clip: {failure}");
		var pausedSession = pausedPlayer.Player.PlaybackSession;
		await WaitUntilAsync(() => pausedSession.PlaybackState is MediaPlaybackState.Paused, "The plain player did not come to rest in Paused.");
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");

			// Act
			WinMediaReflection.Invoke(manager, "OnMediaElementMediaEnded", player, null);
			RunQueued(dispatcher);

			// Assert
			Assert.Equal(MediaElementState.Stopped, view.CurrentState);

			// Act
			WinMediaReflection.Invoke(manager, "OnPlaybackSessionPlaybackStateChanged", pausedSession, null);
			RunQueued(dispatcher);

			// Assert
			Assert.Equal(MediaElementState.Stopped, view.CurrentState);
		});
	}

	[Fact]
	public async Task ShouldAutoPlayStartsPlaybackWhenTheMediaOpens()
	{
		SetupWindowsBuilder();
		await RequireVideoRenderingAsync();

		var fixture = await CreateManagerAsync(view =>
		{
			view.ShouldAutoPlay = true;
			view.ShouldLoopPlayback = true;
		});
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.UpdateShouldLoopPlayback();
			fixture.Element!.Width = 160;
			fixture.Element.Height = 120;
		});

		// MediaPlayerElement passes AutoPlay on to its MediaPlayer only while it is in a live visual tree (the MediaPlayer's own default is
		// false), so the element is on screen while the source is applied.
		await HostAsync(fixture.Element!, async _ =>
		{
			await OpenAsync(fixture.View, VideoSource, fixture.Manager);

			Assert.True(fixture.Player!.AutoPlay);
			await WaitUntilAsync(() => fixture.Player.PlaybackSession.PlaybackState is MediaPlaybackState.Playing, "AutoPlay did not start the native player.", decodeTimeoutMilliseconds);
		});
	}

	[Fact]
	public async Task SeekOnTheUiThreadMovesTheNativePositionWithoutDispatching()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync(recordDispatches: true);
		var dispatchesBefore = fixture.Dispatcher!.DispatchCount;

		await InvokeOnMainThreadAsync(async () => await fixture.Manager.Seek(TimeSpan.FromSeconds(1)));

		Assert.Equal(dispatchesBefore, fixture.Dispatcher.DispatchCount);
		await WaitUntilAsync(() => IsNear(fixture.Player!.PlaybackSession.Position, 1), $"The position stayed at {fixture.Player!.PlaybackSession.Position}.");
	}

	[Fact]
	public async Task SeekThatMustBeDispatchedQueuesThePositionUpdateOnTheDispatcher()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync(dispatchRequired: true);
		var dispatchesBefore = fixture.Dispatcher!.DispatchCount;

		await InvokeOnMainThreadAsync(async () => await fixture.Manager.Seek(TimeSpan.FromSeconds(1.5)));

		Assert.True(fixture.Dispatcher.DispatchCount > dispatchesBefore, "The position update was not queued on the dispatcher.");
		await WaitUntilAsync(() => IsNear(fixture.Player!.PlaybackSession.Position, 1.5), $"The position stayed at {fixture.Player!.PlaybackSession.Position}.");
	}

	[Fact]
	public async Task SeekFromABackgroundThreadIsDispatchedToTheUiThread()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();

		await Task.Run(() => fixture.Manager.Seek(TimeSpan.FromSeconds(1.5)));

		await WaitUntilAsync(() => IsNear(fixture.Player!.PlaybackSession.Position, 1.5), $"The position stayed at {fixture.Player!.PlaybackSession.Position}.");
	}

	[Fact]
	public async Task SeekOnTheUiThreadWithACancelledTokenThrowsAndKeepsThePosition()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
			InvokeOnMainThreadAsync(async () => await fixture.Manager.Seek(TimeSpan.FromSeconds(1), cancellation.Token)));

		await FlushDispatcherAsync();
		Assert.True(IsNear(fixture.Player!.PlaybackSession.Position, 0, 0.2), $"The position moved to {fixture.Player.PlaybackSession.Position}.");
	}

	[Fact]
	public async Task SeekThatMustBeDispatchedWithACancelledTokenThrows()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync(dispatchRequired: true);
		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
			InvokeOnMainThreadAsync(async () => await fixture.Manager.Seek(TimeSpan.FromSeconds(1), cancellation.Token)));
	}

	[Fact]
	public async Task SeekThatMustBeDispatchedWithACancelledTokenKeepsThePosition()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync(dispatchRequired: true);
		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
			InvokeOnMainThreadAsync(async () => await fixture.Manager.Seek(TimeSpan.FromSeconds(1), cancellation.Token)));

		await FlushDispatcherAsync();
		Assert.True(IsNear(fixture.Player!.PlaybackSession.Position, 0, 0.2), $"The cancelled seek moved the position to {fixture.Player.PlaybackSession.Position}.");
	}

	// A token cancelled after the manager checked it, while the update waits in the dispatcher queue (here: cancelled by the dispatcher at the
	// moment the update is queued). WaitAsync(token) ends the wait, not the queued update: only the update's own check keeps it from moving the
	// position when the UI thread runs it.
	[Fact]
	public async Task SeekCancelledWhileItsUpdateIsQueuedKeepsThePosition()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync(dispatchRequired: true);
		using var cancellation = new CancellationTokenSource();
		var dispatchesBefore = fixture.Dispatcher!.DispatchCount;
		fixture.Dispatcher.BeforeDispatch = cancellation.Cancel;

		try
		{
			await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
				InvokeOnMainThreadAsync(async () => await fixture.Manager.Seek(TimeSpan.FromSeconds(1), cancellation.Token)));
		}
		finally
		{
			fixture.Dispatcher.BeforeDispatch = null;
		}

		Assert.True(fixture.Dispatcher.DispatchCount > dispatchesBefore, "The position update was not queued on the dispatcher.");
		await FlushDispatcherAsync();

		// A position update that ran would show within a moment, so the wait is expected to time out.
		var moved = await AssertHelpers.Wait(() => !IsNear(fixture.Player!.PlaybackSession.Position, 0, 0.2), 1000, 50);
		Assert.False(moved, $"The cancelled seek moved the position to {fixture.Player!.PlaybackSession.Position}.");
	}

	[Fact]
	public async Task SeekFromABackgroundThreadWithACancelledTokenThrows()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		using var cancellation = new CancellationTokenSource();
		await cancellation.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.Run(() => fixture.Manager.Seek(TimeSpan.FromSeconds(1), cancellation.Token)));
	}

	[Fact]
	public async Task SeekRaisesSeekCompleted()
	{
		// Arrange
		SetupWindowsBuilder();
		// A machine that renders no video raises no native SeekCompleted either (a Windows 11 26200 ARM64 VM: none within 20 s).
		await RequireVideoRenderingAsync();

		var fixture = await OpenVideoAsync();
		var completedSource = new TaskCompletionSource<(bool IsOnTheUiThread, TimeSpan Position)>(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.SeekCompleted += (_, _) => completedSource.TrySetResult((!TestDispatcher.Current.IsDispatchRequired, fixture.View.Position));

		// Act
		await InvokeOnMainThreadAsync(async () => await fixture.Manager.Seek(TimeSpan.FromSeconds(1)));
		var (isOnTheUiThread, position) = await completedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));

		// Assert
		Assert.True(isOnTheUiThread, "SeekCompleted was raised on a worker thread.");
		Assert.True(IsNear(position, 1), $"Position was {position} when SeekCompleted was raised.");
	}

	// The clip does not loop and stays paused, and the player is moved away from both ends first, so that every seek moves it.
	[Theory]
	[InlineData(WinMediaSeekOutsideTheMedia.BeforeTheStart)]
	[InlineData(WinMediaSeekOutsideTheMedia.BeyondTheEnd)]
	[InlineData(WinMediaSeekOutsideTheMedia.TheEnd)]
	public async Task SeekOutsideTheMediaGoesToItsStartOrItsEndAndRaisesSeekCompleted(WinMediaSeekOutsideTheMedia target)
	{
		SetupWindowsBuilder();
		// A machine that renders no video raises no native SeekCompleted either, and its seeks outside the clip never complete.
		await RequireVideoRenderingAsync();

		var fixture = await OpenVideoAsync(loop: false);
		var seeksCompleted = 0;
		fixture.View.SeekCompleted += (_, _) => Interlocked.Increment(ref seeksCompleted);
		await SeekNativeAsync(fixture, 1);
		await WaitUntilAsync(() => Volatile.Read(ref seeksCompleted) > 0, "The native seek to 1 s raised no SeekCompleted.");
		var seeksCompletedBefore = Volatile.Read(ref seeksCompleted);
		var (requested, expected) = WinMediaSeeks.OutsideTheMedia(target, fixture.Player!.PlaybackSession.NaturalDuration);

		await InvokeOnMainThreadAsync(async () => await fixture.Manager.Seek(requested));

		await WaitUntilAsync(() => Volatile.Read(ref seeksCompleted) > seeksCompletedBefore, "The seek outside the media raised no SeekCompleted.");
		await WaitUntilAsync(() => IsNear(fixture.Player.PlaybackSession.Position, expected.TotalSeconds), "The seek outside the media did not go to the start or the end of the media.");
	}

	[Fact]
	public async Task SpeedChangeSetsTheNativePlaybackRate()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		var playRequests = 0;
		fixture.View.PlayRequested += (_, _) => Interlocked.Increment(ref playRequests);

		await SetSpeedAsync(fixture, 2);
		await WaitUntilAsync(() => Math.Abs(fixture.Player!.PlaybackSession.PlaybackRate - 2) < 0.001, "The native playback rate did not follow Speed.");

		await SetSpeedAsync(fixture, 1.5);
		await WaitUntilAsync(() => Math.Abs(fixture.Player!.PlaybackSession.PlaybackRate - 1.5) < 0.001, "The native playback rate did not follow the second Speed.");

		// Neither 1 -> 2 nor 2 -> 1.5 passes through zero, so neither pauses nor requests Play.
		Assert.Equal(0, playRequests);
	}

	[Fact]
	public async Task SpeedZeroPausesPlayingMediaAndPositiveSpeedRequestsPlayAgain()
	{
		SetupWindowsBuilder();
		await RequireZeroRateAsync();

		var fixture = await OpenVideoAsync();
		await PlayAsync(fixture);
		var playRequests = 0;
		fixture.View.PlayRequested += (_, _) => Interlocked.Increment(ref playRequests);

		await SetSpeedAsync(fixture, 0);
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.PlaybackState is MediaPlaybackState.Paused, "Speed 0 did not pause the native player.", decodeTimeoutMilliseconds);
		Assert.Equal(0, fixture.Player!.PlaybackSession.PlaybackRate);
		Assert.Equal(0, playRequests);

		// Zero to zero neither pauses nor requests Play.
		await InvokeOnMainThreadAsync(() => fixture.Manager.UpdateSpeed());
		Assert.Equal(0, playRequests);

		// MediaElement.Play() only raises PlayRequested here: without a handler, nothing else happens.
		await SetSpeedAsync(fixture, 1);
		Assert.Equal(1, playRequests);
		Assert.Equal(1, fixture.Player.PlaybackSession.PlaybackRate, 3);
	}

	[Fact]
	public async Task PlayingAtZeroSpeedRestoresTheNativeRateAndSpeed()
	{
		SetupWindowsBuilder();
		await RequirePlayAtZeroRateAsync();

		var fixture = await OpenVideoAsync();
		await SetSpeedAsync(fixture, 0);
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.PlaybackRate == 0, "The native rate did not become 0.");

		var nativePlaying = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.Player!.PlaybackSession.PlaybackStateChanged += (session, _) =>
		{
			if (session.PlaybackState is MediaPlaybackState.Playing)
			{
				nativePlaying.TrySetResult();
			}
		};

		// Playing with rate 0 is reported as Playing by the platform (a plain MediaPlayer was probed for exactly that).
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await nativePlaying.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));

		await WaitUntilAsync(() => Math.Abs(fixture.Player!.PlaybackSession.PlaybackRate - 1) < 0.001, "The native rate was not restored to 1.");
		await WaitUntilAsync(() => Math.Abs(fixture.View.Speed - 1) < 0.001, "Speed did not follow the restored native rate.");
	}

	[Fact]
	public async Task NativeRateChangeFlowsBackToSpeed()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();

		// The event arrives off the UI thread.
		fixture.Player!.PlaybackSession.PlaybackRate = 1.5;

		await WaitUntilAsync(() => Math.Abs(fixture.View.Speed - 1.5) < 0.001, "Speed did not follow the native playback rate.");
	}

	[Fact]
	public async Task NativeRateChangeWithinTheToleranceDoesNotChangeSpeed()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await SetSpeedAsync(fixture, 1.5);
		await WaitUntilAsync(() => Math.Abs(fixture.Player!.PlaybackSession.PlaybackRate - 1.5) < 0.001, "The native rate did not become 1.5.");

		// Registered after the manager's handler: once it ran, the manager's handler ran for the same event.
		var rateChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.Player!.PlaybackSession.PlaybackRateChanged += (_, _) => rateChanged.TrySetResult();

		fixture.Player.PlaybackSession.PlaybackRate = 1.505;
		await rateChanged.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await FlushDispatcherAsync();

		// 1.5 vs 1.505 is within the 0.01 tolerance of the comparison.
		Assert.Equal(1.5, fixture.View.Speed);
	}

	[Fact]
	public async Task NativeRateChangeHandledOnTheUiThreadUpdatesSpeedInline()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = fixture.Player!.PlaybackSession;
			session.PlaybackRate = 1.5;

			WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackRateChanged", session, null);

			Assert.Equal(1.5, fixture.View.Speed, 3);
		});
	}

	// The plain players of the probes and of these tests must not open the clip with SetUriSource: see WinMediaAssets.NewPlaybackItem.
	[Fact]
	public async Task PlainPlayerOpensTheClipAsItsOwnMediaPlaybackItem()
	{
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		var (plain, failure) = await WinMediaPlainPlayer.OpenAsync(WinMediaAssets.VideoUri, TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await using (plain)
		{
			Assert.True(failure is null, $"A plain MediaPlayer did not open the clip: {failure}");
			var clip = Assert.IsType<MediaPlaybackItem>(plain.Player.Source);
			await WaitUntilAsync(() => clip.VideoTracks.Count == 1, "The item the plain player opened does not list the video track of the clip.");
		}
	}

	// The worker thread of a rate event reads the rate and queues the update of Speed, so the app can apply a newer Speed before the update
	// runs. The manager's handler gets the session of a plain player, whose rate the test sets as that newer Speed would set it: no event of
	// the manager's own player can then queue an update of its own.
	[Fact]
	public async Task QueuedRateChangeOfAnEarlierSpeedDoesNotUndoANewerSpeed()
	{
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		var (plain, failure) = await WinMediaPlainPlayer.OpenAsync(WinMediaAssets.VideoUri, TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await using (plain)
		{
			Assert.True(failure is null, $"A plain MediaPlayer did not open the clip: {failure}");
			var session = plain.Player.PlaybackSession;
			var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

			await InvokeOnMainThreadAsync(() =>
			{
				var view = new MediaElement();
				var manager = new WinMediaManager(MauiContext, view, dispatcher);
				var platformView = new WinMediaView(manager.CreatePlatformView());
				RegisterCleanup(() =>
				{
					manager.Dispose();
					platformView.Dispose();
					view.Dispose();
				});

				session.PlaybackRate = 2;
				WinMediaReflection.Invoke(manager, "OnPlaybackSessionPlaybackRateChanged", session, null);
				var queuedUpdate = Assert.Single(dispatcher.TakeQueued());

				view.Speed = 1.5;
				session.PlaybackRate = 1.5;
				queuedUpdate();

				Assert.Equal(1.5, view.Speed);
			});
		}
	}

	[Fact]
	public async Task MediaOpenedHandledOnTheUiThreadSetsTheDurationInline()
	{
		// Arrange
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await WaitUntilAsync(() => fixture.View.Duration > TimeSpan.Zero, "Duration was never set after MediaOpened.");

		await InvokeOnMainThreadAsync(() =>
		{
			((IMediaElement)fixture.View).Duration = TimeSpan.Zero;

			// Act
			WinMediaReflection.Invoke(fixture.Manager, "OnMediaElementMediaOpened", fixture.Player, null);

			// Assert
			Assert.Equal(fixture.Player!.PlaybackSession.NaturalDuration, fixture.View.Duration);
		});
	}

	// A seek slider takes its maximum from Duration in a MediaOpened handler, and Position can still be that of the media that was replaced
	[Fact]
	public async Task DurationAndPositionAreThoseOfTheMediaWhenMediaOpenedIsRaised()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);
		var clip = WinMediaAssets.NewPlaybackItem(WinMediaAssets.VideoUri);

		// Registered before the manager's cleanup, so it runs after the player was disposed
		RegisterCleanup(clip.Source.Dispose);
		var nativeOpenedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var (view, manager, player) = await InvokeOnMainThreadAsync(() =>
		{
			var (createdView, createdManager, _) = CreateManagerWithDispatcher(dispatcher);
			var createdPlayer = createdManager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");

			// Subscribed after the manager: once one of these ran, the manager has queued its update of the same event
			createdPlayer.MediaOpened += (_, _) => nativeOpenedSource.TrySetResult();
			createdPlayer.MediaFailed += (_, args) => nativeOpenedSource.TrySetException(new InvalidOperationException($"The clip did not open: {args.Error}."));
			createdPlayer.Source = clip;
			return (createdView, createdManager, createdPlayer);
		});
		await nativeOpenedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));

		await InvokeOnMainThreadAsync(() =>
		{
			// The updates that the open queued could set both values before the update under test does
			_ = dispatcher.TakeQueued();
			((IMediaElement)view).CurrentStateChanged(MediaElementState.Opening);
			((IMediaElement)view).Position = TimeSpan.FromSeconds(5);
			TimeSpan? reportedDuration = null;
			TimeSpan? reportedPosition = null;
			view.MediaOpened += (_, _) => (reportedDuration, reportedPosition) = (view.Duration, view.Position);

			// Act
			WinMediaReflection.Invoke(manager, "OnMediaElementMediaOpened", player, null);
			RunQueued(dispatcher);

			// Assert
			Assert.True(player.PlaybackSession.NaturalDuration > TimeSpan.Zero, "Precondition: the clip has a duration.");
			AotSafeAssert.Equal<TimeSpan?>(player.PlaybackSession.NaturalDuration, reportedDuration);
			AotSafeAssert.Equal<TimeSpan?>(player.PlaybackSession.Position, reportedPosition);
		});
	}

	// An app computes the aspect ratio of the video in its MediaOpened handler
	[Fact]
	public async Task MediaOpenedIsRaisedAfterTheVideoSizeThatWasReportedBeforeIt()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			((IMediaElement)view).MediaWidth = 1;
			var widthsWhenOpened = new List<int>();
			view.MediaOpened += (_, _) => widthsWhenOpened.Add(view.MediaWidth);

			// Act
			WinMediaReflection.Invoke(manager, "OnNaturalVideoSizeChanged", player.PlaybackSession, null);
			WinMediaReflection.Invoke(manager, "OnMediaElementMediaOpened", player, null);

			// Assert
			AotSafeAssert.Empty(widthsWhenOpened);

			// Act
			RunQueued(dispatcher);

			// Assert
			// A player without media answers with the width 0
			AotSafeAssert.SequenceEqual([0], widthsWhenOpened);
		});
	}

	[Fact]
	public async Task MediaOpenedHandlerReadsTheSizeOfTheOpenedVideo()
	{
		// Arrange
		SetupWindowsBuilder();
		// A machine that renders no video raises no NaturalVideoSizeChanged when the media opens
		await RequireVideoRenderingAsync();
		var fixture = await CreateManagerAsync();
		(int Width, int Height)? sizeWhenOpened = null;
		fixture.View.MediaOpened += (_, _) => sizeWhenOpened = (fixture.View.MediaWidth, fixture.View.MediaHeight);

		// Act
		await OpenAsync(fixture.View, VideoSource, fixture.Manager);

		// Assert
		AotSafeAssert.Equal<(int, int)?>((WinMediaAssets.VideoWidth, WinMediaAssets.VideoHeight), sizeWhenOpened);
	}

	// The native MediaOpened arrives on a worker thread, so the handler queues all it does for the opened media: the duration, a Play() that came
	// while the source was loading, the MediaOpened of the view and the metadata. If the MediaElement's handler is disconnected before the queue
	// runs (the user leaves the page while the media is opening; an unloaded MauiMediaElement is disposed at once: MediaPlayer.Dispose,
	// SetMediaPlayer(null)), the queued update finds no player. The manager and the platform view are built as MediaElementHandler builds them,
	// around a dispatcher that reports a worker thread and hands the queued update to the test, which runs it inside Record.Exception: on the
	// real dispatcher queue an exception ends the app (microsoft-ui-xaml#8940). No media is decoded: the handler is called as the event would.
	[Fact]
	public async Task QueuedUpdateOfOpenedMediaThatRunsAfterThePlatformViewWasDisposedDoesNothing()
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new MediaElement();
			var manager = new WinMediaManager(MauiContext, view, dispatcher);
			var platformView = new WinMediaView(manager.CreatePlatformView());
			RegisterCleanup(() =>
			{
				manager.Dispose();
				platformView.Dispose();
				view.Dispose();
			});

			var openedCount = 0;
			view.MediaOpened += (_, _) => openedCount++;
			manager.Play();

			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			WinMediaReflection.Invoke(manager, "OnMediaElementMediaOpened", player, null);
			var queuedUpdates = dispatcher.TakeQueued();
			Assert.NotEmpty(queuedUpdates);

			manager.Dispose();
			platformView.Dispose();

			// Act
			var exceptions = queuedUpdates.Select(static runQueuedUpdate => Record.Exception(runQueuedUpdate)).ToArray();

			// Assert
			Assert.All(exceptions, Assert.Null);
			Assert.DoesNotContain(loggerFactory.Entries, static entry => entry.Level >= LogLevel.Warning);
			Assert.Equal(0, openedCount);
			Assert.Equal(TimeSpan.Zero, view.Duration);
			Assert.Null(WinMediaReflection.GetField<object?>(manager, "metadata"));
		});
	}

	// The same for a position update that had to be queued (a Seek off the UI thread). The clip is opened on the native player directly: the
	// manager's own source update would wait for the dispatcher that this test holds. DispatchAsync hands an exception of the queued update to the
	// task it returns, so a failing update shows in the Seek task, not in the queued action.
	[Fact]
	public async Task QueuedSeekUpdateThatRunsAfterThePlatformViewWasDisposedDoesNothing()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);
		var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var (manager, platformView) = await InvokeOnMainThreadAsync(() =>
		{
			var view = new MediaElement();
			var createdManager = new WinMediaManager(MauiContext, view, dispatcher);
			var createdPlatformView = new WinMediaView(createdManager.CreatePlatformView());
			var clip = WinMediaAssets.NewPlaybackItem(WinMediaAssets.VideoUri);
			RegisterCleanup(() =>
			{
				createdManager.Dispose();
				createdPlatformView.Dispose();
				view.Dispose();
				clip.Source.Dispose();
			});

			// Subscribed after the manager: when these run, the manager's handlers have run for the same event.
			var player = createdManager.PlayerElement!.MediaPlayer;
			player.MediaOpened += (_, _) => opened.TrySetResult();
			player.MediaFailed += (_, args) => opened.TrySetException(new InvalidOperationException($"The clip did not open: {args.Error}."));
			player.Source = clip;

			return (createdManager, createdPlatformView);
		});
		await opened.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));

		await InvokeOnMainThreadAsync(async () =>
		{
			// What the open queued (the duration, the metadata, the state and the video size) is not part of this test.
			_ = dispatcher.TakeQueued();

			// Act
			var seek = manager.Seek(TimeSpan.FromSeconds(1));
			var runQueuedUpdate = Assert.Single(dispatcher.TakeQueued(), IsNotPlayerEventUpdate);

			// MediaElementHandler.DisconnectHandler disposes the manager and the unloaded platform view.
			manager.Dispose();
			platformView.Dispose();

			// Assert
			Assert.Null(Record.Exception(runQueuedUpdate));
			await seek.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		});
	}

	// The same for the write of rate 1 that a Playing state at rate 0 queues. The manager's handler gets the session of a plain player that plays at
	// rate 0, so the write the guard must stop stays observable: that player outlives the manager's platform view, and its rate must stay 0.
	[Fact]
	public async Task QueuedRateWriteThatRunsAfterThePlatformViewWasDisposedDoesNothing()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequirePlayAtZeroRateAsync();
		var (plain, failure) = await WinMediaPlainPlayer.OpenAsync(WinMediaAssets.VideoUri, TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await using (plain)
		{
			Assert.True(failure is null, $"A plain MediaPlayer did not open the clip: {failure}");
			var session = plain.Player.PlaybackSession;
			plain.Player.IsLoopingEnabled = true;
			plain.Player.PlaybackRate = 0;
			plain.Player.Play();
			await WaitUntilAsync(() => session.PlaybackState is MediaPlaybackState.Playing, "The plain player did not report Playing at rate 0.");
			var dispatcher = new WinMediaCapturingDispatcher();

			await InvokeOnMainThreadAsync(() =>
			{
				var view = new MediaElement();
				var manager = new WinMediaManager(MauiContext, view, dispatcher);
				var platformView = new WinMediaView(manager.CreatePlatformView());
				RegisterCleanup(() =>
				{
					manager.Dispose();
					platformView.Dispose();
					view.Dispose();
				});
				Assert.Equal(0, session.PlaybackRate);

				// Act
				WinMediaReflection.Invoke(manager, "OnPlaybackSessionPlaybackStateChanged", session, null);
				var queuedWrite = Assert.Single(dispatcher.TakeQueued(), IsNotPlayerEventUpdate);

				// MediaElementHandler.DisconnectHandler disposes the manager and the unloaded platform view.
				manager.Dispose();
				platformView.Dispose();

				// Assert
				Assert.Null(Record.Exception(queuedWrite));
				Assert.Equal(0, session.PlaybackRate);
			});
		}
	}

	// The same for the update of Speed that a rate event queues: when it runs, it reads the rate of the session again, which the disposal closed.
	[Fact]
	public async Task QueuedSpeedUpdateThatRunsAfterThePlatformViewWasDisposedDoesNothing()
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new MediaElement();
			var manager = new WinMediaManager(MauiContext, view, dispatcher);
			var platformView = new WinMediaView(manager.CreatePlatformView());
			RegisterCleanup(() =>
			{
				manager.Dispose();
				platformView.Dispose();
				view.Dispose();
			});

			var session = manager.PlayerElement?.MediaPlayer.PlaybackSession ?? throw new InvalidOperationException("The manager created no player.");

			// Without a handler the view's Speed does not reach the session, so the event of the session's rate 1 queues an update of Speed.
			view.Speed = 2;
			WinMediaReflection.Invoke(manager, "OnPlaybackSessionPlaybackRateChanged", session, null);
			var queuedUpdate = Assert.Single(dispatcher.TakeQueued());

			// MediaElementHandler.DisconnectHandler disposes the manager and the unloaded platform view.
			manager.Dispose();
			platformView.Dispose();

			Assert.Null(Record.Exception(queuedUpdate));
			Assert.Equal(2, view.Speed);
		});
	}

	// The state is read when the update runs, so what the app did while it waited in the queue is not overwritten with an older state
	[Fact]
	public async Task QueuedStateUpdateReportsTheStateThatThePlayerHasWhenItRuns()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var (plain, failure) = await WinMediaPlainPlayer.OpenAsync(new Uri(clip), TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds), static player => player.IsVideoFrameServerEnabled = true);
		await using (plain)
		{
			Assert.True(failure is null, $"A plain MediaPlayer did not open the clip: {failure}");
			var session = plain.Player.PlaybackSession;
			plain.Player.IsLoopingEnabled = true;
			plain.Player.Play();
			await WaitUntilAsync(() => session.PlaybackState is MediaPlaybackState.Playing, "The plain player did not start playing.");
			var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);
			var (view, manager, _) = await InvokeOnMainThreadAsync(() => CreateManagerWithDispatcher(dispatcher));
			WinMediaReflection.Invoke(manager, "OnPlaybackSessionPlaybackStateChanged", session, null);

			// Act
			plain.Player.Pause();
			await WaitUntilAsync(() => session.PlaybackState is MediaPlaybackState.Paused, "The plain player did not pause.");
			await InvokeOnMainThreadAsync(() => RunQueued(dispatcher));

			// Assert
			Assert.Equal(MediaElementState.Paused, view.CurrentState);
		}
	}

	// The event of a Playing that still waits for the UI thread when Stop() is called must not overwrite Stopped
	[Fact]
	public async Task QueuedStateUpdateDoesNotOverwriteTheStateOfAStop()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var (plain, failure) = await WinMediaPlainPlayer.OpenAsync(new Uri(clip), TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds), static player => player.IsVideoFrameServerEnabled = true);
		await using (plain)
		{
			Assert.True(failure is null, $"A plain MediaPlayer did not open the clip: {failure}");
			var session = plain.Player.PlaybackSession;
			plain.Player.IsLoopingEnabled = true;
			plain.Player.Play();
			await WaitUntilAsync(() => session.PlaybackState is MediaPlaybackState.Playing, "The plain player did not start playing.");
			var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);
			var (view, manager, _) = await InvokeOnMainThreadAsync(() => CreateManagerWithDispatcher(dispatcher));
			WinMediaReflection.Invoke(manager, "OnPlaybackSessionPlaybackStateChanged", session, null);
			var queuedUpdates = dispatcher.TakeQueued();
			plain.Player.Pause();
			await WaitUntilAsync(() => session.PlaybackState is MediaPlaybackState.Paused, "The plain player did not pause.");

			// Act
			await InvokeOnMainThreadAsync(() =>
			{
				manager.Stop();
				foreach (var runQueuedUpdate in queuedUpdates)
				{
					runQueuedUpdate();
				}
			});

			// Assert
			Assert.Equal(MediaElementState.Stopped, view.CurrentState);
		}
	}

	// The user can play again with the transport controls before a busy UI thread has handled the pause of Stop(). The native player is played
	// directly, as those controls do.
	[Fact]
	public async Task NativePlayBeforeTheQueuedPauseOfAStopIsHandledIsReported()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = WinMediaAssets.NewPlaybackItem(new Uri(await FindClipThatPlaysAsync()));

		// Registered before the manager's cleanup, so it runs after the player was disposed
		RegisterCleanup(clip.Source.Dispose);
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);
		var (view, manager, player) = await InvokeOnMainThreadAsync(() =>
		{
			var (createdView, createdManager, _) = CreateManagerWithDispatcher(dispatcher);
			var createdPlayer = createdManager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			createdPlayer.IsVideoFrameServerEnabled = true;
			createdPlayer.IsLoopingEnabled = true;
			createdPlayer.AutoPlay = true;

			// Given to the player directly: a source update of the manager would wait for the updates that the dispatcher holds back
			createdPlayer.Source = clip;
			return (createdView, createdManager, createdPlayer);
		});
		var session = player.PlaybackSession;
		await WaitUntilAsync(() => session.PlaybackState is MediaPlaybackState.Playing, "The native player did not start playing.");

		// Act
		await InvokeOnMainThreadAsync(() => manager.Stop());
		await WaitUntilAsync(() => session.PlaybackState is MediaPlaybackState.Paused, "The native player did not pause on Stop().");

		// The player's own event of the pause can still be on its way, and would then arrive after the play below
		WinMediaReflection.Invoke(manager, "OnPlaybackSessionPlaybackStateChanged", session, null);

		// Assert
		Assert.Equal(MediaElementState.Stopped, view.CurrentState);

		// Act
		player.Play();
		await WaitUntilAsync(() => session.PlaybackState is MediaPlaybackState.Playing, "The native player did not play again after Stop().");
		await InvokeOnMainThreadAsync(() => RunQueued(dispatcher));

		// Assert
		Assert.Equal(MediaElementState.Playing, view.CurrentState);
	}

	// A playlist app that already started its next media must not get the events of the previous one. The update is run once before that, to show
	// that it raises the event.
	[Theory]
	[InlineData("OnMediaElementMediaOpened")]
	[InlineData("OnMediaElementMediaEnded")]
	[InlineData("OnPlaybackSessionSeekCompleted")]
	public async Task QueuedEventThatRunsAfterANewerSourceStartedIsNotRaised(string handlerName)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(async () =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			object sender = IsPlayerHandler(handlerName) ? player : player.PlaybackSession;
			var raisedCount = 0;
			view.MediaOpened += (_, _) => raisedCount++;
			view.MediaEnded += (_, _) => raisedCount++;
			view.SeekCompleted += (_, _) => raisedCount++;

			// Act
			WinMediaReflection.Invoke(manager, handlerName, sender, null);
			RunQueued(dispatcher);

			// Assert
			Assert.Equal(1, raisedCount);

			// Arrange
			((IMediaElement)view).Duration = TimeSpan.FromSeconds(1);
			WinMediaReflection.Invoke(manager, handlerName, sender, null);
			var runQueuedUpdate = Assert.Single(dispatcher.TakeQueued());

			// Act
			var newerSourceUpdateTask = manager.UpdateSource();
			runQueuedUpdate();

			// Assert
			Assert.Equal(1, raisedCount);
			Assert.Equal(TimeSpan.FromSeconds(1), view.Duration);

			RunQueued(dispatcher);
			await newerSourceUpdateTask;
		});
	}

	// An app that moves on to its next item in MediaEnded would skip the item that loads if the end of the previous media were reported meanwhile
	[Theory]
	[InlineData("OnMediaElementMediaOpened")]
	[InlineData("OnMediaElementMediaEnded")]
	[InlineData("OnPlaybackSessionSeekCompleted")]
	public async Task EventOfThePreviousMediaWhileANewerSourceLoadsIsNotRaised(string handlerName)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(async () =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			object sender = IsPlayerHandler(handlerName) ? player : player.PlaybackSession;
			var raisedCount = 0;
			view.MediaOpened += (_, _) => raisedCount++;
			view.MediaEnded += (_, _) => raisedCount++;
			view.SeekCompleted += (_, _) => raisedCount++;
			((IMediaElement)view).Duration = TimeSpan.FromSeconds(1);

			// Without it a new source pauses the previous media at once
			view.ShouldAutoPlay = true;

			// The update waits for its first step, which the test holds back: the player still has the previous media
			var newerSourceUpdateTask = manager.UpdateSource().AsTask();
			var queuedSourceUpdateSteps = dispatcher.TakeQueued();

			// Act
			WinMediaReflection.Invoke(manager, handlerName, sender, null);
			RunQueued(dispatcher);

			// Assert
			Assert.Equal(0, raisedCount);
			Assert.Equal(TimeSpan.FromSeconds(1), view.Duration);

			// Arrange
			foreach (var runStep in queuedSourceUpdateSteps)
			{
				runStep();
			}

			RunQueued(dispatcher);
			await newerSourceUpdateTask;

			// Act
			WinMediaReflection.Invoke(manager, handlerName, sender, null);
			RunQueued(dispatcher);

			// Assert
			Assert.Equal(1, raisedCount);
		});
	}

	// The player can report new media on a worker thread before the call that gives it the media returns
	[Fact]
	public async Task EventThatArrivesWhileThePlayerIsGivenItsMediaIsRaised()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(async () =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			var endedCount = 0;
			view.MediaEnded += (_, _) => endedCount++;

			// The update waits for its first step, which the test holds back: the player has no media of this update yet
			var sourceUpdateTask = manager.UpdateSource().AsTask();
			var queuedSourceUpdateSteps = dispatcher.TakeQueued();
			var version = WinMediaReflection.GetField<int>(manager, "sourceUpdateVersion");
			Action raiseEventOfTheNewMedia = () => WinMediaReflection.Invoke(manager, "OnMediaElementMediaEnded", player, null);

			// Act
			WinMediaReflection.Invoke(manager, "GivePlayerMedia", version, raiseEventOfTheNewMedia);
			RunQueued(dispatcher);

			// Assert
			Assert.Equal(1, endedCount);

			foreach (var runStep in queuedSourceUpdateSteps)
			{
				runStep();
			}

			RunQueued(dispatcher);
			await sourceUpdateTask;
		});
	}

	// The user can pause the previous media while the next source loads, and no later event would report that state
	[Theory]
	[InlineData("OnPlaybackSessionPlaybackStateChanged")]
	[InlineData("OnNaturalVideoSizeChanged")]
	public async Task StateOrVideoSizeThatThePlayerReportsWhileANewerSourceLoadsIsApplied(string handlerName)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(async () =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var session = manager.PlayerElement?.MediaPlayer.PlaybackSession ?? throw new InvalidOperationException("The manager created no player.");

			// The session of a player without media answers with None and 0 x 0. Without ShouldAutoPlay the new source would pause the player.
			((IMediaElement)view).CurrentStateChanged(MediaElementState.Playing);
			((IMediaElement)view).MediaWidth = 1;
			view.ShouldAutoPlay = true;
			var newerSourceUpdateTask = manager.UpdateSource().AsTask();
			var queuedSourceUpdateSteps = dispatcher.TakeQueued();

			// Act
			WinMediaReflection.Invoke(manager, handlerName, session, null);
			RunQueued(dispatcher);

			// Assert
			var isApplied = handlerName is "OnNaturalVideoSizeChanged" ? view.MediaWidth is 0 : view.CurrentState is MediaElementState.None;
			Assert.True(isApplied, $"CurrentState is {view.CurrentState} and MediaWidth is {view.MediaWidth}.");

			foreach (var runStep in queuedSourceUpdateSteps)
			{
				runStep();
			}

			RunQueued(dispatcher);
			await newerSourceUpdateTask;
		});
	}

	// An app sets properties of the MediaElement in the handlers of its events, which only the UI thread may do
	[Theory]
	[InlineData("OnMediaElementMediaOpened")]
	[InlineData("OnMediaElementMediaEnded")]
	[InlineData("OnPlaybackSessionSeekCompleted")]
	public async Task EventThatThePlayerRaisesOnAWorkerThreadIsRaisedOnTheUiThread(string handlerName)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync();
		var player = fixture.Player ?? throw new InvalidOperationException("The manager created no player.");
		var isRaisedOnTheUiThreadSource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnRaised(object? sender, EventArgs e) => isRaisedOnTheUiThreadSource.TrySetResult(!TestDispatcher.Current.IsDispatchRequired);
		fixture.View.MediaOpened += OnRaised;
		fixture.View.MediaEnded += OnRaised;
		fixture.View.SeekCompleted += OnRaised;

		// Act
		await Task.Run(() => WinMediaReflection.Invoke(fixture.Manager, handlerName, IsPlayerHandler(handlerName) ? player : player.PlaybackSession, null));

		// Assert
		Assert.True(await isRaisedOnTheUiThreadSource.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds)));
	}

	// SeekTo reports the position it asked for, and the player can settle elsewhere. An app that shows Position when the seek has completed must get
	// the player's. A network stream often still buffers then.
	[Theory]
	[InlineData(MediaElementState.Paused)]
	[InlineData(MediaElementState.Buffering)]
	public async Task PositionIsThatOfThePlayerWhenSeekCompletedIsRaised(MediaElementState state)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			((IMediaElement)view).CurrentStateChanged(state);
			((IMediaElement)view).Position = TimeSpan.FromSeconds(5);
			var reportedPositions = new List<TimeSpan>();
			view.SeekCompleted += (_, _) => reportedPositions.Add(view.Position);

			// Act
			WinMediaReflection.Invoke(manager, "OnPlaybackSessionSeekCompleted", player.PlaybackSession, null);
			RunQueued(dispatcher);

			// Assert
			AotSafeAssert.SequenceEqual([TimeSpan.Zero], reportedPositions);
		});
	}

	// Only MediaOpened and a source update catch what a handler throws. The remarks of Source tell apps to catch in the handlers of the other events.
	[Theory]
	[InlineData("OnMediaElementMediaEnded")]
	[InlineData("OnPlaybackSessionSeekCompleted")]
	public async Task ExceptionOfAMediaEndedOrSeekCompletedHandlerIsNotCaught(string handlerName)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (view, manager, _) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			var handlerException = new InvalidOperationException("The handler failed.");
			EventHandler throwHandlerException = (_, _) => throw handlerException;
			view.MediaEnded += throwHandlerException;
			view.SeekCompleted += throwHandlerException;
			WinMediaReflection.Invoke(manager, handlerName, IsPlayerHandler(handlerName) ? player : player.PlaybackSession, null);
			var runQueuedUpdate = Assert.Single(dispatcher.TakeQueued());

			// Act
			var exception = Record.Exception(runQueuedUpdate);

			// Assert
			// MAUI's WeakEventManager wraps it in a TargetInvocationException
			Assert.Same(handlerException, exception?.GetBaseException());
			GC.KeepAlive(throwHandlerException);
		});
	}

	// A playlist app that already started its next media must not get the failure of the previous one. A first failure is run before that, to show
	// that its update raises the event.
	[Fact]
	public async Task QueuedFailureThatRunsAfterANewerSourceStartedIsNotReported()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);
		var firstItem = WinMediaAssets.NewPlaybackItem(WinMediaAssets.CorruptUri);
		var secondItem = WinMediaAssets.NewPlaybackItem(WinMediaAssets.CorruptUri);

		// Registered before the manager's cleanup, so it runs after the player was disposed
		RegisterCleanup(() =>
		{
			firstItem.Source.Dispose();
			secondItem.Source.Dispose();
		});
		var reportedFailureCount = 0;
		EventHandler<MediaFailedEventArgs> countReportedFailure = (_, _) => reportedFailureCount++;
		var nativeFailureCount = 0;
		var (view, manager, player) = await InvokeOnMainThreadAsync(() =>
		{
			var (createdView, createdManager, _) = CreateManagerWithDispatcher(dispatcher);
			var createdPlayer = createdManager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			createdView.MediaFailed += countReportedFailure;

			// Subscribed after the manager: once this ran, the manager has queued its update of the same failure
			createdPlayer.MediaFailed += (_, _) => Interlocked.Increment(ref nativeFailureCount);
			createdPlayer.Source = firstItem;
			return (createdView, createdManager, createdPlayer);
		});
		await WaitUntilAsync(() => Volatile.Read(ref nativeFailureCount) > 0, "The first corrupt clip raised no MediaFailed.");

		// Act
		await InvokeOnMainThreadAsync(() => RunQueued(dispatcher));

		// Assert
		Assert.Equal(1, reportedFailureCount);

		// Arrange
		await InvokeOnMainThreadAsync(() => player.Source = secondItem);
		await WaitUntilAsync(() => Volatile.Read(ref nativeFailureCount) > 1, "The second corrupt clip raised no MediaFailed.");

		await InvokeOnMainThreadAsync(async () =>
		{
			var queuedUpdates = dispatcher.TakeQueued();

			// The first failure left Failed behind, so the check below starts from another state
			((IMediaElement)view).CurrentStateChanged(MediaElementState.Playing);

			// Act
			var newerSourceUpdateTask = manager.UpdateSource();
			foreach (var runQueuedUpdate in queuedUpdates)
			{
				runQueuedUpdate();
			}

			// Assert
			Assert.Equal(1, reportedFailureCount);
			Assert.NotEqual(MediaElementState.Failed, view.CurrentState);

			RunQueued(dispatcher);
			await newerSourceUpdateTask;
		});
		GC.KeepAlive(countReportedFailure);
	}

	// The failure of the previous media must not mark the source that still loads as failed
	[Fact]
	public async Task FailureOfThePreviousMediaWhileANewerSourceLoadsIsNotReported()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);
		var corruptItem = WinMediaAssets.NewPlaybackItem(WinMediaAssets.CorruptUri);

		// Registered before the manager's cleanup, so it runs after the player was disposed
		RegisterCleanup(corruptItem.Source.Dispose);
		var reportedFailureCount = 0;
		EventHandler<MediaFailedEventArgs> countReportedFailure = (_, _) => reportedFailureCount++;
		var nativeFailureSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var (view, player, newerSourceUpdateTask, queuedSourceUpdateSteps) = await InvokeOnMainThreadAsync(() =>
		{
			var (createdView, createdManager, _) = CreateManagerWithDispatcher(dispatcher);
			var createdPlayer = createdManager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			createdView.MediaFailed += countReportedFailure;

			// Subscribed after the manager: once this ran, the manager has queued its update of the same failure
			createdPlayer.MediaFailed += (_, _) => nativeFailureSource.TrySetResult();

			// The update waits for its first step, which the test holds back: the player still has the previous media
			var updateTask = createdManager.UpdateSource().AsTask();
			return (createdView, createdPlayer, updateTask, dispatcher.TakeQueued());
		});

		// Act
		await InvokeOnMainThreadAsync(() => player.Source = corruptItem);
		await nativeFailureSource.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await InvokeOnMainThreadAsync(() => RunQueued(dispatcher));

		// Assert
		Assert.Equal(0, reportedFailureCount);
		Assert.NotEqual(MediaElementState.Failed, view.CurrentState);

		await InvokeOnMainThreadAsync(async () =>
		{
			foreach (var runStep in queuedSourceUpdateSteps)
			{
				runStep();
			}

			RunQueued(dispatcher);
			await newerSourceUpdateTask;
		});
		GC.KeepAlive(countReportedFailure);
	}

	// The user leaves the page while the media opens, seeks or ends
	[Theory]
	[InlineData("OnPlaybackSessionPlaybackStateChanged")]
	[InlineData("OnNaturalVideoSizeChanged")]
	[InlineData("OnPlaybackSessionSeekCompleted")]
	[InlineData("OnMediaElementMediaEnded")]
	public async Task QueuedPlayerEventThatRunsAfterThePlatformViewWasDisposedDoesNothing(string handlerName)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (view, manager, platformView) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			((IMediaElement)view).CurrentStateChanged(MediaElementState.Playing);
			var seeksCompleted = 0;
			view.SeekCompleted += (_, _) => seeksCompleted++;
			WinMediaReflection.Invoke(manager, handlerName, IsPlayerHandler(handlerName) ? player : player.PlaybackSession, null);
			var queuedUpdates = dispatcher.TakeQueued();
			Assert.NotEmpty(queuedUpdates);

			// MediaElementHandler.DisconnectHandler disposes the manager and the unloaded platform view.
			manager.Dispose();
			platformView.Dispose();

			// Act
			var exceptions = queuedUpdates.Select(static runQueuedUpdate => Record.Exception(runQueuedUpdate)).ToArray();

			// Assert
			Assert.All(exceptions, Assert.Null);
			Assert.Equal(MediaElementState.Playing, view.CurrentState);
			Assert.Equal(0, seeksCompleted);
		});
	}

	// The user leaves the page while an event of the player arrives: Dispose has already changed the source version, which the state and the video size
	// event read, and the update runs after the platform view closed the player
	[Theory]
	[InlineData("OnPlaybackSessionPlaybackStateChanged")]
	[InlineData("OnNaturalVideoSizeChanged")]
	[InlineData("OnMediaElementMediaEnded")]
	[InlineData("OnPlaybackSessionSeekCompleted")]
	[InlineData("OnMediaElementMediaOpened")]
	public async Task PlayerEventThatArrivesWhileTheManagerIsDisposedDoesNothing(string handlerName)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (view, manager, platformView) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");
			var session = player.PlaybackSession;
			((IMediaElement)view).CurrentStateChanged(MediaElementState.Playing);
			((IMediaElement)view).MediaWidth = 1;
			var raisedEventCount = 0;
			EventHandler<MediaStateChangedEventArgs> countStateChange = (_, _) => raisedEventCount++;
			EventHandler countEvent = (_, _) => raisedEventCount++;
			view.StateChanged += countStateChange;
			view.MediaEnded += countEvent;
			view.SeekCompleted += countEvent;
			view.MediaOpened += countEvent;

			// Act
			manager.Dispose();
			WinMediaReflection.Invoke(manager, handlerName, IsPlayerHandler(handlerName) ? player : session, null);
			var queuedUpdates = dispatcher.TakeQueued();

			// Assert
			Assert.NotEmpty(queuedUpdates);

			// Act
			// Not before the handler: the state handler itself reads the session, which this closes
			platformView.Dispose();
			var exceptions = queuedUpdates.Select(static runQueuedUpdate => Record.Exception(runQueuedUpdate)).ToArray();

			// Assert
			Assert.All(exceptions, Assert.Null);
			Assert.Equal(MediaElementState.Playing, view.CurrentState);
			Assert.Equal(1, view.MediaWidth);
			Assert.Equal(0, raisedEventCount);
			GC.KeepAlive(countStateChange);
			GC.KeepAlive(countEvent);
		});
	}

	// While the app closes its last window, the player goes on raising events, and a queued update that reads a XAML object once WinUI has shut down
	// ends the app. A test cannot close that window, so this does not reproduce the shutdown: the updates run on a worker thread, where reading a
	// XAML object throws as well. Artwork is left out, because its poster is a XAML object.
	[Theory]
	[InlineData("OnPlaybackSessionPlaybackStateChanged")]
	[InlineData("OnNaturalVideoSizeChanged")]
	[InlineData("OnPlaybackSessionPlaybackRateChanged")]
	[InlineData("OnPlaybackSessionPositionChanged")]
	[InlineData("OnPlaybackSessionSeekCompleted")]
	[InlineData("OnMediaElementMediaOpened")]
	[InlineData("OnMediaElementMediaEnded")]
	[InlineData("OnMediaElementVolumeChanged")]
	[InlineData("OnMediaElementIsMutedChanged")]
	public async Task QueuedPlayerEventReadsNoXamlObjectDirectly(string handlerName)
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);
		var queuedUpdates = await InvokeOnMainThreadAsync(() =>
		{
			var (view, manager, platformView) = CreateManagerWithDispatcher(dispatcher);
			var player = manager.PlayerElement?.MediaPlayer ?? throw new InvalidOperationException("The manager created no player.");

			// Values that differ from the player's, so that the updates write them and the picture-in-picture handler of the platform view runs
			((IMediaElement)view).CurrentStateChanged(MediaElementState.Playing);
			((IMediaElement)view).MediaWidth = 1;
			((IMediaElement)view).MediaHeight = 1;
			((IMediaElement)view).Duration = TimeSpan.FromSeconds(1);
			((IMediaElement)view).Position = TimeSpan.FromSeconds(1);
			view.Speed = 2;
			view.Volume = 0.5;
			view.ShouldMute = true;
			platformView.ConnectMediaElement(view);

			WinMediaReflection.Invoke(manager, handlerName, IsPlayerHandler(handlerName) ? player : player.PlaybackSession, null);

			return dispatcher.TakeQueued();
		});
		Assert.NotEmpty(queuedUpdates);

		// Act
		var exceptions = await Task.Run(() => queuedUpdates.Select(static runQueuedUpdate => Record.Exception(runQueuedUpdate)).ToArray());

		// Assert
		Assert.All(exceptions, Assert.Null);

		// A failure of the metadata of opened media is only logged
		Assert.DoesNotContain(loggerFactory.Entries, static entry => entry.Level >= LogLevel.Warning);
	}

	[Fact]
	public async Task MediaOpenedWithoutPlayerIsIgnored()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		var fixture = await CreateManagerAsync();
		var opened = 0;
		fixture.View.MediaOpened += (_, _) => Interlocked.Increment(ref opened);

		// Act
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.PlayerElement = null;
			WinMediaReflection.Invoke(fixture.Manager, "OnMediaElementMediaOpened", fixture.Player, null);
		});

		// Assert
		Assert.Equal(0, opened);
	}

	[Theory]
	[InlineData(MediaElementState.Playing)]
	[InlineData(MediaElementState.Paused)]
	[InlineData(MediaElementState.Stopped)]
	public async Task UpdateStatusCopiesTheNativePositionInPlaybackStates(MediaElementState state)
	{
		// Arrange
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await SeekNativeAsync(fixture, 1);

		await InvokeOnMainThreadAsync(() =>
		{
			((IMediaElement)fixture.View).CurrentStateChanged(state);
			ResetPosition(fixture);

			// Act
			fixture.Manager.UpdateStatus();

			// Assert
			// The player is paused at about 1 s, so it does not move between the manager's read and ours.
			var nativePosition = fixture.Player!.PlaybackSession.Position;
			Assert.True(nativePosition > TimeSpan.Zero, "Precondition: the native player is not at the start.");
			Assert.True((nativePosition - fixture.View.Position).Duration() < TimeSpan.FromMilliseconds(50), $"MediaElement.Position is {fixture.View.Position}, the native position is {nativePosition}.");
		});
	}

	[Theory]
	[InlineData(MediaElementState.None)]
	[InlineData(MediaElementState.Opening)]
	[InlineData(MediaElementState.Buffering)]
	[InlineData(MediaElementState.Failed)]
	public async Task UpdateStatusKeepsThePositionInOtherStates(MediaElementState state)
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await SeekNativeAsync(fixture, 1);

		await InvokeOnMainThreadAsync(() =>
		{
			((IMediaElement)fixture.View).CurrentStateChanged(state);
			ResetPosition(fixture);

			fixture.Manager.UpdateStatus();

			Assert.Equal(TimeSpan.Zero, fixture.View.Position);
		});
	}

	[Fact]
	public async Task UpdateStatusWithoutPlayerKeepsThePosition()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await SeekNativeAsync(fixture, 1);

		await InvokeOnMainThreadAsync(() =>
		{
			((IMediaElement)fixture.View).CurrentStateChanged(MediaElementState.Playing);
			ResetPosition(fixture);
			fixture.Manager.PlayerElement = null;

			fixture.Manager.UpdateStatus();

			Assert.Equal(TimeSpan.Zero, fixture.View.Position);
		});
	}

	[Fact]
	public async Task UpdateStatusKeepsThePositionWhenThereIsNoApplication()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await SeekNativeAsync(fixture, 1);

		await InvokeOnMainThreadAsync(() =>
		{
			((IMediaElement)fixture.View).CurrentStateChanged(MediaElementState.Playing);
			ResetPosition(fixture);
			using var scope = new WinMediaApplicationScope();
			Application.Current = null;

			fixture.Manager.UpdateStatus();

			Assert.Equal(TimeSpan.Zero, fixture.View.Position);
		});
	}

	[Fact]
	public async Task UpdateStatusKeepsThePositionWhenTheApplicationHasNoWindow()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await SeekNativeAsync(fixture, 1);

		await InvokeOnMainThreadAsync(() =>
		{
			((IMediaElement)fixture.View).CurrentStateChanged(MediaElementState.Playing);
			ResetPosition(fixture);
			using var scope = new WinMediaApplicationScope();
			var application = new WinMediaFakeApplication();
			Assert.Empty(application.Windows);

			fixture.Manager.UpdateStatus();

			Assert.Equal(TimeSpan.Zero, fixture.View.Position);
		});
	}

	[Fact]
	public async Task UpdateStatusKeepsThePositionWhenTheLastWindowHasNoPlatformWindow()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await SeekNativeAsync(fixture, 1);

		await InvokeOnMainThreadAsync(() =>
		{
			((IMediaElement)fixture.View).CurrentStateChanged(MediaElementState.Playing);
			ResetPosition(fixture);
			using var scope = new WinMediaApplicationScope();
			var application = new WinMediaFakeApplication(() => new Window(new ContentPage()));
			var window = application.AddWindow();
			Assert.Null(window.Handler);

			fixture.Manager.UpdateStatus();

			// Media can play on while the app closes its window (#2067): ParentWindow.Exists is false because the window of the current page has no handler.
			Assert.Equal(TimeSpan.Zero, fixture.View.Position);
		});
	}

	[Fact]
	public async Task UpdateStatusKeepsThePositionWhenTheLastWindowHasNoPage()
	{
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await SeekNativeAsync(fixture, 1);

		await InvokeOnMainThreadAsync(() =>
		{
			((IMediaElement)fixture.View).CurrentStateChanged(MediaElementState.Playing);
			ResetPosition(fixture);
			using var scope = new WinMediaApplicationScope();
			var application = new WinMediaFakeApplication(() => new Window());
			application.AddWindow();

			Assert.Null(Record.Exception(() => fixture.Manager.UpdateStatus()));
			Assert.Equal(TimeSpan.Zero, fixture.View.Position);
		});
	}

	// An update that comes while Buffering is reported is dropped, as one of media that opens or buffers is. The manager's three session handlers
	// are detached so that only the test raises events, and no late native one can move the position.
	[Fact]
	public async Task PositionIsReadAgainWhenTheStateChangesAfterADroppedUpdate()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await OpenVideoAsync();
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "Paused was never reported after opening.");
		var session = fixture.Player!.PlaybackSession;
		await InvokeOnMainThreadAsync(() =>
		{
			DetachNativeStateHandler(fixture);
			DetachNativePositionHandlers(fixture);
			((IMediaElement)fixture.View).CurrentStateChanged(MediaElementState.Buffering);
		});

		await SeekNativeAsync(fixture, 1);
		await InvokeOnMainThreadAsync(() => WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPositionChanged", session, null));
		await FlushDispatcherAsync();
		Assert.Equal(TimeSpan.Zero, fixture.View.Position);

		// Act
		await InvokeOnMainThreadAsync(() => WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPlaybackStateChanged", session, null));

		// Assert
		await WaitUntilAsync(() => IsNear(fixture.View.Position, 1), () => $"MediaElement.Position is {fixture.View.Position} after the state changed.");
	}

	// The fixture's MediaElement has no handler, so nothing asks the manager for its status: only the session's events move the position. The
	// times between the changes are logged, not asserted: Windows chooses the pace.
	[Fact]
	public async Task PositionFollowsThePlayingMedia()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync();
		await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);
		var changeTimestamps = new ConcurrentQueue<long>();
		fixture.View.PositionChanged += (_, _) => changeTimestamps.Enqueue(Stopwatch.GetTimestamp());

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());

		// Assert
		await WaitUntilAsync(() => fixture.View.Position > TimeSpan.FromSeconds(0.3), () => $"MediaElement.Position is {fixture.View.Position} while {Path.GetFileName(clip)} plays.");

		foreach (var speed in (double[])[1, 2])
		{
			await SetSpeedAsync(fixture, speed);
			changeTimestamps.Clear();
			await Task.Delay(1500);
			var timestamps = changeTimestamps.ToArray();
			var millisecondsBetweenChanges = timestamps.Zip(timestamps.Skip(1), static (earlier, later) => Stopwatch.GetElapsedTime(earlier, later).TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture));
			Console.WriteLine($"[PositionFollowsThePlayingMedia] {Path.GetFileName(clip)} at Speed {speed.ToString(CultureInfo.InvariantCulture)}, milliseconds between PositionChanged events: {string.Join(", ", millisecondsBetweenChanges)}");
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SourceAfterPlayWithoutASourceWaitsForPlay(bool isPreviousSourceCleared)
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync();
		if (isPreviousSourceCleared)
		{
			await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);
			await SetSourceAsync(fixture.View, null, fixture.Manager);
		}

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);

		// Assert
		await AssertStaysAtTheStartAsync(fixture);

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());

		// Assert
		await WaitUntilAsync(() => fixture.View.Position > TimeSpan.FromSeconds(0.3), () => $"MediaElement.Position is {fixture.View.Position} after Play().");
	}

	// ShouldAutoPlayStartsPlaybackWhenTheMediaOpens needs a machine that renders video: this one proves everywhere that ShouldAutoPlay keeps the update
	// from pausing the player
	[Fact]
	public async Task SourceAfterPlayWithoutASourceStartsWithShouldAutoPlay()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync();
		await InvokeOnMainThreadAsync(() => fixture.View.ShouldAutoPlay = true);

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);

		// Assert
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.Position > TimeSpan.FromSeconds(0.3), () => $"The source is at {fixture.Player!.PlaybackSession.Position} with ShouldAutoPlay.");
	}

	[Fact]
	public async Task SourceThatReplacesPlayingMediaWaitsForPlay()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync();
		await OpenAndPlayAsync(fixture, clip);

		// Act
		await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);

		// Assert
		await AssertStaysAtTheStartAsync(fixture);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PlayRightAfterTheSourceIsSetStartsIt(bool isReplacingPlayingMedia)
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync();
		if (isReplacingPlayingMedia)
		{
			await OpenAndPlayAsync(fixture, clip);
		}

		var openedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaOpened += (_, _) => openedSource.TrySetResult();

		// Act
		await InvokeOnMainThreadAsync(async () =>
		{
			fixture.View.Source = MediaSource.FromFile(clip);
			var sourceUpdateTask = fixture.Manager.UpdateSource();
			fixture.Manager.Play();
			await sourceUpdateTask;
		});

		// Assert
		await openedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.Position > TimeSpan.FromSeconds(0.3), () => $"The new source is at {fixture.Player!.PlaybackSession.Position} after Play().");
	}

	[Fact]
	public async Task PauseAfterPlayOfALoadingSourceKeepsItPaused()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync();
		await OpenAndPlayAsync(fixture, clip);
		var openedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaOpened += (_, _) => openedSource.TrySetResult();

		// Act
		await InvokeOnMainThreadAsync(async () =>
		{
			fixture.View.Source = MediaSource.FromFile(clip);
			var sourceUpdateTask = fixture.Manager.UpdateSource();
			fixture.Manager.Play();
			fixture.Manager.Pause();
			await sourceUpdateTask;
		});

		// Assert
		await openedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
		await AssertStaysAtTheStartAsync(fixture);
	}

	// The Play() of the loading source is repeated once the media has opened, which must not undo what a MediaOpened handler asks for
	[Theory]
	[InlineData(MediaElementState.Paused)]
	[InlineData(MediaElementState.Stopped)]
	public async Task PauseOrStopInAMediaOpenedHandlerHasTheLastWord(MediaElementState requestedState)
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync();
		await OpenAndPlayAsync(fixture, clip);
		var requestedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaOpened += (_, _) =>
		{
			// An exception must fail this test, not only be logged
			try
			{
				if (requestedState is MediaElementState.Stopped)
				{
					fixture.Manager.Stop();
				}
				else
				{
					fixture.Manager.Pause();
				}

				requestedSource.TrySetResult();
			}
			catch (Exception exception)
			{
				requestedSource.TrySetException(exception);
			}
		};

		// Act
		await InvokeOnMainThreadAsync(async () =>
		{
			fixture.View.Source = MediaSource.FromFile(clip);
			var sourceUpdateTask = fixture.Manager.UpdateSource();
			fixture.Manager.Play();
			await sourceUpdateTask;
		});
		await requestedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));

		// Assert
		await WaitUntilTheOwnPlayerRestsInPausedAsync(fixture);
		await WaitUntilAsync(() => fixture.View.CurrentState == requestedState, () => $"CurrentState is {fixture.View.CurrentState} instead of {requestedState}.");
	}

	// The player raises its events on worker threads. Two threads that each set a property of the MediaElement for the first time corrupt the
	// Dictionary in which MAUI keeps its values, and a later read of any property then ends the app ("Operations that change non-concurrent
	// collections must have exclusive access"). That race is rare, so these tests check what prevents it: the thread that changes the properties.
	[Fact]
	public async Task OpeningMediaChangesTheStateOnTheUiThread()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		var fixture = await CreateManagerAsync();
		var raisedOffTheUiThread = new WinMediaOffUiThreadRecorder(fixture.View);

		// Act
		await OpenAsync(fixture.View, VideoSource, fixture.Manager);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "Paused was never reported after opening.");
		await FlushDispatcherAsync();

		// Assert
		Assert.Empty(raisedOffTheUiThread);
	}

	[Fact]
	public async Task OpeningAVideoChangesTheVideoSizeOnTheUiThread()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireVideoRenderingAsync();
		var fixture = await CreateManagerAsync();
		var raisedOffTheUiThread = new WinMediaOffUiThreadRecorder(fixture.View);

		// Act
		await OpenAsync(fixture.View, VideoSource, fixture.Manager);
		await WaitUntilAsync(() => fixture.View.MediaHeight == WinMediaAssets.VideoHeight, "MediaHeight did not follow the natural video size.");

		// Assert
		Assert.DoesNotContain(nameof(MediaElement.MediaWidth), raisedOffTheUiThread);
		Assert.DoesNotContain(nameof(MediaElement.MediaHeight), raisedOffTheUiThread);
	}

	// Needs no video renderer: a player without media answers with the size 0 x 0
	[Fact]
	public async Task VideoSizeThatAWorkerThreadReportsChangesOnTheUiThread()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync();
		var session = fixture.Player?.PlaybackSession ?? throw new InvalidOperationException("The manager created no player.");
		await InvokeOnMainThreadAsync(() =>
		{
			((IMediaElement)fixture.View).MediaWidth = 1;
			((IMediaElement)fixture.View).MediaHeight = 1;
		});
		var raisedOffTheUiThread = new WinMediaOffUiThreadRecorder(fixture.View);

		// Act
		await Task.Run(() => WinMediaReflection.Invoke(fixture.Manager, "OnNaturalVideoSizeChanged", session, null));
		await FlushDispatcherAsync();

		// Assert
		Assert.Equal(0, fixture.View.MediaWidth);
		Assert.Equal(0, fixture.View.MediaHeight);
		Assert.Empty(raisedOffTheUiThread);
	}

	[Fact]
	public async Task TheEndOfTheMediaChangesTheStateOnTheUiThread()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync(loop: false);
		var raisedOffTheUiThread = new WinMediaOffUiThreadRecorder(fixture.View);
		await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);
		var endedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaEnded += (_, _) => endedSource.TrySetResult();

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		// Not for Stopped, which is set before MediaEnded is raised
		await endedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));

		// Assert
		Assert.Empty(raisedOffTheUiThread);
	}

	// A playlist app starts its next media from MediaEnded, without a dispatch
	[Fact]
	public async Task SourceSetInAMediaEndedHandlerPlaysTheNextMedia()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var view = NewMediaElement();
		var handler = await ConnectAsync(view);
		var player = await GetPlayerAsync(handler);
		await InvokeOnMainThreadAsync(() => player.IsVideoFrameServerEnabled = true);
		var endedCount = 0;
		var openedCount = 0;
		var failedCount = 0;
		EventHandler setTheNextSource = (_, _) =>
		{
			if (Interlocked.Increment(ref endedCount) is 1)
			{
				view.Source = MediaSource.FromFile(clip);
				view.Play();
			}
		};
		EventHandler countOpened = (_, _) => Interlocked.Increment(ref openedCount);
		EventHandler<MediaFailedEventArgs> countFailed = (_, _) => Interlocked.Increment(ref failedCount);
		view.MediaEnded += setTheNextSource;
		view.MediaOpened += countOpened;
		view.MediaFailed += countFailed;
		await OpenAsync(view, MediaSource.FromFile(clip));

		// Act
		await InvokeOnMainThreadAsync(() => view.Play());

		// Assert
		await WaitUntilAsync(() => Volatile.Read(ref openedCount) > 1, "The source that the MediaEnded handler set never opened.");
		await WaitUntilAsync(() => Volatile.Read(ref endedCount) > 1, "The next media never played to its end.");
		Assert.Equal(0, Volatile.Read(ref failedCount));

		// MediaElement holds its handlers weakly, so a garbage collection would take these
		GC.KeepAlive(setTheNextSource);
		GC.KeepAlive(countOpened);
		GC.KeepAlive(countFailed);
	}

	// With ShouldAutoPlay the previous media plays on while the next source loads
	[Fact]
	public async Task EndOfThePreviousMediaWhileASlowSourceLoadsIsNotReported()
	{
		// Arrange
		SetupWindowsBuilder();
		var clip = await FindClipThatPlaysAsync();
		var video = WinMediaAssets.ReadVideoBytes();
		using var releaseNextSource = new ManualResetEventSlim();
		await using var server = new WinMediaHttpServer
		{
			Handler = request =>
			{
				if (request.Method is "HEAD")
				{
					releaseNextSource.Wait(TimeSpan.FromSeconds(30));
				}

				return WinMediaResponse.ServeBytes(request, video, "video/mp4");
			},
		}.Start();
		var fixture = await CreateFrameServerManagerAsync();
		var player = fixture.Player ?? throw new InvalidOperationException("The manager created no player.");
		await InvokeOnMainThreadAsync(() => fixture.View.ShouldAutoPlay = true);
		await OpenAndPlayAsync(fixture, clip);
		var openedCount = 0;
		var endedCount = 0;
		var nativeEndSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var nextSource = MediaSource.FromUri(server.UriFor("video.mp4"), new Dictionary<string, string> { ["X-Device-Test"] = "42" });

		try
		{
			// Act
			var sourceUpdateTask = SetSourceAsync(fixture.View, nextSource, fixture.Manager);
			await WaitUntilAsync(() => server.Requests.Any(static request => request.Method is "HEAD"), "The next source never measured its resource.");
			await InvokeOnMainThreadAsync(() =>
			{
				fixture.View.MediaOpened += (_, _) => Interlocked.Increment(ref openedCount);
				fixture.View.MediaEnded += (_, _) => Interlocked.Increment(ref endedCount);

				// Subscribed after the manager: once this ran, the manager has queued its update of the same end
				player.MediaEnded += (_, _) => nativeEndSource.TrySetResult();

				// The clip looped until now, so that it could not end before the next source started to load
				fixture.View.ShouldLoopPlayback = false;
				fixture.Manager.UpdateShouldLoopPlayback();
			});
			await nativeEndSource.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));
			await FlushDispatcherAsync();

			// Assert
			Assert.Equal(0, Volatile.Read(ref endedCount));

			// Act
			releaseNextSource.Set();
			await sourceUpdateTask.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));

			// Assert
			await WaitUntilAsync(() => Volatile.Read(ref openedCount) is 1, "The next source never reported that it opened.");
		}
		finally
		{
			releaseNextSource.Set();
		}
	}

	[Fact]
	public async Task MediaThatCannotBeOpenedChangesTheStateOnTheUiThread()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync();
		var raisedOffTheUiThread = new WinMediaOffUiThreadRecorder(fixture.View);
		var failedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaFailed += (_, _) => failedSource.TrySetResult();

		// Act
		await SetSourceAsync(fixture.View, MediaSource.FromFile(WinMediaAssets.CorruptPath), fixture.Manager);
		await failedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds));

		// Assert
		Assert.Empty(raisedOffTheUiThread);
	}

	// Without ShouldAutoPlay the update pauses the player, which must not report Paused for a MediaElement that never had a source
	[Fact]
	public async Task ManagerWithoutASourceReportsNoState()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateFrameServerManagerAsync();
		var reportedStates = new ConcurrentQueue<MediaElementState>();
		fixture.View.StateChanged += (_, e) => reportedStates.Enqueue(e.NewState);

		// Act
		await SetSourceAsync(fixture.View, null, fixture.Manager);

		// Assert
		Assert.False(
			await AssertHelpers.Wait(() => !reportedStates.IsEmpty, 1000, 50),
			$"Reported without a source: {string.Join(", ", reportedStates)}.");
	}

	// A seek that does not go through MediaElement.SeekTo, as the transport controls make one. The session raises PositionChanged on a worker
	// thread, and the manager queues the update on the UI thread, which is the only thread that may change the MediaElement.
	[Fact]
	public async Task PositionFollowsASeekOfThePausedPlayerOnTheUiThread()
	{
		// Arrange
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync(recordDispatches: true);
		var positionUpdatesBefore = fixture.Dispatcher!.PlayerEventDispatchCount;

		// Act
		await SeekNativeAsync(fixture, 1);

		// Assert
		await WaitUntilAsync(() => IsNear(fixture.View.Position, 1), () => $"MediaElement.Position is {fixture.View.Position} after a seek of the paused player to 1 s.");
		Assert.True(fixture.Dispatcher.PlayerEventDispatchCount > positionUpdatesBefore, "The position update was not queued on the dispatcher.");
	}

	[Fact]
	public async Task StopTakesThePositionBackToTheStart()
	{
		// Arrange
		SetupWindowsBuilder();

		var fixture = await OpenVideoAsync();
		await SeekNativeAsync(fixture, 1);
		await WaitUntilAsync(() => IsNear(fixture.View.Position, 1), () => $"Precondition: MediaElement.Position is {fixture.View.Position} after a seek to 1 s.");
		var positionWhenStopped = TimeSpan.Zero;
		fixture.View.StateChanged += (_, e) =>
		{
			if (e.NewState is MediaElementState.Stopped)
			{
				positionWhenStopped = fixture.View.Position;
			}
		};

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Stop());

		// Assert
		await WaitUntilAsync(() => fixture.View.Position == TimeSpan.Zero, () => $"MediaElement.Position is {fixture.View.Position} after Stop().");
		Assert.Equal(MediaElementState.Stopped, fixture.View.CurrentState);
		Assert.True(IsNear(positionWhenStopped, 1), $"MediaElement.Position was {positionWhenStopped} when Stopped was reported.");
	}

	[Fact]
	public async Task ClearingTheSourceResetsPositionAndDuration()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await OpenVideoAsync();
		await SeekNativeAsync(fixture, 1);
		await WaitUntilAsync(() => IsNear(fixture.View.Position, 1) && fixture.View.Duration > TimeSpan.Zero,
			() => $"Precondition: MediaElement.Position is {fixture.View.Position} and Duration is {fixture.View.Duration}.");

		// Act
		await SetSourceAsync(fixture.View, null, fixture.Manager);

		// Assert
		Assert.Equal(TimeSpan.Zero, fixture.View.Position);
		Assert.Equal(TimeSpan.Zero, fixture.View.Duration);
	}

	// The native player is not paused by Dispose and its platform view is still there, so only the unsubscription and the release of the player keep
	// the position from moving. Paused, which allows position updates, stays reported.
	[Fact]
	public async Task DisposedManagerNoLongerUpdatesThePosition()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await OpenVideoAsync(recordDispatches: true);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "Paused was never reported after opening.");
		var session = fixture.Player!.PlaybackSession;
		await InvokeOnMainThreadAsync(() => fixture.Manager.Dispose());
		await FlushDispatcherAsync();
		var positionUpdatesBefore = fixture.Dispatcher!.PlayerEventDispatchCount;
		var nativePositionChanges = 0;
		session.PositionChanged += (_, _) => Interlocked.Increment(ref nativePositionChanges);

		// Act
		await SeekNativeAsync(fixture, 1);
		await WaitUntilAsync(() => Volatile.Read(ref nativePositionChanges) > 0, "The seek raised no PositionChanged.");

		// Assert
		Assert.Equal(positionUpdatesBefore, fixture.Dispatcher.PlayerEventDispatchCount);

		// Act
		// An update that PositionChanged queued before Dispose runs after it
		await InvokeOnMainThreadAsync(() => WinMediaReflection.Invoke(fixture.Manager, "OnPlaybackSessionPositionChanged", session, null));
		await FlushDispatcherAsync();

		// Assert
		Assert.Equal(TimeSpan.Zero, fixture.View.Position);
	}

	// The update is run once before the disposal, to show that it reaches the position
	[Fact]
	public async Task QueuedPositionUpdateThatRunsAfterThePlatformViewWasDisposedDoesNothing()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher();

		await InvokeOnMainThreadAsync(() =>
		{
			var view = new MediaElement();
			var manager = new WinMediaManager(MauiContext, view, dispatcher);
			var platformView = new WinMediaView(manager.CreatePlatformView());
			RegisterCleanup(() =>
			{
				manager.Dispose();
				platformView.Dispose();
				view.Dispose();
			});

			var session = manager.PlayerElement?.MediaPlayer.PlaybackSession ?? throw new InvalidOperationException("The manager created no player.");
			((IMediaElement)view).CurrentStateChanged(MediaElementState.Playing);

			((IMediaElement)view).Position = TimeSpan.FromSeconds(5);
			WinMediaReflection.Invoke(manager, "OnPlaybackSessionPositionChanged", session, null);
			Assert.Single(dispatcher.TakeQueued())();
			Assert.Equal(TimeSpan.Zero, view.Position);

			((IMediaElement)view).Position = TimeSpan.FromSeconds(5);
			WinMediaReflection.Invoke(manager, "OnPlaybackSessionPositionChanged", session, null);
			var queuedUpdate = Assert.Single(dispatcher.TakeQueued());

			// Act
			manager.Dispose();
			platformView.Dispose();

			// Assert
			Assert.Null(Record.Exception(queuedUpdate));
			Assert.Equal(TimeSpan.FromSeconds(5), view.Position);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task OpeningAnUnusableSourceRaisesMediaFailedWithTheNativeErrorText(bool useCorruptFile)
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		await RequireMediaPlayerAsync();

		var states = new ConcurrentQueue<MediaElementState>();
		var fixture = await CreateManagerAsync(view => view.StateChanged += (_, e) => states.Enqueue(e.NewState));
		var failed = new TaskCompletionSource<MediaFailedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaFailed += (_, e) => failed.TrySetResult(e);

		// Registered after the manager's handler, so the manager's handler has already run when this reports what the platform said.
		var native = new TaskCompletionSource<(MediaPlayerError Error, string? ExtendedMessage, string ErrorMessage)>(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.Player!.MediaFailed += (_, args) => native.TrySetResult((args.Error, args.ExtendedErrorCode?.Message, args.ErrorMessage));

		// Registered after the manager's handler, so the manager has queued its update of the same state
		var closedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.Player.PlaybackSession.PlaybackStateChanged += (session, _) =>
		{
			if (session.PlaybackState is MediaPlaybackState.None)
			{
				closedSource.TrySetResult();
			}
		};

		// Act
		// Nothing listens on port 1, so the connection is refused.
		await SetSourceAsync(fixture.View, useCorruptFile
			? new FileMediaSource { Path = WinMediaAssets.CorruptPath }
			: new UriMediaSource { Uri = new Uri("http://127.0.0.1:1/never.mp4") }, fixture.Manager);

		var raised = await failed.Task.WaitAsync(TimeSpan.FromMilliseconds(refusedConnectionTimeoutMilliseconds));
		var (error, extendedMessage, errorMessage) = await native.Task.WaitAsync(TimeSpan.FromMilliseconds(refusedConnectionTimeoutMilliseconds));
		await closedSource.Task.WaitAsync(TimeSpan.FromMilliseconds(refusedConnectionTimeoutMilliseconds));
		await FlushDispatcherAsync();

		// Assert
		// The parts of the message depend on what the platform reported, so the expectation is rebuilt from the platform's own values.
		var expected = string.Join(", ", new[]
		{
			error.ToString(),
			extendedMessage is null ? string.Empty : $"Error code: {extendedMessage}",
			string.IsNullOrWhiteSpace(errorMessage) ? string.Empty : $"Error message: {errorMessage}",
		}.Where(part => part.Length > 0));
		Assert.Equal(expected, raised.ErrorMessage);
		Assert.Contains(loggerFactory.Entries, entry => entry.Level is LogLevel.Error && entry.Message == expected);

		// The platform also moves its own state to None after a failed open, which must not overwrite Failed
		Assert.Contains(MediaElementState.Failed, states);
		Assert.Equal(MediaElementState.Failed, fixture.View.CurrentState);
		Assert.Equal(TimeSpan.Zero, fixture.View.Duration);
		Assert.Equal(TimeSpan.Zero, fixture.View.Position);
	}

	[Fact]
	public async Task NextSourceAfterAFailedOneReportsItsStates()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireDecoderAsync();
		var fixture = await CreateManagerAsync();
		await SetSourceAsync(fixture.View, MediaSource.FromFile(WinMediaAssets.CorruptPath), fixture.Manager);
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Failed, "The corrupt file was never reported as Failed.");

		// Act
		await OpenAsync(fixture.View, VideoSource, fixture.Manager);

		// Assert
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, "The state of the next source was not reported after a failed one.");
	}

	[Fact]
	public Task MediaFailedMessageContainsTheErrorMessageThePlatformDelivered() =>
		AssertTheArmOfTheFirstFailureThatReachesItAsync(
			observation => !string.IsNullOrWhiteSpace(observation.ErrorMessage),
			"an ErrorMessage",
			observation => Assert.Contains($"Error message: {observation.ErrorMessage}", observation.Raised.ErrorMessage, StringComparison.Ordinal));

	[Fact]
	public Task MediaFailedMessageLeavesOutABlankErrorMessage() =>
		AssertTheArmOfTheFirstFailureThatReachesItAsync(
			observation => string.IsNullOrWhiteSpace(observation.ErrorMessage),
			"a blank ErrorMessage",
			observation => Assert.DoesNotContain("Error message:", observation.Raised.ErrorMessage, StringComparison.Ordinal));

	[Fact]
	public Task MediaFailedMessageContainsTheExtendedErrorCodeThePlatformDelivered() =>
		AssertTheArmOfTheFirstFailureThatReachesItAsync(
			observation => observation.ExtendedMessage is not null,
			"an ExtendedErrorCode",
			observation => Assert.Contains($"Error code: {observation.ExtendedMessage}", observation.Raised.ErrorMessage, StringComparison.Ordinal));

	[Fact]
	public Task MediaFailedMessageLeavesOutAMissingExtendedErrorCode() =>
		AssertTheArmOfTheFirstFailureThatReachesItAsync(
			observation => observation.ExtendedMessage is null,
			"no ExtendedErrorCode",
			observation => Assert.DoesNotContain("Error code:", observation.Raised.ErrorMessage, StringComparison.Ordinal));

	static bool IsNear(TimeSpan actual, double expectedSeconds, double toleranceSeconds = 0.35) =>
		Math.Abs(actual.TotalSeconds - expectedSeconds) <= toleranceSeconds;

	// The handlers of the player's own events get the player, those of its session get the session
	static bool IsPlayerHandler(string handlerName) => handlerName.StartsWith("OnMediaElement", StringComparison.Ordinal);

	// The player's events queue updates of their own, at any time
	static bool IsNotPlayerEventUpdate(Action action) => !WinMediaDispatcher.IsPlayerEventUpdate(action);

	static async Task PlayAsync(WinMediaManagerFixture fixture)
	{
		// A frame-server player plays without a video renderer
		if (fixture.Player?.IsVideoFrameServerEnabled is not true)
		{
			await RequireVideoRenderingAsync();
		}

		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await WaitUntilAsync(() => fixture.Player!.PlaybackSession.PlaybackState is MediaPlaybackState.Playing, "The native player never started playing.", decodeTimeoutMilliseconds);
	}

	// In one call on the UI thread, as the handler's mapper applies Speed: in between, a late rate event of the earlier Speed would find the
	// player still at that rate and take Speed back to it.
	static Task SetSpeedAsync(WinMediaManagerFixture fixture, double speed) => InvokeOnMainThreadAsync(() =>
	{
		fixture.View.Speed = speed;
		fixture.Manager.UpdateSpeed();
	});

	static void AssertInOrder(MediaElementState[] actual, params MediaElementState[] expected)
	{
		var index = 0;
		foreach (var state in actual)
		{
			if (index < expected.Length && state == expected[index])
			{
				index++;
			}
		}

		Assert.True(index == expected.Length, $"Expected the state sequence [{string.Join(", ", expected)}] as a subsequence of [{string.Join(", ", actual)}].");
	}

	static void DetachNativeStateHandler(WinMediaManagerFixture fixture) =>
		fixture.Player!.PlaybackSession.PlaybackStateChanged -= CreateSessionHandler(fixture, "OnPlaybackSessionPlaybackStateChanged");

	static void DetachNativePositionHandlers(WinMediaManagerFixture fixture)
	{
		fixture.Player!.PlaybackSession.PositionChanged -= CreateSessionHandler(fixture, "OnPlaybackSessionPositionChanged");
		fixture.Player.PlaybackSession.SeekCompleted -= CreateSessionHandler(fixture, "OnPlaybackSessionSeekCompleted");
	}

	static Windows.Foundation.TypedEventHandler<MediaPlaybackSession, object> CreateSessionHandler(WinMediaManagerFixture fixture, string methodName)
	{
		var handler = typeof(CommunityToolkit.Maui.Core.Views.MediaManager).GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic)
			?? throw new MissingMethodException(typeof(CommunityToolkit.Maui.Core.Views.MediaManager).FullName, methodName);

		return handler.CreateDelegate<Windows.Foundation.TypedEventHandler<MediaPlaybackSession, object>>(fixture.Manager);
	}

	// After the Play() and the pause of the test, the manager's own player either played and paused or never started, so a second spent in Paused
	// means it has settled.
	static Task WaitUntilTheOwnPlayerRestsInPausedAsync(WinMediaManagerFixture fixture)
	{
		var pausedFor = new Stopwatch();
		return WaitUntilAsync(() =>
		{
			if (fixture.Player!.PlaybackSession.PlaybackState is not MediaPlaybackState.Paused)
			{
				pausedFor.Reset();
				return false;
			}

			pausedFor.Start();
			return pausedFor.Elapsed >= TimeSpan.FromSeconds(1);
		}, "The player did not come to rest in Paused after Play() and the pause.");
	}

	static async Task OpenAndPlayAsync(WinMediaManagerFixture fixture, string clip)
	{
		await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await WaitUntilAsync(() => fixture.View.Position > TimeSpan.FromSeconds(0.3), "Precondition: the first source did not play.");
	}

	static async Task AssertStaysAtTheStartAsync(WinMediaManagerFixture fixture) =>
		Assert.False(
			await AssertHelpers.Wait(() => fixture.Player!.PlaybackSession.Position > TimeSpan.Zero, 2000, 50),
			"The source started by itself, without ShouldAutoPlay.");

	// Only plain players say which clip this machine plays, so that a toolkit regression cannot turn into a skip
	static async Task<string> FindClipThatPlaysAsync()
	{
		await RequireDecoderAsync();

		string? clipThatPlays = null;

		foreach (var path in (string[])[WinMediaAssets.VideoPath, WinMediaAssets.TonePath])
		{
			var (plain, failure) = await WinMediaPlainPlayer.OpenAsync(new Uri(path), TimeSpan.FromMilliseconds(decodeTimeoutMilliseconds), static player => player.IsVideoFrameServerEnabled = true);
			await using (plain)
			{
				if (failure is not null)
				{
					continue;
				}

				plain.Player.Play();
				if (await AssertHelpers.Wait(() => plain.Player.PlaybackSession.Position > TimeSpan.FromSeconds(0.3), 5000, 50))
				{
					clipThatPlays = path;
					break;
				}
			}
		}

		DeviceTestCapabilities.Require(
			DeviceTestCapabilities.MediaPlayback,
			clipThatPlays is not null,
			"This machine plays neither the test clip with a frame-server player nor the test tone, so no position moves.");
		return clipThatPlays;
	}

	// The seek raised PositionChanged, whose update copied the native position already. Taken back to the start in the same turn of the UI thread as
	// UpdateStatus, the position can only move through UpdateStatus.
	static void ResetPosition(WinMediaManagerFixture fixture) => ((IMediaElement)fixture.View).Position = TimeSpan.Zero;

	static async Task SeekNativeAsync(WinMediaManagerFixture fixture, double seconds)
	{
		fixture.Player!.PlaybackSession.Position = TimeSpan.FromSeconds(seconds);
		await WaitUntilAsync(() => IsNear(fixture.Player.PlaybackSession.Position, seconds), "The native position did not move.");
	}

	// Loops by default so that a slow machine cannot run into the end of the 2 s clip while a test waits.
	async Task<WinMediaManagerFixture> OpenVideoAsync(bool loop = true, Action<MediaElement>? configure = null, bool? dispatchRequired = null, bool recordDispatches = false,
		bool isVideoFrameServerEnabled = false)
	{
		await RequireDecoderAsync();

		// Not every machine plays the video clip with a frame-server player, and the tests that ask for one need only media that plays
		var source = isVideoFrameServerEnabled ? MediaSource.FromFile(await FindClipThatPlaysAsync()) : VideoSource;

		var fixture = await CreateManagerAsync(view =>
		{
			view.ShouldLoopPlayback = loop;
			configure?.Invoke(view);
		}, dispatchRequired: dispatchRequired, recordDispatches: recordDispatches);

		var player = fixture.Player ?? throw new InvalidOperationException("The manager created no player.");
		await InvokeOnMainThreadAsync(() =>
		{
			player.IsVideoFrameServerEnabled = isVideoFrameServerEnabled;
			fixture.Manager.UpdateShouldLoopPlayback();
		});
		await OpenAsync(fixture.View, source, fixture.Manager);
		return fixture;
	}

	// A frame-server player needs no video renderer
	async Task<WinMediaManagerFixture> CreateFrameServerManagerAsync(bool loop = true)
	{
		var fixture = await CreateManagerAsync(view => view.ShouldLoopPlayback = loop);
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.Player!.IsVideoFrameServerEnabled = true;
			fixture.Manager.UpdateShouldLoopPlayback();
		});
		return fixture;
	}

	async Task<FailureObservation> ObserveFailureAsync(string sourceName, MediaSource source)
	{
		var fixture = await CreateManagerAsync();
		var failed = new TaskCompletionSource<MediaFailedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.MediaFailed += (_, e) => failed.TrySetResult(e);

		// Registered after the manager's handler, so the manager's handler has already run when this reports what the platform delivered.
		var native = new TaskCompletionSource<(MediaPlayerError Error, string? ExtendedMessage, string ErrorMessage)>(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.Player!.MediaFailed += (_, args) => native.TrySetResult((args.Error, args.ExtendedErrorCode?.Message, args.ErrorMessage));

		await SetSourceAsync(fixture.View, source, fixture.Manager);

		// One of the sources is a refused connection, which needs the longer timeout.
		var raised = await failed.Task.WaitAsync(TimeSpan.FromMilliseconds(refusedConnectionTimeoutMilliseconds));
		var (error, extendedMessage, errorMessage) = await native.Task.WaitAsync(TimeSpan.FromMilliseconds(refusedConnectionTimeoutMilliseconds));
		Assert.StartsWith(error.ToString(), raised.ErrorMessage, StringComparison.Ordinal);
		return new FailureObservation(sourceName, raised, error, extendedMessage, errorMessage);
	}

	async Task AssertTheArmOfTheFirstFailureThatReachesItAsync(Func<FailureObservation, bool> reachesTheArm, string arm, Action<FailureObservation> assertTheArm)
	{
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var corrupt = File.ReadAllBytes(WinMediaAssets.CorruptPath);
		await using var server = new WinMediaHttpServer
		{
			Handler = request => request.Path == "/corrupt.mp4" ? WinMediaResponse.ServeBytes(request, corrupt, "video/mp4") : WinMediaResponse.NotFound(),
		}.Start();

		var delivered = new List<string>();
		foreach (var (name, create) in UnusableSources)
		{
			var observation = await ObserveFailureAsync(name, create(server));
			if (reachesTheArm(observation))
			{
				assertTheArm(observation);
				return;
			}

			delivered.Add($"{name}: {observation.Error}, ExtendedErrorCode {(observation.ExtendedMessage is null ? "null" : "set")}, ErrorMessage {(string.IsNullOrWhiteSpace(observation.ErrorMessage) ? "blank" : "set")}");
		}

		throw new SkipException($"The platform delivered {arm} for none of the unusable sources ({string.Join("; ", delivered)}), so this arm of OnMediaElementMediaFailed cannot be reached on this machine.");
	}

	// OnMediaElementMediaFailed builds the message from an ErrorMessage (blank or not) and an ExtendedErrorCode (null or not), and which unusable
	// source produces which arm is up to the platform. So each arm has its own test that uses the first of several unusable sources for which the
	// platform delivered that arm, and skips visibly when none did.
	sealed record FailureObservation(string SourceName, MediaFailedEventArgs Raised, MediaPlayerError Error, string? ExtendedMessage, string ErrorMessage);
}