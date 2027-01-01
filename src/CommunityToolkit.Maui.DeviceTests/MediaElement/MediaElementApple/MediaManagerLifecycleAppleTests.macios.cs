using System.Reflection;
using AVFoundation;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners;
using CommunityToolkit.Maui.Views;
using Foundation;
using Microsoft.Extensions.Logging;
using ObjCRuntime;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

// The manager is created directly (its public API) so that the tests see exactly what CreatePlatformView does, without the handler's
// property mapper.
[Category(TestCategory.MediaElementApple)]
[Collection(TestCollections.DisableParallelization)]
public class MediaManagerLifecycleAppleTests : AppleMediaElementTestBase
{
	[Fact]
	public async Task CreatePlatformViewReturnsAnAvPlayerHostedByThePlayerViewController()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(CreateMediaElement());

			var (player, controller) = manager.CreatePlatformView();

			Assert.IsType<AVPlayer>(player);
			Assert.Same(player, controller.Player);
			Assert.Same(player, manager.NativePlayer);
			Assert.Same(controller, manager.NativePlayerViewController);
		});
	}

	// AVKit only calls the delegate methods the delegate answers: the other tests call the C# overrides directly, so only this proves AVKit can reach
	// them, and that AVKit keeps its own dismiss and restore behavior for picture-in-picture and full screen
	[Fact]
	public async Task PlayerViewControllerDelegateAnswersOnlyTheFullScreenAndPictureInPictureSelectorsItHandles()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(CreateMediaElement());
			var (_, controller) = manager.CreatePlatformView();
			var playerViewControllerDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);

			Assert.True(playerViewControllerDelegate.RespondsToSelector(new Selector("playerViewController:willBeginFullScreenPresentationWithAnimationCoordinator:")));
			Assert.True(playerViewControllerDelegate.RespondsToSelector(new Selector("playerViewController:willEndFullScreenPresentationWithAnimationCoordinator:")));
			Assert.True(playerViewControllerDelegate.RespondsToSelector(new Selector("playerViewControllerWillStartPictureInPicture:")));
			Assert.True(playerViewControllerDelegate.RespondsToSelector(new Selector("playerViewControllerDidStartPictureInPicture:")));
			Assert.True(playerViewControllerDelegate.RespondsToSelector(new Selector("playerViewController:failedToStartPictureInPictureWithError:")));
			Assert.True(playerViewControllerDelegate.RespondsToSelector(new Selector("playerViewControllerDidStopPictureInPicture:")));
			Assert.False(playerViewControllerDelegate.RespondsToSelector(new Selector("playerViewControllerWillStopPictureInPicture:")));
			Assert.False(playerViewControllerDelegate.RespondsToSelector(new Selector("playerViewControllerShouldAutomaticallyDismissAtPictureInPictureStart:")));
			Assert.False(playerViewControllerDelegate.RespondsToSelector(new Selector("playerViewController:restoreUserInterfaceForPictureInPictureStopWithCompletionHandler:")));
			Assert.False(playerViewControllerDelegate.RespondsToSelector(new Selector("playerViewController:restoreUserInterfaceForFullScreenExitWithCompletionHandler:")));
		});
	}

	// AVKit tells the delegate of the AVPlayerViewController about a full screen transition before the transition runs
	[Fact]
	public async Task FullScreenTransitionChangesTheFullScreenStateOfTheMediaElementOnceItHasEnded()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			List<FullScreenStateChangedEventArgs> fullScreenStateChanges = [];
			mediaElement.FullScreenStateChanged += (_, e) => fullScreenStateChanges.Add(e);
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var fullScreenDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			using var coordinator = new AppleFakeTransitionCoordinator();

			fullScreenDelegate.WillBeginFullScreenPresentation(controller, coordinator);

			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			coordinator.End(cancelled: false);
			Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
			var entered = Assert.Single(fullScreenStateChanges);
			Assert.Equal(MediaElementScreenState.Default, entered.PreviousState);
			Assert.Equal(MediaElementScreenState.FullScreen, entered.NewState);

			fullScreenDelegate.WillEndFullScreenPresentation(controller, coordinator);

			Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
			coordinator.End(cancelled: false);
			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Equal(2, fullScreenStateChanges.Count);
			Assert.Equal(MediaElementScreenState.FullScreen, fullScreenStateChanges[1].PreviousState);
			Assert.Equal(MediaElementScreenState.Default, fullScreenStateChanges[1].NewState);
		});
	}

	// The user can let go of the swipe that dismisses the full screen player before it is far enough: the player then stays full screen
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CancelledFullScreenTransitionKeepsTheFullScreenStateOfTheMediaElement(bool isLeavingFullScreen)
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var fullScreenDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			using var coordinator = new AppleFakeTransitionCoordinator();
			if (isLeavingFullScreen)
			{
				fullScreenDelegate.WillBeginFullScreenPresentation(controller, coordinator);
				coordinator.End(cancelled: false);
			}

			var fullScreenStateBefore = mediaElement.FullScreenState;
			List<FullScreenStateChangedEventArgs> fullScreenStateChanges = [];
			mediaElement.FullScreenStateChanged += (_, e) => fullScreenStateChanges.Add(e);

			if (isLeavingFullScreen)
			{
				fullScreenDelegate.WillEndFullScreenPresentation(controller, coordinator);
			}
			else
			{
				fullScreenDelegate.WillBeginFullScreenPresentation(controller, coordinator);
			}

			coordinator.End(cancelled: true);

			Assert.Equal(isLeavingFullScreen ? MediaElementScreenState.FullScreen : MediaElementScreenState.Default, fullScreenStateBefore);
			Assert.Equal(fullScreenStateBefore, mediaElement.FullScreenState);
			Assert.Empty(fullScreenStateChanges);
		});
	}

	// AnimateAlongsideTransition answers false when it does not queue the animation block. UIKit can still run the completion then, so the state
	// changes there, and not at all for a cancelled transition
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FullScreenTransitionWhoseAnimationIsNotQueuedChangesTheFullScreenStateOnlyWhenItCompletes(bool cancelled)
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			List<FullScreenStateChangedEventArgs> fullScreenStateChanges = [];
			mediaElement.FullScreenStateChanged += (_, e) => fullScreenStateChanges.Add(e);
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var fullScreenDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			using var coordinator = new AppleFakeTransitionCoordinator { QueuesAnimations = false };

			fullScreenDelegate.WillBeginFullScreenPresentation(controller, coordinator);

			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Empty(fullScreenStateChanges);

			coordinator.End(cancelled);

			Assert.Equal(cancelled ? MediaElementScreenState.Default : MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
			Assert.Equal(cancelled ? 0 : 1, fullScreenStateChanges.Count);
		});
	}

	[Fact]
	public async Task FullScreenTransitionThatEndsAfterTheManagerWasDisposedLeavesTheFullScreenStateOfTheMediaElement()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			using var manager = CreateManager(mediaElement);
			var (_, controller) = manager.CreatePlatformView();
			var fullScreenDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			using var coordinator = new AppleFakeTransitionCoordinator();
			fullScreenDelegate.WillBeginFullScreenPresentation(controller, coordinator);

			manager.Dispose();
			var failure = Record.Exception(() => coordinator.End(cancelled: false));

			Assert.Null(failure);
			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
		});
	}

	// Calling CreatePlatformView again releases what the first call made: the first view controller must not report full screen anymore
	[Fact]
	public async Task CreatePlatformViewTwiceReleasesThePlayerViewControllerDelegateOfTheFirstPlayerViewController()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var mediaElement = CreateMediaElement();
			List<FullScreenStateChangedEventArgs> fullScreenStateChanges = [];
			mediaElement.FullScreenStateChanged += (_, e) => fullScreenStateChanges.Add(e);
			using var manager = CreateManager(mediaElement);

			var (_, firstController) = manager.CreatePlatformView();
			var firstDelegate = Assert.IsType<PlayerViewControllerDelegate>(firstController.Delegate);

			var (_, secondController) = manager.CreatePlatformView();

			Assert.Null(firstController.Delegate);
			var secondDelegate = Assert.IsType<PlayerViewControllerDelegate>(secondController.Delegate);
			Assert.NotSame(firstDelegate, secondDelegate);

			using var coordinator = new AppleFakeTransitionCoordinator();
			firstDelegate.WillBeginFullScreenPresentation(firstController, coordinator);
			coordinator.End(cancelled: false);

			Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			Assert.Empty(fullScreenStateChanges);
		});
	}

	// The native controller holds its delegate weakly and can outlive the manager, for example while a presentation animation still runs
	[Fact]
	public async Task DisposeDetachesThePlayerViewControllerDelegateFromAPlayerViewControllerThatOutlivesTheManager()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(CreateMediaElement());
			var (_, controller) = manager.CreatePlatformView();
			var fullScreenDelegate = Assert.IsType<PlayerViewControllerDelegate>(controller.Delegate);
			using var nativeHolder = NSArray.FromNSObjects(controller, fullScreenDelegate);

			manager.Dispose();

			var heldController = nativeHolder.GetItem<AVKit.AVPlayerViewController>(0);
			Assert.NotNull(heldController);
			Assert.Null(heldController.Delegate);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CreatePlatformViewAppliesTheMutedStateOfTheMediaElement(bool shouldMute)
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(new MediaElement { ShouldMute = shouldMute });

			var (player, _) = manager.CreatePlatformView();

			Assert.Equal(shouldMute, player.Muted);
		});
	}

	[Theory]
	[InlineData(0.0)]
	[InlineData(0.25)]
	[InlineData(0.98)]
	public async Task CreatePlatformViewAppliesTheVolumeOfTheMediaElement(double volume)
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(new MediaElement { Volume = volume });

			var (player, _) = manager.CreatePlatformView();

			Assert.Equal(volume, player.Volume, precision: 3);
		});
	}

	[Theory]
	[InlineData(1.0)]
	[InlineData(0.995)]
	public async Task CreatePlatformViewLeavesThePlayerVolumeAloneWithinTheTolerance(double volume)
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(new MediaElement { Volume = volume });

			var (player, _) = manager.CreatePlatformView();

			// A new AVPlayer is at full volume; a difference of at most 0.01 is not written to the player.
			Assert.Equal(1.0f, player.Volume);
		});
	}

	AppleMediaManager CreateManager(MediaElement mediaElement) => new(MauiContext, mediaElement, TestDispatcher.Current);

	[Fact]
	public async Task CreatePlatformViewConfiguresTheNowPlayingInfoCenterPolicyOfThePlatform()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(CreateMediaElement());

			var (_, controller) = manager.CreatePlatformView();

