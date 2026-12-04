using System.Collections.Concurrent;
using Android.Content;
using Android.Media;
using Android.Runtime;
using AndroidX.Media3.ExoPlayer;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using PlayerConsts = AndroidX.Media3.Common.BasePlayer.InterfaceConsts;

namespace CommunityToolkit.Maui.DeviceTests;

// The player follows Android's guidelines for media apps (https://developer.android.com/media/optimize/audio-focus). Another request for the
// audio focus, from this test, stands for another app: the system gives the focus to one request at a time, whichever app made it.
[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerAudioFocusAndroidTests : MediaElementAndroidTestBase
{
	[Fact]
	public async Task LosingTheAudioFocusPausesTheMediaElement()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(PlayTheToneInALoop);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);

			using var audioFocusHolder = AudioFocusHolder.Request(AudioFocus.Gain);

			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.False(GetPlayer(mediaElement).PlayWhenReady);
		});
	}

	// A transient loss is a phone call or a navigation prompt: the player stops playing, and plays again once the focus comes back.
	[Fact]
	public async Task LosingTheAudioFocusForAWhileStopsPlaybackUntilTheFocusComesBack()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(PlayTheToneInALoop);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			var player = GetPlayer(mediaElement);

			using (AudioFocusHolder.Request(AudioFocus.GainTransient))
			{
				await WaitUntilAsync(() => player.PlaybackSuppressionReason == PlayerConsts.PlaybackSuppressionReasonTransientAudioFocusLoss && !player.IsPlaying,
					() => $"The player kept playing while another request held the audio focus: {DescribePlayer(player)}.");
				Assert.True(player.PlayWhenReady);
			}

			await WaitUntilAsync(() => player.PlaybackSuppressionReason == PlayerConsts.PlaybackSuppressionReasonNone && player.IsPlaying,
				() => $"The player did not play again once the audio focus came back: {DescribePlayer(player)}.");
		});
	}

	// A muted MediaElement plays no sound, so it leaves the audio focus, and the media of another app plays on; unmuted, it takes the focus.
	[Fact]
	public async Task MutedMediaElementTakesTheAudioFocusOnlyOnceItIsUnmuted()
	{
		SetupProbeBuilder();
		using var audioFocusHolder = AudioFocusHolder.Request(AudioFocus.Gain);
		var mediaElement = await CreateMediaElementAsync(element =>
		{
			element.ShouldMute = true;
			PlayTheToneInALoop(element);
		});

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);
			await Task.Delay(500);
			// Assert.Empty of an enum collection makes a generic method at run time, which NativeAOT cannot
			Assert.True(audioFocusHolder.FocusChanges.IsEmpty, $"The muted MediaElement took the audio focus. Focus changes: [{string.Join(", ", audioFocusHolder.FocusChanges)}].");

			mediaElement.ShouldMute = false;

			await WaitUntilAsync(() => audioFocusHolder.FocusChanges.Contains(AudioFocus.Loss),
				() => $"The unmuted MediaElement did not take the audio focus. Focus changes: [{string.Join(", ", audioFocusHolder.FocusChanges)}].");
			Assert.Equal(MediaElementState.Playing, mediaElement.CurrentState);
		});
	}

	[Fact]
	public async Task AudioBecomingNoisyPausesTheMediaElement()
	{
		SetupProbeBuilder();
		var mediaElement = await CreateMediaElementAsync(PlayTheToneInALoop);

		await HostAsync(mediaElement, async _ =>
		{
			await WaitForStateAsync(mediaElement, MediaElementState.Playing);

			SendAudioBecomingNoisy(GetPlayer(mediaElement));

			await WaitForStateAsync(mediaElement, MediaElementState.Paused);
			Assert.False(GetPlayer(mediaElement).PlayWhenReady);
		});
	}

	static void PlayTheToneInALoop(MediaElement mediaElement)
	{
		mediaElement.ShouldLoopPlayback = true;
		mediaElement.ShouldAutoPlay = true;
		mediaElement.Source = MediaSource.FromResource(toneAsset);
	}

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

	sealed class AudioFocusHolder : Java.Lang.Object, AudioManager.IOnAudioFocusChangeListener
	{
		readonly AudioManager audioManager;
		readonly AudioFocusRequestClass audioFocusRequest;

		AudioFocusHolder(AudioFocus focusGain)
		{
			audioManager = (AudioManager)(Android.App.Application.Context.GetSystemService(Context.AudioService) ?? throw new InvalidOperationException("No AudioManager."));
			var audioAttributes = new Android.Media.AudioAttributes.Builder().SetUsage(AudioUsageKind.Media)!.Build()!;
			audioFocusRequest = new AudioFocusRequestClass.Builder(focusGain)
				.SetAudioAttributes(audioAttributes)!
				.SetOnAudioFocusChangeListener(this)!
				.Build()!;
		}

		public ConcurrentQueue<AudioFocus> FocusChanges { get; } = new();

		public static AudioFocusHolder Request(AudioFocus focusGain)
		{
			var audioFocusHolder = new AudioFocusHolder(focusGain);
			var result = audioFocusHolder.audioManager.RequestAudioFocus(audioFocusHolder.audioFocusRequest);
			if (result is not AudioFocusRequest.Granted)
			{
				audioFocusHolder.Dispose();
				throw new InvalidOperationException($"The audio focus request was not granted: {result}.");
			}

			return audioFocusHolder;
		}

		public void OnAudioFocusChange(AudioFocus focusChange) => FocusChanges.Enqueue(focusChange);

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				audioManager.AbandonAudioFocusRequest(audioFocusRequest);
			}

			base.Dispose(disposing);
		}
	}
}