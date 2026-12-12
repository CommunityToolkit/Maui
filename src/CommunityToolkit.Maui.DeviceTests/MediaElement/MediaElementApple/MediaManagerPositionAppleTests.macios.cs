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
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));

			mediaElement.Play();

			await WaitUntilAsync(() => mediaElement.Position > TimeSpan.FromSeconds(0.3), "MediaElement.Position did not follow the playing media.");
		});
	}

	// A seek that does not go through MediaElement.SeekTo, as the playback controls or a remote command make one
	[Fact]
	public async Task SeekOfThePausedPlayerItselfUpdatesThePosition()
	{
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			var player = handler.Manager!.NativePlayer!;
			Assert.Equal(0, player.Rate);

			player.Seek(CMTime.FromSeconds(1, 600), CMTime.Zero, CMTime.Zero);

			await WaitUntilAsync(() => Math.Abs(mediaElement.Position.TotalSeconds - 1) < 0.05, $"MediaElement.Position is {mediaElement.Position} after a seek of the paused player to 1 s.");
		});
	}

	[Fact]
	public async Task StopTakesThePositionBackToTheStart()
	{
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			await mediaElement.SeekTo(TimeSpan.FromSeconds(1));
			await WaitUntilAsync(() => mediaElement.Position > TimeSpan.FromSeconds(0.9), "Precondition: MediaElement.Position did not follow the seek to 1 s.");

			mediaElement.Stop();

			await WaitUntilAsync(() => mediaElement.Position == TimeSpan.Zero, $"MediaElement.Position is {mediaElement.Position} after Stop().");
		});
	}

	[Fact]
	public async Task PositionObserverBelongsToTheCurrentPlayer()
	{
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));

			Assert.Same(handler.Manager!.NativePlayer, GetPositionObserverPlayer(handler.Manager));
		});
	}

	// Removing the observer from any other player than the one that added it throws NSInvalidArgumentException, which ends the app. The test makes
	// the manager's Player another player before the source is applied, as SourceAfterThePlayerFailedOpensInANewPlayer does.
	[Fact]
	public async Task PlayerThatReplacesAFailedPlayerTakesOverThePositionObserver()
	{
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
				await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));

				var replacement = handler.Manager.NativePlayer!;
				Assert.NotSame(fake, replacement);
				Assert.Same(replacement, GetPositionObserverPlayer(handler.Manager));

				mediaElement.Play();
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
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			var manager = handler.Manager!;
			Assert.NotNull(GetPositionObserverPlayer(manager));

			handler.Disconnect();

			Assert.Null(GetPositionObserverPlayer(manager));
		});
	}

	static AVPlayer? GetPositionObserverPlayer(MediaManager manager)
	{
		var observer = ((AVPlayer Player, NSObject Token)?)typeof(MediaManager).GetField("periodicTimeObserver", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(manager);
		return observer?.Player;
	}
}