#if IOS
			// iOS: the toolkit publishes the Now Playing info itself (Metadata), so the controller must not.
			Assert.False(controller.UpdatesNowPlayingInfoCenter);
#else
			// Mac Catalyst: the controller keeps publishing it. True is also AVPlayerViewController's default, so this arm documents the
			// platform's state rather than proving the assignment.
			Assert.True(controller.UpdatesNowPlayingInfoCenter);
#endif
		});
	}

	[Fact]
	public async Task CreatePlatformViewSwitchesTheAudioSessionToPlayback()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var session = AVAudioSession.SharedInstance();
			session.SetCategory(AVAudioSessionCategory.Ambient);
			Assert.Equal(AVAudioSessionCategory.Ambient.GetConstant()!.ToString(), session.Category.ToString());
			using var manager = CreateManager(CreateMediaElement());

			// Act
			manager.CreatePlatformView();

			// Assert
			Assert.Equal(AVAudioSessionCategory.Playback.GetConstant()!.ToString(), session.Category.ToString());
			Assert.Equal(AVAudioSessionCategoryOptions.MixWithOthers, session.CategoryOptions & AVAudioSessionCategoryOptions.MixWithOthers);
		});
	}

	static readonly (bool Active, AVAudioSessionSetActiveOptions Options) activation = (true, default);
	static readonly (bool Active, AVAudioSessionSetActiveOptions Options) deactivationNotifyingOthers = (false, AVAudioSessionSetActiveOptions.NotifyOthersOnDeactivation);

	// AVAudioSession is shared by the whole app, so disposing one MediaElement mustn't deactivate it while another still holds it: only the
	// last manager to be disposed deactivates it, once, with NotifyOthersOnDeactivation, which lets an app that it interrupted resume. A second
	// CreatePlatformView doesn't count the manager again, and a second Dispose doesn't release it again.
	[Fact]
	public async Task OnlyTheLastManagerHoldingTheAudioSessionDeactivatesIt()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			using var session = AppleAudioSessionRecorder.Install();
			var first = CreateManager(CreateMediaElement());
			var second = CreateManager(CreateMediaElement());
			try
			{
				first.CreatePlatformView();
				ReportTimeControlStatus(first, AVPlayerTimeControlStatus.Playing);
				first.CreatePlatformView();
				ReportTimeControlStatus(first, AVPlayerTimeControlStatus.Playing);
				second.CreatePlatformView();
				ReportTimeControlStatus(second, AVPlayerTimeControlStatus.Playing);
				AotSafeAssert.SequenceEqual([activation], session.Calls);

				// Act
				first.Dispose();
				first.Dispose();

				// Assert
				AotSafeAssert.Empty(session.Deactivations);

				// Act
				second.Dispose();

				// Assert
				AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], session.Deactivations);
			}
			finally
			{
				first.Dispose();
				second.Dispose();
			}
		});
	}

	// A muted InterruptWhenAudible MediaElement never activates the session, but it plays through it: disposing the MediaElement that did
	// activate the session mustn't stop it
	[Fact]
	public async Task DisposingTheManagerThatActivatedTheAudioSessionKeepsItActiveForAMutedInterruptWhenAudibleOne()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange
			AssertNoManagerHoldsTheAudioSession();
			using var session = AppleAudioSessionRecorder.Install();
			var activating = CreateManager(CreateMediaElement());
			var mutedElement = CreateMediaElement();
			mutedElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			mutedElement.ShouldMute = true;
			var muted = CreateManager(mutedElement);
			try
			{
				muted.CreatePlatformView();
				activating.CreatePlatformView();
				ReportTimeControlStatus(activating, AVPlayerTimeControlStatus.Playing);
				ReportTimeControlStatus(muted, AVPlayerTimeControlStatus.Playing);

				// Act
				activating.Dispose();

				// Assert
				AotSafeAssert.SequenceEqual([activation], session.Calls);

				// Act
				muted.Dispose();

				// Assert
				AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], session.Deactivations);
			}
			finally
			{
				activating.Dispose();
				muted.Dispose();
			}
		});
	}

	// The app may have activated the session itself, for a player of its own
	[Fact]
	public async Task MutedInterruptWhenAudibleManagersNeitherActivateNorDeactivateTheAudioSession()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			// Arrange
			AssertNoManagerHoldsTheAudioSession();
			using var session = AppleAudioSessionRecorder.Install();
			var mediaElement = CreateMediaElement();
			mediaElement.AudioInterruptionMode = AudioInterruptionMode.InterruptWhenAudible;
			mediaElement.ShouldMute = true;
			using var manager = CreateManager(mediaElement);

			// Act
			manager.CreatePlatformView();
			ReportTimeControlStatus(manager, AVPlayerTimeControlStatus.Playing);
			manager.Dispose();

			// Assert
			AotSafeAssert.Empty(session.Calls);
		});
	}

	// A manager whose activation failed interrupted no app, so it doesn't hold the session: the manager that did activate it deactivates it when
	// it's disposed, and disposing the other one afterwards doesn't deactivate it again. The failure is logged.
	[Fact]
	public async Task ManagerWhoseActivationFailedDoesNotHoldTheAudioSession()
	{
		// Arrange
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			AssertNoManagerHoldsTheAudioSession();
			var activationError = new NSError(new NSString("CommunityToolkit.Maui.DeviceTests"), 1);
			using var session = AppleAudioSessionRecorder.Install();
			var failed = CreateManager(CreateMediaElement());
			var holding = CreateManager(CreateMediaElement());
			try
			{
				failed.CreatePlatformView();
				holding.CreatePlatformView();
				session.NextActivationError = activationError;

				// Act
				ReportTimeControlStatus(failed, AVPlayerTimeControlStatus.Playing);
				ReportTimeControlStatus(holding, AVPlayerTimeControlStatus.Playing);

				// Assert
				AotSafeAssert.SequenceEqual([activation, activation], session.Calls);
				var warning = Assert.Single(Logs.Entries, entry => entry.Level is LogLevel.Warning);
				Assert.Equal($"Failed to activate the audio session: {activationError.LocalizedDescription}", warning.Message);

				// Act
				holding.Dispose();

				// Assert
				AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], session.Deactivations);

				// Act
				failed.Dispose();

				// Assert
				AotSafeAssert.SequenceEqual([deactivationNotifyingOthers], session.Deactivations);
			}
			finally
			{
				failed.Dispose();
				holding.Dispose();
			}
		});
	}

	[Fact]
	public async Task CreatePlatformViewObservesTheErrorNotificationsOfPlayerItems()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(CreateMediaElement());
			manager.CreatePlatformView();

			NSNotificationCenter.DefaultCenter.PostNotificationName(AVPlayerItem.PlaybackStalledNotification, null);

			Assert.Single(Logs.Entries, entry => entry.Level is LogLevel.Warning);
		});
	}

	[Fact]
	public async Task CreatePlatformViewTwiceReplacesTheErrorObserversInsteadOfAddingMore()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(CreateMediaElement());
			manager.CreatePlatformView();
			manager.CreatePlatformView();

			NSNotificationCenter.DefaultCenter.PostNotificationName(AVPlayerItem.PlaybackStalledNotification, null);

			Assert.Single(Logs.Entries, entry => entry.Level is LogLevel.Warning);
		});
	}

	[Fact]
	public async Task CreatePlatformViewTwiceDisposesTheObserversOfTheFirstPlayer()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(CreateMediaElement());
			manager.CreatePlatformView();
			var firstObservers = new[]
			{
				manager.NativeMutedObserver, manager.NativeVolumeObserver, manager.NativeStatusObserver,
				manager.NativeTimeControlStatusObserver, manager.NativeRateObserver
			};

			manager.CreatePlatformView();
			var secondObservers = new[]
			{
				manager.NativeMutedObserver, manager.NativeVolumeObserver, manager.NativeStatusObserver,
				manager.NativeTimeControlStatusObserver, manager.NativeRateObserver
			};

			Assert.All(firstObservers, observer => Assert.Equal(NativeHandle.Zero, ((NSObject)observer!).Handle));
			Assert.All(secondObservers, observer => Assert.NotEqual(NativeHandle.Zero, ((NSObject)observer!).Handle));
		});
	}

	[Fact]
	public async Task CreatePlatformViewTwiceDisposesTheMetadataOfTheFirstPlayer()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(CreateMediaElement());
			manager.CreatePlatformView();
			var metaDataField = typeof(MediaManager).GetField("metaData", BindingFlags.NonPublic | BindingFlags.Instance)!;
			metaDataField.SetValue(manager, new Metadata(manager.NativePlayer!, () => { }));

			manager.CreatePlatformView();

			Assert.Null(metaDataField.GetValue(manager));
		});
	}

	[Fact]
	public async Task CreatePlatformViewTwiceReplacesThePlayedToEndObserverInsteadOfAddingAnother()
	{
		SetupApple();
		var mediaElement = CreateMediaElement();
		var events = new MediaElementEvents(mediaElement);
		AppleMediaManager? manager = null;

		try
		{
			await InvokeOnMainThreadAsync(() =>
			{
				manager = CreateManager(mediaElement);
				manager.CreatePlatformView();
				manager.CreatePlatformView();

				// The notification names the item the (second) player is playing.
				var item = new AVPlayerItem(AVAsset.FromUrl(NSUrl.FromFilename(BundlePath("video", "mp4"))));
				manager.NativePlayerViewController!.Player!.ReplaceCurrentItemWithPlayerItem(item);
				NSNotificationCenter.DefaultCenter.PostNotificationName(AVPlayerItem.DidPlayToEndTimeNotification, item);
			});

			await WaitUntilAsync(() => events.Ended > 0, "The played-to-end notification was not handled.");
			await InvokeOnMainThreadAsync(() => { });

			Assert.Equal(1, events.Ended);
		}
		finally
		{
			await InvokeOnMainThreadAsync(() => manager?.Dispose());
		}
	}

	[Fact]
	public async Task CreatePlatformViewRegistersTheObserversOfThePlayer()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(CreateMediaElement());

			manager.CreatePlatformView();

			Assert.Equal(NSKeyValueObservingOptions.Initial | NSKeyValueObservingOptions.New, manager.NativeValueObserverOptions);
			Assert.NotNull(manager.NativeMutedObserver);
			Assert.NotNull(manager.NativeVolumeObserver);
			Assert.NotNull(manager.NativeStatusObserver);
			Assert.NotNull(manager.NativeTimeControlStatusObserver);
			Assert.NotNull(manager.NativeRateObserver);
			Assert.NotNull(manager.NativePlayedToEndObserver);
			Assert.NotNull(manager.NativeErrorObserver);
			Assert.NotNull(manager.NativeItemFailedToPlayToEndTimeObserver);
			Assert.NotNull(manager.NativePlaybackStalledObserver);

			// There is no item to observe yet.
			Assert.Null(manager.NativeCurrentItemErrorObserver);
		});
	}

	[Fact]
	public async Task AddPlayerObserversWithoutPlayerRegistersNothing()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			using var manager = CreateManager(CreateMediaElement());

			typeof(MediaManager).GetMethod("AddPlayerObservers", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(manager, [manager.NativeValueObserverOptions]);

			Assert.Null(manager.NativeMutedObserver);
			Assert.Null(manager.NativeVolumeObserver);
			Assert.Null(manager.NativeStatusObserver);
			Assert.Null(manager.NativeTimeControlStatusObserver);
		});
	}

	[Fact]
	public async Task LoadingASourceObservesTheErrorOfItsItem()
	{
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			var manager = handler.Manager!;
			await manager.TakeSourceUpdates();
			Assert.Null(manager.NativeCurrentItemErrorObserver);

			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			var firstObserver = manager.NativeCurrentItemErrorObserver;
			Assert.NotNull(firstObserver);

			await LoadAsync(mediaElement, handler, ResourceSource(AudioResource));
			var secondObserver = manager.NativeCurrentItemErrorObserver;
			Assert.NotNull(secondObserver);
			Assert.NotSame(firstObserver, secondObserver);

			// AddObserver returns an NSObject that removes the observation and releases its native handle in Dispose. The test keeps a
			// reference, so only Dispose can have cleared the handle of the replaced item's observer.
			Assert.Equal(NativeHandle.Zero, Assert.IsType<NSObject>(firstObserver, exactMatch: false).Handle);
			Assert.NotEqual(NativeHandle.Zero, Assert.IsType<NSObject>(secondObserver, exactMatch: false).Handle);

			mediaElement.Source = null;
			await manager.TakeSourceUpdates();
			Assert.Null(manager.NativeCurrentItemErrorObserver);
			Assert.Equal(NativeHandle.Zero, ((NSObject)secondObserver).Handle);
		});
	}

	[Fact]
	public async Task DisposeClearsTheObserversOfThePlayerAndOfTheItem()
	{
		SetupApple();
		var mediaElement = CreateMediaElement();

		await HostAsync(mediaElement, async handler =>
		{
			var manager = handler.Manager!;
			await LoadAsync(mediaElement, handler, ResourceSource(VideoResource));
			Assert.NotNull(manager.NativeCurrentItemErrorObserver);

			manager.Dispose();

			Assert.Null(manager.NativeMutedObserver);
			Assert.Null(manager.NativeVolumeObserver);
			Assert.Null(manager.NativeStatusObserver);
			Assert.Null(manager.NativeTimeControlStatusObserver);
			Assert.Null(manager.NativeRateObserver);
			Assert.Null(manager.NativeCurrentItemErrorObserver);
		});
	}

	[Fact]
	public async Task DisposeReleasesThePlayerAndThePlayerViewController()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var manager = CreateManager(CreateMediaElement());
			var (player, controller) = manager.CreatePlatformView();
			Assert.NotEqual(NativeHandle.Zero, player.Handle);

			manager.Dispose();

			Assert.Equal(NativeHandle.Zero, player.Handle);
			Assert.Equal(NativeHandle.Zero, controller.Handle);
			Assert.Null(manager.NativePlayer);
			Assert.Null(manager.NativePlayerViewController);
		});
	}

	[Fact]
	public async Task DisposePausesThePlayerAndRemovesItsItem()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var manager = CreateManager(CreateMediaElement());
			manager.CreatePlatformView();
			var fake = new AppleFakeAVPlayer();
			manager.NativePlayer = fake;

			manager.Dispose();

			Assert.Equal(1, fake.PauseCount);
			Assert.Null(Assert.Single(fake.ReplacedItems));
		});
	}

	[Fact]
	public async Task DisposeTurnsTheIdleTimerBackOn()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var manager = CreateManager(CreateMediaElement());
			manager.CreatePlatformView();
			UIApplication.SharedApplication.IdleTimerDisabled = true;

			try
			{
				manager.Dispose();

				Assert.False(UIApplication.SharedApplication.IdleTimerDisabled);
			}
			finally
			{
				UIApplication.SharedApplication.IdleTimerDisabled = false;
			}
		});
	}

	[Fact]
	public async Task DisposeStopsObservingErrorNotifications()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var manager = CreateManager(CreateMediaElement());
			manager.CreatePlatformView();
			NSNotificationCenter.DefaultCenter.PostNotificationName(AVPlayerItem.PlaybackStalledNotification, null);
			Assert.Single(Logs.Entries, entry => entry.Level is LogLevel.Warning);

			manager.Dispose();
			NSNotificationCenter.DefaultCenter.PostNotificationName(AVPlayerItem.PlaybackStalledNotification, null);
			NSNotificationCenter.DefaultCenter.PostNotificationName(AVPlayerItem.ItemFailedToPlayToEndTimeNotification, null);
			NSNotificationCenter.DefaultCenter.PostNotificationName(AVPlayerItem.NewErrorLogEntryNotification, null);

			Assert.Single(Logs.Entries, entry => entry.Level is LogLevel.Warning);
		});
	}

	[Fact]
	public async Task DisposeOfAPlayerThatTheManagerNeverObservedDoesNotThrow()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var manager = CreateManager(CreateMediaElement());
			var player = new AVPlayer();
			manager.NativePlayer = player;

			var exception = Record.Exception(manager.Dispose);

			Assert.Null(exception);
			Assert.Equal(NativeHandle.Zero, player.Handle);
			Assert.Null(manager.NativePlayer);
		});
	}

	[Fact]
	public async Task DisposeWithoutCreatePlatformViewDoesNothing()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var manager = CreateManager(CreateMediaElement());

			manager.Dispose();

			Assert.Null(manager.NativePlayer);
			Assert.Null(manager.NativePlayerViewController);
		});
	}

	[Fact]
	public async Task DisposeTwiceIsHarmless()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var manager = CreateManager(CreateMediaElement());
			var (player, _) = manager.CreatePlatformView();
			manager.Dispose();

			var exception = Record.Exception(manager.Dispose);

			Assert.Null(exception);
			Assert.Equal(NativeHandle.Zero, player.Handle);
		});
	}

	[Fact]
	public async Task DisposeWithoutDisposingReleasesNothing()
	{
		SetupApple();

		await InvokeOnMainThreadAsync(() =>
		{
			var manager = CreateManager(CreateMediaElement());
			var (player, controller) = manager.CreatePlatformView();

			try
			{
				manager.DisposeCore(disposing: false);

				Assert.Same(player, manager.NativePlayer);
				Assert.Same(controller, manager.NativePlayerViewController);
				Assert.NotEqual(NativeHandle.Zero, player.Handle);
				Assert.NotEqual(NativeHandle.Zero, controller.Handle);
			}
			finally
			{
				manager.Dispose();
			}
		});
	}
}