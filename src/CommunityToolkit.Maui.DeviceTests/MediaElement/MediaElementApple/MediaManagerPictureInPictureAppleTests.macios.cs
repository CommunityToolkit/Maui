using AVKit;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Foundation;

namespace CommunityToolkit.Maui.DeviceTests;

// The tests call the delegate's callbacks themselves, so they run on any simulator: an iPhone simulator has no picture-in-picture
// (IsPictureInPictureSupported is false) and AVKit would never call them there.
[Category(TestCategory.MediaElementApple)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerPictureInPictureAppleTests : AppleMediaElementTestBase
{
	AppleMediaManager CreateManager(MediaElement mediaElement) => new(MauiContext, mediaElement, TestDispatcher.Current);

	[Fact]
	public async Task PictureInPictureFromTheInlinePlayerReportsPictureInPictureOnceItHasStartedAndDefaultOnceItHasStopped()
	{
		// Arrange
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

			// Act
			playerViewControllerDelegate.WillStartPictureInPicture(controller);

			// Assert
			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Empty(changes);

			// Act
			playerViewControllerDelegate.DidStartPictureInPicture(controller);

			// Assert
			Assert.Equal(MediaElementScreenState.PictureInPicture, mediaElement.FullScreenState);
			var started = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, started.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, started.NewState);

			// Act
			playerViewControllerDelegate.DidStopPictureInPicture(controller);

			// Assert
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
		// Arrange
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

			// Act
			playerViewControllerDelegate.WillStartPictureInPicture(controller);
			playerViewControllerDelegate.DidStartPictureInPicture(controller);
			playerViewControllerDelegate.WillEndFullScreenPresentation(controller, coordinator);
			coordinator.End(cancelled: false);

			// Assert
			Assert.Equal(MediaElementScreenState.PictureInPicture, mediaElement.FullScreenState);
			var moved = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.FullScreen, moved.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, moved.NewState);

			// Act
			// AVKit puts the video back on the page, not in full screen, and sends no full-screen callback
			playerViewControllerDelegate.DidStopPictureInPicture(controller);

			// Assert
			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Equal(2, changes.Count);
			Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].PreviousState);
			Assert.Equal(MediaElementScreenState.Default, changes[1].NewState);
		});
	}

	[Fact]
	public async Task FullScreenThatBeginsDuringPictureInPictureIsReportedOncePictureInPictureHasStopped()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var playerViewControllerDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			using var coordinator = new AppleFakeTransitionCoordinator();
			playerViewControllerDelegate.WillStartPictureInPicture(controller);
			playerViewControllerDelegate.DidStartPictureInPicture(controller);
			List<FullScreenStateChangedEventArgs> changes = [];
			mediaElement.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			playerViewControllerDelegate.WillBeginFullScreenPresentation(controller, coordinator);
			coordinator.End(cancelled: false);

			// Assert
			Assert.Equal(MediaElementScreenState.PictureInPicture, mediaElement.FullScreenState);
			Assert.Empty(changes);

			// Act
			playerViewControllerDelegate.DidStopPictureInPicture(controller);

			// Assert
			Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
			var stopped = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.PictureInPicture, stopped.PreviousState);
			Assert.Equal(MediaElementScreenState.FullScreen, stopped.NewState);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FailedToStartReportsWhereTheVideoIsThen(bool didFullScreenEndBeforeTheFailure)
	{
		// Arrange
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

			// Act
			playerViewControllerDelegate.WillStartPictureInPicture(controller);
			if (didFullScreenEndBeforeTheFailure)
			{
				playerViewControllerDelegate.WillEndFullScreenPresentation(controller, coordinator);
				coordinator.End(cancelled: false);

				// Assert
				Assert.Empty(changes);
			}

			// Act
			using var error = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);
			playerViewControllerDelegate.FailedToStartPictureInPicture(controller, error);

			// Assert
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

	[Fact]
	public async Task RepeatedDidStopRaisesNothingMore()
	{
		// Arrange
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

			// Act
			playerViewControllerDelegate.DidStopPictureInPicture(controller);

			// Assert
			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Empty(changes);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AllowsPictureInPicturePlaybackFollowsShouldAllowPictureInPicture(bool shouldAllowPictureInPicture)
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			mediaElement.ShouldAllowPictureInPicture = shouldAllowPictureInPicture;
			using var manager = CreateManager(mediaElement);

			// Act
			var (_, controller) = manager.CreatePlatformView();

			// Assert
			Assert.Equal(shouldAllowPictureInPicture, controller.AllowsPictureInPicturePlayback);

			// Act
			mediaElement.ShouldAllowPictureInPicture = !shouldAllowPictureInPicture;
			manager.UpdateShouldAllowPictureInPicture();

			// Assert
			Assert.Equal(!shouldAllowPictureInPicture, controller.AllowsPictureInPicturePlayback);
		});
	}

	// Turning AllowsPictureInPicturePlayback off could end a picture-in-picture that already shows, and the setting must not: it reaches AVKit once
	// picture-in-picture has stopped
	[Fact]
	public async Task TurningShouldAllowPictureInPictureOffDuringPictureInPictureWaitsUntilItHasStopped()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var playerViewControllerDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			playerViewControllerDelegate.WillStartPictureInPicture(controller);
			playerViewControllerDelegate.DidStartPictureInPicture(controller);

			// Act
			mediaElement.ShouldAllowPictureInPicture = false;
			manager.UpdateShouldAllowPictureInPicture();

			// Assert
			Assert.True(controller.AllowsPictureInPicturePlayback);
			Assert.Equal(MediaElementScreenState.PictureInPicture, mediaElement.FullScreenState);

			// Act
			playerViewControllerDelegate.DidStopPictureInPicture(controller);

			// Assert
			Assert.False(controller.AllowsPictureInPicturePlayback);
			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
		});
	}

	// A page popped during picture-in-picture disconnects its handler before AVKit stops picture-in-picture: the late callbacks of the released
	// delegate must change nothing, because the disconnect already reported Default. The video starts full screen because a delegate that
	// still listened would then report FullScreen: another Default would change nothing and the test couldn't fail
	[Fact]
	public async Task DidStopAfterTheManagerWasDisposedChangesNothing()
	{
		// Arrange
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
			playerViewControllerDelegate.WillStartPictureInPicture(controller);
			playerViewControllerDelegate.DidStartPictureInPicture(controller);
			((IMediaElement)mediaElement).ReportFullScreenState(MediaElementScreenState.Default);
			manager.Dispose();
			List<FullScreenStateChangedEventArgs> changes = [];
			mediaElement.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			var failure = Record.Exception(() => playerViewControllerDelegate.DidStopPictureInPicture(controller));

			// Assert
			Assert.Null(failure);
			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Empty(changes);
		});
	}
}
