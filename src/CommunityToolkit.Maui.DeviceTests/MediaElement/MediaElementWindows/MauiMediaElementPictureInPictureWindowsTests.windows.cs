using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;
using CommunityToolkit.Maui.Primitives;
using CommunityToolkit.Maui.Views;
using Microsoft.Graphics.Canvas;
using Microsoft.Maui.Platform;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.DirectX;
using Application = Microsoft.Maui.Controls.Application;
using Visibility = Microsoft.UI.Xaml.Visibility;
using Window = Microsoft.Maui.Controls.Window;

namespace CommunityToolkit.Maui.DeviceTests;

// Windows' picture-in-picture is the window's compact overlay presenter, with the element in a popup of its own (issue #3556)
public partial class MauiMediaElementWindowsTests
{
	const uint closeMessage = 0x0010;

	// Room for every button of the template, Cast and picture-in-picture included, and below the 720 at which WinUI caps the controls
	const double widthWithRoomForEveryButton = 700;

	public enum PictureInPictureRoute
	{
		FromThePageAndBack,
		FromThePageToFullScreen,
		FromFullScreenAndBack,
		FromFullScreenToThePage
	}

	[Fact]
	public async Task PictureInPictureClickShowsTheElementInACompactOverlayWindowAndASecondClickRestoresIt()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			var windowedKind = context.AppWindow.Presenter.Kind;
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			context.ClickPictureInPicture();

