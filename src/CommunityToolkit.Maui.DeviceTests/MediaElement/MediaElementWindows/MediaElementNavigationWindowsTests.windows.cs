using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Primitives;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using Microsoft.UI.Windowing;
using MediaPlayerElement = Microsoft.UI.Xaml.Controls.MediaPlayerElement;

namespace CommunityToolkit.Maui.DeviceTests;

// A video that plays in the pages of a real .NET MAUI Window while navigation covers, hides or pops its page
[Category(TestCategory.MediaElementNavigationWindows)]
[Collection(TestCollections.DisableParallelization)]
public class MediaElementNavigationWindowsTests : PopupWindowHostTestBase
{
	const int timeout = 20000;

	public enum Navigation
	{
		Push,
		PushModal,
		GoToFlyoutItem
	}

	[Theory]
	[InlineData(Navigation.Push)]
	[InlineData(Navigation.PushModal)]
	[InlineData(Navigation.GoToFlyoutItem)]
	public Task CoveringOrHidingThePagePausesTheVideoAndLeavesFullScreen(Navigation navigation) =>
		LeavingThePagePausesTheVideoAndLeavesFullScreenAsync(shell => NavigateAsync(shell, navigation), shell => NavigateBackAsync(shell, navigation));

	[Theory]
	[InlineData(ShellDestination.FlyoutItem)]
	[InlineData(ShellDestination.FlyoutItemNotVisitedYet)]
	[InlineData(ShellDestination.Tab)]
	public Task CurrentItemSetByTheAppPausesTheVideoAndLeavesFullScreen(ShellDestination destination) =>
		LeavingThePagePausesTheVideoAndLeavesFullScreenAsync(
			shell =>
			{
				MediaElementShellScenarios.SetCurrentItem(shell, destination);
				return Task.CompletedTask;
			},
			shell =>
			{
				MediaElementShellScenarios.SetCurrentItemBack(shell, destination);
				return Task.CompletedTask;
			});

