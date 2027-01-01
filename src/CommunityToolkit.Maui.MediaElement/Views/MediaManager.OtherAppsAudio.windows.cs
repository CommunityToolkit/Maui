using CommunityToolkit.Maui.Media.Services;
using Microsoft.Extensions.Logging;

namespace CommunityToolkit.Maui.Core.Views;

partial class MediaManager
{
	// Media that buffers, or whose volume changes, has not started again: music that the user resumed meanwhile must not be paused a second time.
	// UI thread only
	bool hasAskedOtherAppsToPause;

	// MediaElement keeps its CurrentState when the handler disconnects: until this manager's player reports one, it can be the Playing of an earlier player.
	// UI thread only
	internal bool HasPlayerReportedState { get; set; }

	// Tests count the requests here
	internal Func<Task> PauseOtherAppsAsync { get; set; } = OtherAppsMedia.PauseAsync;

	// UI thread only
	internal void UpdateOtherAppsAudio()
	{
		var canStopOtherApps = MediaElement.AudioInterruptionMode switch
		{
			Core.AudioInterruptionMode.DoNotMix => true,
			Core.AudioInterruptionMode.InterruptWhenAudible => IsAudible,
			_ => false,
		};
		var isPlaying = MediaElement.CurrentState switch
		{
			MediaElementState.Playing => true,
			// Media that runs out of data goes on by itself
			MediaElementState.Buffering => hasAskedOtherAppsToPause,
			_ => false,
		};

		// An update that was queued before Dispose runs after it, and then finds no player
		var shouldStopOtherApps = mediaPlayer is not null && canStopOtherApps && HasPlayerReportedState && isPlaying;

		if (shouldStopOtherApps && !hasAskedOtherAppsToPause)
		{
			PauseOtherAppsAsync().SafeFireAndForget(exception => Logger.LogWarning(exception, "Unable to ask other apps to pause: they play on"));
		}

		hasAskedOtherAppsToPause = shouldStopOtherApps;
	}
}