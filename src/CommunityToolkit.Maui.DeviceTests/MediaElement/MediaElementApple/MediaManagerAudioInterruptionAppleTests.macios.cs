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

	// iOS adds MixWithOthers to a session that ducks others: ducking implies mixing.
	[Theory]
	[InlineData(AudioInterruptionMode.Default, false, (AVAudioSessionCategoryOptions)0)]
	[InlineData(AudioInterruptionMode.DoNotMix, false, (AVAudioSessionCategoryOptions)0)]
	[InlineData(AudioInterruptionMode.MixWithOthers, false, AVAudioSessionCategoryOptions.MixWithOthers)]
	[InlineData(AudioInterruptionMode.DuckOthers, false, AVAudioSessionCategoryOptions.DuckOthers | AVAudioSessionCategoryOptions.MixWithOthers)]
	[InlineData(AudioInterruptionMode.NonInterrupting, true, (AVAudioSessionCategoryOptions)0)]
	[InlineData(AudioInterruptionMode.AdaptiveInterruption, false, (AVAudioSessionCategoryOptions)0)]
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
			Assert.Equal(expectedOptions, session.CategoryOptions & mixingOptions);
		});
	}

	[Theory]
	[InlineData(true, 1.0)]
	[InlineData(false, 0.0)]
	public async Task AdaptiveInterruptionStartsAmbientWhileMutedOrSilent(bool shouldMute, double volume)
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.AdaptiveInterruption;
			mediaElement.ShouldMute = shouldMute;
			mediaElement.Volume = volume;
			using var manager = CreateManager(mediaElement);

			manager.CreatePlatformView();

			Assert.Equal(ambient, session.Category.ToString());
		});
	}

	[Fact]
	public async Task AdaptiveInterruptionFollowsMuteAndVolume()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.AdaptiveInterruption;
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

	// An explicit Play() is the interaction that promotes the session, even while muted. Autoplay does not go through Play().
	[Fact]
	public async Task PlayPromotesAdaptiveInterruptionWhileMuted()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = ResetAudioSession();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.AdaptiveInterruption;
			mediaElement.ShouldMute = true;
			using var manager = CreateManager(mediaElement);
			manager.CreatePlatformView();
			Assert.Equal(ambient, session.Category.ToString());

			manager.Play();

			Assert.Equal(playback, session.Category.ToString());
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