	Task LeavingThePagePausesTheVideoAndLeavesFullScreenAsync(Func<Shell, Task> leavePageAsync, Func<Shell, Task> comeBackAsync) => RunWithPlayingVideoAsync(async (window, shell, mediaElement) =>
	{
		// Arrange
		var windowedKind = GetAppWindow(window).Presenter.Kind;
		await PressFullScreenButtonAsync(mediaElement);
		await AssertEventuallyAsync(() => mediaElement.FullScreenState is MediaElementScreenState.FullScreen, "The video did not enter full screen.");

		// Act
		await leavePageAsync(shell);

		// Assert
		await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The video did not pause.");
		await AssertEventuallyAsync(() => GetAppWindow(window).Presenter.Kind == windowedKind, "The window did not leave full screen.");
		Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);

		// Act
		await comeBackAsync(shell);

		// Assert
		await StaysTrueAsync(() => mediaElement.CurrentState is MediaElementState.Paused && mediaElement.FullScreenState is MediaElementScreenState.Default, "Coming back resumed the video or its full screen.");
	});

	[Fact]
	public Task ToolkitPopupKeepsTheVideoPlaying() => RunWithPlayingVideoAsync(async (_, shell, mediaElement) =>
	{
		// Arrange
		var popup = new Popup();
		var hasOpened = false;
		popup.Opened += (_, _) => hasOpened = true;

		// Act
		var showPopupTask = shell.ShowPopupAsync(popup, new PopupOptions { Shape = null }, token: CancellationToken.None);
		await AssertEventuallyAsync(() => hasOpened, "The popup was never shown.");

		// Assert
		await StaysTrueAsync(() => mediaElement.CurrentState is not MediaElementState.Paused and not MediaElementState.Stopped, "The popup paused the video.");

		await shell.ClosePopupAsync();
		await showPopupTask;
	});

	[Fact]
	public Task VideoInPictureInPicturePlaysOnACoveredPageUntilPictureInPictureEnds() => RunWithPlayingVideoAsync(async (_, shell, mediaElement) =>
	{
		// Arrange
		await PressPictureInPictureButtonAsync(mediaElement);
		await AssertEventuallyAsync(() => mediaElement.FullScreenState is MediaElementScreenState.PictureInPicture, "The video did not enter picture-in-picture.");

		// Act
		await NavigateAsync(shell, Navigation.Push);

		// Assert
		await StaysTrueAsync(() => mediaElement.CurrentState is not MediaElementState.Paused and not MediaElementState.Stopped, "The pushed page paused the video in picture-in-picture.");

		// Act
		await PressPictureInPictureButtonAsync(mediaElement);

		// Assert
		await AssertEventuallyAsync(() => mediaElement is { FullScreenState: MediaElementScreenState.Default, CurrentState: MediaElementState.Paused }, "The video did not pause when picture-in-picture ended on the covered page.");
	});

	[Fact]
	public Task PoppingAPageWithTheManualDisconnectPolicyStopsTheVideo() => RunInShellWithMediaElementAsync(async shell =>
	{
		// Arrange
		await RequireVideoRenderingAsync();
		var mediaElement = CreateVideo();
		HandlerProperties.SetDisconnectPolicy(mediaElement, HandlerDisconnectPolicy.Manual);
		var page = new ContentPage { Content = mediaElement };
		await shell.Navigation.PushAsync(page, false);
		await PlayAsync(mediaElement);

		try
		{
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

	[Fact]
	public Task VideoThatOpensOnACoveredPageDoesNotKeepPlaying() => RunInShellWithMediaElementAsync(async shell =>
	{
		// Arrange
		await RequireVideoRenderingAsync();
		var mediaElement = new MediaElement { ShouldAutoPlay = true, ShouldLoopPlayback = true };
		var page = new ContentPage { Content = mediaElement };
		await shell.Navigation.PushAsync(page, false);
		await page.OnLoadedAsync();
		await NavigateAsync(shell, Navigation.Push);

		var pauseCount = 0;
		mediaElement.PauseRequested += (_, _) => pauseCount++;

		// Act
		mediaElement.Source = MediaSource.FromResource("mediaplayer/video.mp4");

		// Windows can leave the video of a page that isn't shown paused, although AutoPlay is on
		mediaElement.Play();

		// Assert
		await AssertEventuallyAsync(() => pauseCount is 1 && mediaElement is { MediaWidth: > 0, CurrentState: MediaElementState.Paused }, "The video that opened on the covered page did not pause.");
		await StaysTrueAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The video that opened on the covered page played on.");
	});

	// The size of the previous video must not pass for that of the audio, which keeps playing on a covered page
	[Fact]
	public Task AudioThatOpensAfterAVideoOnACoveredPageKeepsPlaying() => RunWithPlayingVideoAsync(async (_, shell, mediaElement) =>
	{
		// Arrange
		await NavigateAsync(shell, Navigation.Push);
		await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Paused, "The video did not pause.");
		var pauseCount = 0;
		mediaElement.PauseRequested += (_, _) => pauseCount++;

		// Act
		mediaElement.Source = MediaSource.FromResource("exoplayer/tone.wav");
		mediaElement.Play();

		// Assert
		await AssertEventuallyAsync(() => mediaElement is { MediaWidth: 0, CurrentState: MediaElementState.Playing }, "The audio never played.");
		await StaysTrueAsync(() => pauseCount is 0, "The covered page paused the audio.");
	});

	[Fact]
	public Task NextVideoOfTheSameSizeReportsItsSize() => RunWithPlayingVideoAsync(async (_, _, mediaElement) =>
	{
		// Arrange
		var (width, height) = (mediaElement.MediaWidth, mediaElement.MediaHeight);
		var wasReset = false;
		mediaElement.PropertyChanged += (_, e) => wasReset |= e.PropertyName is nameof(MediaElement.MediaWidth) && mediaElement.MediaWidth is 0;

		// Act
		mediaElement.Source = MediaSource.FromResource("mediaplayer/video.mp4");

		// Assert
		await AssertEventuallyAsync(() => wasReset && mediaElement.MediaWidth == width && mediaElement.MediaHeight == height, "The size of the next video was never reported.");
	});

	// Runs in CI too: it needs no video that renders
	[Fact]
	public Task CoveringThePageLeavesFullScreenWithoutMedia()
	{
		// Arrange
		SetupMediaElementBuilder();
		var shell = MediaElementShellScenarios.CreateShell(out var firstPage);
		var mediaElement = new MediaElement { ShouldShowPlaybackControls = true };
		firstPage.Content = mediaElement;

		return RunInWindowAsync(shell, firstPage, async window =>
		{
			DeviceTestCapabilities.Require(DeviceTestCapabilities.MediaPlayback, await WinMediaProbe.PlayerUnavailableReason);
			var windowedKind = GetAppWindow(window).Presenter.Kind;

			try
			{
				await PressFullScreenButtonAsync(mediaElement);
				await AssertEventuallyAsync(() => mediaElement.FullScreenState is MediaElementScreenState.FullScreen, "The media element did not enter full screen.");

				// Act
				await NavigateAsync(shell, Navigation.Push);

				// Assert
				await AssertEventuallyAsync(() => GetAppWindow(window).Presenter.Kind == windowedKind, "The window did not leave full screen.");
				Assert.Equal(MediaElementScreenState.Default, mediaElement.FullScreenState);
			}
			finally
			{
				mediaElement.ReturnToPage();
			}
		});
	}

	Task RunWithPlayingVideoAsync(Func<Window, Shell, MediaElement, Task> runScenario)
	{
		SetupMediaElementBuilder();
		var shell = MediaElementShellScenarios.CreateShell(out var firstPage);
		var mediaElement = CreateVideo();
		firstPage.Content = mediaElement;

		return RunInWindowAsync(shell, firstPage, async window =>
		{
			await RequireVideoRenderingAsync();
			await PlayAsync(mediaElement);

			try
			{
				await runScenario(window, shell, mediaElement);
			}
			finally
			{
				mediaElement.ReturnToPage();
			}
		});
	}

	Task RunInShellWithMediaElementAsync(Func<Shell, Task> runScenario)
	{
		SetupMediaElementBuilder();
		var shell = MediaElementShellScenarios.CreateShell(out var firstPage);
		return RunInWindowAsync(shell, firstPage, _ => runScenario(shell));
	}

	void SetupMediaElementBuilder() => SetupBuilder(static builder => builder.ConfigureMauiHandlers(static handlers => handlers.AddHandler<MediaElement, MediaElementHandler>()));

	static MediaElement CreateVideo() => new()
	{
		ShouldAutoPlay = true,
		ShouldLoopPlayback = true,
		ShouldShowPlaybackControls = true,
		Source = MediaSource.FromResource("mediaplayer/video.mp4")
	};

	// As WinMediaTestBase: the Windows CI jobs declare VideoRendering missing, because a runner without a GPU never reports the size of a video
	static async Task RequireVideoRenderingAsync()
	{
		DeviceTestCapabilities.SkipIfDeclaredMissing(DeviceTestCapabilities.VideoRendering);
		DeviceTestCapabilities.Require(DeviceTestCapabilities.MediaPlayback, await WinMediaProbe.DecoderUnavailableReason);
		DeviceTestCapabilities.Require(DeviceTestCapabilities.VideoRendering, await WinMediaProbe.VideoRenderingUnavailableReason);
	}

	static async Task NavigateAsync(Shell shell, Navigation navigation)
	{
		var page = new ContentPage { Content = new Label { Text = "Another page" } };

		await (navigation switch
		{
			Navigation.Push => shell.Navigation.PushAsync(page, false),
			Navigation.PushModal => shell.Navigation.PushModalAsync(page, false),
			_ => shell.GoToAsync("//second", false)
		});
	}

	static Task NavigateBackAsync(Shell shell, Navigation navigation) => navigation switch
	{
		Navigation.Push => shell.Navigation.PopAsync(false),
		Navigation.PushModal => shell.Navigation.PopModalAsync(false),
		_ => shell.GoToAsync("//first", false)
	};

	static async Task PressFullScreenButtonAsync(MediaElement mediaElement)
	{
		var controls = await GetTransportControlsAsync(mediaElement);
		WinMediaAutomation.Invoke(controls.FullScreenButton);
	}

	static async Task PressPictureInPictureButtonAsync(MediaElement mediaElement)
	{
		var controls = await GetTransportControlsAsync(mediaElement);
		WinMediaAutomation.Invoke(controls.PictureInPictureButton);
	}

	static async Task<CustomTransportControls> GetTransportControlsAsync(MediaElement mediaElement)
	{
		var view = Assert.IsType<MauiMediaElement>(mediaElement.Handler?.PlatformView);
		var player = WinMediaReflection.GetField<MediaPlayerElement>(view, "mediaPlayerElement");
		var controls = Assert.IsType<CustomTransportControls>(player.TransportControls);
		await AssertEventuallyAsync(() => controls.FullScreenButton.Name == "FullWindowButton", "The FullWindowButton of the template was never found.");
		return controls;
	}

	static AppWindow GetAppWindow(Window window) => Assert.IsType<MauiWinUIWindow>(window.Handler?.PlatformView, exactMatch: false).AppWindow;

	static async Task PlayAsync(MediaElement mediaElement)
	{
		await AssertEventuallyAsync(() => mediaElement.MediaWidth > 0, "The video never opened.");

		// Windows now and then opens the video without starting it, although AutoPlay is on
		mediaElement.Play();
		await AssertEventuallyAsync(() => mediaElement.CurrentState is MediaElementState.Playing, "The video never played.");
	}

	static Task AssertEventuallyAsync(Func<bool> isExpected, string message) => AssertionExtensions.AssertEventually(isExpected, timeout, 50, message);

	// There is no event to wait for when nothing happens: a wrong change gets this long to arrive
	static Task StaysTrueAsync(Func<bool> isExpected, string message) =>
		VisualBehaviorHelpers.AssertStaysFalseAsync(() => !isExpected(), message, windowMilliseconds: 1000, intervalMilliseconds: 100);
}