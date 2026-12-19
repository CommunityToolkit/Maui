using AVKit;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Foundation;

namespace CommunityToolkit.Maui.DeviceTests;

// The tests call the delegate's callbacks in the order AVKit calls them on an iPad and on Mac Catalyst (issue #3556), so they run on any
// simulator: an iPhone simulator has no picture-in-picture (IsPictureInPictureSupported is false) and AVKit would never call them there.
[Category(TestCategory.MediaElementApple)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerPictureInPictureAppleTests : AppleMediaElementTestBase
{
	AppleMediaManager CreateManager(MediaElement mediaElement) => new(MauiContext, mediaElement, TestDispatcher.Current);

	[Fact]
	public async Task PictureInPictureFromTheInlinePlayerReportsPictureInPictureOnceItHasStartedAndDefaultOnceItHasStopped()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			Console.WriteLine($"AVPictureInPictureController.IsPictureInPictureSupported: {AVPictureInPictureController.IsPictureInPictureSupported}");
			var mediaElement = CreateMediaElement();
			List<FullScreenStateChangedEventArgs> changes = [];
			mediaElement.FullScreenStateChanged += (_, e) => changes.Add(e);
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var playerViewControllerDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);

			playerViewControllerDelegate.WillStartPictureInPicture(controller);

			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Empty(changes);

			playerViewControllerDelegate.DidStartPictureInPicture(controller);

			Assert.Equal(MediaElementScreenState.PictureInPicture, mediaElement.FullScreenState);
			var started = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, started.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, started.NewState);

			playerViewControllerDelegate.DidStopPictureInPicture(controller);

			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Equal(2, changes.Count);
			Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].PreviousState);
			Assert.Equal(MediaElementScreenState.Default, changes[1].NewState);
		});
	}

	// From full screen, AVKit ends its full-screen player after DidStart. Reported, that end would say Default while the picture-in-picture
	// window still shows: the move must be a single FullScreen to PictureInPicture.
	[Fact]
	public async Task PictureInPictureFromFullScreenReportsOneChangeAndAbsorbsTheFullScreenEndThatFollowsDidStart()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var playerViewControllerDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			using var coordinator = new AppleFakeTransitionCoordinator();
			playerViewControllerDelegate.WillBeginFullScreenPresentation(controller, coordinator);
			coordinator.End(cancelled: false);
			Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
			List<FullScreenStateChangedEventArgs> changes = [];
			mediaElement.FullScreenStateChanged += (_, e) => changes.Add(e);

			playerViewControllerDelegate.WillStartPictureInPicture(controller);
			playerViewControllerDelegate.DidStartPictureInPicture(controller);
			playerViewControllerDelegate.WillEndFullScreenPresentation(controller, coordinator);
			coordinator.End(cancelled: false);

			Assert.Equal(MediaElementScreenState.PictureInPicture, mediaElement.FullScreenState);
			var moved = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.FullScreen, moved.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, moved.NewState);

			// AVKit puts the video back on the page, not in full screen, and sends no full-screen callback
			playerViewControllerDelegate.DidStopPictureInPicture(controller);

			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Equal(2, changes.Count);
			Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].PreviousState);
			Assert.Equal(MediaElementScreenState.Default, changes[1].NewState);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FailedToStartReportsWhereTheVideoIsThen(bool didFullScreenEndBeforeTheFailure)
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var playerViewControllerDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			using var coordinator = new AppleFakeTransitionCoordinator();
			playerViewControllerDelegate.WillBeginFullScreenPresentation(controller, coordinator);
			coordinator.End(cancelled: false);
			List<FullScreenStateChangedEventArgs> changes = [];
			mediaElement.FullScreenStateChanged += (_, e) => changes.Add(e);

			playerViewControllerDelegate.WillStartPictureInPicture(controller);
			if (didFullScreenEndBeforeTheFailure)
			{
				playerViewControllerDelegate.WillEndFullScreenPresentation(controller, coordinator);
				coordinator.End(cancelled: false);
				Assert.Empty(changes);
			}

			using var error = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);
			playerViewControllerDelegate.FailedToStartPictureInPicture(controller, error);

			if (didFullScreenEndBeforeTheFailure)
			{
				Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
				var left = Assert.Single(changes);
				Assert.Equal(MediaElementScreenState.FullScreen, left.PreviousState);
				Assert.Equal(MediaElementScreenState.Default, left.NewState);
			}
			else
			{
				Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
				Assert.Empty(changes);
			}
		});
	}

	// Mac Catalyst raises DidStop twice when the user closes the picture-in-picture window
	[Fact]
	public async Task RepeatedDidStopRaisesNothingMore()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var playerViewControllerDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			playerViewControllerDelegate.WillStartPictureInPicture(controller);
			playerViewControllerDelegate.DidStartPictureInPicture(controller);
			playerViewControllerDelegate.DidStopPictureInPicture(controller);
			List<FullScreenStateChangedEventArgs> changes = [];
			mediaElement.FullScreenStateChanged += (_, e) => changes.Add(e);

			playerViewControllerDelegate.DidStopPictureInPicture(controller);

			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Empty(changes);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AllowsPictureInPicturePlaybackFollowsShouldAllowPictureInPicture(bool shouldAllowPictureInPicture)
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			mediaElement.ShouldAllowPictureInPicture = shouldAllowPictureInPicture;
			using var manager = CreateManager(mediaElement);

			var (_, controller) = manager.CreatePlatformView();

			Assert.Equal(shouldAllowPictureInPicture, controller.AllowsPictureInPicturePlayback);

			mediaElement.ShouldAllowPictureInPicture = !shouldAllowPictureInPicture;
			manager.UpdateShouldAllowPictureInPicture();

			Assert.Equal(!shouldAllowPictureInPicture, controller.AllowsPictureInPicturePlayback);
		});
	}

	// AVKit ends picture-in-picture at once when AllowsPictureInPicturePlayback turns false while it shows, and the setting must not end one that
	// already shows: it reaches AVKit once picture-in-picture has stopped
	[Fact]
	public async Task TurningShouldAllowPictureInPictureOffDuringPictureInPictureWaitsUntilItHasStopped()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var playerViewControllerDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			playerViewControllerDelegate.WillStartPictureInPicture(controller);
			playerViewControllerDelegate.DidStartPictureInPicture(controller);

			mediaElement.ShouldAllowPictureInPicture = false;
			manager.UpdateShouldAllowPictureInPicture();

			Assert.True(controller.AllowsPictureInPicturePlayback);
			Assert.Equal(MediaElementScreenState.PictureInPicture, mediaElement.FullScreenState);

			playerViewControllerDelegate.DidStopPictureInPicture(controller);

			Assert.False(controller.AllowsPictureInPicturePlayback);
			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
		});
	}

	// A page popped during picture-in-picture disconnects its handler before AVKit stops picture-in-picture: the late callbacks of the released
	// delegate must change nothing, because the disconnect already reported Default
	[Fact]
	public async Task DidStopAfterTheManagerWasDisposedChangesNothing()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var playerViewControllerDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			playerViewControllerDelegate.WillStartPictureInPicture(controller);
			playerViewControllerDelegate.DidStartPictureInPicture(controller);
			((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.Default);

			manager.Dispose();
			List<FullScreenStateChangedEventArgs> changes = [];
			mediaElement.FullScreenStateChanged += (_, e) => changes.Add(e);
			var failure = Record.Exception(() => playerViewControllerDelegate.DidStopPictureInPicture(controller));

			Assert.Null(failure);
			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Empty(changes);
		});
	}
}
