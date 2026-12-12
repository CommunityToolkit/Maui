using AVFoundation;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// AVAudioSession is process-wide, so each test first moves it to SoloAmbient, a category that no mode uses: whatever a test then reads was
// set by the manager, not left behind by an earlier test.
[Category(TestCategory.MediaElementApple)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerAudioInterruptionAppleTests : AppleMediaElementTestBase
{
	const AVAudioSessionCategoryOptions mixingOptions = AVAudioSessionCategoryOptions.MixWithOthers | AVAudioSessionCategoryOptions.DuckOthers;

	static readonly string playback = AVAudioSessionCategory.Playback.GetConstant()!.ToString();
	static readonly string ambient = AVAudioSessionCategory.Ambient.GetConstant()!.ToString();
	static readonly string soloAmbient = AVAudioSessionCategory.SoloAmbient.GetConstant()!.ToString();

	AppleMediaManager CreateManager(MediaElement mediaElement) => new(MauiContext, mediaElement, TestDispatcher.Current);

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
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = mode;
			using var manager = CreateManager(mediaElement);

			manager.CreatePlatformView();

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
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			mediaElement.ShouldMute = shouldMute;
			mediaElement.Volume = volume;
			using var manager = CreateManager(mediaElement);

			manager.CreatePlatformView();

			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	// Default must leave existing apps unchanged, including options an app set itself. What SetCategory(Playback) without options does to them
	// differs between OS versions, so the test measures it on this device.
	[Fact]
	public async Task DefaultModeKeepsTheAudioSessionOptionsAsBeforeAudioInterruptionModeExisted()
	{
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
			manager.CreatePlatformView();

			Assert.Equal(AudioInterruptionMode.Default, mediaElement.AudioInterruptionMode);
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(expectedOptions, session.CategoryOptions);
		});
	}

	[Fact]
	public async Task VolumeOfZeroSilencesThePlayerEvenWithinTheVolumeTolerance()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			mediaElement.Volume = 0.005;
			using var manager = CreateManager(mediaElement);
			var (player, _) = manager.CreatePlatformView();

			mediaElement.Volume = 0;
			manager.UpdateVolume();

			Assert.Equal(0f, player.Volume);
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	[Fact]
	public async Task VolumeLeavingZeroReachesThePlayerEvenWithinTheVolumeTolerance()
	{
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

			mediaElement.Volume = 0.005;
			manager.UpdateVolume();

			Assert.Equal(0.005f, player.Volume);
			Assert.Equal(playback, session.Category.ToString());
		});
	}

	// Dispose releases the session only for a manager with a player, so a mode change before CreatePlatformView mustn't activate it
	[Fact]
	public async Task AudioInterruptionModeChangeWithoutAPlayerLeavesTheAudioSessionAlone()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);

			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;
			manager.UpdateAudioInterruptionMode();

			Assert.Equal(soloAmbient, session.Category.ToString());
		});
	}

	[Fact]
	public async Task InterruptWhenAudibleFollowsMuteAndVolume()
	{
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

			mediaElement.ShouldMute = false;
			manager.UpdateShouldMute();
			Assert.Equal(playback, session.Category.ToString());

			mediaElement.Volume = 0;
			manager.UpdateVolume();
			Assert.Equal(ambient, session.Category.ToString());

			mediaElement.Volume = 0.5;
			manager.UpdateVolume();
			Assert.Equal(playback, session.Category.ToString());
		});
	}

	// The test changes the session behind MediaManager's back, so a volume change that reapplied it would show
	[Fact]
	public async Task InterruptWhenAudibleSetsTheAudioSessionOnlyWhenAudibilityChanges()
	{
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

			mediaElement.Volume = 0.5;
			manager.UpdateVolume();
			mediaElement.ShouldMute = false;
			manager.UpdateShouldMute();
			Assert.Equal(soloAmbient, session.Category.ToString());

			mediaElement.Volume = 0;
			manager.UpdateVolume();
			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	// Apps often call Play() from code for a muted background video, which must not stop other apps' audio
	[Fact]
	public async Task PlayLeavesInterruptWhenAudibleAmbientWhileMuted()
	{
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

			manager.Play();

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
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = mode;
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			var session = ResetAudioSession();

			mediaElement.ShouldMute = true;
			manager.UpdateShouldMute();
			mediaElement.Volume = 0.5;
			manager.UpdateVolume();
			manager.Play();

			Assert.Equal(soloAmbient, session.Category.ToString());
		});
	}

	// Apple asks to duck other apps' audio only for a few seconds, and ducking lasts until the session is deactivated: the session ducks while
	// the media plays, so other apps' audio comes back up once it pauses.
	[Fact]
	public async Task DuckOthersDucksOnlyWhileTheMediaPlays()
	{
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.DuckOthers;

		await HostAsync(mediaElement, async handler =>
		{
			var session = AVAudioSession.SharedInstance();
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);

			mediaElement.Play();
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "The player did not start playing.");
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.DuckOthers | AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);

			mediaElement.Pause();
			await WaitUntilAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The player did not pause.");
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);
		});
	}

	[Fact]
	public async Task ChangingTheModeOfAHostedMediaElementUpdatesTheAudioSession()
	{
		SetupApple();
		var mediaElement = CreateMediaElement();
		mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;

		await HostAsync(mediaElement, async handler =>
		{
			await handler.Manager!.TakeSourceUpdates();
			var session = AVAudioSession.SharedInstance();
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & mixingOptions);

			mediaElement.AudioInterruptionMode = AudioInterruptionMode.NonInterrupting;
			Assert.Equal(ambient, session.Category.ToString());

			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;
			Assert.Equal(playback, session.Category.ToString());
			Assert.Equal((AVAudioSessionCategoryOptions)0, session.CategoryOptions & mixingOptions);
		});
	}
}