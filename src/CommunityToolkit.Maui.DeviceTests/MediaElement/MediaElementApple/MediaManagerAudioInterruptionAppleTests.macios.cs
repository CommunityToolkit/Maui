using AVFoundation;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Foundation;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.DeviceTests;

// AVAudioSession is process-wide, so a test first moves it to SoloAmbient, a category that no mode uses, or checks the category that it
// starts from: whatever it then reads was set by the manager, not left behind by an earlier test.
[Category(TestCategory.MediaElementApple)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerAudioInterruptionAppleTests : AppleMediaElementTestBase
{
	const string longAudioResource = "avplayer/long.m4a";
	const AVAudioSessionCategoryOptions mixingOptions = AVAudioSessionCategoryOptions.MixWithOthers | AVAudioSessionCategoryOptions.DuckOthers;

	static readonly string playback = AVAudioSessionCategory.Playback.GetConstant()!.ToString();
	static readonly string ambient = AVAudioSessionCategory.Ambient.GetConstant()!.ToString();
	static readonly string soloAmbient = AVAudioSessionCategory.SoloAmbient.GetConstant()!.ToString();
	static readonly string playAndRecord = AVAudioSessionCategory.PlayAndRecord.GetConstant()!.ToString();
	static readonly (bool Active, AVAudioSessionSetActiveOptions Options) activation = (true, default);
	static readonly (bool Active, AVAudioSessionSetActiveOptions Options) deactivationNotifyingOthers = (false, AVAudioSessionSetActiveOptions.NotifyOthersOnDeactivation);

	AppleMediaManager CreateManager(MediaElement mediaElement) => new(MauiContext, mediaElement, TestDispatcher.Current);

	static AVAudioSession ResetAudioSession()
	{
		var session = AVAudioSession.SharedInstance();
		session.SetCategory(AVAudioSessionCategory.SoloAmbient, 0);
		Assert.Equal(soloAmbient, session.Category.ToString());
		return session;
	}

	static MediaElement CreateMediaElement(AudioInterruptionMode mode, bool shouldMute = false)
	{
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = mode;
		mediaElement.ShouldMute = shouldMute;
		return mediaElement;
	}

	// Leaves the session as a MediaElement without a mode does, which the other MediaElement tests expect.
	protected override async ValueTask DisposeAsyncCore()
	{
		try
		{
			await base.DisposeAsyncCore();
		}
		finally
		{
			await InvokeOnMainThreadAsync(() => AVAudioSession.SharedInstance().SetCategory(AVAudioSessionCategory.Playback, AVAudioSessionCategoryOptions.MixWithOthers));
		}
	}

	[Fact]
	public async Task CreatePlatformViewSetsTheMixingPlaybackCategoryForMixWithOthers()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			using var manager = CreateManager(CreateMediaElement(AudioInterruptionMode.MixWithOthers));

			// Act
			manager.CreatePlatformView();

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);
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

			// Ambient always mixes, and iOS 15 reports that as MixWithOthers even when no option is set, so only ducking can be ruled out
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & AVAudioSessionCategoryOptions.DuckOthers);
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
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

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
			ReportTimeControlStatus(handler.Manager, AVPlayerTimeControlStatus.Playing);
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
			ReportTimeControlStatus(handler.Manager, AVPlayerTimeControlStatus.Playing);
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
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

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

	// A write that changes nothing would still show, because the recorder sees every call to SetCategory
	[Fact]
	public async Task InterruptWhenAudibleSetsTheAudioSessionOnlyWhenAudibilityChanges()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
			Assert.Single(recorder.CategoryCalls);

			// Act
			mediaElement.Volume = 0.5;
			manager.UpdateVolume();
			mediaElement.Volume = 0.25;
			manager.UpdateVolume();
			mediaElement.ShouldMute = false;
			manager.UpdateShouldMute();

			// Assert
			Assert.Single(recorder.CategoryCalls);

			// Act
			mediaElement.Volume = 0;
			manager.UpdateVolume();

			// Assert
			Assert.Equal(2, recorder.CategoryCalls.Count);
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	// Apps often call Play() from code for a muted background video, which must not stop other apps' audio
	[Fact]
	public async Task PlayLeavesInterruptWhenAudibleAmbientWhileMuted()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true);
			mediaElement.Source = ResourceSource(longAudioResource);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			await manager.UpdateSource();
			Assert.Equal(ambient, session.Category.ToString());

			// Act
			manager.Play();

			// Assert
			Assert.True(manager.NativePlayer!.TimeControlStatus is not AVPlayerTimeControlStatus.Paused, "Play() did not start the player.");
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	public async Task MuteVolumeAndPlayLeaveTheAudioSessionOfOtherModesAlone(AudioInterruptionMode mode)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement(mode);
			mediaElement.Source = ResourceSource(longAudioResource);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			await manager.UpdateSource();
			session.SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);

			// Act
			mediaElement.ShouldMute = true;
			manager.UpdateShouldMute();
			mediaElement.Volume = 0.5;
			manager.UpdateVolume();
			manager.Play();

			// Assert
			Assert.True(manager.NativePlayer!.TimeControlStatus is not AVPlayerTimeControlStatus.Paused, "Play() did not start the player.");
			Assert.Equal(playAndRecord, session.Category.ToString());
		});
	}

	[Fact]
	public async Task ChangingTheModeOfAHostedMediaElementUpdatesTheAudioSession()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
		mediaElement.ShouldMute = true;

		await HostAsync(mediaElement, async handler =>
		{
			await handler.Manager!.TakeSourceUpdates();
			ReportTimeControlStatus(handler.Manager, AVPlayerTimeControlStatus.Playing);
			var session = AVAudioSession.SharedInstance();
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			// Assert
			Assert.Equal(ambient, session.Category.ToString());

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;
			// Assert
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);
		});
	}

	[Fact]
	public async Task UnmutingPlayingInterruptWhenAudibleActivatesTheAudioSessionAndDisposingReleasesIt()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			Assert.Equal(ambient, session.Category.ToString());
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
			AotSafeAssert.Empty(recorder.Calls);

			// Act
			mediaElement.ShouldMute = false;
			manager.UpdateShouldMute();

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			AotSafeAssert.SequenceEqual([activation], recorder.Calls);

			// Act
			manager.Dispose();

			// Assert
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		});
	}

	[Fact]
	public async Task PlayingMediaPlaysOnAcrossUnmuteAndMute()
	{
		// Arrange
		SetupApple();
		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
		});
		var mediaElement = CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true);
		var events = new MediaElementEvents(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			var session = AVAudioSession.SharedInstance();
			var player = handler.Manager!.NativePlayer!;
			await LoadAsync(mediaElement, handler, ResourceSource(longAudioResource));
			mediaElement.Play();
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Playing && player.CurrentTime.Seconds > 0.2, "The media did not start playing.");
			events.States.Clear();

			// Act
			mediaElement.ShouldMute = false;
			var secondsAtUnmute = player.CurrentTime.Seconds;
			await WaitUntilAsync(() => player.CurrentTime.Seconds > secondsAtUnmute + 0.5, "The media did not play on after it was unmuted.");

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			AotSafeAssert.DoesNotContain(MediaElementState.Paused, events.States);
			Assert.Equal(1f, player.Rate);

			// Act
			mediaElement.ShouldMute = true;
			var secondsAtMute = player.CurrentTime.Seconds;
			await WaitUntilAsync(() => player.CurrentTime.Seconds > secondsAtMute + 0.5, "The media did not play on after it was muted.");

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
			AotSafeAssert.DoesNotContain(MediaElementState.Paused, events.States);
			Assert.Equal(1f, player.Rate);
		});
	}

	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible)]
	public async Task HeadphoneDisconnectPausesAudibleMediaInEveryMode(AudioInterruptionMode mode)
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement(mode);

		await HostAsync(mediaElement, async handler =>
		{
			var player = handler.Manager!.NativePlayer!;
			await PlayLongAudioAsync(mediaElement, handler);

			// Act
			await PostRouteChangeAsync(AVAudioSessionRouteChangeReason.NewDeviceAvailable);

			// Assert
			await WaitUntilPlayingOnAsync(player);

			// Act
			await PostRouteChangeAsync(AVAudioSessionRouteChangeReason.OldDeviceUnavailable);

			// Assert
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Paused, () => $"The media was not paused: {mediaElement.CurrentState}.");
			Assert.Equal(AVPlayerTimeControlStatus.Paused, player.TimeControlStatus);
		});
	}

	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix, true)]
	[InlineData(AudioInterruptionMode.MixWithOthers, true)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, true)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, false)]
	[InlineData(AudioInterruptionMode.MixWithOthers, false)]
	public async Task HeadphoneDisconnectPausesSilentMediaOnlyOnceAudible(AudioInterruptionMode mode, bool isSilencedByMuting)
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement(mode, shouldMute: isSilencedByMuting);
		mediaElement.Volume = isSilencedByMuting ? 1 : 0;

		await HostAsync(mediaElement, async handler =>
		{
			var player = handler.Manager!.NativePlayer!;
			await PlayLongAudioAsync(mediaElement, handler);

			// Act
			await PostRouteChangeAsync(AVAudioSessionRouteChangeReason.OldDeviceUnavailable);

			// Assert
			Assert.Equal(1f, player.Rate);
			await WaitUntilPlayingOnAsync(player);

			// Act
			mediaElement.ShouldMute = false;
			mediaElement.Volume = 1;
			await PostRouteChangeAsync(AVAudioSessionRouteChangeReason.OldDeviceUnavailable);

			// Assert
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Paused, () => $"The media was not paused: {mediaElement.CurrentState}.");
		});
	}

	[Fact]
	public async Task HeadphoneDisconnectLeavesStoppedMediaStopped()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement(AudioInterruptionMode.MixWithOthers);

		await HostAsync(mediaElement, async handler =>
		{
			await PlayLongAudioAsync(mediaElement, handler);
			mediaElement.Stop();
			Assert.Equal(MediaElementState.Stopped, mediaElement.CurrentState);

			// Act
			await PostRouteChangeAsync(AVAudioSessionRouteChangeReason.OldDeviceUnavailable);

			// Assert
			Assert.Equal(MediaElementState.Stopped, mediaElement.CurrentState);
		});
	}

	// Posted as the system does when headphones are plugged in or unplugged: by the session, with the reason, on a secondary thread. The
	// manager's dispatch to the main thread is queued before this task's continuation, so it has run once the caller's await returns.
	static Task PostRouteChangeAsync(AVAudioSessionRouteChangeReason reason) => Task.Run(() =>
	{
		using var userInfo = NSDictionary.FromObjectAndKey(NSNumber.FromUInt64((ulong)reason), new NSString("AVAudioSessionRouteChangeReasonKey"));
		NSNotificationCenter.DefaultCenter.PostNotificationName(AVAudioSession.RouteChangeNotification, AVAudioSession.SharedInstance(), userInfo);
	});

	static async Task PlayLongAudioAsync(MediaElement mediaElement, AppleMediaElementHandler handler)
	{
		await LoadAsync(mediaElement, handler, ResourceSource(longAudioResource));
		mediaElement.Play();
		await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Playing && handler.Manager!.NativePlayer!.CurrentTime.Seconds > 0.2, "The media did not start playing.");
	}

	static Task WaitUntilPlayingOnAsync(AVPlayer player)
	{
		var startingSeconds = player.CurrentTime.Seconds;
		return WaitUntilAsync(() => player.CurrentTime.Seconds > startingSeconds + 0.5, "The media stopped playing.");
	}

	[Fact]
	public async Task MutingOneMediaElementKeepsTheAudioSessionOfAnAudibleOneThatPlays()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			var firstElement = CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true);
			var secondElement = CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true);
			using var first = CreateManager(firstElement);
			using var second = CreateManager(secondElement);
			first.CreatePlatformView();
			second.CreatePlatformView();
			ReportTimeControlStatus(first, AVPlayerTimeControlStatus.Playing);
			ReportTimeControlStatus(second, AVPlayerTimeControlStatus.Playing);
			firstElement.ShouldMute = false;
			first.UpdateShouldMute();
			secondElement.ShouldMute = false;
			second.UpdateShouldMute();

			// Act
			firstElement.ShouldMute = true;
			first.UpdateShouldMute();

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(3, recorder.CategoryCalls.Count);

			// Act
			secondElement.ShouldMute = true;
			second.UpdateShouldMute();

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
			Assert.Equal(4, recorder.CategoryCalls.Count);
		});
	}

	[Fact]
	public async Task MutedMediaElementThatPlaysNextToAnAudibleOneLeavesTheAudioSessionAloneAndKeepsHoldingIt()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var audible = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			audible.CreatePlatformView();
			ReportTimeControlStatus(audible, AVPlayerTimeControlStatus.Playing);
			using var muted = CreateManager(CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true));

			// Act
			muted.CreatePlatformView();
			ReportTimeControlStatus(muted, AVPlayerTimeControlStatus.Playing);

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			Assert.Single(recorder.CategoryCalls);

			// Act
			audible.Dispose();

			// Assert
			AotSafeAssert.Empty(recorder.Deactivations);

			// Act
			muted.Dispose();

			// Assert
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		});
	}

	[Theory]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, true, AudioInterruptionMode.DoNotMix, true, (AVAudioSessionCategoryOptions)0)]
	[InlineData(AudioInterruptionMode.MixWithOthers, false, AudioInterruptionMode.DoNotMix, false, AVAudioSessionCategoryOptions.MixWithOthers)]
	[InlineData(AudioInterruptionMode.DoNotMix, false, AudioInterruptionMode.MixWithOthers, false, (AVAudioSessionCategoryOptions)0)]
	public async Task DisposingAMediaElementGivesTheAudioSessionToTheOneThatStillPlays(AudioInterruptionMode survivorMode, bool isSurvivorMuted, AudioInterruptionMode closingMode, bool isAmbient, AVAudioSessionCategoryOptions expectedOptions)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var survivor = CreateManager(CreateMediaElement(survivorMode, isSurvivorMuted));
			survivor.CreatePlatformView();
			ReportTimeControlStatus(survivor, AVPlayerTimeControlStatus.Playing);
			using var closing = CreateManager(CreateMediaElement(closingMode));
			closing.CreatePlatformView();

			ReportTimeControlStatus(closing, AVPlayerTimeControlStatus.Playing);

			// The stronger of the two decides while both play
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);

			// Act
			closing.Dispose();

			// Assert
			Assert.Equal(isAmbient ? ambient : playback, session.Category.ToString());

			// Ambient always mixes, and iOS 15 reports that as MixWithOthers even when no option is set
			var comparedOptions = isAmbient ? AVAudioSessionCategoryOptions.DuckOthers : mixingOptions;
			Assert.Equal(expectedOptions, session.CategoryOptions & comparedOptions);
		});
	}

	// The surviving element reports nothing: the one that pauses or plays decides for both
	[Theory]
	[InlineData(AudioInterruptionMode.MixWithOthers, false, AudioInterruptionMode.DoNotMix, false, AVAudioSessionCategoryOptions.MixWithOthers)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, true, AudioInterruptionMode.DoNotMix, true, (AVAudioSessionCategoryOptions)0)]
	public async Task PausingAnExclusiveMediaElementGivesTheAudioSessionToTheOneThatStillPlaysUntilItPlaysAgain(AudioInterruptionMode survivorMode, bool isSurvivorMuted, AudioInterruptionMode pausingMode, bool isAmbient, AVAudioSessionCategoryOptions expectedOptions)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var survivor = CreateManager(CreateMediaElement(survivorMode, isSurvivorMuted));
			survivor.CreatePlatformView();
			ReportTimeControlStatus(survivor, AVPlayerTimeControlStatus.Playing);
			using var pausing = CreateManager(CreateMediaElement(pausingMode));
			pausing.CreatePlatformView();
			ReportTimeControlStatus(pausing, AVPlayerTimeControlStatus.Playing);
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);
			using var recorder = AppleAudioSessionRecorder.Install();

			// Act
			ReportTimeControlStatus(pausing, AVPlayerTimeControlStatus.Paused);

			// Assert
			Assert.Equal(isAmbient ? ambient : playback, session.Category.ToString());
			Assert.Single(recorder.CategoryCalls);
			AotSafeAssert.Empty(recorder.Calls);

			// Ambient always mixes, and iOS 15 reports that as MixWithOthers even when no option is set
			var comparedOptions = isAmbient ? AVAudioSessionCategoryOptions.DuckOthers : mixingOptions;
			Assert.Equal(expectedOptions, session.CategoryOptions & comparedOptions);

			// Act
			ReportTimeControlStatus(pausing, AVPlayerTimeControlStatus.Playing);

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);
		});
	}

	// Uses the real player: AVPlayer reports a pause and the end of its media with a rate of 0
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExclusiveMediaThatStopsPlayingGivesTheAudioSessionToTheOneThatStillPlays(bool playsToTheEnd)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var survivor = CreateManager(CreateMediaElement(AudioInterruptionMode.MixWithOthers));
			survivor.CreatePlatformView();
			ReportTimeControlStatus(survivor, AVPlayerTimeControlStatus.Playing);
			var mediaElement = CreateMediaElement(AudioInterruptionMode.DoNotMix);
			mediaElement.Source = ResourceSource(playsToTheEnd ? AudioResource : longAudioResource);
			using var stopping = CreateManager(mediaElement);
			stopping.CreatePlatformView();
			await stopping.UpdateSource();
			stopping.Play();
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);

			// Act
			if (!playsToTheEnd)
			{
				await WaitUntilAsync(() => stopping.NativePlayer!.TimeControlStatus is AVPlayerTimeControlStatus.Playing, "The media did not start playing.");
				stopping.Pause();
			}

			// Assert
			await WaitUntilAsync(() => (session.CategoryOptions & mixingOptions) is AVAudioSessionCategoryOptions.MixWithOthers, "The media that stopped did not give the audio session back.");
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(0f, stopping.NativePlayer!.Rate);
		});
	}

	// Uses the real player: with ShouldAutoPlay nothing pauses it before its media is taken away
	[Fact]
	public async Task ClearingTheSourceOfAutoPlayingExclusiveMediaGivesTheAudioSessionBackUntilTheNextSourcePlays()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var survivor = CreateManager(CreateMediaElement(AudioInterruptionMode.MixWithOthers));
			survivor.CreatePlatformView();
			ReportTimeControlStatus(survivor, AVPlayerTimeControlStatus.Playing);
			var mediaElement = CreateMediaElement(AudioInterruptionMode.DoNotMix);
			mediaElement.ShouldAutoPlay = true;
			mediaElement.Source = ResourceSource(longAudioResource);
			using var cleared = CreateManager(mediaElement);
			cleared.CreatePlatformView();
			await cleared.UpdateSource();
			await WaitUntilAsync(() => cleared.NativePlayer!.TimeControlStatus is AVPlayerTimeControlStatus.Playing, "The media did not start playing.");
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);

			// Act
			mediaElement.Source = null;
			await cleared.UpdateSource();

			// Assert
			await WaitUntilAsync(() => (session.CategoryOptions & mixingOptions) is AVAudioSessionCategoryOptions.MixWithOthers, "The media whose source was cleared did not give the audio session back.");
			Assert.Equal(playback, session.Category.ToString());

			// Act
			mediaElement.Source = ResourceSource(longAudioResource);
			await cleared.UpdateSource();

			// Assert
			await WaitUntilAsync(() => (session.CategoryOptions & mixingOptions) is 0, "The next media did not take the audio session.");
			Assert.Equal(playback, session.Category.ToString());
		});
	}

	// Uses the real player: at each restart it reports Paused, with its rate still set
	[Fact]
	public async Task LoopingExclusiveMediaThatRestartsNextToAMixingOneWritesNothing()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var survivor = CreateManager(CreateMediaElement(AudioInterruptionMode.MixWithOthers));
			survivor.CreatePlatformView();
			ReportTimeControlStatus(survivor, AVPlayerTimeControlStatus.Playing);
			var mediaElement = CreateMediaElement(AudioInterruptionMode.DoNotMix);
			mediaElement.ShouldLoopPlayback = true;
			mediaElement.Source = ResourceSource(AudioResource);
			using var looping = CreateManager(mediaElement);
			looping.CreatePlatformView();
			await looping.UpdateSource();
			var player = looping.NativePlayer!;
			var playsToTheEnd = 0;
			using var playedToEndObserver = AVPlayerItem.Notifications.ObserveDidPlayToEndTime(looping.NativePlayerItem!, (_, _) => Interlocked.Increment(ref playsToTheEnd));
			looping.Play();
			using var recorder = AppleAudioSessionRecorder.Install();

			// Act
			await WaitUntilAsync(
				() => Volatile.Read(ref playsToTheEnd) >= 2 && player.TimeControlStatus is AVPlayerTimeControlStatus.Playing && player.CurrentTime.Seconds > 0.3,
				() => $"The media did not restart twice: it played to its end {playsToTheEnd} times.",
				timeout: 10000);

			// Assert
			AotSafeAssert.Empty(recorder.CategoryCalls);
		});
	}

	// A failed item can leave its player waiting for good, with its rate still set
	[Fact]
	public async Task ExclusiveMediaThatFailsWhileThePlayerWaitsGivesTheAudioSessionToTheOneThatStillPlays()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var survivor = CreateManager(CreateMediaElement(AudioInterruptionMode.MixWithOthers));
			survivor.CreatePlatformView();
			ReportTimeControlStatus(survivor, AVPlayerTimeControlStatus.Playing);
			using var failing = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			failing.CreatePlatformView();
			ReportTimeControlStatus(failing, AVPlayerTimeControlStatus.Playing);
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);
			var player = failing.NativePlayer;
			var waitingPlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.WaitingToPlayAtSpecifiedRate, Rate = 1 };
			Assert.Equal(1f, waitingPlayer.Rate);
			failing.NativePlayer = waitingPlayer;
			using var item = new AppleFakeAVPlayerItem(AVAsset.FromUrl(NSUrl.FromFilename(BundlePath("video", "mp4")))) { StatusOverride = AVPlayerItemStatus.Failed };

			// Act
			try
			{
				await failing.RunItemStatusHandler(item, CancellationToken.None);
			}
			finally
			{
				failing.NativePlayer = player;
			}

			// Assert
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);
		});
	}

	// A mode that lets other audio play writes its category when the MediaElement is created, also over the Ambient category of a muted one that plays
	[Fact]
	public async Task ClosingAMediaElementThatNeverPlayedGivesTheAudioSessionToTheOneThatStillPlays()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var survivor = CreateManager(CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true));
			survivor.CreatePlatformView();
			ReportTimeControlStatus(survivor, AVPlayerTimeControlStatus.Playing);
			using var closing = CreateManager(CreateMediaElement());
			closing.CreatePlatformView();
			Assert.Equal(playback, session.Category.ToString());
			using var recorder = AppleAudioSessionRecorder.Install();

			// Act
			closing.Dispose();

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
			AotSafeAssert.Empty(recorder.Calls);
		});
	}

	// The user can start the waiting media with the player's own Play button, which can activate the session before MediaElement hears of it
	[Theory]
	[InlineData(AudioInterruptionMode.MixWithOthers, false, false)]
	[InlineData(AudioInterruptionMode.MixWithOthers, false, true)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, true, false)]
	public async Task ClosingExclusiveMediaGivesTheAudioSessionToTheMediaElementThatWaits(AudioInterruptionMode waitingMode, bool isWaitingMuted, bool hasPlayed)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var waiting = CreateManager(CreateMediaElement(waitingMode, isWaitingMuted));
			waiting.CreatePlatformView();
			if (hasPlayed)
			{
				ReportTimeControlStatus(waiting, AVPlayerTimeControlStatus.Playing);
				ReportTimeControlStatus(waiting, AVPlayerTimeControlStatus.Paused);
			}

			using var exclusive = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			exclusive.CreatePlatformView();
			ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Playing);
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);
			using var recorder = AppleAudioSessionRecorder.Install();

			// Act
			exclusive.Dispose();

			// Assert
			Assert.Equal(isWaitingMuted ? ambient : playback, session.Category.ToString());

			// Ambient always mixes, and iOS 15 reports that as MixWithOthers even when no option is set
			var comparedOptions = isWaitingMuted ? AVAudioSessionCategoryOptions.DuckOthers : mixingOptions;
			Assert.Equal(isWaitingMuted ? 0 : AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & comparedOptions);
			(bool, AVAudioSessionSetActiveOptions)[] expectedCalls = hasPlayed ? [] : [deactivationNotifyingOthers];
			AotSafeAssert.SequenceEqual(expectedCalls, recorder.Calls);
		});
	}

	[Fact]
	public async Task CategoryThatSomethingElseSetSurvivesClosingExclusiveMedia()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var waiting = CreateManager(CreateMediaElement(AudioInterruptionMode.MixWithOthers));
			waiting.CreatePlatformView();
			using var exclusive = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			exclusive.CreatePlatformView();
			ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Playing);
			session.SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);

			// Act
			exclusive.Dispose();

			// Assert
			Assert.Equal(playAndRecord, session.Category.ToString());
		});
	}

	[Fact]
	public async Task ClosingExclusiveMediaLeavesTheAudioSessionToThePausedDoNotMixOne()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var waiting = CreateManager(CreateMediaElement(AudioInterruptionMode.MixWithOthers));
			waiting.CreatePlatformView();
			using var paused = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			paused.CreatePlatformView();
			ReportTimeControlStatus(paused, AVPlayerTimeControlStatus.Playing);
			ReportTimeControlStatus(paused, AVPlayerTimeControlStatus.Paused);
			using var closing = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			closing.CreatePlatformView();
			ReportTimeControlStatus(closing, AVPlayerTimeControlStatus.Playing);
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);

			// Act
			closing.Dispose();

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);
		});
	}

	[Fact]
	public async Task PausedExclusiveMediaElementDoesNotDecideForAMutedOneThatStartsPlaying()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var muted = CreateManager(CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true));
			muted.CreatePlatformView();
			using var paused = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			paused.CreatePlatformView();
			ReportTimeControlStatus(paused, AVPlayerTimeControlStatus.Playing);
			ReportTimeControlStatus(paused, AVPlayerTimeControlStatus.Paused);
			Assert.Equal(playback, session.Category.ToString());

			// Act
			ReportTimeControlStatus(muted, AVPlayerTimeControlStatus.Playing);

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	// The player's own play button doesn't call Play(): only the time control status reports the start to the audio session code, which then has to write
	// the category before it activates the session
	[Fact]
	public async Task MixingMediaElementThatThePlayerStartsAfterAPausedExclusiveOneSetsTheMixingCategoryBeforeItActivates()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var mixing = CreateManager(CreateMediaElement(AudioInterruptionMode.MixWithOthers));
			mixing.CreatePlatformView();
			using var exclusive = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			exclusive.CreatePlatformView();
			ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Playing);
			ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Paused);
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);
			using var recorder = AppleAudioSessionRecorder.Install();

			// Act
			ReportTimeControlStatus(mixing, AVPlayerTimeControlStatus.Playing);

			// Assert
			AotSafeAssert.SequenceEqual(["setCategory:withOptions:error:", "setActive:error:"], recorder.Selectors);
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);
		});
	}

	[Fact]
	public async Task MediaElementThatPlaysAfterAMutedOneWasClosedGetsItsOwnCategoryBack()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.DoNotMix);
			mediaElement.Source = ResourceSource(AudioResource);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			await manager.UpdateSource();
			using (var muted = CreateManager(CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true)))
			{
				muted.CreatePlatformView();
			}

			Assert.Equal(ambient, session.Category.ToString());

			// Act
			manager.Play();

			// Assert
			await WaitUntilAsync(() => session.Category.ToString() == playback, "Playing the media did not give its MediaElement's category back.");
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);
		});
	}

	// SpeechToText records with PlayAndRecord, which a MediaElement must not end by itself
	[Fact]
	public async Task CategoryThatSomethingElseSetSurvivesPlayUnmuteAndDispose()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			var mutedElement = CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true);
			using var muted = CreateManager(mutedElement);
			muted.CreatePlatformView();
			using var other = CreateManager(CreateMediaElement());
			other.CreatePlatformView();
			session.SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);
			Assert.Equal(playAndRecord, session.Category.ToString());

			// Act
			ReportTimeControlStatus(muted, AVPlayerTimeControlStatus.Playing);

			// Assert
			Assert.Equal(playAndRecord, session.Category.ToString());

			// Act
			mutedElement.ShouldMute = false;
			muted.UpdateShouldMute();

			// Assert
			Assert.Equal(playAndRecord, session.Category.ToString());

			// Act
			mutedElement.ShouldMute = true;
			muted.UpdateShouldMute();
			other.Dispose();

			// Assert
			Assert.Equal(playAndRecord, session.Category.ToString());
		});
	}

	[Fact]
	public async Task ModeChangeAppliesEvenAfterSomethingElseSetTheCategory()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.DoNotMix);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			var session = ResetAudioSession();

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
			manager.UpdateAudioInterruptionMode();

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);
		});
	}

	[Fact]
	public async Task VolumeChangeOfAPausedMediaElementLeavesTheAudioSessionToTheMutedOneThatPlays()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			var pausedElement = CreateMediaElement();
			using var paused = CreateManager(pausedElement);
			paused.CreatePlatformView();
			using var muted = CreateManager(CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true));
			muted.CreatePlatformView();
			ReportTimeControlStatus(muted, AVPlayerTimeControlStatus.Playing);
			Assert.Equal(ambient, session.Category.ToString());

			// Act
			pausedElement.Volume = 0.5;
			paused.UpdateVolume();
			paused.UpdateAudioInterruptionMode();

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	[Fact]
	public async Task MediaElementsWithoutAModeNeverAskForAnAudioSessionThatStopsOtherApps()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			var firstElement = CreateMediaElement();
			using var first = CreateManager(firstElement);
			using var second = CreateManager(CreateMediaElement());

			// Act
			first.CreatePlatformView();
			first.UpdateAudioInterruptionMode();
			first.UpdateVolume();
			first.UpdateShouldMute();
			ReportTimeControlStatus(first, AVPlayerTimeControlStatus.Playing);
			second.CreatePlatformView();
			ReportTimeControlStatus(second, AVPlayerTimeControlStatus.Playing);
			ReportTimeControlStatus(first, AVPlayerTimeControlStatus.Paused);
			ReportTimeControlStatus(first, AVPlayerTimeControlStatus.Playing);
			firstElement.ShouldMute = true;
			first.UpdateShouldMute();
			firstElement.Volume = 0;
			first.UpdateVolume();
			first.Dispose();
			second.Dispose();

			// Assert
			AotSafeAssert.SequenceEqual(["setCategory:withOptions:error:", "setCategory:withOptions:error:", "setActive:error:", "setCategory:withOptions:error:", "setActive:withOptions:error:"], recorder.Selectors);
			(string, AVAudioSessionCategoryOptions?) mixingPlayback = (playback, AVAudioSessionCategoryOptions.MixWithOthers);
			AotSafeAssert.SequenceEqual([mixingPlayback, mixingPlayback, mixingPlayback], recorder.CategoryCalls);
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		});
	}

	[Fact]
	public async Task ConnectingAHandlerAppliesTheModeOnce()
	{
		// Arrange
		SetupApple();
		var recorder = await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			return AppleAudioSessionRecorder.Install();
		});

		try
		{
			// Act
			await HostAsync(CreateMediaElement(), async handler =>
			{
				await handler.Manager!.TakeSourceUpdates();

				// Assert
				AotSafeAssert.SequenceEqual([(playback, (AVAudioSessionCategoryOptions?)AVAudioSessionCategoryOptions.MixWithOthers)], recorder.CategoryCalls);
				AotSafeAssert.Empty(recorder.Calls);
			});
		}
		finally
		{
			await InvokeOnMainThreadAsync(recorder.Dispose);
		}
	}

	[Fact]
	public async Task CategoryThatAHandlerSetsWhileConnectingSurvives()
	{
		// Arrange
		SetupApple(builder => builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<MediaElement, AppleOwnCategoryMediaElementHandler>()));
		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
		});

		// Act
		await HostAsync(CreateMediaElement(), async handler =>
		{
			await handler.Manager!.TakeSourceUpdates();

			// Assert
			Assert.IsType<AppleOwnCategoryMediaElementHandler>(handler);
			Assert.Equal(soloAmbient, AVAudioSession.SharedInstance().Category.ToString());
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ChangingFromDoNotMixLetsOtherAudioPlayAtOnce(bool isPlaying)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.DoNotMix);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
			if (!isPlaying)
			{
				ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
			}

			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
			manager.UpdateAudioInterruptionMode();

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);
		});
	}

	[Fact]
	public async Task ChangingPlayingMutedInterruptWhenAudibleMediaToMixWithOthersSetsTheMixingPlaybackCategory()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
			Assert.Equal(ambient, session.Category.ToString());

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
			manager.UpdateAudioInterruptionMode();

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);
		});
	}

	[Fact]
	public async Task RefusedCategoryIsLoggedAndDoesNotActivateTheAudioSession()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			var categoryError = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);
			using var recorder = AppleAudioSessionRecorder.Install();
			using var manager = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			manager.CreatePlatformView();
			recorder.NextCategoryError = categoryError;

			// Act
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Assert
			AotSafeAssert.Empty(recorder.Calls);
			var warning = Assert.Single(Logs.Entries, entry => entry.Level is LogLevel.Warning);
			Assert.Equal($"Failed to set the audio session category Playback: {categoryError.LocalizedDescription}", warning.Message);

			// Act
			manager.Dispose();

			// Assert
			AotSafeAssert.Empty(recorder.Calls);
		});
	}

	// A failed item can leave its player waiting for good, with no further change of the time control status
	[Fact]
	public async Task MediaThatFailsWhileThePlayerWaitsNoLongerDecidesTheAudioSession()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var failing = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			failing.CreatePlatformView();
			ReportTimeControlStatus(failing, AVPlayerTimeControlStatus.Playing);
			var player = failing.NativePlayer;
			failing.NativePlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.WaitingToPlayAtSpecifiedRate };
			using var item = new AppleFakeAVPlayerItem(AVAsset.FromUrl(NSUrl.FromFilename(BundlePath("video", "mp4")))) { StatusOverride = AVPlayerItemStatus.Failed };

			// Act
			try
			{
				await failing.RunItemStatusHandler(item, CancellationToken.None);
			}
			finally
			{
				failing.NativePlayer = player;
			}

			using var muted = CreateManager(CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true));
			muted.CreatePlatformView();

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	[Fact]
	public async Task PlayerThatPausesWithAFailedItemNoLongerDecidesTheAudioSession()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var failing = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			failing.CreatePlatformView();
			ReportTimeControlStatus(failing, AVPlayerTimeControlStatus.Playing);
			using var item = new AppleFakeAVPlayerItem(AVAsset.FromUrl(NSUrl.FromFilename(BundlePath("video", "mp4"))))
			{
				ErrorOverride = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1)
			};
			var pausedWithFailedItem = new AppleFakeAVPlayer
			{
				StatusOverride = AVPlayerStatus.ReadyToPlay,
				TimeControlStatusOverride = AVPlayerTimeControlStatus.Paused,
				UseCurrentItemOverride = true,
				CurrentItemOverride = item
			};

			// Act
			Poke(failing, failing.NativePlayer!, pausedWithFailedItem, "timeControlStatus");
			using var muted = CreateManager(CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true));
			muted.CreatePlatformView();

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible)]
	public async Task ExclusiveModeLeavesTheAudioSessionAloneUntilPlaybackStarts(AudioInterruptionMode mode)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var manager = CreateManager(CreateMediaElement(mode));

			// Act
			manager.CreatePlatformView();

			// Assert
			AotSafeAssert.Empty(recorder.Selectors);
			Assert.Equal(soloAmbient, session.Category.ToString());

			// Act
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Assert
			AotSafeAssert.SequenceEqual(["setCategory:withOptions:error:", "setActive:error:"], recorder.Selectors);
			AotSafeAssert.SequenceEqual([(playback, (AVAudioSessionCategoryOptions?)0)], recorder.CategoryCalls);

			// Act
			manager.Dispose();

			// Assert
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		});
	}

	[Fact]
	public async Task UnmutingAPausedInterruptWhenAudibleMediaElementLeavesTheAudioSessionAloneUntilPlaybackStarts()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			Assert.Equal(ambient, session.Category.ToString());

			// Act
			mediaElement.ShouldMute = false;
			manager.UpdateShouldMute();

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
			Assert.Single(recorder.CategoryCalls);
			AotSafeAssert.Empty(recorder.Calls);

			// Act
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			AotSafeAssert.SequenceEqual([activation], recorder.Calls);
		});
	}

	[Fact]
	public async Task MixWithOthersActivatesTheAudioSessionOnlyWhenPlaybackStarts()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var manager = CreateManager(CreateMediaElement(AudioInterruptionMode.MixWithOthers));

			// Act
			manager.CreatePlatformView();

			// Assert
			AotSafeAssert.SequenceEqual([(playback, (AVAudioSessionCategoryOptions?)AVAudioSessionCategoryOptions.MixWithOthers)], recorder.CategoryCalls);
			AotSafeAssert.Empty(recorder.Calls);

			// Act
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Assert
			AotSafeAssert.SequenceEqual([activation], recorder.Calls);
		});
	}

	// The app may have activated the session itself, for a player of its own
	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	public async Task MediaElementThatNeverPlayedDoesNotDeactivateTheAudioSession(AudioInterruptionMode mode)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var manager = CreateManager(CreateMediaElement(mode));
			manager.CreatePlatformView();

			// Act
			manager.Dispose();

			// Assert
			AotSafeAssert.Empty(recorder.Calls);
		});
	}

	[Fact]
	public async Task MediaElementThatOnlyWaitsDoesNotKeepTheAudioSessionActive()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var first = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			first.CreatePlatformView();
			ReportTimeControlStatus(first, AVPlayerTimeControlStatus.Playing);
			using var second = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			second.CreatePlatformView();

			// Act
			first.Dispose();

			// Assert
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);

			// Act
			ReportTimeControlStatus(second, AVPlayerTimeControlStatus.Playing);

			// Assert
			AotSafeAssert.Equal(activation, recorder.Calls[^1]);
			Assert.Equal(playback, session.Category.ToString());
		});
	}

	[Fact]
	public async Task PlayingAgainAfterAPauseLeavesTheAudioSessionAlone()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var manager = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			manager.CreatePlatformView();
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Act
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Assert
			Assert.Equal(2, recorder.Selectors.Count);
		});
	}

	[Fact]
	public async Task CategorySetBeforeTheFirstPlaybackSurvivesIt()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var manager = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			manager.CreatePlatformView();
			session.SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);

			// Act
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Assert
			Assert.Equal(playAndRecord, session.Category.ToString());
			AotSafeAssert.Empty(recorder.Calls);
		});
	}

	[Fact]
	public async Task FirstPlaybackReplacesTheCategoryThatWasThereWhenTheMediaElementWasCreated()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var muted = CreateManager(CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true));
			muted.CreatePlatformView();
			session.SetCategory(AVAudioSessionCategory.PlayAndRecord, 0);
			using var exclusive = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			exclusive.CreatePlatformView();

			// Act
			ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Playing);

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			AotSafeAssert.SequenceEqual([activation], recorder.Calls);
		});
	}

	[Fact]
	public async Task ExclusiveModeSetWhilePausedAppliesWhenPlaybackStartsEvenAfterSomethingElseSetTheCategory()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			var session = ResetAudioSession();

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;
			manager.UpdateAudioInterruptionMode();

			// Assert
			Assert.Equal(soloAmbient, session.Category.ToString());

			// Act
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Assert
			Assert.Equal(playback, session.Category.ToString());
			AotSafeAssert.Equal((playback, (AVAudioSessionCategoryOptions?)0), recorder.CategoryCalls[^1]);
		});
	}

	// The system refuses an activation during a phone call, for example
	[Fact]
	public async Task RefusedActivationIsTriedAgainWhenPlaybackStartsAgain()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			var activationError = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);
			using var recorder = AppleAudioSessionRecorder.Install();
			using var manager = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			manager.CreatePlatformView();
			recorder.NextActivationError = activationError;
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Act
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Assert
			AotSafeAssert.SequenceEqual([activation, activation], recorder.Calls);
			var warning = Assert.Single(Logs.Entries, entry => entry.Level is LogLevel.Warning);
			Assert.Equal($"Failed to activate the audio session: {activationError.LocalizedDescription}", warning.Message);

			// Act
			manager.Dispose();

			// Assert
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		});
	}

	// Uses the real player and its observer: loading media must not take the session either
	[Fact]
	public async Task LoadedButPausedDoNotMixMediaLeavesTheAudioSessionAloneUntilPlay()
	{
		// Arrange
		SetupApple();
		var recorder = await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			return AppleAudioSessionRecorder.Install();
		});

		try
		{
			var mediaElement = CreateMediaElement(AudioInterruptionMode.DoNotMix);

			await HostAsync(mediaElement, async handler =>
			{
				var session = AVAudioSession.SharedInstance();

				// Act
				await LoadAsync(mediaElement, handler, ResourceSource(longAudioResource));

				// Assert
				Assert.Equal(soloAmbient, session.Category.ToString());
				AotSafeAssert.Empty(recorder.CategoryCalls);

				// Act
				mediaElement.Play();

				// Assert
				await WaitUntilAsync(() => session.Category.ToString() == playback, "Playing the media did not set the Playback category.");
				AotSafeAssert.Contains(activation, recorder.Calls);
			});
		}
		finally
		{
			await InvokeOnMainThreadAsync(recorder.Dispose);
		}
	}

	// AVPlayer can activate the audio session before it reports the start, so the category must be there while the player is still paused
	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix, false, false)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, true, true)]
	public async Task PlaySetsTheCategoryWhileThePlayerIsStillPaused(AudioInterruptionMode mode, bool shouldMute, bool isAfterAPausedExclusiveOne)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement(mode, shouldMute);
			mediaElement.Source = ResourceSource(longAudioResource);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			await manager.UpdateSource();
			using var exclusive = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			if (isAfterAPausedExclusiveOne)
			{
				exclusive.CreatePlatformView();
				ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Playing);
				ReportTimeControlStatus(exclusive, AVPlayerTimeControlStatus.Paused);
			}

			using var recorder = AppleAudioSessionRecorder.Install();
			List<AVPlayerTimeControlStatus> statusesAtCategoryCalls = [];
			recorder.ObserveCategoryCall = () => statusesAtCategoryCalls.Add(manager.NativePlayer!.TimeControlStatus);

			// Act
			manager.Play();

			// Assert
			AotSafeAssert.SequenceEqual([AVPlayerTimeControlStatus.Paused], statusesAtCategoryCalls);
			Assert.Equal(isAfterAPausedExclusiveOne ? ambient : playback, session.Category.ToString());
		});
	}

	[Fact]
	public async Task StartThatThePlayerRefusesDoesNotCountAsPlaying()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.DoNotMix);
			mediaElement.Source = ResourceSource(longAudioResource);
			using var refused = CreateManager(mediaElement);
			refused.CreatePlatformView();
			await refused.UpdateSource();
			var player = refused.NativePlayer;
			refused.NativePlayer = new AppleFakeAVPlayer { TimeControlStatusOverride = AVPlayerTimeControlStatus.Paused };

			// Act
			try
			{
				refused.Play();
			}
			finally
			{
				refused.NativePlayer = player;
			}

			using var muted = CreateManager(CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true));
			muted.CreatePlatformView();

			// Assert
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	[Fact]
	public async Task PlayingFailedMediaLeavesTheAudioSessionAlone()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(async () =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.DoNotMix);
			mediaElement.Source = ResourceSource(longAudioResource);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			await manager.UpdateSource();
			using var item = new AppleFakeAVPlayerItem(AVAsset.FromUrl(NSUrl.FromFilename(BundlePath("video", "mp4")))) { StatusOverride = AVPlayerItemStatus.Failed };
			await manager.RunItemStatusHandler(item, CancellationToken.None);
			using var recorder = AppleAudioSessionRecorder.Install();

			// Act
			manager.Play();

			// Assert
			AotSafeAssert.Empty(recorder.Selectors);
			Assert.Equal(soloAmbient, session.Category.ToString());
		});
	}

	[Fact]
	public async Task SecondExclusiveMediaElementThatStartsNextToAPlayingOneWritesNothing()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			using var first = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			first.CreatePlatformView();
			ReportTimeControlStatus(first, AVPlayerTimeControlStatus.Playing);
			using var second = CreateManager(CreateMediaElement(AudioInterruptionMode.DoNotMix));
			second.CreatePlatformView();

			// Act
			ReportTimeControlStatus(second, AVPlayerTimeControlStatus.Playing);

			// Assert
			AotSafeAssert.SequenceEqual(["setCategory:withOptions:error:", "setActive:error:"], recorder.Selectors);

			// Act
			first.Dispose();

			// Assert
			AotSafeAssert.Empty(recorder.Deactivations);

			// Act
			second.Dispose();

			// Assert
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		});
	}

	[Fact]
	public async Task ActivationRefusedOnUnmuteDuringPlaybackIsTriedAgainAtTheNextStart()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			ResetAudioSession();
			using var recorder = AppleAudioSessionRecorder.Install();
			var mediaElement = CreateMediaElement(AudioInterruptionMode.InterruptWhenAudible, shouldMute: true);
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
			recorder.NextActivationError = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);
			mediaElement.ShouldMute = false;
			manager.UpdateShouldMute();

			// Act
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Paused);
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);

			// Assert
			AotSafeAssert.SequenceEqual([activation, activation], recorder.Calls);

			// Act
			manager.Dispose();

			// Assert
			AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], recorder.Deactivations);
		});
	}
}