			// Assert
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			var entered = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, entered.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, entered.NewState);
			AssertTheElementIsInThePictureInPicturePopup(context);
			Assert.Equal(CompactOverlaySize.Medium, Assert.IsType<CompactOverlayPresenter>(context.AppWindow.Presenter).InitialSize);
			await WaitForTheElementToFitTheWindowAsync(context);

			// Act
			context.ClickPictureInPicture();

			// Assert
			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The window did not leave compact overlay.");
			Assert.Equal(2, changes.Count);
			Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].PreviousState);
			Assert.Equal(MediaElementScreenState.Default, changes[1].NewState);
			Assert.False(context.PictureInPicturePopup.IsOpen);
			Assert.Same(context.Element, Assert.Single(context.View.Children));
			Assert.Equal(320, context.Element.Width);
			Assert.Equal(180, context.Element.Height);
		});
	}

	// The app can resize the small window, the user can't: the element follows it through XamlRoot.Changed
	[Fact]
	public async Task PictureInPictureElementFollowsTheSizeOfTheWindow()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			await WaitForTheElementToFitTheWindowAsync(context);
			var widthBefore = context.Element.Width;

			// Act
			context.AppWindow.Resize(new Windows.Graphics.SizeInt32(context.AppWindow.Size.Width + 120, context.AppWindow.Size.Height + 60));

			// Assert
			await AssertionExtensions.AssertEventually(() => context.Element.Width > widthBefore, 5000, 50, "The element did not grow with the window.");
			await WaitForTheElementToFitTheWindowAsync(context);

			context.ClickPictureInPicture();
		});
	}

	[Fact]
	public async Task PictureInPictureFromFullScreenReturnsToFullScreen()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			var windowedKind = context.AppWindow.Presenter.Kind;
			Shell.SetNavBarIsVisible(context.Page, true);
			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			context.ClickPictureInPicture();

			// Assert
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			var entered = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.FullScreen, entered.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, entered.NewState);
			AssertTheElementIsInThePictureInPicturePopup(context);
			Assert.False(Shell.GetNavBarIsVisible(context.Page));

			// Act
			context.ClickPictureInPicture();

			// Assert
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not return to full screen.");
			Assert.Equal(2, changes.Count);
			Assert.Equal(MediaElementScreenState.FullScreen, changes[1].NewState);
			await context.WaitForTheElementInThePopupAsync("The element did not return to the full-screen popup.");
			Assert.False(context.PictureInPicturePopup.IsOpen);
			var display = DeviceDisplay.Current.MainDisplayInfo;
			Assert.Equal(display.Width / display.Density, context.Element.Width, 1);

			// Act
			context.Click();

			// Assert
			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The window did not leave full screen.");
			Assert.Equal(MediaElementScreenState.Default, changes[^1].NewState);
			Assert.True(Shell.GetNavBarIsVisible(context.Page));
			Assert.Same(context.Element, Assert.Single(context.View.Children));
		});
	}

	// The full-screen button goes straight from picture-in-picture to full screen, as one move
	[Fact]
	public async Task FullScreenClickDuringPictureInPictureGoesStraightToFullScreen()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			var windowedKind = context.AppWindow.Presenter.Kind;
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			context.Click();

			// Assert
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			var moved = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.PictureInPicture, moved.PreviousState);
			Assert.Equal(MediaElementScreenState.FullScreen, moved.NewState);
			Assert.False(context.PictureInPicturePopup.IsOpen);
			await context.WaitForTheElementInThePopupAsync("The element did not move into the full-screen popup.");

			// Act
			// Full screen remembers the windowed presenter, not the compact overlay one
			context.Click();

			// Assert
			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The window did not return to its presenter of before picture-in-picture.");
			Assert.Equal(MediaElementScreenState.Default, changes[^1].NewState);
		});
	}

	// The handler disconnects during picture-in-picture (the page is popped): the window gets its presenter back and the popup closes, once
	[Fact]
	public async Task DisposeDuringPictureInPictureRestoresTheWindowAndReportsDefaultOnce()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			var windowedKind = context.AppWindow.Presenter.Kind;
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			context.View.Dispose();

			// Assert
			await context.WaitForPresenterAsync(kind => kind == windowedKind, "Dispose did not restore the window's presenter.");
			var left = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, left.NewState);
			Assert.False(context.PictureInPicturePopup.IsOpen);
		});
	}

	// The window's close button pauses and leaves picture-in-picture: the window stays open (issue #3556, Unresolved Question 2)
	[Fact]
	public async Task CloseButtonDuringPictureInPictureLeavesItAndPausesInsteadOfClosingTheWindow()
	{
		await RequireDecoderAsync();

		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			var windowedKind = context.AppWindow.Presenter.Kind;
			var mediaPlayer = context.Element.MediaPlayer;
			mediaPlayer.IsMuted = true;
			// A clip that ends also settles in Paused
			mediaPlayer.IsLoopingEnabled = true;
			mediaPlayer.Source = Windows.Media.Core.MediaSource.CreateFromUri(WinMediaAssets.VideoUri);
			mediaPlayer.Play();
			await AssertionExtensions.AssertEventually(() => mediaPlayer.PlaybackSession.PlaybackState is Windows.Media.Playback.MediaPlaybackState.Playing,
				decodeTimeoutMilliseconds, 50, "The video never started playing.");
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			PostMessage(Microsoft.UI.Win32Interop.GetWindowFromWindowId(context.AppWindow.Id), closeMessage, 0, 0);

			// Assert
			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The close button did not leave picture-in-picture.");
			Assert.True(context.AppWindow.IsVisible);
			var left = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, left.NewState);
			Assert.Same(context.Element, Assert.Single(context.View.Children));
			await WaitUntilAsync(() => mediaPlayer.PlaybackSession.PlaybackState is Windows.Media.Playback.MediaPlaybackState.Paused, "The close button did not pause the video.");
		});
	}

	// In a playlist, the Play() of the next source is repeated once that source has opened, which must not start a video the user closed meanwhile.
	// Only the request is read, because CI's Windows runners play no video in a window: PauseAfterPlayOfALoadingSourceKeepsItPaused shows its effect.
	[Fact]
	public async Task CloseButtonDuringPictureInPictureWithdrawsThePlayRequest()
	{
		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var mediaElement = NewMediaElement(element => element.ShouldShowPlaybackControls = true);
		var handler = await ConnectAsync(mediaElement);
		var platformView = await InvokeOnMainThreadAsync(() => handler.MauiView);
		var manager = handler.Manager!;
		bool IsPlayRequested() => WinMediaReflection.GetField<bool>(manager, "isPlayRequested");

		await HostAsync(platformView, window => RunAgainstTheRunnerPageAsync(async (_, _) =>
		{
			// Set after the handler connected, which sets the size of an element without a Source to 0
			((IMediaElement)mediaElement).MediaWidth = 1280;
			((IMediaElement)mediaElement).MediaHeight = 720;
			var controls = Assert.IsType<CustomTransportControls>(handler.PlayerElement.TransportControls);
			await AssertionExtensions.AssertEventually(
				() => controls.PictureInPictureButton is { Name: "PictureInPictureButton", Visibility: Visibility.Visible },
				5000, 50, "The picture-in-picture button of the template never showed.");

			try
			{
				WinMediaAutomation.Invoke(controls.PictureInPictureButton);
				await AssertionExtensions.AssertEventually(() => mediaElement.FullScreenState is MediaElementScreenState.PictureInPicture, 5000, 50, "Pressing the button did not put the media element in picture-in-picture.");
				mediaElement.Play();
				Assert.True(IsPlayRequested());

				// Act
				PostMessage(Microsoft.UI.Win32Interop.GetWindowFromWindowId(window.AppWindow.Id), closeMessage, 0, 0);

				// Assert
				await AssertionExtensions.AssertEventually(() => mediaElement.FullScreenState is MediaElementScreenState.Default, 5000, 50, "The close button did not leave picture-in-picture.");
				Assert.False(IsPlayRequested(), "The close button left the request to play, which starts the next source once it has opened.");
			}
			finally
			{
				window.AppWindow.SetPresenter(AppWindowPresenterKind.Default);
				WinMediaReflection.GetField<Microsoft.UI.Xaml.Controls.Primitives.Popup>(platformView, "pictureInPicturePopup").IsOpen = false;
			}
		}));
	}

	// Leaving a picture-in-picture that started full screen for the page (the close button, or the page is popped) skips full screen: the
	// window gets its presenter of before full screen back, and the navigation bar that full screen hid shows again
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task LeavingPictureInPictureFromFullScreenForThePageRestoresTheWindowedPresenterAndTheNavigationBar(bool isLeftByTheCloseButton)
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			var windowedKind = context.AppWindow.Presenter.Kind;
			Shell.SetNavBarIsVisible(context.Page, true);
			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			if (isLeftByTheCloseButton)
			{
				PostMessage(Microsoft.UI.Win32Interop.GetWindowFromWindowId(context.AppWindow.Id), closeMessage, 0, 0);
			}
			else
			{
				context.View.Dispose();
			}

			// Assert
			await context.WaitForPresenterAsync(kind => kind == windowedKind, "Leaving picture-in-picture did not restore the windowed presenter.");
			var left = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.PictureInPicture, left.PreviousState);
			Assert.Equal(MediaElementScreenState.Default, left.NewState);
			Assert.True(Shell.GetNavBarIsVisible(context.Page));
			Assert.False(context.Popup.IsOpen);
			Assert.False(context.PictureInPicturePopup.IsOpen);

			if (isLeftByTheCloseButton)
			{
				Assert.True(context.AppWindow.IsVisible);
				Assert.Same(context.Element, Assert.Single(context.View.Children));
				Assert.Equal(320, context.Element.Width);
				Assert.Equal(180, context.Element.Height);
			}
		});
	}

	// Only the element's own picture-in-picture counts: a window the app put in compact overlay itself leaves the state alone, and keeps its
	// presenter when the element leaves picture-in-picture
	[Fact]
	public async Task CompactOverlayThatTheAppAppliedIsNotPictureInPictureAndStaysAfterTheElementLeavesIt()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			// Act
			context.AppWindow.SetPresenter(AppWindowPresenterKind.CompactOverlay);

			// Assert
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The app could not apply compact overlay.");
			Assert.Empty(changes);

			// Act
			context.ClickPictureInPicture();
			context.ClickPictureInPicture();

			// Assert
			Assert.Equal(2, changes.Count);
			Assert.Equal(MediaElementScreenState.Default, changes[1].NewState);
			Assert.Equal(AppWindowPresenterKind.CompactOverlay, context.AppWindow.Presenter.Kind);
		});
	}

	[Theory]
	[InlineData(true, 1280, true)]
	[InlineData(false, 1280, false)]
	[InlineData(true, 0, false)]
	public async Task PictureInPictureButtonShowsOnlyWhenAllowedForAVideo(bool shouldAllowPictureInPicture, int mediaWidth, bool isButtonVisible)
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			await context.ShowTheFullWindowButtonAsync();
			var mediaElement = CreateMediaElementWithVideo(shouldAllowPictureInPicture);
			((IMediaElement)mediaElement).MediaWidth = mediaWidth;

			// Act
			context.View.ConnectMediaElement(mediaElement);

			// Assert
			await AssertionExtensions.AssertEventually(() => context.Controls.PictureInPictureButton.Name == "PictureInPictureButton", 5000, 50, "The PictureInPictureButton of the template was never found.");
			Assert.Equal(isButtonVisible ? Visibility.Visible : Visibility.Collapsed, context.Controls.PictureInPictureButton.Visibility);

			// Act
			context.View.DisconnectMediaElement();

			// Assert
			Assert.Equal(Visibility.Collapsed, context.Controls.PictureInPictureButton.Visibility);
		});
	}

	// MediaManager sets the video size on the UI thread, but nothing stops other code from setting a property on another thread
	[Fact]
	public async Task VideoSizeSetFromAWorkerThreadShowsTheButtonOnTheUIThread()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			await context.ShowTheFullWindowButtonAsync();
			var mediaElement = new MediaElement();
			context.View.ConnectMediaElement(mediaElement);
			await AssertionExtensions.AssertEventually(() => context.Controls.PictureInPictureButton.Name == "PictureInPictureButton", 5000, 50, "The PictureInPictureButton of the template was never found.");
			Assert.Equal(Visibility.Collapsed, context.Controls.PictureInPictureButton.Visibility);

			// Act
			await Task.Run(() =>
			{
				((IMediaElement)mediaElement).MediaWidth = 1280;
				((IMediaElement)mediaElement).MediaHeight = 720;
			});

			// Assert
			Assert.Equal(1280, mediaElement.MediaWidth);
			Assert.Equal(720, mediaElement.MediaHeight);
			await AssertionExtensions.AssertEventually(() => context.Controls.PictureInPictureButton.Visibility is Visibility.Visible, 5000, 50, "The button never showed for the video.");
			context.View.DisconnectMediaElement();
		});
	}

	// Turning the setting off during picture-in-picture keeps the button, so that the user can always leave
	[Fact]
	public async Task PictureInPictureButtonStaysWhileItShowsAfterTheSettingIsTurnedOff()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			await context.ShowTheFullWindowButtonAsync();
			var mediaElement = CreateMediaElementWithVideo();
			context.View.ConnectMediaElement(mediaElement);
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");

			// Act
			mediaElement.ShouldAllowPictureInPicture = false;

			// Assert
			Assert.Equal(Visibility.Visible, context.Controls.PictureInPictureButton.Visibility);

			// Act
			context.ClickPictureInPicture();

			// Assert
			Assert.Equal(Visibility.Collapsed, context.Controls.PictureInPictureButton.Visibility);
			context.View.DisconnectMediaElement();
		});
	}

	// WinUI 3 compiles out its compact overlay button but still ships its strings, so the name follows the language of the other buttons
	[Fact]
	public async Task PictureInPictureButtonIsNamedWithWinUIsMiniViewStrings()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			await context.ShowTheFullWindowButtonAsync();

			// Act
			context.View.ConnectMediaElement(CreateMediaElementWithVideo());

			// Assert
			await AssertionExtensions.AssertEventually(() => context.Controls.PictureInPictureButton.Name == "PictureInPictureButton", 5000, 50, "The PictureInPictureButton of the template was never found.");
			Assert.Equal(CustomTransportControls.LoadEnterPictureInPictureText(), WinMediaAutomation.GetName(context.Controls.PictureInPictureButton));
			Assert.Equal(CustomTransportControls.LoadEnterPictureInPictureText(), WinMediaAutomation.GetToolTipText(context.Controls.PictureInPictureButton));
			Assert.NotEqual(CustomTransportControls.LoadEnterPictureInPictureText(), CustomTransportControls.LoadExitPictureInPictureText());

			// Act
			context.ClickPictureInPicture();

			// Assert
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			Assert.Equal(CustomTransportControls.LoadExitPictureInPictureText(), WinMediaAutomation.GetName(context.Controls.PictureInPictureButton));

			context.ClickPictureInPicture();
			context.View.DisconnectMediaElement();
		});
	}

	// MAUI's CloseWindow closes the XAML window without AppWindow.Closing, so the view can be disposed in picture-in-picture after its window is gone
	[Fact]
	public async Task DisposeAfterTheWindowClosedDuringPictureInPictureReportsDefaultWithoutThrowing()
	{
		// Arrange
		MauiMediaElement? view = null;
		List<FullScreenStateChangedEventArgs> changes = [];

		await RunFullScreenScenarioAsync(async context =>
		{
			view = context.View;
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
		});

		Assert.NotNull(view);

		// Act
		await InvokeOnMainThreadAsync(view.Dispose);

		// Assert
		Assert.Equal(2, changes.Count);
		Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].PreviousState);
		Assert.Equal(MediaElementScreenState.Default, changes[1].NewState);
	}

	// WinUI shows collapsed buttons again as soon as the bar has room, so the toolkit's hidden button must be one it never shows
	[Theory]
	[InlineData(true, 1280, true)]
	[InlineData(false, 1280, false)]
	[InlineData(true, 0, false)]
	public async Task PictureInPictureButtonFollowsTheSettingAndTheVideoAfterThePlayerGetsWider(bool shouldAllowPictureInPicture, int mediaWidth, bool isButtonShown)
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			var mediaElement = CreateMediaElementWithVideo(shouldAllowPictureInPicture);
			((IMediaElement)mediaElement).MediaWidth = mediaWidth;
			await ShowNarrowCommandBarAsync(context, mediaElement);

			// Act
			context.View.Width = widthWithRoomForEveryButton;
			await WaitForTheCommandBarToGrowAsync(context);

			// Assert
			Assert.Equal(isButtonShown, IsButtonShown(context, "PictureInPictureButton"));

			context.View.DisconnectMediaElement();
		});
	}

	[Fact]
	public async Task PictureInPictureButtonStaysHiddenInFullScreenWhenTheSettingIsOff()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			await ShowNarrowCommandBarAsync(context, CreateMediaElementWithVideo(shouldAllowPictureInPicture: false));

			// Act
			context.Click();
			await context.WaitForTheElementInThePopupAsync("The element did not move into the full-screen popup.");
			await WaitForTheCommandBarToGrowAsync(context);

			// Assert
			Assert.False(IsButtonShown(context, "PictureInPictureButton"));

			context.Click();
			context.View.DisconnectMediaElement();
		});
	}

	// The button appears once the video opens, after WinUI has spread the other buttons over the bar
	[Theory]
	[InlineData(320)]
	[InlineData(400)]
	[InlineData(640)]
	public async Task FullScreenButtonStaysInTheBarWhenTheVideoOpensLate(int viewWidth)
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			await context.ShowTheFullWindowButtonAsync();
			context.Controls.ShowAndHideAutomatically = false;
			var mediaElement = new MediaElement();
			context.View.ConnectMediaElement(mediaElement);
			var fullScreenButton = context.Controls.FullScreenButton;
			await AssertionExtensions.AssertEventually(() => fullScreenButton.ActualWidth > 0, 5000, 50, "The command bar was never laid out.");
			await WaitForTheQueuedMeasuresOfTheCommandBarAsync(context);
			await SavePictureAsync(context.View, $"windows-command-bar-{viewWidth}-without-video.png");

			// Act
			((IMediaElement)mediaElement).MediaWidth = 1280;
			((IMediaElement)mediaElement).MediaHeight = 720;

			// Assert
			Assert.Equal(Visibility.Visible, context.Controls.PictureInPictureButton.Visibility);
			await AssertionExtensions.AssertEventually(() => context.Controls.PictureInPictureButton.ActualWidth > 0, 5000, 50, "The picture-in-picture button was never laid out.");
			await WaitForTheQueuedMeasuresOfTheCommandBarAsync(context);
			await SavePictureAsync(context.View, $"windows-command-bar-{viewWidth}-with-video.png");
			await AssertionExtensions.AssertEventually(
				() => fullScreenButton.TransformToVisual(context.Controls).TransformPoint(new Windows.Foundation.Point(fullScreenButton.ActualWidth, 0)).X <= context.Controls.ActualWidth + 1,
				5000, 50, "The full-screen button was pushed out of the command bar.");
			Assert.Equal(Visibility.Visible, fullScreenButton.Visibility);

			context.View.DisconnectMediaElement();
		}, viewWidth);
	}

	// MAUI enforces the app's minimum window size through the window's messages, which only a MauiWinUIWindow handles
	[Fact]
	public async Task PictureInPictureWindowIsSmallerThanTheMinimumSizeOfTheApp()
	{
		const int minimumWidth = 800;
		const int minimumHeight = 600;

		// Arrange
		SetupWindowsBuilder();
		await RequireMediaPlayerAsync();
		var fixture = await CreateViewAsync();

		await InvokeOnMainThreadAsync(async () =>
		{
			// A MauiWinUIWindow makes itself Essentials' active window, which DeviceDisplay reads, and closing it doesn't undo that
			var activeWindowBefore = WindowStateManager.Default.GetActiveWindow();
			var platformWindow = new Microsoft.Maui.MauiWinUIWindow { Content = fixture.View };
			try
			{
				var mauiWindow = new Window(new ContentPage())
				{
					MinimumWidth = minimumWidth,
					MinimumHeight = minimumHeight,
					Handler = new PlatformWindowHandler(platformWindow)
				};
				WinMediaFakeApplication application;
				using (new WinMediaApplicationScope())
				{
					application = new WinMediaFakeApplication(() => mauiWindow);
					application.AddWindow();
				}

				void ClickPictureInPicture()
				{
					using var scope = new WinMediaApplicationScope();
					Application.Current = application;
					WinMediaReflection.Invoke(fixture.View, "OnPictureInPictureButtonClick", null, null);
				}

				platformWindow.Activate();
				await AssertionExtensions.AssertEventually(() => fixture.View.IsLoaded, 5000, 50, "The element was never loaded in its window.");
				platformWindow.UpdateMinimumSize(mauiWindow);
				var appWindow = platformWindow.AppWindow;
				var minimumWidthInPixels = (int)(minimumWidth * fixture.View.XamlRoot.RasterizationScale);

				void AssertTheWindowCannotShrinkBelowTheMinimum()
				{
					appWindow.Resize(new Windows.Graphics.SizeInt32(400, 300));
					Assert.True(appWindow.Size.Width >= minimumWidthInPixels - 1, $"The window shrank to {appWindow.Size.Width} pixels, below the minimum of {minimumWidthInPixels}.");
				}

				AssertTheWindowCannotShrinkBelowTheMinimum();

				// Act
				ClickPictureInPicture();

				// Assert
				await AssertionExtensions.AssertEventually(() => appWindow.Presenter.Kind is AppWindowPresenterKind.CompactOverlay && appWindow.Size.Width < minimumWidthInPixels,
					5000, 50, "The picture-in-picture window stayed as large as the minimum size of the app.");

				// Act
				ClickPictureInPicture();

				// Assert
				await AssertionExtensions.AssertEventually(() => appWindow.Presenter.Kind is not AppWindowPresenterKind.CompactOverlay, 5000, 50, "The window did not leave compact overlay.");
				AssertTheWindowCannotShrinkBelowTheMinimum();

				// Act
				ClickPictureInPicture();

				// Assert
				await AssertionExtensions.AssertEventually(() => appWindow.Presenter.Kind is AppWindowPresenterKind.CompactOverlay, 5000, 50, "The window did not enter compact overlay again.");

				// Act
				fixture.View.Dispose();

				// Assert
				await AssertionExtensions.AssertEventually(() => appWindow.Presenter.Kind is not AppWindowPresenterKind.CompactOverlay, 5000, 50, "Dispose did not leave compact overlay.");
				AssertTheWindowCannotShrinkBelowTheMinimum();
			}
			finally
			{
				platformWindow.Close();
				if (activeWindowBefore is not null)
				{
					WindowStateManager.Default.OnPlatformWindowInitialized(activeWindowBefore);
				}
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PictureInPictureWindowOpensInTheBottomRightCornerOfItsDisplay(bool isShownFullScreenFirst)
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			var appWindow = context.AppWindow;
			MoveWindowAwayFromTheCorner(appWindow);
			if (isShownFullScreenFirst)
			{
				context.Click();
				await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			}

			// Act
			context.ClickPictureInPicture();

			// Assert
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			var workArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
			await AssertionExtensions.AssertEventually(
				() => Math.Abs(appWindow.Position.X + appWindow.Size.Width - (workArea.X + workArea.Width)) <= 1
					&& Math.Abs(appWindow.Position.Y + appWindow.Size.Height - (workArea.Y + workArea.Height)) <= 1,
				5000, 50, "The picture-in-picture window is not in the bottom-right corner of its display.");

			context.ClickPictureInPicture();
		});
	}

	// Picture-in-picture moves the window to the corner, which must not change where the window returns to
	[Theory]
	[InlineData(PictureInPictureRoute.FromThePageAndBack, false)]
	[InlineData(PictureInPictureRoute.FromThePageToFullScreen, false)]
	[InlineData(PictureInPictureRoute.FromFullScreenAndBack, false)]
	[InlineData(PictureInPictureRoute.FromFullScreenToThePage, false)]
	[InlineData(PictureInPictureRoute.FromThePageAndBack, true)]
	[InlineData(PictureInPictureRoute.FromFullScreenAndBack, true)]
	[InlineData(PictureInPictureRoute.FromThePageToFullScreen, true)]
	[InlineData(PictureInPictureRoute.FromFullScreenToThePage, true)]
	public async Task WindowReturnsToItsPositionAndSizeAfterPictureInPicture(PictureInPictureRoute route, bool isMaximized)
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			// Arrange
			var appWindow = context.AppWindow;
			MoveWindowAwayFromTheCorner(appWindow);
			var overlappedPresenter = Assert.IsType<OverlappedPresenter>(appWindow.Presenter);
			if (isMaximized)
			{
				overlappedPresenter.Maximize();
				await AssertionExtensions.AssertEventually(() => overlappedPresenter.State is OverlappedPresenterState.Maximized, 5000, 50, "The window was never maximized.");
			}

			var positionBefore = appWindow.Position;
			var sizeBefore = appWindow.Size;
			var isShownFullScreenFirst = route is PictureInPictureRoute.FromFullScreenAndBack or PictureInPictureRoute.FromFullScreenToThePage;
			if (isShownFullScreenFirst)
			{
				context.Click();
				await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			}

			// Act
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");

			switch (route)
			{
				case PictureInPictureRoute.FromThePageAndBack:
					context.ClickPictureInPicture();
					break;

				case PictureInPictureRoute.FromThePageToFullScreen:
					context.Click();
					await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
					await WaitForTheWindowToCoverItsDisplayAsync(appWindow);
					context.Click();
					break;

				case PictureInPictureRoute.FromFullScreenAndBack:
					context.ClickPictureInPicture();
					await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not return to full screen.");
					await WaitForTheWindowToCoverItsDisplayAsync(appWindow);
					context.Click();
					break;

				case PictureInPictureRoute.FromFullScreenToThePage:
					PostMessage(Microsoft.UI.Win32Interop.GetWindowFromWindowId(appWindow.Id), closeMessage, 0, 0);
					break;

				default:
					throw new ArgumentOutOfRangeException(nameof(route), route, null);
			}

			// Assert
			await AssertionExtensions.AssertEventually(
				() => appWindow.Presenter.Kind is AppWindowPresenterKind.Overlapped
					&& appWindow.Position.X == positionBefore.X && appWindow.Position.Y == positionBefore.Y
					&& appWindow.Size.Width == sizeBefore.Width && appWindow.Size.Height == sizeBefore.Height,
				5000, 50, $"The window did not return to {positionBefore.X},{positionBefore.Y} {sizeBefore.Width}x{sizeBefore.Height}.");
			AotSafeAssert.Equal(
				isMaximized ? OverlappedPresenterState.Maximized : OverlappedPresenterState.Restored,
				Assert.IsType<OverlappedPresenter>(appWindow.Presenter).State);
		});
	}

	static MediaElement CreateMediaElementWithVideo(bool shouldAllowPictureInPicture = true)
	{
		var mediaElement = new MediaElement { ShouldAllowPictureInPicture = shouldAllowPictureInPicture };
		((IMediaElement)mediaElement).MediaWidth = 1280;
		((IMediaElement)mediaElement).MediaHeight = 720;
		return mediaElement;
	}

	static void AssertTheElementIsInThePictureInPicturePopup(FullScreenContext context)
	{
		Assert.Empty(context.View.Children);
		Assert.False(context.Popup.IsOpen);
		Assert.True(context.PictureInPicturePopup.IsOpen);
		Assert.True(context.PictureInPicturePopup.ShouldConstrainToRootBounds);
		Assert.Same(context.Element, context.PictureInPicturePopup.Child);
	}

	static Task WaitForTheWindowToCoverItsDisplayAsync(AppWindow appWindow)
	{
		var displayBounds = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Nearest).OuterBounds;
		return AssertionExtensions.AssertEventually(
			() => appWindow.Position.X == displayBounds.X && appWindow.Position.Y == displayBounds.Y
				&& appWindow.Size.Width == displayBounds.Width && appWindow.Size.Height == displayBounds.Height,
			5000, 50, "The full-screen window does not cover its display.");
	}

	static void MoveWindowAwayFromTheCorner(AppWindow appWindow)
	{
		var workArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
		appWindow.MoveAndResize(new Windows.Graphics.RectInt32(workArea.X + 40, workArea.Y + 40, 640, 480));
	}

	// Not CommandBar.PrimaryCommands: no C# code names the type of RepeatButton, so in a trimmed app it is only an ICommandBarElement there, not a UIElement
	static bool IsButtonShown(FullScreenContext context, string name) =>
		GetTemplateChild(context.Controls, name) is UIElement button
			? button.Visibility is Visibility.Visible
			: throw new InvalidOperationException($"The template has no button named {name}.");

	static async Task ShowNarrowCommandBarAsync(FullScreenContext context, MediaElement mediaElement)
	{
		await context.ShowTheFullWindowButtonAsync();
		context.View.ConnectMediaElement(mediaElement);
		await AssertionExtensions.AssertEventually(() => !IsButtonShown(context, "RepeatButton"), 5000, 50, "The command bar never dropped a button at 320.");
	}

	// WinUI shows collapsed buttons again highest DropoutOrder first, so once RepeatButton (1) is back, every button with a higher order had its turn
	static Task WaitForTheCommandBarToGrowAsync(FullScreenContext context) =>
		AssertionExtensions.AssertEventually(() => IsButtonShown(context, "RepeatButton"), 5000, 50, "The command bar never used the wider room.");

	// WinUI queues its measures of the bar, so a second pass covers one that was queued during the first
	static async Task WaitForTheQueuedMeasuresOfTheCommandBarAsync(FullScreenContext context)
	{
		for (var measure = 0; measure < 2; measure++)
		{
			TaskCompletionSource queueDrainedSource = new();
			Assert.True(context.View.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => queueDrainedSource.SetResult()));
			await queueDrainedSource.Task.WaitAsync(TimeSpan.FromSeconds(5));
		}
	}

	// CI uploads the folder of the results file. The visual runner has no results file, so it saves no pictures.
	static async Task SavePictureAsync(FrameworkElement element, string fileName)
	{
		var folder = Path.GetDirectoryName(HeadlessTestRunner.TestResultsFile);
		if (string.IsNullOrEmpty(folder))
		{
			return;
		}

		var renderedElement = new RenderTargetBitmap();
		await renderedElement.RenderAsync(element);
		var pixels = await renderedElement.GetPixelsAsync();
		using var picture = CanvasBitmap.CreateFromBytes(CanvasDevice.GetSharedDevice(), pixels, renderedElement.PixelWidth, renderedElement.PixelHeight, DirectXPixelFormat.B8G8R8A8UIntNormalized);
		await picture.SaveAsync(Path.Combine(folder, fileName), CanvasBitmapFileFormat.Png);
	}

	[UnsafeAccessor(UnsafeAccessorKind.Method)]
	static extern DependencyObject? GetTemplateChild(Microsoft.UI.Xaml.Controls.Control control, string childName);

	[DllImport("user32.dll", EntryPoint = "PostMessageW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool PostMessage(nint windowHandle, uint message, nint wParam, nint lParam);

	Task WaitForTheElementToFitTheWindowAsync(FullScreenContext context) =>
		AssertionExtensions.AssertEventually(() =>
			Math.Abs(context.Element.Width - context.Element.XamlRoot.Size.Width) < 1 && Math.Abs(context.Element.Height - context.Element.XamlRoot.Size.Height) < 1,
			5000, 50, "The element was never sized to the picture-in-picture window.");
}