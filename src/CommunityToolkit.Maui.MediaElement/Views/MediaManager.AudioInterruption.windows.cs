using CommunityToolkit.Maui.Media.Services;
using Microsoft.Extensions.Logging;
using Windows.Media.Playback;

namespace CommunityToolkit.Maui.Core.Views;

partial class MediaManager
{
	// UI thread only
	bool isPlaybackInProgress;
	bool isDuckingOtherApps;

	protected virtual partial void PlatformUpdateAudioInterruptionMode()
	{
		if (Dispatcher.IsDispatchRequired)
		{
			Dispatcher.Dispatch(UpdateOtherAppsAudio);
		}
		else
		{
			UpdateOtherAppsAudio();
		}
	}

	// Windows plays every app's audio together, so the modes that affect other apps do it themselves, and only while the media plays
	void UpdateOtherAppsAudio()
	{
		isPlaybackInProgress = GetPlayerInUse()?.PlaybackSession.PlaybackState switch
		{
			MediaPlaybackState.Playing => true,
			// Media that runs out of data goes on by itself
			MediaPlaybackState.Buffering => isPlaybackInProgress,
			_ => false,
		};

		var shouldDuckOtherApps = isPlaybackInProgress && MediaElement.AudioInterruptionMode is Core.AudioInterruptionMode.DuckOthers;
		if (shouldDuckOtherApps != isDuckingOtherApps)
		{
			isDuckingOtherApps = shouldDuckOtherApps;
			(shouldDuckOtherApps ? OtherAppsAudioDucker.StartAsync() : OtherAppsAudioDucker.StopAsync())
				.SafeFireAndForget(exception => Logger.LogWarning(exception, "Unable to change the volume of other apps' audio"));
		}
	}
}
