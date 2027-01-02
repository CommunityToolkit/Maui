using System.Runtime.CompilerServices;
using Android.App;
using Android.Content.PM;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Views;
using AndroidX.AppCompat.App;
using AndroidX.Core.App;
using AndroidX.Lifecycle;
using AndroidX.Media3.Common;
using AndroidX.Media3.UI;
using AndroidX.RecyclerView.Widget;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;
using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui.Platform;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;
using MauiPlatform = Microsoft.Maui.ApplicationModel.Platform;
using Rect = Android.Graphics.Rect;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MauiMediaElementPictureInPictureAndroidTests : MediaElementAndroidTestBase
{
	const int videoWidth = 1280;
	const int videoHeight = 720;
	const string screenshotFolder = "/sdcard/Download/ctk-picture-in-picture";

	static bool didAndroidHangTwice;

	// The runner's activity doesn't declare SupportsPictureInPicture: the button stays hidden, and nothing throws
	[Fact]
	public async Task PictureInPictureButtonStaysHiddenInAnActivityThatDoesNotDeclarePictureInPicture()
	{
		// Arrange
		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			using var platformView = CreateMauiMediaElementWithAPlayer(runnerActivity, out var playerView);
			var mediaElement = CreateMediaElementWithVideo();

			// Act
			var failure = await Record.ExceptionAsync(async () =>
			{
				platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
				await ShowInActivityAsync(runnerActivity, platformView);
			});

			// Assert
			try
			{
				Assert.Null(failure);
				Assert.Equal(ViewStates.Gone, GetPictureInPictureButton(playerView).Visibility);
			}
			finally
			{
				((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
				platformView.DisconnectMediaElement();
			}
		});
	}

	[Fact]
	public async Task PictureInPictureButtonSitsBeforeTheFullScreenButton()
	{
		// Arrange
		await InvokeOnMainThreadAsync(() =>
		{
			using var platformView = CreateMauiMediaElementWithAPlayer(GetRunnerActivity(), out var playerView);

			// Act
			var pictureInPictureButton = GetPictureInPictureButton(playerView);
			var basicControls = pictureInPictureButton.Parent as ViewGroup ?? throw new InvalidOperationException("The button has no parent.");

			// Assert
			Assert.Equal(GetId(playerView, "exo_basic_controls"), basicControls.Id);
			Assert.Equal(basicControls.IndexOfChild(GetFullscreenButton(playerView)) - 1, basicControls.IndexOfChild(pictureInPictureButton));
			Assert.False(string.IsNullOrEmpty(pictureInPictureButton.ContentDescription));
		});
	}

	[Theory]
	[InlineData(true, videoWidth, videoHeight, true)]
	[InlineData(false, videoWidth, videoHeight, false)]
	[InlineData(true, 0, 0, false)]
	public async Task PictureInPictureButtonShowsOnlyWhenAllowedForAVideoInADeclaringActivity(bool shouldAllowPictureInPicture, int mediaWidth, int mediaHeight, bool isButtonVisible)
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = new MediaElement { ShouldAllowPictureInPicture = shouldAllowPictureInPicture };
			((IMediaElement)mediaElement).MediaWidth = mediaWidth;
			((IMediaElement)mediaElement).MediaHeight = mediaHeight;

			// Act
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);

			// Assert
			Assert.Equal(isButtonVisible ? ViewStates.Visible : ViewStates.Gone, GetPictureInPictureButton(playerView).Visibility);

			// Act
			// The setting follows at once in both directions
			mediaElement.ShouldAllowPictureInPicture = !shouldAllowPictureInPicture;
			var isVisibleAfterToggle = !shouldAllowPictureInPicture && mediaWidth > 0;

			// Assert
			Assert.Equal(isVisibleAfterToggle ? ViewStates.Visible : ViewStates.Gone, GetPictureInPictureButton(playerView).Visibility);

			await Task.CompletedTask;
		});
	}

	// The real path: the button moves the player over the window, hides the controls and enters picture-in-picture; Android's listener then
	// reports it. MoveTaskToBack closes the small window: the video goes back on the page, Default is reported once, and the video pauses.
	[Fact]
	public async Task PictureInPictureButtonEntersPictureInPictureWithThePlayerOverTheWindowAndTheControlsHidden()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			var relativeLayout = GetLayout(platformView);
			var player = GetPlayerOf(playerView);
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;

			// Act
			GetPictureInPictureButton(playerView).PerformClick();

			// Assert
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			var started = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, started.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, started.NewState);
			Assert.Equal(GetDecorView(hostActivity).Handle, ParentHandle(relativeLayout));
			Assert.False(playerView.UseController);

			// Arrange
			player.PlayWhenReady = true;
			await WaitUntilAndroidRecordedPictureInPictureAsync();

			// Act
			hostActivity.MoveTaskToBack(true);

			// Assert
			await WaitUntilAsync(() => changes.Count > 1, "Closing picture-in-picture was never reported.", videoWaitTimeout);

			Assert.Equal(MediaElementScreenState.Default, changes[^1].NewState);
			Assert.Equal(2, changes.Count);
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.True(playerView.UseController);

			// Up to Android 13, the activity can stop only after Android reported the end, on Android 12.0 up to about 14 seconds later
			await WaitUntilAsync(() => !player.PlayWhenReady, "The video played on after its small window was closed.", videoWaitTimeout);
		});
	}

	// Catches: the page showing through the transparent player view in the small window.
	[Fact]
	public async Task PlayerViewOfAMediaElementWithABackgroundIsBlackInPictureInPicture()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			platformView.ConnectMediaElement(CreateMediaElementWithVideo(), NullLogger.Instance);
			var relativeLayout = GetLayout(platformView);
			platformView.UpdatePlayerBackground(hasBackground: true);
			AotSafeAssert.Equal(AColor.Transparent, GetPlayerBackgroundColor(playerView));
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			GetPictureInPictureButton(playerView).PerformClick();

			// Assert
			// IsInPictureInPictureMode is true before Android reports the start, and Android never reports the end of a window that closes before that
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			AotSafeAssert.Equal(AColor.Black, GetPlayerBackgroundColor(playerView));

			// Arrange
			await WaitUntilAndroidRecordedPictureInPictureAsync();

			// Act
			hostActivity.MoveTaskToBack(true);

			// Assert
			await WaitUntilAsync(() => ParentHandle(relativeLayout) == platformView.Handle, "The video never went back on the page.", videoWaitTimeout);
			AotSafeAssert.Equal(AColor.Transparent, GetPlayerBackgroundColor(playerView));
		});
	}

	// Android's listener reports the end of picture-in-picture while the activity is still started: the user expanded it, unless the activity stops
	// next (ActivityThatStopsAfterTheReportedEnd_PausesAndPutsThePlayerBackOnThePage), so the video goes back where it was and keeps playing
	[Fact]
	public async Task EndOfPictureInPictureWhileTheActivityIsStartedExpandsIt()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var relativeLayout = GetLayout(platformView);
			var player = GetPlayerOf(playerView);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			player.PlayWhenReady = true;

			// Act
			ReportPictureInPictureMode(hostActivity, isInPictureInPictureMode: false);

			// Assert
			Assert.Equal(2, changes.Count);
			Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].PreviousState);
			Assert.Equal(MediaElementScreenState.Default, changes[1].NewState);
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			Assert.True(playerView.UseController);
			Assert.True(player.PlayWhenReady);
		});
	}

	// This presses the button a user presses and reads what an app reads, so a handler that doesn't give the view its media element fails here
	[Fact]
	public async Task PictureInPictureButtonChangesFullScreenStateOfTheMediaElement()
	{
		// Arrange
		SkipWithoutPictureInPicture();
		SetupProbeBuilder();

		await WithMediaElementInPictureInPictureHostAsync(async (hostActivity, mediaElement) =>
		{
			List<FullScreenStateChangedEventArgs> changes = [];
			mediaElement.FullScreenStateChanged += (_, e) => changes.Add(e);
			var pictureInPictureButton = GetPictureInPictureButton(GetPlayerView(mediaElement));

			// Act
			mediaElement.ShouldAllowPictureInPicture = false;

			// Assert
			Assert.Equal(ViewStates.Gone, pictureInPictureButton.Visibility);

			// Act
			mediaElement.ShouldAllowPictureInPicture = true;

			// Assert
			Assert.Equal(ViewStates.Visible, pictureInPictureButton.Visibility);

			// Act
			pictureInPictureButton.PerformClick();

			// Assert
			await WaitUntilAsync(() => mediaElement.FullScreenState is MediaElementScreenState.PictureInPicture, "The button never put the media element in picture-in-picture.", videoWaitTimeout);
			Assert.True(hostActivity.IsInPictureInPictureMode);
			var started = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, started.PreviousState);
		});
	}

	// Only a real Home press shows Android 12's automatic start: the settings of an activity can't be read back. Before Android 12 the same press
	// reaches the toolkit through the user-leave hint.
	// A video that buffers while the player means to play still counts as playing
	[Theory]
	[InlineData(MediaElementState.Playing)]
	[InlineData(MediaElementState.Buffering)]
	public async Task HomeDuringFullScreenPlaybackEntersPictureInPicture(MediaElementState stateWhenHomeIsPressed)
	{
		// Arrange
		SkipWithoutPictureInPicture();
		SkipWithoutAShell();
		SetupProbeBuilder();

		await WithMediaElementInPictureInPictureHostAsync(async (hostActivity, mediaElement) =>
		{
			// Full screen moves the PlayerView out of the platform view, where GetPlayerView looks for it
			var playerView = GetPlayerView(mediaElement);
			var player = GetPlayerOf(playerView);
			GetFullscreenButton(playerView).PerformClick();
			player.PlayWhenReady = true;
			SetCurrentState(mediaElement, stateWhenHomeIsPressed);

			// Act
			await PressHomeAsync();

			// Assert
			await WaitUntilAsync(() => mediaElement.FullScreenState is MediaElementScreenState.PictureInPicture, "Home never started picture-in-picture.", videoWaitTimeout);
			Assert.True(hostActivity.IsInPictureInPictureMode);
		});
	}

	[Theory]
	[InlineData(true, MediaElementState.Paused)]
	[InlineData(false, MediaElementState.Playing)]
	public async Task HomeLeavesAPausedOrInlineVideoWhereItIs(bool isFullScreen, MediaElementState stateWhenHomeIsPressed)
	{
		// Arrange
		SkipWithoutPictureInPicture();
		SkipWithoutAShell();
		SetupProbeBuilder();

		await WithMediaElementInPictureInPictureHostAsync(async (hostActivity, mediaElement) =>
		{
			// The automatic start is on first, so that this also covers turning it off again
			var fullScreenButton = GetFullscreenButton(GetPlayerView(mediaElement));
			fullScreenButton.PerformClick();
			SetCurrentState(mediaElement, MediaElementState.Playing);
			if (!isFullScreen)
			{
				fullScreenButton.PerformClick();
			}

			SetCurrentState(mediaElement, stateWhenHomeIsPressed);
			var fullScreenStateBeforeHome = mediaElement.FullScreenState;

			// Act
			await PressHomeAsync();

			// Assert
			await WaitUntilAsync(() => !IsStarted(hostActivity), "Home never sent the app to the background.", videoWaitTimeout);
			Assert.False(hostActivity.IsInPictureInPictureMode);
			Assert.Equal(fullScreenStateBeforeHome, mediaElement.FullScreenState);
		});
	}

	// Pausing a video that buffers leaves CurrentState at Buffering: only the player says that it was paused
	[Fact]
	public async Task HomeLeavesAFullScreenVideoThatWasPausedWhileBufferingWhereItIs()
	{
		// Arrange
		SkipWithoutPictureInPicture();
		SkipWithoutAShell();
		SetupProbeBuilder();

		await WithMediaElementInPictureInPictureHostAsync(async (hostActivity, mediaElement) =>
		{
			var playerView = GetPlayerView(mediaElement);
			var player = GetPlayerOf(playerView);
			GetFullscreenButton(playerView).PerformClick();
			player.PlayWhenReady = true;
			SetCurrentState(mediaElement, MediaElementState.Buffering);
			player.PlayWhenReady = false;

			// Act
			await PressHomeAsync();

			// Assert
			await WaitUntilAsync(() => !IsStarted(hostActivity), "Home never sent the app to the background.", videoWaitTimeout);
			Assert.False(hostActivity.IsInPictureInPictureMode);
			Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
		});
	}

	// The small window makes the list drop the row while its video covers the window. Taking the video out of the decor view during that layout
	// would crash the whole test app, not only fail this test.
	[Fact]
	public async Task HomeFromAFullScreenVideoInAListRowThatTheSmallWindowDrops_EntersPictureInPictureWithoutCrashing()
	{
		// Arrange
		SkipWithoutPictureInPicture();
		SkipWithoutAShell();
		SetupProbeBuilder();

		await WithMediaElementInPictureInPictureHostAsync(async (hostActivity, mediaElement) =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var playerView = GetPlayerView(mediaElement);
			var relativeLayout = GetLayout(platformView);
			await ShowInSecondListRowAsync(hostActivity, platformView);
			GetFullscreenButton(playerView).PerformClick();
			SetCurrentState(mediaElement, MediaElementState.Playing);
			List<FullScreenStateChangedEventArgs> changes = [];
			mediaElement.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			await PressHomeAsync();

			// Assert
			await WaitUntilAsync(() => changes.Count > 0 && hostActivity.IsInPictureInPictureMode, "Home never started picture-in-picture.", videoWaitTimeout);
			await WaitUntilAsync(() => !platformView.IsAttachedToWindow, "The list never dropped the row of the video, so this test checked nothing.", videoWaitTimeout);
			var started = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.FullScreen, started.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, started.NewState);
			Assert.Equal(GetDecorView(hostActivity).Handle, ParentHandle(relativeLayout));
		});
	}

	// Android sizes the picture-in-picture window from the aspect ratio it was given: a next video of another shape gives it a new one
	[Fact]
	public async Task NextVideoOfAnotherShapeDuringPictureInPictureUpdatesTheAspectRatio()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			var window = GetDecorView(hostActivity);

			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			await WaitUntilAsync(() => IsShaped(window, videoWidth, videoHeight), "The window never took the shape of the video.", videoWaitTimeout);
			hostActivity.AppliedPictureInPictureParams.Clear();

			// Act
			((IMediaElement)mediaElement).MediaWidth = videoHeight;
			((IMediaElement)mediaElement).MediaHeight = videoWidth;

			// Assert
			await WaitUntilAsync(() => IsShaped(window, videoHeight, videoWidth), "The window never took the shape of the next video.", videoWaitTimeout);
			Assert.Single(changes);

			// A shape sent between the two changes would be one that neither video has
			Assert.Single(hostActivity.AppliedPictureInPictureParams);
		});
	}

	[Fact]
	public async Task PictureInPictureTurnedOffFromTheStartNeverTouchesTheActivity()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			mediaElement.ShouldAllowPictureInPicture = false;

			// Act
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			SetCurrentState(mediaElement, MediaElementState.Playing);
			GetFullscreenButton(playerView).PerformClick();
			GetFullscreenButton(playerView).PerformClick();

			// Assert
			Assert.Empty(hostActivity.AppliedPictureInPictureParams);
			Assert.Equal(ViewStates.Gone, GetPictureInPictureButton(playerView).Visibility);

			await Task.CompletedTask;
		});
	}

	// Android 12 and later report an automatic start only after its animation: the video can buffer, or the app can pause it, in between
	[Fact]
	public async Task FullScreenVideoThatPausesBeforeAndroidReportsTheAutomaticStart_ReportsPictureInPicture()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			SetCurrentState(mediaElement, MediaElementState.Playing);
			GetFullscreenButton(playerView).PerformClick();
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			SetCurrentState(mediaElement, MediaElementState.Paused);
			ReportPictureInPictureMode(hostActivity, isInPictureInPictureMode: true);

			// Assert
			var started = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.FullScreen, started.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, started.NewState);

			await Task.CompletedTask;
		});
	}

	[Fact]
	public async Task PictureInPictureThatTheAppStartedItself_LeavesAMediaElementOnThePageAlone()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			SetCurrentState(mediaElement, MediaElementState.Playing);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			ReportPictureInPictureMode(hostActivity, isInPictureInPictureMode: true);
			ReportPictureInPictureMode(hostActivity, isInPictureInPictureMode: false);

			// Assert
			Assert.Empty(changes);
			Assert.Equal(platformView.Handle, ParentHandle(GetLayout(platformView)));

			await Task.CompletedTask;
		});
	}

	[Fact]
	public async Task AutomaticStartWithTwoPlayingVideos_GoesToTheOneThatIsFullScreen()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, fullScreenView, fullScreenPlayerView) =>
		{
			using var otherView = CreateMauiMediaElementWithAPlayer(hostActivity, out _);
			hostActivity.AddContentView(otherView, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
			await WaitUntilAsync(() => otherView.IsAttachedToWindow, "The picture-in-picture activity never showed the second view.");
			var fullScreenMediaElement = CreateMediaElementWithVideo();
			var otherMediaElement = CreateMediaElementWithVideo();
			fullScreenView.ConnectMediaElement(fullScreenMediaElement, NullLogger.Instance);
			otherView.ConnectMediaElement(otherMediaElement, NullLogger.Instance);
			SetCurrentState(fullScreenMediaElement, MediaElementState.Playing);
			GetFullscreenButton(fullScreenPlayerView).PerformClick();
			List<FullScreenStateChangedEventArgs> fullScreenViewChanges = [];
			List<FullScreenStateChangedEventArgs> otherViewChanges = [];
			fullScreenView.FullScreenStateChanged += (_, e) => fullScreenViewChanges.Add(e);
			otherView.FullScreenStateChanged += (_, e) => otherViewChanges.Add(e);

			// Act
			SetCurrentState(otherMediaElement, MediaElementState.Playing);
			SetCurrentState(otherMediaElement, MediaElementState.Paused);
			ReportPictureInPictureMode(hostActivity, isInPictureInPictureMode: true);

			// Assert
			Assert.Equal(MediaElementScreenState.PictureInPicture, Assert.Single(fullScreenViewChanges).NewState);
			Assert.Empty(otherViewChanges);
		});
	}

	// The app can change ShouldShowPlaybackControls during picture-in-picture, for example from its FullScreenStateChanged handler: its value
	// wins over the one saved when picture-in-picture started
	[Fact]
	public async Task ShouldShowPlaybackControlsSetDuringPictureInPictureAppliesWhenItEnds()
	{
		// Arrange
		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			using var platformView = CreateMauiMediaElementWithAPlayer(runnerActivity, out var playerView);
			await ShowInActivityAsync(runnerActivity, platformView);
			var mediaElement = CreateMediaElementWithVideo();
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			try
			{
				// Act
				platformView.OnPictureInPictureStarted();
				mediaElement.ShouldShowPlaybackControls = false;

				platformView.OnPictureInPictureEnded(wasClosed: false);

				// Assert
				Assert.False(playerView.UseController);
			}
			finally
			{
				platformView.DisconnectMediaElement();
				((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
			}
		});
	}

	// The activity's coordinator lives as long as the activity and holds the element while it's in picture-in-picture: it lets go of it once
	// the view leaves it, as when the page is popped
	[Fact]
	public async Task ViewAndMediaElementAreCollectedAfterPictureInPicture()
	{
		// Arrange
		SkipWithoutPictureInPicture();
		WeakReference? hostActivityReference = null;
		WeakReference? platformViewReference = null;
		WeakReference? mediaElementReference = null;

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var window = GetDecorView(hostActivity);
			var fullWidth = window.Width;
			var hasPictureInPictureStarted = false;
			platformView.FullScreenStateChanged += (_, e) => hasPictureInPictureStarted |= e.NewState is MediaElementScreenState.PictureInPicture;
			GetPictureInPictureButton(playerView).PerformClick();

			// Not IsInPictureInPictureMode: Android sets it before the start, and finishing the activity then ends picture-in-picture before it shows
			await WaitUntilAsync(() => hasPictureInPictureStarted, "Picture-in-picture never started.", videoWaitTimeout);
			await WaitUntilSmallWindowIsDrawnAsync(window, fullWidth);

			// Act
			platformView.DisconnectMediaElement();
			((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
			playerView.Player?.Release();
			hostActivityReference = new(hostActivity);
			platformViewReference = new(platformView);
			mediaElementReference = new(mediaElement);
		});

		var references = new[]
		{
			("PictureInPictureHostActivity", hostActivityReference ?? throw new InvalidOperationException("The test never ran.")),
			("MauiMediaElement", platformViewReference ?? throw new InvalidOperationException("The test never ran.")),
			("MediaElement", mediaElementReference ?? throw new InvalidOperationException("The test never ran."))
		};

		// Assert
		// Android lets go of a destroyed activity, and of the views of its window, only after several collections, also without
		// picture-in-picture: a leak is an object that is never freed, so the check gets a few passes
		for (var pass = 0; pass < 4 && references.Any(reference => reference.Item2.IsAlive); pass++)
		{
			await AssertionExtensions.WaitForCollect(references.Select(reference => reference.Item2).ToArray());
		}

		await AssertCollectedAsync(references);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExpandingPictureInPicturePutsThePlayerAndTheControlsBackWhereTheyWere(bool didStartFullScreen)
	{
		// Arrange
		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			using var platformView = CreateMauiMediaElementWithAPlayer(runnerActivity, out var playerView);
			await ShowInActivityAsync(runnerActivity, platformView);
			try
			{
				var relativeLayout = GetLayout(platformView);
				var decorView = GetDecorView(runnerActivity);
				playerView.UseController = true;
				if (didStartFullScreen)
				{
					GetFullscreenButton(playerView).PerformClick();
				}

				List<FullScreenStateChangedEventArgs> changes = [];
				platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

				// Act
				// What Android's listener does after the automatic start from full screen, or after the button
				platformView.OnPictureInPictureStarted();

				// Assert
				Assert.False(playerView.UseController);

				// Act
				platformView.OnPictureInPictureEnded(wasClosed: false);

				// Assert
				var expected = didStartFullScreen ? MediaElementScreenState.FullScreen : MediaElementScreenState.Default;
				Assert.Equal(2, changes.Count);
				Assert.Equal(MediaElementScreenState.PictureInPicture, changes[0].NewState);
				Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].PreviousState);
				Assert.Equal(expected, changes[1].NewState);
				Assert.True(playerView.UseController);
				Assert.Equal(didStartFullScreen ? decorView.Handle : platformView.Handle, ParentHandle(relativeLayout));

				if (didStartFullScreen)
				{
					GetFullscreenButton(playerView).PerformClick();
				}
			}
			finally
			{
				((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ClosingPictureInPicturePausesAndPutsThePlayerBackOnThePage(bool didStartFullScreen)
	{
		// Arrange
		await InvokeOnMainThreadAsync(async () =>
		{
			var runnerActivity = GetRunnerActivity();
			using var platformView = CreateMauiMediaElementWithAPlayer(runnerActivity, out var playerView);
			await ShowInActivityAsync(runnerActivity, platformView);
			try
			{
				var relativeLayout = GetLayout(platformView);
				var player = GetPlayerOf(playerView);
				if (didStartFullScreen)
				{
					GetFullscreenButton(playerView).PerformClick();
				}

				platformView.OnPictureInPictureStarted();
				player.PlayWhenReady = true;
				List<FullScreenStateChangedEventArgs> changes = [];
				platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

				// Act
				platformView.OnPictureInPictureEnded(wasClosed: true);

				// Assert
				var left = Assert.Single(changes);
				Assert.Equal(MediaElementScreenState.PictureInPicture, left.PreviousState);
				Assert.Equal(MediaElementScreenState.Default, left.NewState);
				Assert.False(player.PlayWhenReady);
				Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
			}
			finally
			{
				((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
			}
		});
	}

	// Picture-in-picture that the app started with its own code, or that Android ended twice, belongs to no element: the state stays
	[Fact]
	public async Task PictureInPictureEndWithoutAStartChangesNothing()
	{
		// Arrange
		await InvokeOnMainThreadAsync(() =>
		{
			using var platformView = CreateMauiMediaElementWithAPlayer(GetRunnerActivity(), out _);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			platformView.OnPictureInPictureEnded(wasClosed: true);

			// Assert
			Assert.Empty(changes);
		});
	}

	// Android 8.1 to 10 report only the end, never the start, when the user comes back to the app before the start animation has ended
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PictureInPictureEndBeforeItsStartIsReported_PutsThePlayerAndTheControlsBackWhereTheyWere(bool didStartFullScreen)
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync((hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var relativeLayout = GetLayout(platformView);
			var decorView = GetDecorView(hostActivity);
			var player = GetPlayerOf(playerView);
			player.PlayWhenReady = true;
			if (didStartFullScreen)
			{
				GetFullscreenButton(playerView).PerformClick();
			}

			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			GetPictureInPictureButton(playerView).PerformClick();

			// Assert
			Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));
			Assert.False(playerView.UseController);

			// Act
			// Right after the click, which only posts the start, so that Android never starts picture-in-picture in this test
			platformView.OnPictureInPictureEnded(wasClosed: false);

			// Assert
			Assert.Equal(didStartFullScreen ? decorView.Handle : platformView.Handle, ParentHandle(relativeLayout));
			Assert.True(playerView.UseController);
			Assert.True(player.PlayWhenReady);
			Assert.Empty(changes);
			return Task.CompletedTask;
		});
	}

	// Up to Android 13, a closed window's activity can stop after Android reported the end. Android 12.0 doesn't pause it before the end either.
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task ActivityThatStopsAfterTheReportedEnd_PausesAndPutsThePlayerBackOnThePage(bool didStartFullScreen, bool isResumedAtTheEnd)
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithRequestedPictureInPictureAsync(didStartFullScreen, request =>
		{
			// Act
			if (!isResumedAtTheEnd)
			{
				ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnPause);
			}

			ReportPictureInPictureMode(request.HostActivity, isInPictureInPictureMode: true);
			ReportPictureInPictureMode(request.HostActivity, isInPictureInPictureMode: false);

			if (isResumedAtTheEnd)
			{
				ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnPause);
			}

			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnStop);

			// Assert
			Assert.False(GetPlayerOf(request.PlayerView).PlayWhenReady);
			Assert.Equal(request.PlatformView.Handle, ParentHandle(request.Layout));
			Assert.True(request.PlayerView.UseController);
			AotSafeAssert.SequenceEqual(
				didStartFullScreen
					? [MediaElementScreenState.PictureInPicture, MediaElementScreenState.FullScreen, MediaElementScreenState.Default]
					: [MediaElementScreenState.PictureInPicture, MediaElementScreenState.Default],
				request.Changes.Select(change => change.NewState));
			return Task.CompletedTask;
		});
	}

	// Android 12.0 doesn't resume the activity after the expand of a picture-in-picture that it started on its own: only the focus comes
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExpandedVideoPlaysOnWhenTheActivityStopsLater(bool isConfirmedByFocusOnly)
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithRequestedPictureInPictureAsync(isFullScreen: true, async request =>
		{
			// Act
			if (isConfirmedByFocusOnly)
			{
				ReportPictureInPictureMode(request.HostActivity, isInPictureInPictureMode: true);
				ReportPictureInPictureMode(request.HostActivity, isInPictureInPictureMode: false);
				await ReportWindowFocusAsync(request.HostActivity);
			}
			else
			{
				ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnPause);
				ReportPictureInPictureMode(request.HostActivity, isInPictureInPictureMode: true);
				ReportPictureInPictureMode(request.HostActivity, isInPictureInPictureMode: false);
				ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnResume);
			}

			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnPause);
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnStop);

			// Assert
			Assert.True(GetPlayerOf(request.PlayerView).PlayWhenReady);
			Assert.Equal(GetDecorView(request.HostActivity).Handle, ParentHandle(request.Layout));
			AotSafeAssert.SequenceEqual([MediaElementScreenState.PictureInPicture, MediaElementScreenState.FullScreen], request.Changes.Select(change => change.NewState));
		});
	}

	// A locked screen stops the activity too, and the small window is still there when the user unlocks it
	[Fact]
	public async Task LockedScreenDuringPictureInPictureChangesNothing_AndACloseStillPauses()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithRequestedPictureInPictureAsync(isFullScreen: false, request =>
		{
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnPause);
			ReportPictureInPictureMode(request.HostActivity, isInPictureInPictureMode: true);

			// Act
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnStop);
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnStart);
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnResume);
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnPause);

			// Assert
			Assert.Equal(MediaElementScreenState.PictureInPicture, Assert.Single(request.Changes).NewState);
			Assert.True(GetPlayerOf(request.PlayerView).PlayWhenReady);
			Assert.Equal(GetDecorView(request.HostActivity).Handle, ParentHandle(request.Layout));
			Assert.False(request.PlayerView.UseController);

			// Act
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnStop);
			ReportPictureInPictureMode(request.HostActivity, isInPictureInPictureMode: false);

			// Assert
			AotSafeAssert.SequenceEqual([MediaElementScreenState.PictureInPicture, MediaElementScreenState.Default], request.Changes.Select(change => change.NewState));
			Assert.False(GetPlayerOf(request.PlayerView).PlayWhenReady);
			Assert.Equal(request.PlatformView.Handle, ParentHandle(request.Layout));
			return Task.CompletedTask;
		});
	}

	// Android 11 can report neither the start nor the end when the user comes back to the app before the start animation has ended
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReturnBeforeAndroidReportsTheStart_PutsTheVideoAndTheControlsBack(bool didStartFullScreen)
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithRequestedPictureInPictureAsync(didStartFullScreen, async request =>
		{
			// Act
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnPause);
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnResume);
			await ReportWindowFocusAsync(request.HostActivity);

			// Assert
			Assert.Equal(didStartFullScreen ? GetDecorView(request.HostActivity).Handle : request.PlatformView.Handle, ParentHandle(request.Layout));
			Assert.True(request.PlayerView.UseController);
			Assert.True(GetPlayerOf(request.PlayerView).PlayWhenReady);
			Assert.Empty(request.Changes);

			// Act
			GetPictureInPictureButton(request.PlayerView).PerformClick();

			// Assert
			await WaitUntilAsync(() => request.HostActivity.PictureInPictureRequestCount is 2, "The button never asked Android for picture-in-picture again.", videoWaitTimeout);
		});
	}

	// Android 8.1 resumes and pauses the activity while the start animation runs, and then reports the start as usual
	[Fact]
	public async Task ResumeDuringTheStartAnimation_StillEntersPictureInPicture()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithRequestedPictureInPictureAsync(isFullScreen: false, request =>
		{
			// Act
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnPause);
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnResume);
			ReportLifecycleEvent(request.HostActivity, Lifecycle.Event.OnPause);
			ReportPictureInPictureMode(request.HostActivity, isInPictureInPictureMode: true);

			// Assert
			Assert.Equal(MediaElementScreenState.PictureInPicture, Assert.Single(request.Changes).NewState);
			Assert.False(request.PlayerView.UseController);
			Assert.Equal(GetDecorView(request.HostActivity).Handle, ParentHandle(request.Layout));
			return Task.CompletedTask;
		});
	}

	// The real path of an expand: the user has the video back, so a later stop of the activity is the user leaving the app, not a closed window
	[Fact]
	public async Task ExpandedPictureInPictureKeepsPlayingWhenTheUserLeavesTheApp()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var player = GetPlayerOf(playerView);
			player.PlayWhenReady = true;
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => changes is [.., { NewState: MediaElementScreenState.PictureInPicture }], "Picture-in-picture never started.", videoWaitTimeout);
			await WaitUntilAndroidOpenedThePictureInPictureMenuAsync();
			ExpandPictureInPicture(hostActivity);
			await WaitUntilAsync(() => changes is [.., { NewState: MediaElementScreenState.Default }], "Picture-in-picture never expanded.", videoWaitTimeout);
			await WaitUntilAsync(() => IsResumed(hostActivity) && platformView.HasWindowFocus, "The user never had the expanded activity back.", videoWaitTimeout);

			// Act
			hostActivity.MoveTaskToBack(true);

			// Assert
			await WaitUntilAsync(() => !IsStarted(hostActivity), "The activity never went to the back.", videoWaitTimeout);
			Assert.True(player.PlayWhenReady);
			Assert.Equal(2, changes.Count);
		});
	}

	// A closed page first takes the view out of the window, which alone keeps the media element in picture-in-picture, and then disconnects the
	// handler, which takes the media element out of picture-in-picture (Android's small window stays open)
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DetachingThenDisconnectingTheHandlerDuringPictureInPictureReportsDefaultOnce(bool didStartFullScreen)
	{
		// Arrange
		SkipWithoutPictureInPicture();
		SetupProbeBuilder();

		await WithMediaElementInPictureInPictureHostAsync(async (hostActivity, mediaElement) =>
		{
			var platformView = GetMauiMediaElement(mediaElement);
			var playerView = GetPlayerView(mediaElement);
			var relativeLayout = GetLayout(platformView);
			var decorView = GetDecorView(hostActivity);
			if (didStartFullScreen)
			{
				GetFullscreenButton(playerView).PerformClick();
			}

			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && mediaElement.FullScreenState is MediaElementScreenState.PictureInPicture, "Picture-in-picture never started.", videoWaitTimeout);
			List<FullScreenStateChangedEventArgs> changes = [];
			mediaElement.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			((ViewGroup?)platformView.Parent)?.RemoveView(platformView);

			// Assert
			Assert.Empty(changes);
			Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));

			// Act
			mediaElement.Handler?.DisconnectHandler();

			// Assert
			var left = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.PictureInPicture, left.PreviousState);
			Assert.Equal(MediaElementScreenState.Default, left.NewState);
			Assert.NotEqual(decorView.Handle, relativeLayout.Parent is Java.Lang.Object parent ? parent.Handle : IntPtr.Zero);
		});
	}

	// A modal page or a Popup has its own window in front of the activity's: the video has to cover that one
	[Fact]
	public async Task PictureInPictureFromADialogShowsTheVideoOverTheDialog()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var dialog = await ShowInDialogAsync(hostActivity, platformView);
			try
			{
				var mediaElement = CreateMediaElementWithVideo();
				platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
				var relativeLayout = GetLayout(platformView);
				List<FullScreenStateChangedEventArgs> changes = [];
				platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

				// Without media the video's frame fills the player: Android covers the small window with the app's icon when the frame has another shape
				var videoFrame = GetVideoFrame(playerView);
				videoFrame.SetAspectRatio((float)videoWidth / videoHeight);
				await WaitUntilAsync(() => IsShaped(videoFrame, videoWidth, videoHeight), "The video's frame never took the shape of the video.");

				// Act
				GetPictureInPictureButton(playerView).PerformClick();

				// Assert
				await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
				await SaveScreenshotAsync("from-a-dialog.png");
				var started = Assert.Single(changes);
				Assert.Equal(MediaElementScreenState.Default, started.PreviousState);
				Assert.Equal(MediaElementScreenState.PictureInPicture, started.NewState);
				var dialogDecorView = dialog.Window?.DecorView ?? throw new InvalidOperationException("The dialog has no window.");
				Assert.Equal(dialogDecorView.Handle, ParentHandle(relativeLayout));
			}
			finally
			{
				dialog.Dismiss();
			}
		});
	}

	// Full screen lies in the activity's window, behind the dialog: an automatic start would show the dialog instead of the video
	[Fact]
	public async Task FullScreenFromADialogNeverTurnsTheAutomaticStartOn()
	{
		// Arrange
		SkipWithoutPictureInPicture();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(31), "Android starts picture-in-picture on its own from Android 12.");

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var dialog = await ShowInDialogAsync(hostActivity, platformView);
			try
			{
				var mediaElement = CreateMediaElementWithVideo();
				platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
				var relativeLayout = GetLayout(platformView);
				hostActivity.AppliedPictureInPictureParams.Clear();

				// Act
				SetCurrentState(mediaElement, MediaElementState.Playing);
				GetFullscreenButton(playerView).PerformClick();

				// Assert
				Assert.Equal(GetDecorView(hostActivity).Handle, ParentHandle(relativeLayout));
				Assert.Empty(hostActivity.AppliedPictureInPictureParams);
			}
			finally
			{
				dialog.Dismiss();
			}
		});
	}

	[Fact]
	public async Task StateChangesThatLeaveTheSettingsAsTheyAreSendThemOnlyOnce()
	{
		// Arrange
		SkipWithoutPictureInPicture();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(31), "Android starts picture-in-picture on its own from Android 12.");

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			GetPlayerOf(playerView).PlayWhenReady = true;
			SetCurrentState(mediaElement, MediaElementState.Playing);
			hostActivity.AppliedPictureInPictureParams.Clear();
			GetFullscreenButton(playerView).PerformClick();

			// The automatic start turns on at once, and the source rect hint follows the layout
			await WaitUntilAsync(() => hostActivity.AppliedPictureInPictureParams.Count > 1, "The source rect hint never followed the layout.", videoWaitTimeout);
			hostActivity.AppliedPictureInPictureParams.Clear();

			// Act
			SetCurrentState(mediaElement, MediaElementState.Buffering);
			SetCurrentState(mediaElement, MediaElementState.Playing);

			// Assert
			Assert.Empty(hostActivity.AppliedPictureInPictureParams);
		});
	}

	// Without the video's own frame as the source rect hint, Android covers the start of the small window with a card.
	// The frame of the page would be as wrong: Android's animation would start from a place where the video no longer is.
	[Fact]
	public async Task FullScreenPlaybackGivesAndroidOnlyTheFullScreenFrameOfTheVideoAsSourceRectHint()
	{
		// Arrange
		SkipWithoutReadableSourceRectHint();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = await ShowPlayingVideoOnThePageAsync(hostActivity, platformView, playerView);
			var frameOnThePage = GetVisibleBounds(GetVideoFrame(playerView));

			// Act
			GetFullscreenButton(playerView).PerformClick();

			// Assert
			await WaitForSourceRectHintOfTheVideoFrameAsync(hostActivity, playerView);
			var frameInFullScreen = GetVisibleBounds(GetVideoFrame(playerView));
			Assert.False(IsCloseTo(frameOnThePage, frameInFullScreen), "The frame on the page must differ from the one in full screen, or this test checks nothing.");
			Assert.All(GetSourceRectHints(hostActivity), hint => AssertCloseTo(frameInFullScreen, hint));

			// Act
			hostActivity.AppliedPictureInPictureParams.Clear();
			hostActivity.RequestedOrientation = ScreenOrientation.Landscape;

			// Assert
			await WaitUntilAsync(() => GetDecorView(hostActivity) is { Width: var width, Height: var height } && width > height, "The activity never rotated.", videoWaitTimeout);
			await WaitForSourceRectHintOfTheVideoFrameAsync(hostActivity, playerView);

			// Act
			hostActivity.AppliedPictureInPictureParams.Clear();
			((IMediaElement)mediaElement).MediaWidth = videoHeight;
			((IMediaElement)mediaElement).MediaHeight = videoWidth;
			GetVideoFrame(playerView).SetAspectRatio((float)videoHeight / videoWidth);

			// Assert
			await WaitUntilAsync(() => IsShaped(GetVideoFrame(playerView), videoHeight, videoWidth), "The video's frame never took the shape of the next video.", videoWaitTimeout);
			await WaitForSourceRectHintOfTheVideoFrameAsync(hostActivity, playerView);
		});
	}

	// Android moves the hint that it holds while the activity is in the small window, so the next automatic start needs a new one
	[Fact]
	public async Task ExpandingPictureInPictureToFullScreenGivesAndroidTheSourceRectHintAgain()
	{
		// Arrange
		SkipWithoutReadableSourceRectHint();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			await ShowPlayingVideoOnThePageAsync(hostActivity, platformView, playerView);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			GetFullscreenButton(playerView).PerformClick();
			await WaitForSourceRectHintOfTheVideoFrameAsync(hostActivity, playerView);
			var frameInFullScreen = GetVisibleBounds(GetVideoFrame(playerView));
			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => changes is [.., { NewState: MediaElementScreenState.PictureInPicture }], "Picture-in-picture never started.", videoWaitTimeout);
			await WaitUntilAsync(() => GetVisibleBounds(GetVideoFrame(playerView)).Width() < frameInFullScreen.Width(), "The video never took the size of the small window.", videoWaitTimeout);
			hostActivity.AppliedPictureInPictureParams.Clear();

			// Act
			ExpandPictureInPicture(hostActivity);

			// Assert
			await WaitUntilAsync(() => changes is [.., { NewState: MediaElementScreenState.FullScreen }], "Picture-in-picture never expanded.", videoWaitTimeout);
			await WaitUntilAsync(() => GetSourceRectHints(hostActivity).Count > 0, "Android never got a source rect hint after picture-in-picture.", videoWaitTimeout);
			AssertCloseTo(frameInFullScreen, Assert.Single(GetSourceRectHints(hostActivity)));
		});
	}

	// Aspect AspectFill and Fill: the frame covers the window, and Android ignores a hint that doesn't have the shape of the small window
	[Theory]
	[InlineData(AspectRatioFrameLayout.ResizeModeZoom)]
	[InlineData(AspectRatioFrameLayout.ResizeModeFill)]
	public async Task VideoThatCoversTheWindowGivesAndroidASourceRectHintOfItsOwnShape(int resizeMode)
	{
		// Arrange
		SkipWithoutReadableSourceRectHint();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			playerView.ResizeMode = resizeMode;
			await ShowPlayingVideoOnThePageAsync(hostActivity, platformView, playerView);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			var window = GetDecorView(hostActivity);
			var expectedHeight = window.Width * videoHeight / videoWidth;
			var expectedTop = (window.Height - expectedHeight) / 2;
			var expectedHint = new Rect(0, expectedTop, window.Width, expectedTop + expectedHeight);

			// Act
			GetFullscreenButton(playerView).PerformClick();

			// Assert
			await WaitUntilAsync(() => GetSourceRectHints(hostActivity).Count > 0, "Full screen never gave Android a source rect hint.", videoWaitTimeout);
			AssertCloseTo(expectedHint, Assert.Single(GetSourceRectHints(hostActivity)));

			// Act
			hostActivity.AppliedPictureInPictureParams.Clear();
			GetPictureInPictureButton(playerView).PerformClick();

			// Assert
			await WaitUntilAsync(() => changes is [.., { NewState: MediaElementScreenState.PictureInPicture }], "Picture-in-picture never started.", videoWaitTimeout);
			AssertCloseTo(expectedHint, Assert.Single(GetSourceRectHints(hostActivity)));
		});
	}

	// Android reports the automatic start only once the small window has settled, so the controls must hide at the pause. Rarely, with Android's
	// animations off, the app gets the report before the pause: the controls are then checked only at the pause.
	[Fact]
	public async Task HomeWhileTheControlsShowHidesThemWhenAndroidPausesTheActivity()
	{
		// Arrange
		SkipWithoutPictureInPicture();
		SkipWithoutAShell();
		Skip.If(Android.OS.Build.VERSION.SdkInt is Android.OS.BuildVersionCodes.S, "Android 12.0 never pauses an activity whose picture-in-picture it starts on its own, so the app isn't told in time.");

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var isPaused = false;
			var isPictureInPictureReported = false;
			var didControlsShowAfterThePause = false;
			hostActivity.HandlePause = () =>
			{
				isPaused = true;
				didControlsShowAfterThePause |= playerView.IsControllerFullyVisible;
			};
			hostActivity.HandlePictureInPictureModeChange = _ =>
			{
				isPictureInPictureReported = true;
				didControlsShowAfterThePause |= isPaused && playerView.IsControllerFullyVisible;
			};
			var mediaElement = await ShowPlayingVideoOnThePageAsync(hostActivity, platformView, playerView);
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			playerView.ControllerShowTimeoutMs = 0;
			GetFullscreenButton(playerView).PerformClick();
			playerView.ShowController();
			await WaitUntilAsync(() => playerView.IsControllerFullyVisible, "The controls never showed.", videoWaitTimeout);

			// Act
			await PressHomeAsync();

			// Assert
			await WaitUntilAsync(() => isPictureInPictureReported, "Home never started picture-in-picture.", videoWaitTimeout);
			await WaitUntilAsync(() => isPaused, "Home never paused the activity.", videoWaitTimeout);
			Assert.False(didControlsShowAfterThePause);
		});
	}

	[Fact]
	public async Task PauseFromAndroid12HidesTheControlsOfTheFullScreenVideoAtOnce()
	{
		// Arrange
		SkipWithoutPictureInPicture();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(31), "Before Android 12, the library starts picture-in-picture itself, so a pause says nothing about a start.");

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = await ShowPlayingVideoOnThePageAsync(hostActivity, platformView, playerView);
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			playerView.ControllerShowTimeoutMs = 0;
			GetFullscreenButton(playerView).PerformClick();
			playerView.ShowController();
			await WaitUntilAsync(() => playerView.IsControllerFullyVisible, "The controls never showed.", videoWaitTimeout);

			// Act
			ReportLifecycleEvent(hostActivity, Lifecycle.Event.OnPause);

			// Assert
			Assert.False(playerView.FindViewById<PlayerControlView>(GetId(playerView, "exo_controller"))?.IsVisible);
			ReportLifecycleEvent(hostActivity, Lifecycle.Event.OnResume);
		});
	}

	// Before Android 12 the library starts picture-in-picture itself, so a pause, such as the screen turning off, says nothing about a start
	[Fact]
	public async Task PauseBeforeAndroid12LeavesTheControlsOfTheFullScreenVideo()
	{
		// Arrange
		SkipWithoutPictureInPicture();
		Skip.If(OperatingSystem.IsAndroidVersionAtLeast(31), "From Android 12, Android starts picture-in-picture on its own, so the library hides the controls at a pause.");

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = await ShowPlayingVideoOnThePageAsync(hostActivity, platformView, playerView);
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			playerView.ControllerShowTimeoutMs = 0;
			GetFullscreenButton(playerView).PerformClick();
			playerView.ShowController();
			await WaitUntilAsync(() => playerView.IsControllerFullyVisible, "The controls never showed.", videoWaitTimeout);

			// Act
			ReportLifecycleEvent(hostActivity, Lifecycle.Event.OnPause);

			// Assert
			Assert.True(playerView.IsControllerFullyVisible);
			ReportLifecycleEvent(hostActivity, Lifecycle.Event.OnResume);
		});
	}

	// Android would restart such an activity when picture-in-picture starts, and the video would be gone
	[Fact]
	public async Task PictureInPictureButtonStaysHiddenWithoutTheConfigurationChanges()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await InvokeOnMainThreadAsync(async () =>
		{
			var hostActivity = await PictureInPictureHostActivityWithoutConfigurationChanges.StartAsync(GetRunnerActivity(), waitTimeout);
			var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out var playerView);
			try
			{
				hostActivity.SetContentView(platformView);
				await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The activity never showed the view.");
				var mediaElement = CreateMediaElementWithVideo();

				// Act
				platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);

				// Assert
				Assert.Equal(ViewStates.Gone, GetPictureInPictureButton(playerView).Visibility);
			}
			finally
			{
				platformView.Dispose();
				await hostActivity.FinishAndWaitAsync(videoWaitTimeout);
			}
		});
	}

	// The picture-in-picture window is so small that a list lays out fewer rows: the dropped row detaches inside the layout of the decor view,
	// where taking the video out of the decor view crashes the app
	[Fact]
	public async Task ListRowThatTheSmallWindowDropsKeepsItsVideoInPictureInPicture()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			await ShowInSecondListRowAsync(hostActivity, platformView);
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var relativeLayout = GetLayout(platformView);
			var decorView = GetDecorView(hostActivity);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			GetPictureInPictureButton(playerView).PerformClick();
			var layoutFailure = Record.Exception(() =>
			{
				decorView.Measure(
					AView.MeasureSpec.MakeMeasureSpec(797, MeasureSpecMode.Exactly),
					AView.MeasureSpec.MakeMeasureSpec(448, MeasureSpecMode.Exactly));
				decorView.Layout(0, 0, 797, 448);
			});

			// Assert
			Assert.Null(layoutFailure);
			Assert.False(platformView.IsAttachedToWindow);
			Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			Assert.Equal(MediaElementScreenState.PictureInPicture, Assert.Single(changes).NewState);
			Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));
		});
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task DetachingDuringPictureInPictureKeepsItUntilAndroidEndsIt(bool didStartFullScreen, bool isClosed)
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var relativeLayout = GetLayout(platformView);
			var player = GetPlayerOf(playerView);
			var decorView = GetDecorView(hostActivity);
			if (didStartFullScreen)
			{
				GetFullscreenButton(playerView).PerformClick();
			}

			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			changes.Clear();
			player.PlayWhenReady = true;

			// Act
			((ViewGroup?)platformView.Parent)?.RemoveView(platformView);

			// Assert
			Assert.Empty(changes);
			Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));

			// Act
			if (isClosed)
			{
				platformView.OnPictureInPictureEnded(wasClosed: true);
			}
			else
			{
				ReportPictureInPictureMode(hostActivity, isInPictureInPictureMode: false);
			}

			// Assert
			var isExpectedInFullScreen = didStartFullScreen && !isClosed;
			var left = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.PictureInPicture, left.PreviousState);
			Assert.Equal(isExpectedInFullScreen ? MediaElementScreenState.FullScreen : MediaElementScreenState.Default, left.NewState);
			Assert.Equal(isExpectedInFullScreen ? decorView.Handle : platformView.Handle, ParentHandle(relativeLayout));
			Assert.Equal(!isClosed, player.PlayWhenReady);
		});
	}

	// The decor view of a destroyed activity can live on in the next one, so the video still leaves it
	[Fact]
	public async Task DestroyingTheActivityDuringPictureInPictureTakesTheLayoutOutOfTheDecorView()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var relativeLayout = GetLayout(platformView);
			var decorView = (ViewGroup)GetDecorView(hostActivity);
			GetFullscreenButton(playerView).PerformClick();

			// What Android's listener does after the automatic start. A real picture-in-picture could end before the activity is destroyed
			platformView.OnPictureInPictureStarted();
			Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));

			(bool IsDestroyed, int IndexInDecorView)? atDestroy = null;
			hostActivity.HandleDestroy = () =>
			{
				((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
				atDestroy = (hostActivity.IsDestroyed || hostActivity.IsFinishing, decorView.IndexOfChild(relativeLayout));
			};

			// Act
			await hostActivity.FinishAndWaitAsync(videoWaitTimeout);

			// Assert
			Assert.NotNull(atDestroy);
			Assert.True(atDestroy.Value.IsDestroyed);
			Assert.Equal(-1, atDestroy.Value.IndexInDecorView);
			Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));
		});
	}

	// During picture-in-picture the view can be detached, as a list row is, and Android then holds back what is posted on it
	[Fact]
	public async Task NextVideoOfAnotherShapeWhileTheViewIsDetachedUpdatesTheAspectRatio()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			var window = GetDecorView(hostActivity);
			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started.", videoWaitTimeout);
			await WaitUntilAsync(() => IsShaped(window, videoWidth, videoHeight), "The window never took the shape of the video.", videoWaitTimeout);
			((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
			hostActivity.AppliedPictureInPictureParams.Clear();

			// Act
			((IMediaElement)mediaElement).MediaWidth = videoHeight;
			((IMediaElement)mediaElement).MediaHeight = videoWidth;

			// Assert
			await WaitUntilAsync(() => IsShaped(window, videoHeight, videoWidth), "The window never took the shape of the next video.", videoWaitTimeout);
		});
	}

	// The user can turn picture-in-picture off in Settings while the button shows. Android then refuses to start it
	[Fact]
	public async Task PictureInPictureButtonHidesWhenTheUserTurnedPictureInPictureOffInSettings()
	{
		// Arrange
		SkipWithoutPictureInPicture();
		SkipWithoutAShell();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var relativeLayout = GetLayout(platformView);
			var pictureInPictureButton = GetPictureInPictureButton(playerView);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			try
			{
				await SetPictureInPicturePermissionAsync("ignore");

				// Act
				pictureInPictureButton.PerformClick();

				// Assert
				Assert.Equal(ViewStates.Gone, pictureInPictureButton.Visibility);
				Assert.Empty(changes);
				Assert.Equal(platformView.Handle, ParentHandle(relativeLayout));

				// Act
				await SetPictureInPicturePermissionAsync("allow");
				SetCurrentState(mediaElement, MediaElementState.Playing);

				// Assert
				Assert.Equal(ViewStates.Visible, pictureInPictureButton.Visibility);
			}
			finally
			{
				// "default" isn't enough: the toolkit only takes "allow" for permission
				await SetPictureInPicturePermissionAsync("allow");
			}
		});
	}

	// Android refuses a start from a stopped activity, after the video has already moved over the window
	[Fact]
	public async Task RefusedPictureInPictureStartPutsTheVideoAndTheControlsBack()
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var relativeLayout = GetLayout(platformView);
			var decorView = GetDecorView(hostActivity);
			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			hostActivity.MoveTaskToBack(true);
			await WaitUntilAsync(() => !IsStarted(hostActivity), "The activity never went to the back.", videoWaitTimeout);

			// Act
			GetPictureInPictureButton(playerView).PerformClick();

			// Assert
			Assert.Equal(decorView.Handle, ParentHandle(relativeLayout));
			await WaitUntilAsync(() => ParentHandle(relativeLayout) == platformView.Handle, "The video never went back into the view.");
			Assert.Empty(changes);
			Assert.True(playerView.UseController);
		});
	}

	// Android 9 and 10 throw this while the small window of an activity that finished still fades out. The activity throws it here, because the real
	// one also breaks Android's window manager until the device restarts.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PictureInPictureStartWhileAnotherSmallWindowFadesOut_PutsTheVideoAndTheControlsBack(bool didStartFullScreen)
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			var mediaElement = CreateMediaElementWithVideo();
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var relativeLayout = GetLayout(platformView);
			var decorView = GetDecorView(hostActivity);
			if (didStartFullScreen)
			{
				GetFullscreenButton(playerView).PerformClick();
			}

			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			hostActivity.PictureInPictureRequestException = new Java.Lang.IllegalArgumentException("addStackReferenceIfNeeded: pinned stack already exist");

			// Act
			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => hostActivity.PictureInPictureRequestCount is 1, "The button never asked Android for picture-in-picture.", videoWaitTimeout);

			// Assert
			Assert.Equal(didStartFullScreen ? decorView.Handle : platformView.Handle, ParentHandle(relativeLayout));
			Assert.Empty(changes);
			Assert.True(playerView.UseController);

			// Act
			hostActivity.PictureInPictureRequestException = null;
			GetPictureInPictureButton(playerView).PerformClick();

			// Assert
			await WaitUntilAsync(() => hostActivity.IsInPictureInPictureMode && changes.Count > 0, "Picture-in-picture never started after the failed start.", videoWaitTimeout);
			Assert.Equal(MediaElementScreenState.PictureInPicture, Assert.Single(changes).NewState);
		});
	}

	// The activity's coordinator lives as long as the activity: a view that is disposed during picture-in-picture, or right after its end, must not
	// stay in it
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DisposedViewIsCollectedWhileThePictureInPictureActivityLivesOn(bool isEndReportedBeforeTheDispose)
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await RunAgainIfAndroidNeverReportsTheStartAsync(async () =>
		{
			PictureInPictureHostActivity? hostActivity = null;
			var recorder = new PictureInPictureStartRecorder();

			try
			{
				var (platformViewReference, mediaElementReference) = await InvokeOnMainThreadAsync(async () =>
				{
					hostActivity = await PictureInPictureHostActivity.StartAsync(GetRunnerActivity(), waitTimeout);
					var references = ShowViewThatReportsPictureInPicture(hostActivity, recorder);
					await WaitUntilAsync(() => IsAttachedWithFocus(references.PlatformView), "The picture-in-picture activity never showed the view, or its window never got the focus: another window may be in front.", videoWaitTimeout);
					ClickPictureInPictureButton(references.PlatformView);
					await RunAndDetectUnreportedStartAsync(hostActivity, () => WaitUntilAsync(() => recorder.HasPictureInPictureStarted, "Picture-in-picture never started.", videoWaitTimeout));
					if (isEndReportedBeforeTheDispose)
					{
						ReportPictureInPictureMode(hostActivity, isInPictureInPictureMode: false);
					}

					// Act
					DisconnectRemoveAndDispose(references.PlatformView);
					return references;
				});

				// Assert
				Assert.True(hostActivity?.IsInPictureInPictureMode);
				await AssertCollectedWithinAsync(TimeSpan.FromSeconds(10), ("MauiMediaElement", platformViewReference), ("MediaElement", mediaElementReference));
				Assert.True(hostActivity?.IsInPictureInPictureMode);
			}
			finally
			{
				if (hostActivity is PictureInPictureHostActivity startedActivity)
				{
					await InvokeOnMainThreadAsync(() => startedActivity.FinishAndWaitAsync(videoWaitTimeout));
				}
			}
		});
	}

	// Android refuses aspect ratios outside 1:2.39 to 2.39:1, and throws for them
	[Theory]
	[InlineData(1920, 1080, 1778)]
	[InlineData(1080, 1920, 563)]
	[InlineData(100, 1000, 419)]
	[InlineData(10000, 100, 2390)]
	public async Task AspectRatioIsClampedToTheLimitsAndroidAccepts(int mediaWidth, int mediaHeight, int expectedNumerator)
	{
		// Arrange
		await InvokeOnMainThreadAsync(() =>
		{
			// Act
			var aspectRatio = PictureInPictureCoordinator.CreateAspectRatio(mediaWidth, mediaHeight);

			// Assert
			// Rational reduces the fraction (1778/1000 is 889/500), so its value is compared, not its numerator
			Assert.NotNull(aspectRatio);
			Assert.Equal(expectedNumerator / 1000.0, aspectRatio.DoubleValue(), 6);
		});
	}

	[Theory]
	[InlineData(1920, 1080)]
	[InlineData(1080, 1920)]
	[InlineData(100, 1000)]
	[InlineData(10000, 100)]
	public async Task ActivityAcceptsTheClampedAspectRatio(int mediaWidth, int mediaHeight)
	{
		// Arrange
		SkipWithoutPictureInPicture();

		await InvokeOnMainThreadAsync(async () =>
		{
			var aspectRatio = PictureInPictureCoordinator.CreateAspectRatio(mediaWidth, mediaHeight);
			var hostActivity = await PictureInPictureHostActivity.StartAsync(GetRunnerActivity(), waitTimeout);
			try
			{
				var pictureInPictureParams = new PictureInPictureParams.Builder().SetAspectRatio(aspectRatio)?.Build() ?? throw new InvalidOperationException("PictureInPictureParams cannot be null");

				// Act
				var failure = Record.Exception(() => hostActivity.SetPictureInPictureParams(pictureInPictureParams));

				// Assert
				Assert.Null(failure);
			}
			finally
			{
				await hostActivity.FinishAndWaitAsync(videoWaitTimeout);
			}
		});
	}

	[Theory]
	[InlineData(0, 720)]
	[InlineData(1280, 0)]
	public async Task NoAspectRatioWithoutAVideo(int mediaWidth, int mediaHeight)
	{
		// Act & Assert
		await InvokeOnMainThreadAsync(() => Assert.Null(PictureInPictureCoordinator.CreateAspectRatio(mediaWidth, mediaHeight)));
	}

	// Not inlined, and the steps on the view too: a local or an async state machine of the test would keep the view alive
	[MethodImpl(MethodImplOptions.NoInlining)]
	static (WeakReference PlatformView, WeakReference MediaElement) ShowViewThatReportsPictureInPicture(PictureInPictureHostActivity hostActivity, PictureInPictureStartRecorder recorder)
	{
		var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out _);
		var mediaElement = CreateMediaElementWithVideo();
		hostActivity.SetContentView(platformView);
		platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
		platformView.FullScreenStateChanged += recorder.OnFullScreenStateChanged;
		return (new WeakReference(platformView), new WeakReference(mediaElement));
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static bool IsAttachedWithFocus(WeakReference platformViewReference) => platformViewReference.Target is MauiMediaElement { IsAttachedToWindow: true, HasWindowFocus: true };

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void ClickPictureInPictureButton(WeakReference platformViewReference)
	{
		var platformView = platformViewReference.Target as MauiMediaElement ?? throw new InvalidOperationException("The view is gone.");
		GetPictureInPictureButton(GetPlayerView(platformView)).PerformClick();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static void DisconnectRemoveAndDispose(WeakReference platformViewReference)
	{
		var platformView = platformViewReference.Target as MauiMediaElement ?? throw new InvalidOperationException("The view is gone.");
		platformView.DisconnectMediaElement();
		((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
		platformView.Dispose();
	}

	static MediaElement CreateMediaElementWithVideo()
	{
		var mediaElement = new MediaElement();
		((IMediaElement)mediaElement).MediaWidth = videoWidth;
		((IMediaElement)mediaElement).MediaHeight = videoHeight;
		return mediaElement;
	}

	static bool HasPictureInPicture() =>
		Android.App.Application.Context.PackageManager?.HasSystemFeature(PackageManager.FeaturePictureInPicture) is true;

	static void SkipWithoutPictureInPicture() =>
		Skip.IfNot(HasPictureInPicture(), "The device has no picture-in-picture (FEATURE_PICTURE_IN_PICTURE).");

	static void SkipWithoutReadableSourceRectHint()
	{
		SkipWithoutPictureInPicture();
		Skip.IfNot(OperatingSystem.IsAndroidVersionAtLeast(33), "An app can read the source rect hint of PictureInPictureParams from Android 13.");
	}

	// In the upper part of the window, so that the video is somewhere else, and smaller, than in full screen
	static async Task<MediaElement> ShowPlayingVideoOnThePageAsync(Activity activity, MauiMediaElement platformView, PlayerView playerView)
	{
		var mediaElement = CreateMediaElementWithVideo();
		platformView.LayoutParameters = new Android.Widget.FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, GetDecorView(activity).Height / 5);
		platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);

		// The player has no media, so nothing else gives the frame the shape of the video
		GetVideoFrame(playerView).SetAspectRatio((float)videoWidth / videoHeight);
		await WaitUntilAsync(() => !playerView.IsLayoutRequested && platformView.Height == GetDecorView(activity).Height / 5, "The view never took its place on the page.", videoWaitTimeout);
		SetCurrentState(mediaElement, MediaElementState.Playing);
		return mediaElement;
	}

	static async Task WaitForSourceRectHintOfTheVideoFrameAsync(PictureInPictureTestActivity activity, PlayerView playerView) =>
		await WaitUntilAsync(
			() => GetSourceRectHints(activity) is [.., Rect hint] && IsCloseTo(GetVisibleBounds(GetVideoFrame(playerView)), hint),
			() => $"The last source rect hint is {GetSourceRectHints(activity).LastOrDefault()?.ToShortString() ?? "none"}, and the video is at {GetVisibleBounds(GetVideoFrame(playerView)).ToShortString()}.",
			videoWaitTimeout);

	static List<Rect> GetSourceRectHints(PictureInPictureTestActivity activity) =>
		[.. activity.AppliedPictureInPictureParams.Select(static pictureInPictureParams => OperatingSystem.IsAndroidVersionAtLeast(33) ? pictureInPictureParams.SourceRectHint : null).OfType<Rect>()];

	static Rect GetVisibleBounds(AView view)
	{
		var bounds = new Rect();
		return view.GetGlobalVisibleRect(bounds) ? bounds : throw new InvalidOperationException("The view isn't visible.");
	}

	// The shape of the small window is rounded to 1/1000, which can move an edge of the hint by a pixel or two
	static bool IsCloseTo(Rect expected, Rect actual) =>
		Math.Abs(expected.Left - actual.Left) <= 2 && Math.Abs(expected.Top - actual.Top) <= 2 && Math.Abs(expected.Right - actual.Right) <= 2 && Math.Abs(expected.Bottom - actual.Bottom) <= 2;

	static void AssertCloseTo(Rect expected, Rect actual) =>
		Assert.True(IsCloseTo(expected, actual), $"Expected {expected.ToShortString()}, actual {actual.ToShortString()}");

	// Android 8 and 9 can accept a start and never report it: once, when the small window's animation ends just as the switch to the Home screen does,
	// https://android.googlesource.com/platform/frameworks/base/+/refs/tags/android-8.1.0_r1/services/core/java/com/android/server/wm/BoundsAnimationController.java#306
	// or at every start until the device restarts, when two threads change the list of running animations at once:
	// https://android.googlesource.com/platform/frameworks/base/+/refs/tags/android-8.1.0_r1/core/java/android/animation/AnimationHandler.java#95
	static async Task RunAgainIfAndroidNeverReportsTheStartAsync(Func<Task> runTest)
	{
		var maximumRuns = didAndroidHangTwice ? 1 : 2;
		var skipReason = string.Empty;
		for (var run = 1; run <= maximumRuns; run++)
		{
			try
			{
				await runTest();
				return;
			}
			catch (UnreportedPictureInPictureStartException exception)
			{
				Android.Util.Log.Warn(nameof(MauiMediaElementPictureInPictureAndroidTests), $"Run {run} of {maximumRuns}: {exception}");
				skipReason = $"{exception.Message} The test's own failure: {exception.InnerException?.Message}";
			}
		}

		// When Android hangs until the device restarts, two runs of every later test would take a CI job to its time limit
		didAndroidHangTwice = true;
		Skip.If(true, skipReason);
	}

	static async Task RunAndDetectUnreportedStartAsync(PictureInPictureHostActivity hostActivity, Func<Task> runTest)
	{
		try
		{
			await runTest();
		}
		catch (Exception exception) when (hostActivity.IsPictureInPictureStartUnreported)
		{
			// The test may have failed for its own reason before a healthy Android made its report
			if (await AssertHelpers.Wait(() => !hostActivity.IsPictureInPictureStartUnreported, waitTimeout, interval: 250))
			{
				throw;
			}

			throw new UnreportedPictureInPictureStartException(exception);
		}
	}

	static void ReportPictureInPictureMode(PictureInPictureHostActivity hostActivity, bool isInPictureInPictureMode) =>
		hostActivity.OnPictureInPictureModeChanged(isInPictureInPictureMode, hostActivity.Resources?.Configuration ?? throw new InvalidOperationException("Configuration cannot be null"));

	// A user can't press a button before the window has the focus. The focus that ends the launch would come after the press otherwise, and look like
	// the user's return from picture-in-picture.
	static Task WaitForWindowFocusAsync(AView view) => SoftKeyboardHelpers.EnsureWindowHasFocusAsync(view, videoWaitTimeout);

	// Android 17 drops the last frame of a window that closes while it's resized for picture-in-picture, and that frame's callback then holds the
	// activity for good. The next frame proves that Android has the resized one.
	static async Task WaitUntilSmallWindowIsDrawnAsync(AView window, int fullWidth)
	{
		await WaitUntilAsync(() => window.Width < fullWidth, "The window never became small.", videoWaitTimeout);
		if (OperatingSystem.IsAndroidVersionAtLeast(29))
		{
			var frameDrawnSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var viewTreeObserver = window.ViewTreeObserver ?? throw new InvalidOperationException("The window has no ViewTreeObserver.");
			viewTreeObserver.RegisterFrameCommitCallback(new Java.Lang.Runnable(() => frameDrawnSource.TrySetResult()));
			window.Invalidate();
			await frameDrawnSource.Task.WaitAsync(TimeSpan.FromMilliseconds(videoWaitTimeout));
		}
	}

	static void ReportLifecycleEvent(AppCompatActivity activity, Lifecycle.Event? lifecycleEvent)
	{
		var lifecycleRegistry = activity.Lifecycle.JavaCast<LifecycleRegistry>() ?? throw new InvalidOperationException("The lifecycle of an AndroidX activity is a LifecycleRegistry.");
		lifecycleRegistry.HandleLifecycleEvent(lifecycleEvent ?? throw new ArgumentNullException(nameof(lifecycleEvent)));
	}

	// Through the whole window, as Android does, and until everything that the views posted has run
	static async Task ReportWindowFocusAsync(PictureInPictureHostActivity hostActivity)
	{
		var decorView = GetDecorView(hostActivity);
		var postedWorkSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		decorView.DispatchWindowFocusChanged(true);
		decorView.Post(postedWorkSource.SetResult);
		await postedWorkSource.Task.WaitAsync(TimeSpan.FromMilliseconds(videoWaitTimeout));
	}

	// The intent of the launcher's icon, which brings the activity back out of the small window
	static void ExpandPictureInPicture(PictureInPictureHostActivity hostActivity) =>
		hostActivity.StartActivity(new Android.Content.Intent(hostActivity, typeof(PictureInPictureHostActivity)).AddFlags(Android.Content.ActivityFlags.NewTask | Android.Content.ActivityFlags.SingleTop));

	static void SkipWithoutAShell() =>
		Skip.If(MauiTestInstrumentation.Current is null, "Shell commands need an instrumentation, which the visual runner doesn't have.");

	static Task SetPictureInPicturePermissionAsync(string mode) =>
		Task.Run(() => AndroidRuntimePermissions.RunShellCommand($"appops set {Android.App.Application.Context.PackageName} PICTURE_IN_PICTURE {mode}"));

	// For a person to look at: nothing asserts on it, so the visual runner, which has no shell, takes none.
	// A folder of its own, so that a run can pull it with XHarness's --device-out-folder
	static Task SaveScreenshotAsync(string fileName) => MauiTestInstrumentation.Current is null
		? Task.CompletedTask
		: Task.Run(() =>
		{
			AndroidRuntimePermissions.RunShellCommand($"mkdir -p {screenshotFolder}");
			AndroidRuntimePermissions.RunShellCommand($"screencap -p {screenshotFolder}/{fileName}");
		});

	// The theme and background of MAUI's dialog for a modal page: Android's own dialog theme would put a frame into the picture-in-picture window
	static async Task<Dialog> ShowInDialogAsync(Activity activity, MauiMediaElement platformView)
	{
		((ViewGroup?)platformView.Parent)?.RemoveView(platformView);
		var dialog = new Dialog(activity, Microsoft.Maui.Controls.Resource.Style.Maui_MainTheme_NoActionBar);
		dialog.Window?.SetBackgroundDrawable(new ColorDrawable(Android.Graphics.Color.Transparent));
		dialog.SetContentView(platformView);
		dialog.Show();
		dialog.Window?.SetLayout(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent);
		await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The dialog never showed the view.");
		await WaitForWindowFocusAsync(platformView);
		return dialog;
	}

	// A RecyclerView that fills the activity, as a CollectionView does, with the view in its second row
	static async Task ShowInSecondListRowAsync(Activity activity, AView videoView)
	{
		// Higher than the small picture-in-picture window, and low enough for the second row to show before that
		var rowHeight = GetDecorView(activity).Height * 3 / 4;
		((ViewGroup?)videoView.Parent)?.RemoveView(videoView);
		var list = new RecyclerView(activity);
		list.SetLayoutManager(new LinearLayoutManager(activity));
		list.SetAdapter(new VideoInSecondRowAdapter(videoView, rowHeight));
		activity.SetContentView(list);
		await WaitUntilAsync(() => videoView.IsAttachedToWindow, "The list never showed the row of the video.");
	}

	// Android tells the activity that picture-in-picture started shortly before it records it for itself, and never reports the end of a window that
	// closes in between. A user can't close the window that early.
	static Task WaitUntilAndroidRecordedPictureInPictureAsync() => MauiTestInstrumentation.Current is null
		? Task.CompletedTask
		: Task.Run(() => AssertHelpers.AssertEventually(
			() => AndroidRuntimePermissions.RunShellCommand("dumpsys activity activities").Contains("mLastReportedPictureInPictureMode=true", StringComparison.Ordinal),
			videoWaitTimeout,
			interval: 250,
			message: "Android never recorded picture-in-picture."));

	// With animations off, as on CI, Android 8.1 can answer an expand that comes before its own menu for the small window has opened by making the window
	// small again, and then never resumes the activity. The menu opens in a fraction of a second, sooner than a user expands.
	static Task WaitUntilAndroidOpenedThePictureInPictureMenuAsync()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(27) || OperatingSystem.IsAndroidVersionAtLeast(28))
		{
			return Task.CompletedTask;
		}

		// The visual runner has no shell that could tell when the menu is open
		return MauiTestInstrumentation.Current is null
			? Task.Delay(1000)
			: Task.Run(() => AssertHelpers.AssertEventually(
				() => IsPictureInPictureMenuOpen(AndroidRuntimePermissions.RunShellCommand("dumpsys activity activities")),
				videoWaitTimeout,
				interval: 250,
				message: "Android never opened its picture-in-picture menu."));
	}

	static bool IsPictureInPictureMenuOpen(string activitiesDump) =>
		activitiesDump.Split("* Hist #").Any(static activity =>
			activity.Split('\n', 2) is [string activityName, string details]
			&& activityName.Contains("PipMenuActivity", StringComparison.Ordinal)
			&& details.Contains("nowVisible=true", StringComparison.Ordinal));

	static Task PressHomeAsync() => Task.Run(() => AndroidRuntimePermissions.RunShellCommand("input keyevent KEYCODE_HOME"));

	static bool IsStarted(AppCompatActivity activity) =>
		activity.Lifecycle.CurrentState.IsAtLeast(Lifecycle.State.Started ?? throw new InvalidOperationException("Lifecycle.State.Started cannot be null"));

	static bool IsResumed(AppCompatActivity activity) =>
		activity.Lifecycle.CurrentState.IsAtLeast(Lifecycle.State.Resumed ?? throw new InvalidOperationException("Lifecycle.State.Resumed cannot be null"));

	// The window's size is whole pixels, so its shape is close to the video's, not equal
	static bool IsShaped(AView window, int width, int height) =>
		window.Height > 0 && Math.Abs((double)window.Width / window.Height - (double)width / height) < 0.05;

	static AView GetLayout(MauiMediaElement platformView) =>
		platformView.GetChildAt(0) ?? throw new InvalidOperationException("The view has no layout.");

	static AView GetDecorView(Activity activity) =>
		activity.Window?.DecorView ?? throw new InvalidOperationException("The activity has no window.");

	static IPlayer GetPlayerOf(PlayerView playerView) =>
		playerView.Player ?? throw new InvalidOperationException("The PlayerView has no player.");

	// The instrumentation's activity, not Platform.CurrentActivity, which can name an activity that a test already finished
	static AppCompatActivity GetRunnerActivity() =>
		MauiTestInstrumentation.Current is MauiTestInstrumentation instrumentation && instrumentation.CurrentExecutionContext is AppCompatActivity testActivity
			? testActivity
			: MauiPlatform.CurrentActivity as AppCompatActivity ?? throw new InvalidOperationException("The runner has no AndroidX activity.");

	static async Task ShowInActivityAsync(Activity activity, MauiMediaElement platformView)
	{
		// Added next to the runner's own content, which later tests and the runner still need
		activity.AddContentView(platformView, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
		await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The activity never showed the view.");
	}

	static int GetId(PlayerView playerView, string name) =>
		playerView.Context?.Resources?.GetIdentifier(name, "id", playerView.Context.PackageName) ?? throw new InvalidOperationException("The PlayerView has no resources.");

	static AColor GetPlayerBackgroundColor(PlayerView playerView) => Assert.IsType<ColorDrawable>(playerView.Background, exactMatch: false).Color;

	static AView GetFullscreenButton(PlayerView playerView) =>
		playerView.FindViewById(GetId(playerView, "exo_fullscreen")) ?? throw new InvalidOperationException("The PlayerView has no full-screen button.");

	static AspectRatioFrameLayout GetVideoFrame(PlayerView playerView) =>
		playerView.FindViewById<AspectRatioFrameLayout>(GetId(playerView, "exo_content_frame")) ?? throw new InvalidOperationException("The PlayerView has no video frame.");

	static Android.Widget.ImageButton GetPictureInPictureButton(PlayerView playerView)
	{
		var basicControls = playerView.FindViewById<ViewGroup>(GetId(playerView, "exo_basic_controls")) ?? throw new InvalidOperationException("The PlayerView has no basic controls.");
		var fullScreenButton = GetFullscreenButton(playerView);
		var index = basicControls.IndexOfChild(fullScreenButton) - 1;
		return index >= 0 && basicControls.GetChildAt(index) is Android.Widget.ImageButton button && button.ContentDescription == button.Context?.GetString(Microsoft.Maui.Controls.Resource.String.ctk_mediaelement_picture_in_picture)
			? button
			: throw new InvalidOperationException("The PlayerView has no picture-in-picture button before its full-screen button.");
	}

	static IntPtr ParentHandle(AView view) =>
		view.Parent is Java.Lang.Object parent ? parent.Handle : throw new InvalidOperationException("The view has no parent.");

	Task WithPictureInPictureHostAsync(Func<PictureInPictureHostActivity, MauiMediaElement, PlayerView, Task> runTest) =>
		RunAgainIfAndroidNeverReportsTheStartAsync(() => InvokeOnMainThreadAsync(async () =>
		{
			var hostActivity = await PictureInPictureHostActivity.StartAsync(GetRunnerActivity(), waitTimeout);
			var platformView = CreateMauiMediaElementWithAPlayer(hostActivity, out var playerView);
			try
			{
				hostActivity.SetContentView(platformView);
				await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The picture-in-picture activity never showed the view.");
				await WaitForWindowFocusAsync(platformView);
				await RunAndDetectUnreportedStartAsync(hostActivity, () => runTest(hostActivity, platformView, playerView));
			}
			finally
			{
				hostActivity.HandlePause = null;
				hostActivity.HandlePictureInPictureModeChange = null;
				platformView.Dispose();
				await hostActivity.FinishAndWaitAsync(videoWaitTimeout);
			}
		}));

	// The button was pressed and Android accepted the start, but hasn't reported it. The test makes every later call of Android itself: Android's own
	// timing plays no part, and every API level goes through the order of calls of each version.
	async Task WithRequestedPictureInPictureAsync(bool isFullScreen, Func<PictureInPictureRequest, Task> runTest)
	{
		await WithPictureInPictureHostAsync(async (hostActivity, platformView, playerView) =>
		{
			hostActivity.ShouldOnlyAcceptPictureInPicture = true;
			var mediaElement = CreateMediaElementWithVideo();
			mediaElement.ShouldShowPlaybackControls = true;
			playerView.UseController = true;
			platformView.ConnectMediaElement(mediaElement, NullLogger.Instance);
			var layout = GetLayout(platformView);

			// Not the state of the media element: Android would start picture-in-picture on its own then
			GetPlayerOf(playerView).PlayWhenReady = true;
			if (isFullScreen)
			{
				GetFullscreenButton(playerView).PerformClick();
			}

			List<FullScreenStateChangedEventArgs> changes = [];
			platformView.FullScreenStateChanged += (_, e) => changes.Add(e);
			GetPictureInPictureButton(playerView).PerformClick();
			await WaitUntilAsync(() => hostActivity.PictureInPictureRequestCount is 1, "The button never asked Android for picture-in-picture.", videoWaitTimeout);

			try
			{
				await runTest(new(hostActivity, platformView, playerView, layout, changes));
			}
			finally
			{
				// Android never paused or stopped the activity, so it doesn't resume it either
				ReportLifecycleEvent(hostActivity, Lifecycle.Event.OnResume);
			}
		});
	}

	// Through the handler and in an activity that declares picture-in-picture, as in an app
	Task WithMediaElementInPictureInPictureHostAsync(Func<PictureInPictureHostActivity, MediaElement, Task> runTest) =>
		RunAgainIfAndroidNeverReportsTheStartAsync(() => InvokeOnMainThreadAsync(async () =>
		{
			var hostActivity = await PictureInPictureHostActivity.StartAsync(GetRunnerActivity(), videoWaitTimeout);
			var mediaElement = CreateMediaElementWithVideo();
			try
			{
				var platformView = mediaElement.ToPlatform(new MauiContext(ApplicationServices, hostActivity));
				hostActivity.SetContentView(platformView);
				await WaitUntilAsync(() => platformView.IsAttachedToWindow, "The picture-in-picture activity never showed the view.");
				await WaitForWindowFocusAsync(platformView);
				await RunAndDetectUnreportedStartAsync(hostActivity, () => runTest(hostActivity, mediaElement));
			}
			finally
			{
				mediaElement.Handler?.DisconnectHandler();
				await hostActivity.FinishAndWaitAsync(videoWaitTimeout);
			}
		}));

	// The layout is the parent of the PlayerView, which moves between the view and the window
	sealed record PictureInPictureRequest(PictureInPictureHostActivity HostActivity, MauiMediaElement PlatformView, PlayerView PlayerView, AView Layout, List<FullScreenStateChangedEventArgs> Changes);

	sealed class UnreportedPictureInPictureStartException(Exception testException)
		: Exception("Android 8 or 9 put the activity in picture-in-picture and never told it so, which is a bug in Android.", testException);

	// FullScreenStateChanged holds its handlers weakly: the test holds this object, so its handler survives a garbage collection
	sealed class PictureInPictureStartRecorder
	{
		public bool HasPictureInPictureStarted { get; private set; }

		public void OnFullScreenStateChanged(object? sender, FullScreenStateChangedEventArgs e) =>
			HasPictureInPictureStarted |= e.NewState is MediaElementScreenState.PictureInPicture;
	}

	sealed class VideoInSecondRowAdapter(AView videoView, int rowHeight) : RecyclerView.Adapter
	{
		const int videoRowPosition = 1;

		public override int ItemCount => 3;

		// A type per row: a recycled row is never reused for another position
		public override int GetItemViewType(int position) => position;

		public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
		{
			var row = new Android.Widget.FrameLayout(parent.Context ?? throw new InvalidOperationException("The list has no context."))
			{
				LayoutParameters = new RecyclerView.LayoutParams(ViewGroup.LayoutParams.MatchParent, rowHeight)
			};
			if (viewType is videoRowPosition)
			{
				((ViewGroup?)videoView.Parent)?.RemoveView(videoView);
				row.AddView(videoView);
			}

			return new Row(row);
		}

		public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
		{
		}

		sealed class Row(AView view) : RecyclerView.ViewHolder(view);
	}
}