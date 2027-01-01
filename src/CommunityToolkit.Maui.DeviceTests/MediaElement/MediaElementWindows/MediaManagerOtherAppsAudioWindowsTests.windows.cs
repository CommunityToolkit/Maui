using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Media.Services;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging;
using Windows.ApplicationModel;
using Windows.Media;
using Windows.Media.Control;
using Windows.Media.Playback;

namespace CommunityToolkit.Maui.DeviceTests;

// Most tests count the requests to pause in place of Windows. The others ask Windows, with the media session of the test app in the role of the other
// app, and only a person runs the one with a real other app.
[Category(TestCategory.MediaManagerWindows)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerOtherAppsAudioWindowsTests : WinMediaTestBase
{
	// The media session service runs out of process: an answer that never comes must end the test, not hang the run
	static readonly TimeSpan windowsAnswerTimeLimit = TimeSpan.FromSeconds(15);

	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix, false, 1.0, 1)]
	[InlineData(AudioInterruptionMode.DoNotMix, true, 1.0, 1)]
	[InlineData(AudioInterruptionMode.DoNotMix, false, 0.0, 1)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, false, 1.0, 1)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, true, 1.0, 0)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, false, 0.0, 0)]
	[InlineData(AudioInterruptionMode.MixWithOthers, false, 1.0, 0)]
	public async Task OtherAppsAreAskedToPauseOnlyOnceTheMediaPlaysInAModeThatStopsThem(AudioInterruptionMode mode, bool isMuted, double volume, int expectedRequestCount)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			view.AudioInterruptionMode = mode;
			view.ShouldMute = isMuted;
			view.Volume = volume;
		});
		var getPauseRequestCount = CountPauseRequests(fixture.Manager);

		// Act
		await ReportStateAsync(fixture, MediaElementState.Opening);
		await ReportStateAsync(fixture, MediaElementState.Buffering);
		await ReportStateAsync(fixture, MediaElementState.Paused);

		// Assert
		AotSafeAssert.Equal(0, getPauseRequestCount());

		// Act
		await ReportStateAsync(fixture, MediaElementState.Playing);

		// Assert
		AotSafeAssert.Equal(expectedRequestCount, getPauseRequestCount());
	}

	[Theory]
	[InlineData("Playing,Buffering,Playing", 1)]
	[InlineData("Playing,Playing", 1)]
	[InlineData("Playing,Paused,Playing", 2)]
	[InlineData("Playing,Stopped,Playing", 2)]
	// A new source
	[InlineData("Playing,Opening,Playing", 2)]
	public async Task OtherAppsAreAskedAgainOnlyWhenTheMediaStartsAgain(string states, int expectedRequestCount)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync(view => view.AudioInterruptionMode = AudioInterruptionMode.DoNotMix);
		var getPauseRequestCount = CountPauseRequests(fixture.Manager);

		// Act
		foreach (var state in states.Split(','))
		{
			await ReportStateAsync(fixture, Enum.Parse<MediaElementState>(state));
		}

		// Assert
		AotSafeAssert.Equal(expectedRequestCount, getPauseRequestCount());
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task MediaThatBecomesAudibleWhileItPlaysAsksOtherAppsToPause(bool isSilencedByMute)
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync(view =>
		{
			view.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			view.ShouldMute = isSilencedByMute;
			view.Volume = isSilencedByMute ? 1 : 0;
		});
		var getPauseRequestCount = CountPauseRequests(fixture.Manager);
		await ReportStateAsync(fixture, MediaElementState.Playing);
		AotSafeAssert.Equal(0, getPauseRequestCount());

		// Act
		await SetSilentAsync(fixture, isSilencedByMute, isSilent: false);

		// Assert
		AotSafeAssert.Equal(1, getPauseRequestCount());

		// Act
		await InvokeOnMainThreadAsync(() =>
		{
			fixture.View.Volume = 0.6;
			fixture.Manager.UpdateVolume();
		});

		// Assert
		AotSafeAssert.Equal(1, getPauseRequestCount());

		// Act
		await SetSilentAsync(fixture, isSilencedByMute, isSilent: true);
		await SetSilentAsync(fixture, isSilencedByMute, isSilent: false);

		// Assert
		AotSafeAssert.Equal(2, getPauseRequestCount());
	}

	[Fact]
	public async Task ChangingTheModeOfPlayingMediaAsksOtherAppsToPauseAtOnce()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateManagerAsync(view => view.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers);
		var getPauseRequestCount = CountPauseRequests(fixture.Manager);

		// Act
		await ReportStateAsync(fixture, MediaElementState.Playing);

		// Assert
		AotSafeAssert.Equal(0, getPauseRequestCount());

		// Act
		await ChangeModeAsync(fixture, AudioInterruptionMode.DoNotMix);

		// Assert
		AotSafeAssert.Equal(1, getPauseRequestCount());

		// Act
		await ChangeModeAsync(fixture, AudioInterruptionMode.InterruptWhenAudible);

		// Assert
		AotSafeAssert.Equal(1, getPauseRequestCount());

		// Act
		await ChangeModeAsync(fixture, AudioInterruptionMode.MixWithOthers);

		// Assert
		AotSafeAssert.Equal(1, getPauseRequestCount());

		// Act
		await ChangeModeAsync(fixture, AudioInterruptionMode.DoNotMix);

		// Assert
		AotSafeAssert.Equal(2, getPauseRequestCount());
	}

	[Fact]
	public async Task MediaElementThatIsShownAgainAsksOtherAppsToPauseOnlyOnceItPlays()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		// A MediaElement that was left while it played still says so when it gets a new manager
		var fixture = await CreateManagerAsync(view =>
		{
			view.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;
			((IMediaElement)view).CurrentStateChanged(MediaElementState.Playing);
		});
		var getPauseRequestCount = CountPauseRequests(fixture.Manager);

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.UpdateAudioInterruptionMode());

		// Assert
		AotSafeAssert.Equal(0, getPauseRequestCount());

		// Act
		await ReportStateAsync(fixture, MediaElementState.Playing);

		// Assert
		AotSafeAssert.Equal(1, getPauseRequestCount());
	}

	[Fact]
	public async Task UpdateOfOtherAppsAudioThatRunsAfterDisposeAsksNoOtherApp()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var dispatcher = new WinMediaCapturingDispatcher(isDispatchRequired: true);

		await InvokeOnMainThreadAsync(() =>
		{
			var (view, manager, platformView) = CreateManagerWithDispatcher(dispatcher);
			var getPauseRequestCount = CountPauseRequests(manager);
			view.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;
			manager.HasPlayerReportedState = true;
			((IMediaElement)view).CurrentStateChanged(MediaElementState.Playing);
			manager.UpdateAudioInterruptionMode();

			// Player events can queue other updates
			var queuedUpdate = Assert.Single(dispatcher.TakeQueued(), static action => action.Method.Name is nameof(MediaManager.UpdateOtherAppsAudio));

			// MediaElementHandler.DisconnectHandler disposes the manager and the unloaded platform view.
			manager.Dispose();
			platformView.Dispose();

			// Act
			queuedUpdate();

			// Assert
			AotSafeAssert.Equal(0, getPauseRequestCount());
		});
	}

	[Fact]
	public async Task NewManagerAsksOtherAppsToPauseThroughWindows()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();

		// Act
		var fixture = await CreateManagerAsync();

		// Assert
		Assert.Equal((Func<Task>)OtherAppsMedia.PauseAsync, fixture.Manager.PauseOtherAppsAsync);
	}

	[Fact]
	public async Task LoopingMediaAsksOtherAppsToPauseOnce()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await OpenQuietlyInDoNotMixAsync();
		var getPauseRequestCount = CountPauseRequests(fixture.Manager);
		var states = new ConcurrentQueue<MediaElementState>();
		fixture.View.StateChanged += (_, e) => states.Enqueue(e.NewState);
		var loopCount = 0;
		var previousPosition = TimeSpan.Zero;

		// Act
		await PlayAsync(fixture);
		await WaitUntilAsync(() =>
		{
			var position = fixture.Player!.PlaybackSession.Position;
			if (position < previousPosition)
			{
				loopCount++;
			}

			previousPosition = position;
			return loopCount >= 2;
		}, () => $"The media looped {loopCount} times, not twice. MediaElement states: {string.Join(", ", states)}.");
		await FlushDispatcherAsync();

		// Assert
		Assert.True(getPauseRequestCount() is 1, $"Other apps were asked {getPauseRequestCount()} times to pause, not once. MediaElement states: {string.Join(", ", states)}.");
	}

	[Fact]
	public async Task PlayingAgainAfterAPauseAsksOtherAppsToPauseAgain()
	{
		// Arrange
		SetupWindowsBuilder();
		var fixture = await OpenQuietlyInDoNotMixAsync();
		var getPauseRequestCount = CountPauseRequests(fixture.Manager);

		// Act
		await PlayAsync(fixture);

		// Assert
		await WaitUntilAsync(() => getPauseRequestCount() is 1, () => $"Other apps were asked {getPauseRequestCount()} times to pause, not once.");

		// Act
		await InvokeOnMainThreadAsync(() => fixture.Manager.Pause());
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Paused, () => $"MediaElement.CurrentState is {fixture.View.CurrentState}, not Paused.");
		await FlushDispatcherAsync();
		await PlayAsync(fixture);

		// Assert
		await WaitUntilAsync(() => getPauseRequestCount() is 2, () => $"Other apps were asked {getPauseRequestCount()} times to pause, not twice.");
	}

	[Fact]
	public async Task FailureToAskOtherAppsIsLoggedAndTheMediaPlaysOn()
	{
		// Arrange
		var loggerFactory = new WinMediaLoggerFactory();
		SetupWindowsBuilder(loggerFactory);
		var fixture = await OpenQuietlyInDoNotMixAsync();
		var failure = new InvalidOperationException("Windows did not answer.");
		fixture.Manager.PauseOtherAppsAsync = () => Task.FromException(failure);

		// Act
		await PlayAsync(fixture);

		// Assert
		await WaitUntilAsync(() => loggerFactory.Entries.Any(entry => ReferenceEquals(entry.Exception, failure)), "The failure to ask other apps to pause was not logged.");
		AotSafeAssert.Equal(LogLevel.Warning, Assert.Single(loggerFactory.Entries, entry => ReferenceEquals(entry.Exception, failure)).Level);
		AotSafeAssert.Equal(MediaPlaybackState.Playing, fixture.Player!.PlaybackSession.PlaybackState);
	}

	[Fact]
	public async Task PlayingMediaOfAnAppIsAskedToPause()
	{
		// Arrange
		SetupWindowsBuilder();
		var (fixture, session) = await PublishPlayingSystemMediaSessionAsync();

		// Act & Assert
		await WaitUntilAskedToPauseAsync(fixture, session);
	}

	[Fact]
	public async Task PausedMediaOfAnAppIsNotAskedToPause()
	{
		// Arrange
		SetupWindowsBuilder();
		var (fixture, session) = await PublishPlayingSystemMediaSessionAsync();
		await WaitUntilAskedToPauseAsync(fixture, session);
		var appId = session.SourceAppUserModelId;
		fixture.Player!.SystemMediaTransportControls.PlaybackStatus = MediaPlaybackStatus.Paused;

		// Read from the session manager that the toolkit keeps: it can get the change later than the one of this test
		var toolkitSessionManager = GetKeptSessionManager();
		await AssertionExtensions.AssertEventually(
			() =>
			{
				var statuses = toolkitSessionManager.GetSessions()
					.Where(toolkitSession => toolkitSession.SourceAppUserModelId == appId)
					.Select(static toolkitSession => toolkitSession.GetPlaybackInfo().PlaybackStatus)
					.ToArray();
				// Windows can still list sessions of earlier players as Closed, under the same app id
				return statuses.Any(static status => status is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
					&& statuses.All(static status => status is not GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
			},
			15000,
			250,
			"Windows did not show the media as paused.");
		var pauseRequestCount = 0;
		var playRequestedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.PauseRequested += (_, _) => Interlocked.Increment(ref pauseRequestCount);
		fixture.View.PlayRequested += (_, _) => playRequestedSource.TrySetResult();

		// Act
		await OtherAppsMedia.PauseAsync(OtherAppsMedia.IsThisApp).WaitAsync(windowsAnswerTimeLimit);

		// Assert
		// Windows raises the button events in order, so a pause request would arrive before this play request
		Assert.True(await WinMediaMediaSessions.Bounded(session.TryPlayAsync()), "The system refused the play command.");
		await playRequestedSource.Task.WaitAsync(windowsAnswerTimeLimit);
		await FlushDispatcherAsync();
		AotSafeAssert.Equal(0, pauseRequestCount);
	}

	[Fact]
	public async Task MediaOfThisAppIsNotAskedToPause()
	{
		// Arrange
		SetupWindowsBuilder();
		var (fixture, session) = await PublishPlayingSystemMediaSessionAsync();

		// Shows that Windows finds the session, so that a session that nobody finds can't pass this test
		await WaitUntilAskedToPauseAsync(fixture, session);
		var pauseRequestCount = 0;
		var playRequestedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		fixture.View.PauseRequested += (_, _) => Interlocked.Increment(ref pauseRequestCount);
		fixture.View.PlayRequested += (_, _) => playRequestedSource.TrySetResult();

		// Act
		// On a developer's PC this pauses the music that plays
		await OtherAppsMedia.PauseAsync().WaitAsync(windowsAnswerTimeLimit);

		// Assert
		var appId = session.SourceAppUserModelId;
		Assert.True(OtherAppsMedia.IsThisApp(appId), $"The app id of this app's media is \"{appId}\".");
		fixture.Player!.SystemMediaTransportControls.PlaybackStatus = MediaPlaybackStatus.Paused;
		Assert.True(await WinMediaMediaSessions.Bounded(session.TryPlayAsync()), "The system refused the play command.");
		await playRequestedSource.Task.WaitAsync(windowsAnswerTimeLimit);
		await FlushDispatcherAsync();
		AotSafeAssert.Equal(0, pauseRequestCount);
	}

	[Theory]
	[InlineData("en-US")]
	[InlineData("tr-TR")]
	public void OnlyIdsOfThisAppAreRecognized(string cultureName)
	{
		// Arrange
		var exeName = Path.GetFileName(Environment.ProcessPath) ?? throw new InvalidOperationException("The process has no path.");
		List<string> idsOfThisApp = [string.Empty, exeName, exeName.ToUpperInvariant()];
		List<string> idsOfOtherApps = ["Spotify.exe", "MSEdge", "308046B0AF4A39CB"];
		if (WinMediaPackaging.IsPackaged)
		{
			var familyName = Package.Current.Id.FamilyName;
			idsOfThisApp.Add($"{familyName}!App");
			idsOfOtherApps.Add($"{familyName}x!App");
		}

		var previousCulture = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo(cultureName);

			// Act
			var unrecognizedIds = idsOfThisApp.Where(static appId => !OtherAppsMedia.IsThisApp(appId)).ToArray();
			var mistakenIds = idsOfOtherApps.Where(OtherAppsMedia.IsThisApp).ToArray();

			// Assert
			AotSafeAssert.Empty(unrecognizedIds);
			AotSafeAssert.Empty(mistakenIds);
		}
		finally
		{
			CultureInfo.CurrentCulture = previousCulture;
		}
	}

	// Run it where another app can play media, such as a browser: it is the only test with a real other app
	[Fact]
	[Category(TestCategory.RequiresUserInteraction)]
	public async Task AnotherAppThatPlaysPausesWhenTheMediaStarts()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaSessionAsync();
		var fixture = await OpenQuietlyInDoNotMixAsync();
		var sessionManager = await WinMediaMediaSessions.Bounded(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
		GlobalSystemMediaTransportControlsSession? playingSession = null;
		TestRunnerLogger?.LogWarning("MANUAL STEP: play a video with sound in a browser within 60 seconds.");

		// Read twice a second at most: frequent reads of another app's state can end this process (https://github.com/microsoft/windows-rs/issues/3734)
		await AssertionExtensions.AssertEventually(
			() =>
			{
				playingSession = sessionManager.GetSessions().FirstOrDefault(static session => !OtherAppsMedia.IsThisApp(session.SourceAppUserModelId)
					&& session.GetPlaybackInfo().PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
				return playingSession is not null;
			},
			60000,
			500,
			"No other app played media.");
		var otherSession = playingSession ?? throw new InvalidOperationException("No other app played media.");

		// Act
		await PlayAsync(fixture);

		// Assert
		await AssertionExtensions.AssertEventually(
			() => otherSession.GetPlaybackInfo().PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused,
			10000,
			500,
			"The other app was not paused.");

		// The media must not pause itself: Windows could answer the request a moment later
		await Task.Delay(TimeSpan.FromSeconds(3));
		AotSafeAssert.Equal(MediaPlaybackState.Playing, fixture.Player!.PlaybackSession.PlaybackState);
	}

	// Call before anything plays
	static Func<int> CountPauseRequests(MediaManager manager)
	{
		var pauseRequestCount = 0;
		manager.PauseOtherAppsAsync = () =>
		{
			Interlocked.Increment(ref pauseRequestCount);
			return Task.CompletedTask;
		};

		return () => Volatile.Read(ref pauseRequestCount);
	}

	// Sets the state as the player's events do, without playing
	static Task ReportStateAsync(WinMediaManagerFixture fixture, MediaElementState state) =>
		InvokeOnMainThreadAsync(() =>
		{
			fixture.Manager.HasPlayerReportedState = true;
			((IMediaElement)fixture.View).CurrentStateChanged(state);
			fixture.Manager.UpdateOtherAppsAudio();
		});

	static Task ChangeModeAsync(WinMediaManagerFixture fixture, AudioInterruptionMode mode) =>
		InvokeOnMainThreadAsync(() =>
		{
			fixture.View.AudioInterruptionMode = mode;
			fixture.Manager.UpdateAudioInterruptionMode();
		});

	static async Task SetSilentAsync(WinMediaManagerFixture fixture, bool usesMute, bool isSilent)
	{
		var player = fixture.Player ?? throw new InvalidOperationException("The manager created no player.");
		var isNativeMuteChange = usesMute && player.IsMuted != isSilent;
		var muteReportedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnIsMutedChanged(MediaPlayer sender, object args) => muteReportedSource.TrySetResult();

		// Subscribed after the manager: when this runs, the manager has queued the copy of the player's mute to the MediaElement
		player.IsMutedChanged += OnIsMutedChanged;
		try
		{
			await InvokeOnMainThreadAsync(() =>
			{
				if (usesMute)
				{
					fixture.View.ShouldMute = isSilent;
					fixture.Manager.UpdateShouldMute();
				}
				else
				{
					fixture.View.Volume = isSilent ? 0 : 0.5;
					fixture.Manager.UpdateVolume();
				}
			});

			// That copy must not run after the next change of ShouldMute, which it would undo
			if (isNativeMuteChange)
			{
				await muteReportedSource.Task.WaitAsync(windowsAnswerTimeLimit);
			}

			// UpdateShouldMute always queues its update
			await FlushDispatcherAsync();
		}
		finally
		{
			player.IsMutedChanged -= OnIsMutedChanged;
		}
	}

	// A looping clip, opened and not playing yet
	async Task<WinMediaManagerFixture> OpenQuietlyInDoNotMixAsync()
	{
		var clip = await FindClipThatPlaysAsync();
		var fixture = await CreateFrameServerManagerAsync(view =>
		{
			view.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;
			view.Volume = 0.02;
		});
		await InvokeOnMainThreadAsync(() => fixture.Manager.UpdateVolume());
		await OpenAsync(fixture.View, MediaSource.FromFile(clip), fixture.Manager);
		return fixture;
	}

	static async Task PlayAsync(WinMediaManagerFixture fixture)
	{
		await InvokeOnMainThreadAsync(() => fixture.Manager.Play());
		await WaitUntilAsync(() => fixture.View.CurrentState is MediaElementState.Playing, () => $"MediaElement.CurrentState is {fixture.View.CurrentState}, not Playing.");
	}

	// The only media session that a test can publish: this app's, which plays the role of another app's where IsThisApp is the condition to pause
	async Task<(WinMediaManagerFixture Fixture, GlobalSystemMediaTransportControlsSession Session)> PublishPlayingSystemMediaSessionAsync()
	{
		await RequireMediaPlayerAsync();
		var token = $"test-{Guid.NewGuid():N}";
		var fixture = await CreateManagerAsync(view =>
		{
			view.MetadataTitle = token;
			view.MetadataArtist = token;
		});
		var session = await PublishSystemMediaSessionAsync(fixture, token);

		// In the CI logs: the id that IsThisApp has to recognize
		Console.WriteLine($"[OtherAppsMedia] The app id of this app's media is \"{session.SourceAppUserModelId}\".");
		return (fixture, session);
	}

	// Asks this app's session to pause, as that of another app. Again and again, because a lookup can miss a new session (CommunityToolkit/Maui#3519)
	static async Task WaitUntilAskedToPauseAsync(WinMediaManagerFixture fixture, GlobalSystemMediaTransportControlsSession session)
	{
		var view = fixture.View;
		var pauseRequestedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnPauseRequested(object? sender, EventArgs e) => pauseRequestedSource.TrySetResult();

		view.PauseRequested += OnPauseRequested;
		try
		{
			Exception? lastFailure = null;
			var tryCount = 0;
			var stopwatch = Stopwatch.StartNew();
			do
			{
				tryCount++;
				try
				{
					await OtherAppsMedia.PauseAsync(OtherAppsMedia.IsThisApp).WaitAsync(windowsAnswerTimeLimit);
				}
				catch (Exception ex)
				{
					lastFailure = ex;
				}

				await Task.Delay(250);
			}
			while (!pauseRequestedSource.Task.IsCompleted && stopwatch.Elapsed < windowsAnswerTimeLimit);

			if (!pauseRequestedSource.Task.IsCompleted)
			{
				Assert.Fail($"Windows did not ask this app to pause. Last failure: {lastFailure?.ToString() ?? "none"}. Sessions: {await WinMediaMediaSessions.DescribeSessionsAsync()}.");
			}

			if (tryCount > 1)
			{
				// The toolkit asks only once per start, so CI has to show how often one try is not enough
				Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[OtherAppsMedia] Windows asked this app to pause after {tryCount} tries. Last failure: {lastFailure?.ToString() ?? "none"}."));
			}

			// A request that is still on its way must arrive before a test starts to count
			await WaitForEarlierButtonPressesAsync(fixture.Player!, session);
		}
		finally
		{
			view.PauseRequested -= OnPauseRequested;
		}
	}

	// Windows raises the button events in order, so earlier presses have arrived once a Next press has. Not Play: this session still shows Playing
	static async Task WaitForEarlierButtonPressesAsync(MediaPlayer player, GlobalSystemMediaTransportControlsSession session)
	{
		var nextPressedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
		{
			if (args.Button is SystemMediaTransportControlsButton.Next)
			{
				nextPressedSource.TrySetResult();
			}
		}

		var controls = player.SystemMediaTransportControls;
		controls.ButtonPressed += OnButtonPressed;
		try
		{
			Assert.True(await WinMediaMediaSessions.Bounded(session.TrySkipNextAsync()), "The system refused the next-track command.");
			await nextPressedSource.Task.WaitAsync(windowsAnswerTimeLimit);
			await FlushDispatcherAsync();
		}
		finally
		{
			controls.ButtonPressed -= OnButtonPressed;
		}
	}

	// The manager that OtherAppsMedia asks for its sessions, once it has asked for one
	static GlobalSystemMediaTransportControlsSessionManager GetKeptSessionManager()
	{
		var field = typeof(OtherAppsMedia).GetField("sessionManager", BindingFlags.Static | BindingFlags.NonPublic)
			?? throw new MissingFieldException(nameof(OtherAppsMedia), "sessionManager");
		return field.GetValue(null) as GlobalSystemMediaTransportControlsSessionManager
			?? throw new InvalidOperationException("OtherAppsMedia keeps no session manager.");
	}
}