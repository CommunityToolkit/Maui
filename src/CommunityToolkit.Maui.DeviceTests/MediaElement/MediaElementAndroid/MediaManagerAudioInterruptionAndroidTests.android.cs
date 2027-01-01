using System.Collections.Concurrent;
using System.Runtime.Versioning;
using Android.Content;
using Android.Media;
using Android.Runtime;
using AndroidX.Media3.ExoPlayer;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using C = AndroidX.Media3.Common.C;
using Media3AudioAttributes = AndroidX.Media3.Common.AudioAttributes;
using PlayerConsts = AndroidX.Media3.Common.BasePlayer.InterfaceConsts;

namespace CommunityToolkit.Maui.DeviceTests;

// The test holds audio focus itself, as another app's player would, and watches whether MediaElement's playback takes it away. A case that
// expects to keep focus then switches to DoNotMix at run time and waits for the loss, which proves the listener was able to see one.
[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
[SupportedOSPlatform("android26.0")]
public class MediaManagerAudioInterruptionAndroidTests : MediaElementAndroidTestBase
{
	const long playedLongEnoughMs = 300;

	[Fact]
	public async Task DefaultModeKeepsExoPlayersDefaultAudioAttributes()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			// Act
			var player = GetPlayer(mediaElement);
			// Assert
			Assert.Equal(AudioInterruptionMode.Default, mediaElement.AudioInterruptionMode);
			Assert.Equal(Media3AudioAttributes.Default, player.AudioAttributes);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
			// Assert
			Assert.Equal(C.AudioContentTypeMovie, player.AudioAttributes!.ContentType);
			Assert.Equal(C.UsageMedia, player.AudioAttributes.Usage);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.Default;
			// Assert
			Assert.Equal(Media3AudioAttributes.Default, player.AudioAttributes);
		});
	}

	// The test resets the player's audio attributes behind MediaManager's back, so a volume change that reapplied them would show
	[Fact]
	public async Task InterruptWhenAudibleSetsTheAudioAttributesOnlyWhenAudibilityChanges()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(element => element.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible);

		await WithHandlerAsync(mediaElement, handler =>
		{
			var player = GetPlayer(mediaElement);
			Assert.Equal(C.AudioContentTypeMovie, player.AudioAttributes!.ContentType);
			player.SetAudioAttributes(Media3AudioAttributes.Default, false);

			// Act
			mediaElement.Volume = 0.5;
			// Assert
			Assert.Equal(Media3AudioAttributes.Default, player.AudioAttributes);

			// Act
			mediaElement.Volume = 0;
			// Assert
			Assert.Equal(C.AudioContentTypeMovie, player.AudioAttributes!.ContentType);
		});
	}

	// ExoPlayer requests AUDIOFOCUS_GAIN for every media playback that handles focus, so other audio gets a full Loss, never a request to duck
	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible)]
	public async Task PlaybackTakesAudioFocus(AudioInterruptionMode mode)
	{
		// Arrange
		SetupProbeBuilder();
		using var otherPlayer = new AudioFocusHolder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = mode);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			// Act
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);

			// Assert
			await WaitUntilAsync(() => otherPlayer.Changes.Contains(AudioFocus.Loss), () => $"The test's focus was not lost: {otherPlayer.Describe()}.");
			AotSafeAssert.DoesNotContain(AudioFocus.LossTransientCanDuck, otherPlayer.Changes);
		});
	}

	// Default is Android's behavior from before AudioInterruptionMode existed. The rows also cover switching to DoNotMix at run time,
	// including from an element whose mode was never set.
	[Theory]
	[InlineData(false, AudioInterruptionMode.Default)]
	[InlineData(true, AudioInterruptionMode.Default)]
	[InlineData(true, AudioInterruptionMode.MixWithOthers)]
	public async Task PlaybackLeavesAudioFocusAloneUntilDoNotMixIsSet(bool isModeSet, AudioInterruptionMode mode)
	{
		// Arrange
		SetupProbeBuilder();
		using var otherPlayer = new AudioFocusHolder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element =>
		{
			if (isModeSet)
			{
				element.AudioInterruptionMode = mode;
			}
		});
		Assert.Equal(mode, mediaElement.AudioInterruptionMode);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			// Act
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			// Assert
			AotSafeAssert.Empty(otherPlayer.Changes);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;

			// Assert
			await WaitUntilAsync(() => otherPlayer.Changes.Contains(AudioFocus.Loss), () => $"The test's focus was not lost after DoNotMix: {otherPlayer.Describe()}.");
		});
	}

	// Silent playback stays out of the way until the media becomes audible
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task InterruptWhenAudibleTakesAudioFocusOnlyOnceAudible(bool startsMuted)
	{
		// Arrange
		SetupProbeBuilder();
		using var otherPlayer = new AudioFocusHolder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element =>
		{
			element.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			if (startsMuted)
			{
				element.ShouldMute = true;
			}
			else
			{
				element.Volume = 0;
			}
		});

		await WithHandlerAsync(mediaElement, async _ =>
		{
			// Act
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			// Assert
			AotSafeAssert.Empty(otherPlayer.Changes);

			// Act
			if (startsMuted)
			{
				mediaElement.ShouldMute = false;
			}
			else
			{
				mediaElement.Volume = 1;
			}

			// Assert
			await WaitUntilAsync(() => otherPlayer.Changes.Contains(AudioFocus.Loss), () => $"The test's focus was not lost once audible: {otherPlayer.Describe()}.");
		});
	}

	// A player that handles audio focus pauses when another app takes it. Once silenced, InterruptWhenAudible has given focus up, so the
	// muted media keeps playing. AudioFocusTakenByAnotherAppPausesPlayback shows the pause that this guards against.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task InterruptWhenAudibleGivesUpAudioFocusOnceSilent(bool isSilencedByMuting)
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayedLongEnoughAsync(mediaElement);

			// Act
			if (isSilencedByMuting)
			{
				mediaElement.ShouldMute = true;
			}
			else
			{
				mediaElement.Volume = 0;
			}

			using var otherPlayer = new AudioFocusHolder();
			var player = GetPlayer(mediaElement);
			// Assert
			await WaitUntilStillPlayingAsync(mediaElement);
			Assert.True(player.PlayWhenReady);
			Assert.Equal(MediaElementState.Playing, mediaElement.CurrentState);
		});
	}

	[Fact]
	public async Task AudioFocusTakenByAnotherAppPausesPlayback()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = AudioInterruptionMode.DoNotMix);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			var player = GetPlayer(mediaElement);

			// Act
			using var otherPlayer = new AudioFocusHolder();

			// Assert
			await WaitUntilAsync(() => !player.PlayWhenReady, () => $"The player kept playing after losing audio focus ({DescribePlayback(mediaElement)}).");
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
		});
	}

	// A short loss, such as a phone call, stops playback, and it plays again once the focus comes back
	[Fact]
	public async Task ShortAudioFocusLossStopsPlaybackUntilTheFocusComesBack()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = AudioInterruptionMode.DoNotMix);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			var player = GetPlayer(mediaElement);

			// Act
			using var phoneCall = new AudioFocusHolder(AudioFocus.GainTransient);

			// Assert
			await WaitUntilSuppressedAsync(player);
			Assert.True(player.PlayWhenReady);
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);

			// Act
			phoneCall.Dispose();

			// Assert
			await WaitUntilAsync(() => player.PlaybackSuppressionReason == PlayerConsts.PlaybackSuppressionReasonNone && player.IsPlaying,
				() => $"The player did not play again once the audio focus came back: {DescribePlayer(player)}.");
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
		});
	}

	[Fact]
	public async Task PauseDuringAShortAudioFocusLossStaysPausedWhenTheFocusComesBack()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = AudioInterruptionMode.DoNotMix);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			var player = GetPlayer(mediaElement);
			using var phoneCall = new AudioFocusHolder(AudioFocus.GainTransient);
			await WaitUntilSuppressedAsync(player);
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);

			// Act
			mediaElement.Pause();
			phoneCall.Dispose();

			// Assert
			await WaitUntilAsync(() => player.PlaybackSuppressionReason == PlayerConsts.PlaybackSuppressionReasonNone,
				() => $"The audio focus did not come back: {DescribePlayer(player)}.");
			Assert.False(player.PlayWhenReady);
			Assert.Equal(MediaElementState.Paused, mediaElement.CurrentState);
		});
	}

	// The server holds the media back, so that the short loss starts while the player is still loading it
	[Fact]
	public async Task MediaThatLoadsDuringAShortAudioFocusLossOpensAsPaused()
	{
		// Arrange
		using var server = new LoopbackHttpServer(new Dictionary<string, (byte[], string)> { ["/tone.wav"] = (await ReadAssetAsync(toneAsset), "audio/wav") });
		var heldMediaResponse = server.HoldResponses("/tone.wav");
		SetupProbeBuilder();
		using var otherPlayer = new AudioFocusHolder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;
			element.ShouldAutoPlay = true;
			element.Source = MediaSource.FromUri(server.GetUri("/tone.wav"));
		});
		using var recorder = new MediaElementRecorder(mediaElement);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			var player = GetPlayer(mediaElement);
			await WaitUntilAsync(() => otherPlayer.Changes.Contains(AudioFocus.Loss), () => $"The test's focus was not lost: {otherPlayer.Describe()}.");
			using var phoneCall = new AudioFocusHolder(AudioFocus.GainTransient);
			await WaitUntilSuppressedAsync(player);
			Assert.Equal(0, recorder.OpenedCount);

			// Act
			heldMediaResponse.SetResult();
			await WaitUntilLoadedAsync(mediaElement, recorder);

			// Assert
			Assert.Equal(MediaElementState.Paused, mediaElement.CurrentState);
			AotSafeAssert.DoesNotContain(MediaElementState.Playing, recorder.States);
		});
	}

	[Theory]
	[InlineData(AudioInterruptionMode.Default)]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.MixWithOthers)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible)]
	public async Task UnpluggingHeadphonesPausesAudiblePlaybackInEveryMode(AudioInterruptionMode mode)
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = mode);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			var player = GetPlayer(mediaElement);

			// Act
			SendAudioBecomingNoisy(player);

			// Assert
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.False(player.PlayWhenReady);
		});
	}

	[Theory]
	[InlineData(AudioInterruptionMode.Default, true)]
	[InlineData(AudioInterruptionMode.DoNotMix, true)]
	[InlineData(AudioInterruptionMode.MixWithOthers, true)]
	[InlineData(AudioInterruptionMode.InterruptWhenAudible, true)]
	[InlineData(AudioInterruptionMode.Default, false)]
	public async Task UnpluggingHeadphonesPausesSilentPlaybackOnlyOnceAudible(AudioInterruptionMode mode, bool isSilencedByMuting)
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element =>
		{
			element.AudioInterruptionMode = mode;
			if (isSilencedByMuting)
			{
				element.ShouldMute = true;
			}
			else
			{
				element.Volume = 0;
			}
		});

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			var player = GetPlayer(mediaElement);

			// Act
			SendAudioBecomingNoisy(player);

			// Assert
			await WaitUntilStillPlayingAsync(mediaElement);
			Assert.True(player.PlayWhenReady);

			// Act
			if (isSilencedByMuting)
			{
				mediaElement.ShouldMute = false;
			}
			else
			{
				mediaElement.Volume = 1;
			}

			SendAudioBecomingNoisy(player);

			// Assert
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.False(player.PlayWhenReady);
		});
	}

	[Fact]
	public async Task UnpluggingHeadphonesLeavesPlaybackAloneOnceMuted()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = AudioInterruptionMode.Default);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			var player = GetPlayer(mediaElement);

			// Act
			mediaElement.ShouldMute = true;
			SendAudioBecomingNoisy(player);

			// Assert
			await WaitUntilStillPlayingAsync(mediaElement);
			Assert.True(player.PlayWhenReady);
		});
	}

	[Fact]
	public async Task SettingTheModeBackToDefaultGivesUpAudioFocusButNotHeadphoneHandling()
	{
		// Arrange
		SetupProbeBuilder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = AudioInterruptionMode.DoNotMix);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			var player = GetPlayer(mediaElement);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.Default;
			using var otherPlayer = new AudioFocusHolder();

			// Assert
			await WaitUntilStillPlayingAsync(mediaElement);
			Assert.True(player.PlayWhenReady);

			// Act
			SendAudioBecomingNoisy(player);

			// Assert
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.False(player.PlayWhenReady);
		});
	}

	// Apps often call Play() from code for a muted background video, which must not stop other apps' audio
	[Fact]
	public async Task PlayLeavesAudioFocusAloneForInterruptWhenAudibleWhileMuted()
	{
		// Arrange
		SetupProbeBuilder();
		using var otherPlayer = new AudioFocusHolder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			element.ShouldMute = true;
			element.ShouldLoopPlayback = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			AotSafeAssert.Empty(otherPlayer.Changes);

			// Act
			mediaElement.Play();
			await WaitUntilPlayedLongEnoughAsync(mediaElement);

			// Assert
			AotSafeAssert.Empty(otherPlayer.Changes);

			// Act
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;

			// Assert
			await WaitUntilAsync(() => otherPlayer.Changes.Contains(AudioFocus.Loss), () => $"The test's focus was not lost after DoNotMix: {otherPlayer.Describe()}.");
		});
	}

	static Task<MediaElement> CreateAutoPlayingMediaElementAsync(Action<MediaElement> configure) =>
		CreateMediaElementAsync(element =>
		{
			configure(element);
			element.ShouldAutoPlay = true;
			element.ShouldLoopPlayback = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});

	// ExoPlayer requests focus before it starts playing, and the system delivers a loss to the main looper that these waits keep running.
	static async Task WaitUntilPlayedLongEnoughAsync(MediaElement mediaElement)
	{
		await WaitForStateAsync(mediaElement, MediaElementState.Playing);
		await WaitUntilAsync(() => GetPlayer(mediaElement).CurrentPosition > playedLongEnoughMs, () => $"The media did not play ({DescribePlayback(mediaElement)}).");
	}

	// The media loops, so near its end the position starts again before it is far enough past the starting one
	static Task WaitUntilStillPlayingAsync(MediaElement mediaElement)
	{
		var player = GetPlayer(mediaElement);
		var startingPosition = player.CurrentPosition;
		return WaitUntilAsync(() => player.CurrentPosition < startingPosition || player.CurrentPosition > startingPosition + playedLongEnoughMs, () => $"The media stopped playing ({DescribePlayback(mediaElement)}).");
	}

	static Task WaitUntilSuppressedAsync(IExoPlayer player) =>
		WaitUntilAsync(() => player.PlaybackSuppressionReason == PlayerConsts.PlaybackSuppressionReasonTransientAudioFocusLoss && !player.IsPlaying,
			() => $"The player kept playing while another app held the audio focus: {DescribePlayer(player)}.");

	static string DescribePlayer(IExoPlayer player) =>
		FormattableString.Invariant($"PlayWhenReady: {player.PlayWhenReady}, IsPlaying: {player.IsPlaying}, PlaybackSuppressionReason: {player.PlaybackSuppressionReason}");

	// Only the system may send ACTION_AUDIO_BECOMING_NOISY, which it does when headphones are unplugged, so the test hands the intent to the
	// receiver that ExoPlayer registered for it. Platforms/Android/proguard.cfg keeps the two fields.
	static void SendAudioBecomingNoisy(IExoPlayer player)
	{
		var audioBecomingNoisyManager = GetJavaField(player.JavaCast<Java.Lang.Object>(), "audioBecomingNoisyManager");
		var receiver = GetJavaField(audioBecomingNoisyManager, "receiver");
		var onReceive = receiver.Class.GetMethod("onReceive", Java.Lang.Class.FromType(typeof(Context)), Java.Lang.Class.FromType(typeof(Intent)))
			?? throw new InvalidOperationException($"{receiver.Class.Name} has no onReceive method.");

		onReceive.Invoke(receiver, Android.App.Application.Context, new Intent(AudioManager.ActionAudioBecomingNoisy));
	}

	static Java.Lang.Object GetJavaField(Java.Lang.Object instance, string name)
	{
		var field = instance.Class.GetDeclaredField(name);
		field.Accessible = true;
		return field.Get(instance) ?? throw new InvalidOperationException($"{instance.Class.Name}.{name} is null.");
	}

	[SupportedOSPlatform("android26.0")]
	sealed class AudioFocusHolder : IDisposable
	{
		readonly AudioFocusListener listener = new();
		readonly AudioManager audioManager;
		readonly AudioFocusRequestClass request;

		public AudioFocusHolder(AudioFocus focusGain = AudioFocus.Gain)
		{
			audioManager = (AudioManager)Android.App.Application.Context.GetSystemService(Context.AudioService)!;
			var attributes = new AudioAttributes.Builder().SetUsage(AudioUsageKind.Media)!.SetContentType(AudioContentType.Music)!.Build()!;
			request = new AudioFocusRequestClass.Builder(focusGain).SetAudioAttributes(attributes)!.SetOnAudioFocusChangeListener(listener)!.Build()!;

			Assert.Equal(AudioFocusRequest.Granted, audioManager.RequestAudioFocus(request));
		}

		public ConcurrentQueue<AudioFocus> Changes => listener.Changes;

		public string Describe() => Changes.IsEmpty ? "no focus change" : string.Join(", ", Changes);

		// The listener is never disposed: Android can still deliver a change on the main thread after the request is abandoned
		public void Dispose() => audioManager.AbandonAudioFocusRequest(request);

		sealed class AudioFocusListener : Java.Lang.Object, AudioManager.IOnAudioFocusChangeListener
		{
			public ConcurrentQueue<AudioFocus> Changes { get; } = new();

			public void OnAudioFocusChange(AudioFocus focusChange) => Changes.Enqueue(focusChange);
		}
	}
}