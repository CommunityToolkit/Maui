using System.Reflection;
using AVFoundation;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using CoreMedia;
using Foundation;

namespace CommunityToolkit.Maui.DeviceTests;

// The player reports the position to the manager through a periodic time observer, which the player calls while the media plays and when its time
// jumps. The observer is added with the other observers of the player and removed with them, by the player that added it.
[Category(TestCategory.MediaElementApple)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerPositionAppleTests : AppleMediaElementTestBase
{
	[Fact]
	public async Task PositionFollowsThePlayingMedia()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));

			// Act
			mediaElement.Play();

			// Assert
			await WaitUntilAsync(() => mediaElement.Position > TimeSpan.FromSeconds(0.3), "MediaElement.Position did not follow the playing media.");
		});
	}

	// A seek that does not go through MediaElement.SeekTo, as the playback controls or a remote command make one
	[Fact]
	public async Task SeekOfThePausedPlayerItselfUpdatesThePosition()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			var player = handler.Manager!.NativePlayer!;
			Assert.Equal(0, player.Rate);

			// Act
			player.Seek(CMTime.FromSeconds(1, 600), CMTime.Zero, CMTime.Zero);

			// Assert
			await WaitUntilAsync(() => Math.Abs(mediaElement.Position.TotalSeconds - 1) < 0.05, () => $"MediaElement.Position is {mediaElement.Position} after a seek of the paused player to 1 s.");
		});
	}

	[Fact]
	public async Task StopTakesThePositionBackToTheStart()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			await mediaElement.SeekTo(TimeSpan.FromSeconds(1));
			await WaitUntilAsync(() => mediaElement.Position > TimeSpan.FromSeconds(0.9), "Precondition: MediaElement.Position did not follow the seek to 1 s.");

			// Act
			mediaElement.Stop();

			// Assert
			await WaitUntilAsync(() => mediaElement.Position == TimeSpan.Zero, () => $"MediaElement.Position is {mediaElement.Position} after Stop().");
		});
	}

	[Fact]
	public async Task PositionObserverBelongsToTheCurrentPlayer()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			// Act
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));

			// Assert
			Assert.Same(handler.Manager!.NativePlayer, GetPositionObserverPlayer(handler.Manager));
		});
	}

	// Removing the observer from any other player than the one that added it throws NSInvalidArgumentException, which ends the app. The test makes
	// the manager's Player another player before the source is applied, as SourceAfterThePlayerFailedOpensInANewPlayer does.
	[Fact]
	public async Task PlayerThatReplacesAFailedPlayerTakesOverThePositionObserver()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			var original = handler.Manager!.NativePlayer!;
			var fake = new AppleFakeAVPlayer { StatusOverride = AVPlayerStatus.Failed };
			handler.Manager.NativePlayer = fake;
			handler.Manager.NativePlayerViewController!.Player = fake;

			try
			{
				// Act
				await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));

				// Assert
				var replacement = handler.Manager.NativePlayer!;
				Assert.NotSame(fake, replacement);
				Assert.Same(replacement, GetPositionObserverPlayer(handler.Manager));

				// Act
				mediaElement.Play();

				// Assert
				await WaitUntilAsync(() => mediaElement.Position > TimeSpan.FromSeconds(0.3), "MediaElement.Position did not follow the media of the new player.");
			}
			finally
			{
				original.Dispose();
			}
		});
	}

	[Fact]
	public async Task DisconnectRemovesThePositionObserver()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			var manager = handler.Manager!;
			Assert.NotNull(GetPositionObserverPlayer(manager));

			// Act
			handler.Disconnect();

			// Assert
			Assert.Null(GetPositionObserverPlayer(manager));
		});
	}

	[Fact]
	public async Task ClearingTheSourceOfEndedMediaResetsDurationAndPosition()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();
		var events = new MediaElementEvents(mediaElement);

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			mediaElement.Play();
			await WaitUntilAsync(() => events.Ended > 0, "The media did not play to its end.");
			await WaitUntilThePlayerRestsAsync(handler.Manager!.NativePlayer!);
			Assert.True(mediaElement.Position > TimeSpan.FromSeconds(0.3), $"Precondition: MediaElement.Position is {mediaElement.Position} at the end of the media.");

			// Act
			mediaElement.Source = null;
			await handler.Manager.TakeSourceUpdates();

			// Assert
			AotSafeAssert.Equal((TimeSpan.Zero, TimeSpan.Zero), (mediaElement.Position, mediaElement.Duration));
		});
	}

	[Fact]
	public async Task ClearingTheSourceOfPausedMediaResetsDurationAndPosition()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			mediaElement.Play();
			await WaitUntilAsync(() => mediaElement.Position > TimeSpan.FromSeconds(0.3), "Precondition: MediaElement.Position did not follow the playing media.");
			mediaElement.Pause();
			await WaitUntilThePlayerRestsAsync(handler.Manager!.NativePlayer!);

			// Act
			mediaElement.Source = null;
			await handler.Manager.TakeSourceUpdates();

			// Assert
			AotSafeAssert.Equal((TimeSpan.Zero, TimeSpan.Zero), (mediaElement.Position, mediaElement.Duration));
		});
	}

	// A player that is left playing without media starts the next source by itself, even without ShouldAutoPlay
	[Fact]
	public async Task ClearingTheSourceRightAfterPlayLeavesThePlayerPaused()
	{
		// Arrange
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			var manager = handler.Manager!;
			var player = manager.NativePlayer!;
			await manager.TakeSourceUpdates();
			mediaElement.Source = ResourceSource(VideoResource);
			mediaElement.Play();
			Assert.Equal(1f, player.Rate);

			// Act
			mediaElement.Source = null;
			await manager.TakeSourceUpdates();

			// Assert
			Assert.Equal(0f, player.Rate);
		});
	}

	// The observer still owes its calls for the end of the playback: one that ran after the media was taken away would reset the values by itself
	static async Task WaitUntilThePlayerRestsAsync(AVPlayer player)
	{
		await WaitUntilAsync(() => player.TimeControlStatus is AVPlayerTimeControlStatus.Paused, () => $"The player did not come to rest: {player.TimeControlStatus}.");
		await Task.Delay(TimeSpan.FromMilliseconds(500));
	}

	static AVPlayer? GetPositionObserverPlayer(MediaManager manager)
	{
		var observer = ((AVPlayer Player, NSObject Token)?)typeof(MediaManager).GetField("periodicTimeObserver", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(manager);
		return observer?.Player;
	}
}