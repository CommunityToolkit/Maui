using AVFoundation;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Foundation;

namespace CommunityToolkit.Maui.DeviceTests;

// AVAudioSession is process-wide, so a test first moves it to SoloAmbient, a category that no mode uses, or checks the category that it
// starts from: whatever it then reads was set by the manager, not left behind by an earlier test.
[Category(TestCategory.MediaElementApple)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerAudioInterruptionAppleTests : AppleMediaElementTestBase
{
	const AVAudioSessionCategoryOptions mixingOptions = AVAudioSessionCategoryOptions.MixWithOthers | AVAudioSessionCategoryOptions.DuckOthers;

	static readonly string playback = AVAudioSessionCategory.Playback.GetConstant()!.ToString();
	static readonly string ambient = AVAudioSessionCategory.Ambient.GetConstant()!.ToString();
	static readonly string soloAmbient = AVAudioSessionCategory.SoloAmbient.GetConstant()!.ToString();

	public enum PlaybackEnd
	{
		Pause,
		Stop,
		EndOfTheMedia
	}

	AppleMediaManager CreateManager(MediaElement mediaElement) => new(MauiContext, mediaElement, TestDispatcher.Current);

	static void EndPlayback(MediaElement mediaElement, PlaybackEnd playbackEnd)
	{
		switch (playbackEnd)
		{
			case PlaybackEnd.Pause:
				mediaElement.Pause();
				break;

			case PlaybackEnd.Stop:
				mediaElement.Stop();
				break;

			// The media ends by itself
			default:
				break;
		}
	}

	static AVAudioSession ResetAudioSession()
	{
		var session = AVAudioSession.SharedInstance();
		session.SetCategory(AVAudioSessionCategory.SoloAmbient, 0);
		Assert.Equal(soloAmbient, session.Category.ToString());
		return session;
	}

	// Leaves the session as MediaElement's default mode does, which the other MediaElement tests expect.
	protected override async ValueTask DisposeAsyncCore()
	{
		try
		{
			await base.DisposeAsyncCore();
		}
		finally
		{
			await InvokeOnMainThreadAsync(() => AVAudioSession.SharedInstance().SetCategory(AVAudioSessionCategory.Playback, 0));
		}
	}

	// DuckOthers ducks only while the media plays (DuckOthersDucksOnlyWhileTheMediaPlays): a new view mixes until then.
	[Theory]
	[InlineData(AudioInterruptionMode.Default, false, (AVAudioSessionCategoryOptions)0)]
	[InlineData(AudioInterruptionMode.DoNotMix, false, (AVAudioSessionCategoryOptions)0)]
	[InlineData(AudioInterruptionMode.MixWithOthers, false, AVAudioSessionCategoryOptions.MixWithOthers)]
	[InlineData(AudioInterruptionMode.DuckOthers, false, AVAudioSessionCategoryOptions.MixWithOthers)]
	[InlineData(AudioInterruptionMode.NonInterrupting, true, (AVAudioSessionCategoryOptions)0)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, false, (AVAudioSessionCategoryOptions)0)]
	public async Task CreatePlatformViewAppliesTheModeToTheAudioSession(AudioInterruptionMode mode, bool isAmbient, AVAudioSessionCategoryOptions expectedOptions)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = mode;
			using var manager = CreateManager(mediaElement);

			// Act
			manager.CreatePlatformView();

			// Assert
			Assert.Equal(isAmbient ? ambient : playback, session.Category.ToString());

			// Ambient always mixes, and iOS 15 reports that as MixWithOthers even when no option is set
			var comparedOptions = isAmbient ? AVAudioSessionCategoryOptions.DuckOthers : mixingOptions;
			Assert.Equal(expectedOptions, session.CategoryOptions & comparedOptions);
		});
	}

	[Theory]
	[InlineData(true, 1.0)]
	[InlineData(false, 0.0)]
	public async Task InterruptWhenAudibleStartsAmbientWhileMutedOrSilent(bool shouldMute, double volume)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			mediaElement.ShouldMute = shouldMute;
			mediaElement.Volume = volume;
			using var manager = CreateManager(mediaElement);

			// Act
			manager.CreatePlatformView();

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	// Default must leave existing apps unchanged, including options an app set itself. What SetCategory(Playback) without options does to them
	// differs between OS versions, so the test measures it on this device.
	[Fact]
	public async Task DefaultModeKeepsTheAudioSessionOptionsAsBeforeAudioInterruptionModeExisted()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = AVAudioSession.SharedInstance();
			session.SetCategory(AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers);
			session.SetCategory(AVAudioSessionCategory.Playback);
			var expectedOptions = session.CategoryOptions;

			session.SetCategory(AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers);
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			// Act
			manager.CreatePlatformView();

			// Assert
			Assert.Equal(AudioInterruptionMode.Default, mediaElement.AudioInterruptionMode);
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(expectedOptions, session.CategoryOptions);
		});
	}

	[Fact]
	public async Task VolumeOfZeroSilencesThePlayerEvenWithinTheVolumeTolerance()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			mediaElement.Volume = 0.005;
			using var manager = CreateManager(mediaElement);
			var (player, _) = manager.CreatePlatformView();

			// Act
			mediaElement.Volume = 0;
			manager.UpdateVolume();

			// Assert
			Assert.Equal(0f, player.Volume);
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	[Fact]
	public async Task VolumeLeavingZeroReachesThePlayerEvenWithinTheVolumeTolerance()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			mediaElement.Volume = 0;
			using var manager = CreateManager(mediaElement);
			var (player, _) = manager.CreatePlatformView();
			Assert.Equal(ambient, session.Category.ToString());

			// Act
			mediaElement.Volume = 0.005;
			manager.UpdateVolume();

			// Assert
			Assert.Equal(0.005f, player.Volume);
			Assert.Equal(playback, session.Category.ToString());
		});
	}

	[Theory]
	[InlineData(0f, 0.005f, true)]
	[InlineData(0.005f, 0f, false)]
	public async Task NativeVolumeChangeToOrFromZeroUpdatesTheAudioSessionEvenWithinTheVolumeTolerance(float startingVolume, float newVolume, bool isAudible)
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
		mediaElement.Volume = startingVolume;

		await HostAsync(mediaElement, async handler =>
		{
			await handler.Manager!.TakeSourceUpdates();
			var session = AVAudioSession.SharedInstance();
			Assert.Equal(isAudible ? ambient : playback, session.Category.ToString());

			// Act
			handler.Manager.NativePlayer!.Volume = newVolume;

			// Assert
			Assert.Equal(newVolume, mediaElement.Volume, precision: 4);
			Assert.Equal(isAudible ? playback : ambient, session.Category.ToString());
		});
	}

	// The user unmutes a video with the player's own controls
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task NativeMutedChangeUpdatesTheAudioSession(bool isMuted)
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
		mediaElement.ShouldMute = !isMuted;

		await HostAsync(mediaElement, async handler =>
		{
			await handler.Manager!.TakeSourceUpdates();
			var session = AVAudioSession.SharedInstance();
			Assert.Equal(isMuted ? playback : ambient, session.Category.ToString());

			// Act
			handler.Manager.NativePlayer!.Muted = isMuted;

			// Assert
			Assert.Equal(isMuted, mediaElement.ShouldMute);
			Assert.Equal(isMuted ? ambient : playback, session.Category.ToString());
		});
	}

	// Dispose releases the session only for a manager with a player, so a mode change before CreatePlatformView mustn't activate it
	[Fact]
	public async Task AudioInterruptionModeChangeWithoutAPlayerLeavesTheAudioSessionAlone()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;
			manager.UpdateAudioInterruptionMode();

			// Assert
			Assert.Equal(soloAmbient, session.Category.ToString());
		});
	}

	[Fact]
	public async Task InterruptWhenAudibleFollowsMuteAndVolume()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			mediaElement.ShouldMute = true;
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			Assert.Equal(ambient, session.Category.ToString());

			// Act
			mediaElement.ShouldMute = false;
			manager.UpdateShouldMute();
			// Assert
			Assert.Equal(playback, session.Category.ToString());

			// Act
			mediaElement.Volume = 0;
			manager.UpdateVolume();
			// Assert
			Assert.Equal(ambient, session.Category.ToString());

			// Act
			mediaElement.Volume = 0.5;
			manager.UpdateVolume();
			// Assert
			Assert.Equal(playback, session.Category.ToString());
		});
	}

	// The test changes the session behind MediaManager's back, so a volume change that reapplied it would show
	[Fact]
	public async Task InterruptWhenAudibleSetsTheAudioSessionOnlyWhenAudibilityChanges()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			Assert.Equal(playback, session.Category.ToString());
			ResetAudioSession();

			// Act
			mediaElement.Volume = 0.5;
			manager.UpdateVolume();
			mediaElement.ShouldMute = false;
			manager.UpdateShouldMute();
			// Assert
			Assert.Equal(soloAmbient, session.Category.ToString());

			// Act
			mediaElement.Volume = 0;
			manager.UpdateVolume();
			// Assert
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	// Apps often call Play() from code for a muted background video, which must not stop other apps' audio
	[Fact]
	public async Task PlayLeavesInterruptWhenAudibleAmbientWhileMuted()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			mediaElement.ShouldMute = true;
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			Assert.Equal(ambient, session.Category.ToString());

			// Act
			manager.Play();

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	[Theory]
	[InlineData(AudioInterruptionMode.Default)]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	[InlineData(AudioInterruptionMode.DuckOthers)]
	[InlineData(AudioInterruptionMode.NonInterrupting)]
	public async Task MuteVolumeAndPlayLeaveTheAudioSessionOfOtherModesAlone(AudioInterruptionMode mode)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = mode;
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			var session = ResetAudioSession();

			// Act
			mediaElement.ShouldMute = true;
			manager.UpdateShouldMute();
			mediaElement.Volume = 0.5;
			manager.UpdateVolume();
			manager.Play();

			// Assert
			Assert.Equal(soloAmbient, session.Category.ToString());
		});
	}

	// Apple asks to duck other apps' audio only for a few seconds, and ducking lasts until the session is deactivated: the session ducks while
	// the media plays, so other apps' audio comes back up once it pauses.
	[Fact]
	public async Task DuckOthersDucksOnlyWhileTheMediaPlays()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;

		await HostAsync(mediaElement, async handler =>
		{
			var session = AVAudioSession.SharedInstance();
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);

			// Act
			mediaElement.Play();

			// Assert
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "The player did not start playing.");
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.DuckOthers | AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);

			// Act
			mediaElement.Pause();

			// Assert
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The player did not pause.");
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);
		});
	}

	[Theory]
	[InlineData(PlaybackEnd.Pause)]
	[InlineData(PlaybackEnd.Stop)]
	[InlineData(PlaybackEnd.EndOfTheMedia)]
	public async Task DuckOthersDeactivatesTheAudioSessionOnceThePlaybackEnds(PlaybackEnd playbackEnd)
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			using var session = AppleAudioSessionRecorder.Install();

			// Act
			mediaElement.Play();

			// Assert
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "The player did not start playing.");
			AotSafeAssert.Contains((true, default(AVAudioSessionSetActiveOptions)), session.Calls);
			AotSafeAssert.Empty(session.Deactivations);

			// Act
			EndPlayback(mediaElement, playbackEnd);

			// Assert
			await WaitUntilAsync(() => session.Deactivations.Any(), "The audio session was never deactivated.", timeout: 20000);
			AotSafeAssert.SequenceEqual([(false, AVAudioSessionSetActiveOptions.NotifyOthersOnDeactivation)], session.Deactivations);
		});
	}

	// AVAudioSession is shared by the whole app: deactivating it would stop the other MediaElement
	[Fact]
	public async Task DuckOthersThatPausesKeepsTheAudioSessionActiveForAnotherMediaElement()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;
		var otherMediaElement = CreateMediaElement();
		otherMediaElement.AudioInterruptionMode = AudioInterruptionMode.NonInterrupting;

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			using var otherManager = CreateManager(otherMediaElement);
			otherManager.CreatePlatformView();
			using var session = AppleAudioSessionRecorder.Install();
			mediaElement.Play();
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "The player did not start playing.");

			// Act
			mediaElement.Pause();

			// Assert
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The player did not pause.");
			AotSafeAssert.Empty(session.Deactivations);
		});
	}

	// The item of media that failed has an error, for which the player's own state is not reported
	[Fact]
	public async Task DuckOthersStopsDuckingWhenThePlayingMediaFails()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;

		await HostAsync(mediaElement, async handler =>
		{
			var session = AVAudioSession.SharedInstance();
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			mediaElement.Play();
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "The player did not start playing.");
			var manager = handler.Manager ?? throw new InvalidOperationException("The handler has no manager.");
			var player = manager.NativePlayer ?? throw new InvalidOperationException("The manager has no player.");
			var failedItem = new AppleFakeAVPlayerItem(AVAsset.FromUrl(NSUrl.FromFilename(BundlePath("video", "mp4")))) { ErrorOverride = new NSError(new NSString("test-domain"), 7) };
			manager.NativePlayer = new AppleFakeAVPlayer { UseCurrentItemOverride = true, CurrentItemOverride = failedItem, TimeControlStatusOverride = AVPlayerTimeControlStatus.Paused };

			try
			{
				// Act
				player.Pause();

				// Assert
				await WaitUntilAsync(() => (session.CategoryOptions & mixingOptions) is AVAudioSessionCategoryOptions.MixWithOthers, "The failed media still ducks the audio of other apps.");
			}
			finally
			{
				manager.NativePlayer = player;
			}
		});
	}

	[Fact]
	public async Task ChangingTheModeOfAHostedMediaElementUpdatesTheAudioSession()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;

		await HostAsync(mediaElement, async handler =>
		{
			await handler.Manager!.TakeSourceUpdates();
			var session = AVAudioSession.SharedInstance();
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.NonInterrupting;
			// Assert
			Assert.Equal(ambient, session.Category.ToString());

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;
			// Assert
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);
		});
	}
}