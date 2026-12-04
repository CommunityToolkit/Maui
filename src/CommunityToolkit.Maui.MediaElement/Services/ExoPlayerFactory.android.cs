using Android.Content;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using AudioAttributes = AndroidX.Media3.Common.AudioAttributes;

namespace CommunityToolkit.Maui.Media.Services;

// Builds the player of a MediaElement to follow Android's guidelines for media apps (https://developer.android.com/media/optimize/audio-focus):
// - it takes the audio focus to play, so the media of another app pauses, and it pauses, or plays more quietly, while another app holds it;
// - it pauses when the audio is about to move from headphones to the speaker (https://developer.android.com/media/platform/output#becoming-noisy).
static class ExoPlayerFactory
{
	// The handler can prepare the source and start playback before it maps ShouldMute and Volume, so the player handles the audio focus from
	// the start only when the MediaElement will be audible
	public static IExoPlayer Create(Context context, bool isAudible)
	{
		var audioAttributes = new AudioAttributes.Builder()
			.SetUsage(C.UsageMedia)?
			.Build() ?? throw new InvalidOperationException("AudioAttributes.Builder.Build() returned null");

		var builder = new ExoPlayerBuilder(context);
		builder.SetAudioAttributes(audioAttributes, isAudible);
		builder.SetHandleAudioBecomingNoisy(true);

		return builder.Build() ?? throw new InvalidOperationException("Player cannot be null");
	}

	// A muted player plays no sound, so it does not take the audio focus: a silent video does not stop the media of another app
	public static void UpdateAudioFocusHandling(IExoPlayer player)
	{
		var isAudible = player.Volume > 0;
		player.SetAudioAttributes(player.AudioAttributes, isAudible);
	}
}