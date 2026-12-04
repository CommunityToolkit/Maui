using System.Collections.Concurrent;
using System.Runtime.Versioning;
using Android.Content;
using Android.Media;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using C = AndroidX.Media3.Common.C;
using Media3AudioAttributes = AndroidX.Media3.Common.AudioAttributes;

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
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync();

		await WithHandlerAsync(mediaElement, handler =>
		{
			var player = GetPlayer(mediaElement);
			Assert.Equal(AudioInterruptionMode.Default, mediaElement.AudioInterruptionMode);
			Assert.Equal(Media3AudioAttributes.Default, player.AudioAttributes);

			mediaElement.AudioInterruptionMode = AudioInterruptionMode.MixWithOthers;
			Assert.Equal(C.AudioContentTypeMovie, player.AudioAttributes!.ContentType);
			Assert.Equal(C.UsageMedia, player.AudioAttributes.Usage);

			mediaElement.AudioInterruptionMode = AudioInterruptionMode.Default;
			Assert.Equal(Media3AudioAttributes.Default, player.AudioAttributes);
		});
	}

	// ExoPlayer requests AUDIOFOCUS_GAIN for every media playback that handles focus, so DuckOthers pauses other audio (a full Loss) rather
	// than ducking it.
	[Theory]
	[InlineData(AudioInterruptionMode.DoNotMix)]
	[InlineData(AudioInterruptionMode.DuckOthers)]
	[InlineData(AudioInterruptionMode.AdaptiveInterruption)]
	public async Task PlaybackTakesAudioFocus(AudioInterruptionMode mode)
	{
		SetupProbeBuilder();
		using var otherPlayer = new AudioFocusHolder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = mode);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);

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
	[InlineData(true, AudioInterruptionMode.NonInterrupting)]
	public async Task PlaybackLeavesAudioFocusAloneUntilDoNotMixIsSet(bool isModeSet, AudioInterruptionMode mode)
	{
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
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			AotSafeAssert.Empty(otherPlayer.Changes);

			mediaElement.AudioInterruptionMode = AudioInterruptionMode.DoNotMix;

			await WaitUntilAsync(() => otherPlayer.Changes.Contains(AudioFocus.Loss), () => $"The test's focus was not lost after DoNotMix: {otherPlayer.Describe()}.");
		});
	}

	// Autoplay starts through PlayWhenReady, not Play(), so silent autoplay stays out of the way until the media becomes audible
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AdaptiveInterruptionTakesAudioFocusOnlyOnceAudible(bool startsMuted)
	{
		SetupProbeBuilder();
		using var otherPlayer = new AudioFocusHolder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element =>
		{
			element.AudioInterruptionMode = AudioInterruptionMode.AdaptiveInterruption;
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
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			AotSafeAssert.Empty(otherPlayer.Changes);

			if (startsMuted)
			{
				mediaElement.ShouldMute = false;
			}
			else
			{
				mediaElement.Volume = 1;
			}

			await WaitUntilAsync(() => otherPlayer.Changes.Contains(AudioFocus.Loss), () => $"The test's focus was not lost once audible: {otherPlayer.Describe()}.");
		});
	}

	// A player that handles audio focus pauses when another app takes it. Once silenced, AdaptiveInterruption has given focus up, so the
	// muted media keeps playing. AudioFocusTakenByAnotherAppPausesPlayback shows the pause that this guards against.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AdaptiveInterruptionGivesUpAudioFocusOnceSilent(bool silenceByMuting)
	{
		SetupProbeBuilder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = AudioInterruptionMode.AdaptiveInterruption);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayedLongEnoughAsync(mediaElement);

			if (silenceByMuting)
			{
				mediaElement.ShouldMute = true;
			}
			else
			{
				mediaElement.Volume = 0;
			}

			using var otherPlayer = new AudioFocusHolder();
			var player = GetPlayer(mediaElement);
			var positionWhenFocusWasTaken = player.CurrentPosition;

			await WaitUntilAsync(() => player.CurrentPosition > positionWhenFocusWasTaken + playedLongEnoughMs, () => $"The silenced media stopped playing ({DescribePlayback(mediaElement)}).");
			Assert.True(player.PlayWhenReady);
			Assert.Equal(MediaElementState.Playing, mediaElement.CurrentState);
		});
	}

	[Fact]
	public async Task AudioFocusTakenByAnotherAppPausesPlayback()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateAutoPlayingMediaElementAsync(element => element.AudioInterruptionMode = AudioInterruptionMode.DoNotMix);

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitUntilPlayedLongEnoughAsync(mediaElement);
			var player = GetPlayer(mediaElement);

			using var otherPlayer = new AudioFocusHolder();

			await WaitUntilAsync(() => !player.PlayWhenReady, () => $"The player kept playing after losing audio focus ({DescribePlayback(mediaElement)}).");
		});
	}

	[Fact]
	public async Task AdaptiveInterruptionTakesAudioFocusOnPlayWhileMuted()
	{
		SetupProbeBuilder();
		using var otherPlayer = new AudioFocusHolder();
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.AudioInterruptionMode = AudioInterruptionMode.AdaptiveInterruption;
			element.ShouldMute = true;
			element.ShouldLoopPlayback = true;
			element.Source = MediaSource.FromResource(toneAsset);
		});

		await WithHandlerAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			AotSafeAssert.Empty(otherPlayer.Changes);

			mediaElement.Play();

			await WaitUntilAsync(() => otherPlayer.Changes.Contains(AudioFocus.Loss), () => $"The test's focus was not lost after Play(): {otherPlayer.Describe()}.");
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

	[SupportedOSPlatform("android26.0")]
	sealed class AudioFocusHolder : Java.Lang.Object, AudioManager.IOnAudioFocusChangeListener
	{
		readonly AudioManager audioManager;
		readonly AudioFocusRequestClass request;

		public AudioFocusHolder()
		{
			audioManager = (AudioManager)Android.App.Application.Context.GetSystemService(Context.AudioService)!;
			var attributes = new AudioAttributes.Builder().SetUsage(AudioUsageKind.Media)!.SetContentType(AudioContentType.Music)!.Build()!;
			request = new AudioFocusRequestClass.Builder(AudioFocus.Gain).SetAudioAttributes(attributes)!.SetOnAudioFocusChangeListener(this)!.Build()!;

			Assert.Equal(AudioFocusRequest.Granted, audioManager.RequestAudioFocus(request));
		}

		public ConcurrentQueue<AudioFocus> Changes { get; } = new();

		public void OnAudioFocusChange(AudioFocus focusChange) => Changes.Enqueue(focusChange);

		public string Describe() => Changes.IsEmpty ? "no focus change" : string.Join(", ", Changes);

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				audioManager.AbandonAudioFocusRequest(request);
			}

			base.Dispose(disposing);
		}
	}
}