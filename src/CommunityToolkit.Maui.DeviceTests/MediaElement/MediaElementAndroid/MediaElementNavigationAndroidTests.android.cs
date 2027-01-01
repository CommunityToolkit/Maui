using AndroidX.Media3.UI;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using AView = Android.Views.View;
using AViewGroup = Android.Views.ViewGroup;

namespace CommunityToolkit.Maui.DeviceTests;

// A video that plays in a page while .NET MAUI's own navigation covers the page
[Category(TestCategory.MediaElementAndroid)]
[Collection(TestCollections.DisableParallelization)]
public class MediaElementNavigationAndroidTests : PopupWindowHostTestBase
{
	// On a loaded emulator host the software H.264 decoder can take far longer than 8 s to start
	const int timeout = 30000;

	// The visual runner ignores TestOptions.SkipCategories, which skips this category below API 26 only in the headless runners
	public MediaElementNavigationAndroidTests()
	{
		MediaElementSupport.SkipIfUnsupported();
		MediaElementSupport.SkipWhereTheVideoDecoderIsUnreliable();
	}

	// The view of the page below stays attached, as under every modal page on Android, so no detach takes the video out of full screen. The Window of
	// the host has no handler, so the modal page itself has no native view here.
	[Fact]
	public Task ModalPagePausesTheVideoAndLeavesFullScreen() => RunWithPlayingVideoAsync(async (page, mediaElement) =>
	{
		// Arrange
		GetFullscreenButton(mediaElement).PerformClick();
		Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);

		// Act
		await page.Navigation.PushModalAsync(new ContentPage(), false);

		// Assert
		Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
		Assert.Same(GetMauiMediaElement(mediaElement), GetPlayerView(mediaElement).Parent?.Parent);
		await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The video did not pause.");

		// Act
		await page.Navigation.PopModalAsync(false);

		// Assert
		// The video left the surface of full screen: a paused ExoPlayer can report Buffering until its decoder has a frame for the other surface
		await StaysTrueAsync(() => GetPlayerView(mediaElement).Player is { PlayWhenReady: false } && mediaElement.CurrentState is not MediaElementState.Playing, "Coming back resumed the video.");
		await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The video did not stay paused.");
	});

	[Fact]
	public Task FullScreenButtonEntersFullScreenAgainAfterAModalPage() => RunWithPlayingVideoAsync(async (page, mediaElement) =>
	{
		// Arrange
		GetFullscreenButton(mediaElement).PerformClick();
		await page.Navigation.PushModalAsync(new ContentPage(), false);
		await page.Navigation.PopModalAsync(false);

		// Act
		GetFullscreenButton(mediaElement).PerformClick();

		// Assert
		Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);
	});

	[Fact]
	public Task ToolkitPopupKeepsTheVideoPlaying() => RunWithPlayingVideoAsync(async (page, mediaElement) =>
	{
		// Act
		var showPopupTask = page.ShowPopupAsync(new Popup(), new PopupOptions { Shape = null }, CancellationToken.None);
		await AssertEventuallyAsync(() => page.Navigation.ModalStack.Count is 1, "The popup was never shown.");

		// Assert
		await StaysTrueAsync(() => mediaElement.CurrentState is not MediaElementState.Paused and not MediaElementState.Stopped, "The popup paused the video.");

		await page.ClosePopupAsync();
		await showPopupTask;
	});

	[Fact]
	public Task VideoThatOpensOnACoveredPageDoesNotKeepPlaying()
	{
		// Arrange
		SetupMediaElementBuilder();
		var mediaElement = new MediaElement { WidthRequest = 200, HeightRequest = 100, ShouldAutoPlay = true, ShouldLoopPlayback = true };
		var page = new ContentPage { Content = mediaElement };

		return RunInWindowAsync(page, page, hostShell: true, async _ =>
		{
			var pauseCount = 0;
			mediaElement.PauseRequested += (_, _) => pauseCount++;
			await page.Navigation.PushModalAsync(new ContentPage(), false);

			try
			{
				// Act
				mediaElement.Source = MediaSource.FromResource("exoplayer/video.mp4");

				// Assert
				await AssertEventuallyAsync(() => pauseCount is 1 && mediaElement is { MediaWidth: > 0, CurrentState: MediaElementState.Paused }, "The video that opened on the covered page did not pause.");
				await StaysTrueAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The video that opened on the covered page played on.");
			}
			finally
			{
				mediaElement.Handler?.DisconnectHandler();
			}
		});
	}

	// ExoPlayer reports the end of the previous video's size after it buffers the new media
	[Fact]
	public Task AudioThatReplacesTheVideoOfACoveredPageKeepsPlaying() => RunWithPlayingVideoAsync(async (page, mediaElement) =>
	{
		// Arrange
		await page.Navigation.PushModalAsync(new ContentPage(), false);
		await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The video did not pause.");

		// Act
		mediaElement.Source = MediaSource.FromResource("exoplayer/tone.wav");

		// Assert
		await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "The audio never played.");
		await StaysTrueAsync(() => mediaElement.CurrentState is not MediaElementState.Paused, "The covered page paused the audio.");
	});

	[Fact]
	public Task PushedShellPagePausesTheVideoAndLeavesFullScreen() =>
		LeavingAShellPagePausesTheVideoAndLeavesFullScreenAsync(static shell => shell.Navigation.PushAsync(new ContentPage(), false));

	[Theory]
	[InlineData(ShellDestination.FlyoutItem)]
	[InlineData(ShellDestination.FlyoutItemNotVisitedYet)]
	[InlineData(ShellDestination.Tab)]
	public Task CurrentItemSetByTheAppPausesTheVideoAndLeavesFullScreen(ShellDestination destination) =>
		LeavingAShellPagePausesTheVideoAndLeavesFullScreenAsync(shell =>
		{
			MediaElementShellScenarios.SetCurrentItem(shell, destination);
			return Task.CompletedTask;
		});

	Task LeavingAShellPagePausesTheVideoAndLeavesFullScreenAsync(Func<Shell, Task> leavePageAsync)
	{
		// Arrange
		SetupMediaElementBuilder();
		var mediaElement = CreateVideo();
		var shell = MediaElementShellScenarios.CreateShell(out var firstPage);
		firstPage.Content = mediaElement;

		return RunInWindowAsync(shell, firstPage, hostShell: true, async _ =>
		{
			try
			{
				await WaitUntilPlayingAsync(mediaElement);
				GetFullscreenButton(mediaElement).PerformClick();
				Assert.Equal(MediaElementScreenState.FullScreen, mediaElement.FullScreenState);

				// Act
				await leavePageAsync(shell);

				// Assert
				await AssertEventuallyAsync(() => mediaElement is { CurrentState: MediaElementState.Paused, FullScreenState: MediaElementScreenState.Default }, "The video did not pause or leave full screen.");
			}
			finally
			{
				mediaElement.Handler?.DisconnectHandler();
			}
		});
	}

	[Fact]
	public Task PoppingAPageWithTheManualDisconnectPolicyStopsTheVideo()
	{
		// Arrange
		SetupMediaElementBuilder();
		var mediaElement = CreateVideo();
		HandlerProperties.SetDisconnectPolicy(mediaElement, HandlerDisconnectPolicy.Manual);
		var shell = PopupDismissedByNavigationScenarios.CreateShell(out var firstPage);

		return RunInWindowAsync(shell, firstPage, hostShell: true, async _ =>
		{
			try
			{
				await shell.Navigation.PushAsync(new ContentPage { Content = mediaElement }, false);
				await WaitUntilPlayingAsync(mediaElement);

				// Act
				await shell.Navigation.PopAsync(false);

				// Assert
				await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Stopped, "The popped page did not stop its video.");
				Assert.NotNull(mediaElement.Handler);
			}
			finally
			{
				mediaElement.Handler?.DisconnectHandler();
			}
		});
	}

	Task RunWithPlayingVideoAsync(Func<ContentPage, MediaElement, Task> runScenario)
	{
		SetupMediaElementBuilder();
		var mediaElement = CreateVideo();
		var page = new ContentPage { Content = mediaElement };

		return RunInWindowAsync(page, page, hostShell: true, async _ =>
		{
			try
			{
				await WaitUntilPlayingAsync(mediaElement);
				await runScenario(page, mediaElement);
			}
			finally
			{
				mediaElement.Handler?.DisconnectHandler();
			}
		});
	}

	static MediaElement CreateVideo() => new()
	{
		WidthRequest = 200,
		HeightRequest = 100,
		ShouldAutoPlay = true,
		ShouldLoopPlayback = true,
		ShouldShowPlaybackControls = true,
		Source = MediaSource.FromResource("exoplayer/video.mp4")
	};

	static Task WaitUntilPlayingAsync(MediaElement mediaElement) =>
		AssertEventuallyAsync(() => mediaElement is { MediaWidth: > 0, CurrentState: MediaElementState.Playing }, "The video never played.");

	void SetupMediaElementBuilder() => SetupBuilder(static builder => builder.ConfigureMauiHandlers(static handlers => handlers.AddHandler<MediaElement, MediaElementHandler>()));

	static MauiMediaElement GetMauiMediaElement(MediaElement mediaElement) => Assert.IsType<MauiMediaElement>(mediaElement.Handler?.PlatformView);

	static PlayerView GetPlayerView(MediaElement mediaElement) => UnsafeAccessors.GetPlayerView(GetMauiMediaElement(mediaElement));

	static AView GetFullscreenButton(MediaElement mediaElement)
	{
		var playerView = GetPlayerView(mediaElement);
		var id = playerView.Context?.Resources?.GetIdentifier("exo_fullscreen", "id", playerView.Context.PackageName) ?? throw new InvalidOperationException("The PlayerView has no resources.");
		return playerView.FindViewById(id) ?? throw new InvalidOperationException("The PlayerView has no full-screen button.");
	}

	static Task AssertEventuallyAsync(Func<bool> isExpected, string message) => AssertionExtensions.AssertEventually(isExpected, timeout, 50, message);

	// There is no event to wait for when nothing happens: a wrong change gets this long to arrive
	static Task StaysTrueAsync(Func<bool> isExpected, string message) =>
		VisualBehaviorHelpers.AssertStaysFalseAsync(() => !isExpected(), message, windowMilliseconds: 1000, intervalMilliseconds: 100);

	static class UnsafeAccessors
	{
		[System.Runtime.CompilerServices.UnsafeAccessor(System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "playerView")]
		static extern ref PlayerView GetPlayerViewField(MauiMediaElement view);

		public static PlayerView GetPlayerView(MauiMediaElement view) => GetPlayerViewField(view);
	}
}