using System.Runtime.InteropServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Primitives;
using CommunityToolkit.Maui.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Visibility = Microsoft.UI.Xaml.Visibility;
using WinGrid = Microsoft.UI.Xaml.Controls.Grid;

namespace CommunityToolkit.Maui.DeviceTests;

// Windows' picture-in-picture is the window's compact overlay presenter, with the element in a popup of its own (issue #3556)
public partial class MauiMediaElementWindowsTests
{
	const uint closeMessage = 0x0010;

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
		Assert.Contains(context.Element, Assert.IsType<WinGrid>(context.PictureInPicturePopup.Child).Children);
	}

	Task WaitForTheElementToFitTheWindowAsync(FullScreenContext context) =>
		AssertionExtensions.AssertEventually(() =>
			Math.Abs(context.Element.Width - context.Element.XamlRoot.Size.Width) < 1 && Math.Abs(context.Element.Height - context.Element.XamlRoot.Size.Height) < 1,
			5000, 50, "The element was never sized to the picture-in-picture window.");

	[Fact]
	public async Task PictureInPictureClickShowsTheElementInACompactOverlayWindowAndASecondClickRestoresIt()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			var windowedKind = context.AppWindow.Presenter.Kind;
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			context.ClickPictureInPicture();

			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			var entered = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, entered.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, entered.NewState);
			AssertTheElementIsInThePictureInPicturePopup(context);
			Assert.Equal(CompactOverlaySize.Medium, Assert.IsType<CompactOverlayPresenter>(context.AppWindow.Presenter).InitialSize);
			await WaitForTheElementToFitTheWindowAsync(context);

			context.ClickPictureInPicture();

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

	// The small window can be resized: the element follows it through XamlRoot.Changed
	[Fact]
	public async Task PictureInPictureElementFollowsTheSizeOfTheWindow()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			await WaitForTheElementToFitTheWindowAsync(context);
			var widthBefore = context.Element.Width;

			context.AppWindow.Resize(new Windows.Graphics.SizeInt32(context.AppWindow.Size.Width + 120, context.AppWindow.Size.Height + 60));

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
			var windowedKind = context.AppWindow.Presenter.Kind;
			Shell.SetNavBarIsVisible(context.Page, true);
			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			context.ClickPictureInPicture();

			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			var entered = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.FullScreen, entered.PreviousState);
			Assert.Equal(MediaElementScreenState.PictureInPicture, entered.NewState);
			AssertTheElementIsInThePictureInPicturePopup(context);
			Assert.False(Shell.GetNavBarIsVisible(context.Page));

			context.ClickPictureInPicture();

			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not return to full screen.");
			Assert.Equal(2, changes.Count);
			Assert.Equal(MediaElementScreenState.FullScreen, changes[1].NewState);
			await context.WaitForTheElementInThePopupAsync("The element did not return to the full-screen popup.");
			Assert.False(context.PictureInPicturePopup.IsOpen);
			var display = DeviceDisplay.Current.MainDisplayInfo;
			Assert.Equal(display.Width / display.Density, context.Element.Width, 1);

			context.Click();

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
			var windowedKind = context.AppWindow.Presenter.Kind;
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			context.Click();

			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			var moved = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.PictureInPicture, moved.PreviousState);
			Assert.Equal(MediaElementScreenState.FullScreen, moved.NewState);
			Assert.False(context.PictureInPicturePopup.IsOpen);
			await context.WaitForTheElementInThePopupAsync("The element did not move into the full-screen popup.");

			// Full screen remembers the windowed presenter, not the compact overlay one
			context.Click();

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
			var windowedKind = context.AppWindow.Presenter.Kind;
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			context.View.Dispose();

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
			var windowedKind = context.AppWindow.Presenter.Kind;
			var mediaPlayer = context.Element.MediaPlayer;
			mediaPlayer.IsMuted = true;
			mediaPlayer.Source = Windows.Media.Core.MediaSource.CreateFromUri(WinMediaAssets.VideoUri);
			mediaPlayer.Play();
			await AssertionExtensions.AssertEventually(() => mediaPlayer.PlaybackSession.PlaybackState is Windows.Media.Playback.MediaPlaybackState.Playing,
				decodeTimeoutMilliseconds, 50, "The video never started playing.");
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			PostMessage(Microsoft.UI.Win32Interop.GetWindowFromWindowId(context.AppWindow.Id), closeMessage, 0, 0);

			await context.WaitForPresenterAsync(kind => kind == windowedKind, "The close button did not leave picture-in-picture.");
			Assert.True(context.AppWindow.IsVisible);
			var left = Assert.Single(changes);
			Assert.Equal(MediaElementScreenState.Default, left.NewState);
			Assert.Same(context.Element, Assert.Single(context.View.Children));
			Assert.Equal(Windows.Media.Playback.MediaPlaybackState.Paused, mediaPlayer.PlaybackSession.PlaybackState);
		});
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
			var windowedKind = context.AppWindow.Presenter.Kind;
			Shell.SetNavBarIsVisible(context.Page, true);
			context.Click();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.FullScreen, "The window did not enter full screen.");
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			if (isLeftByTheCloseButton)
			{
				PostMessage(Microsoft.UI.Win32Interop.GetWindowFromWindowId(context.AppWindow.Id), closeMessage, 0, 0);
			}
			else
			{
				context.View.Dispose();
			}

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
			List<FullScreenStateChangedEventArgs> changes = [];
			context.View.FullScreenStateChanged += (_, e) => changes.Add(e);

			context.AppWindow.SetPresenter(AppWindowPresenterKind.CompactOverlay);
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The app could not apply compact overlay.");
			Assert.Empty(changes);

			context.ClickPictureInPicture();
			context.ClickPictureInPicture();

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
			await context.ShowTheFullWindowButtonAsync();
			var mediaElement = CreateMediaElementWithVideo(shouldAllowPictureInPicture);
			((IMediaElement)mediaElement).MediaWidth = mediaWidth;

			context.View.ConnectMediaElement(mediaElement);

			await AssertionExtensions.AssertEventually(() => context.Controls.PictureInPictureButton.Name == "PictureInPictureButton", 5000, 50, "The PictureInPictureButton of the template was never found.");
			Assert.Equal(isButtonVisible ? Visibility.Visible : Visibility.Collapsed, context.Controls.PictureInPictureButton.Visibility);

			context.View.DisconnectMediaElement();
			Assert.Equal(Visibility.Collapsed, context.Controls.PictureInPictureButton.Visibility);
		});
	}

	// MediaManager sets the video size from MediaPlaybackSession.NaturalVideoSizeChanged, which arrives on a worker thread
	[Fact]
	public async Task VideoSizeSetFromAWorkerThreadShowsTheButtonOnTheUIThread()
	{
		await RunFullScreenScenarioAsync(async context =>
		{
			await context.ShowTheFullWindowButtonAsync();
			var mediaElement = new MediaElement();
			context.View.ConnectMediaElement(mediaElement);
			await AssertionExtensions.AssertEventually(() => context.Controls.PictureInPictureButton.Name == "PictureInPictureButton", 5000, 50, "The PictureInPictureButton of the template was never found.");
			Assert.Equal(Visibility.Collapsed, context.Controls.PictureInPictureButton.Visibility);

			await Task.Run(() =>
			{
				((IMediaElement)mediaElement).MediaWidth = 1280;
				((IMediaElement)mediaElement).MediaHeight = 720;
			});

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
			await context.ShowTheFullWindowButtonAsync();
			var mediaElement = CreateMediaElementWithVideo();
			context.View.ConnectMediaElement(mediaElement);
			context.ClickPictureInPicture();
			await context.WaitForPresenterAsync(kind => kind is AppWindowPresenterKind.CompactOverlay, "The window did not enter compact overlay.");

			mediaElement.ShouldAllowPictureInPicture = false;

			Assert.Equal(Visibility.Visible, context.Controls.PictureInPictureButton.Visibility);

			context.ClickPictureInPicture();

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
			await context.ShowTheFullWindowButtonAsync();
			context.View.ConnectMediaElement(CreateMediaElementWithVideo());
			await AssertionExtensions.AssertEventually(() => context.Controls.PictureInPictureButton.Name == "PictureInPictureButton", 5000, 50, "The PictureInPictureButton of the template was never found.");

			Assert.Equal(CustomTransportControls.LoadEnterPictureInPictureText(), WinMediaAutomation.GetName(context.Controls.PictureInPictureButton));
			Assert.Equal(CustomTransportControls.LoadEnterPictureInPictureText(), WinMediaAutomation.GetToolTipText(context.Controls.PictureInPictureButton));
			Assert.NotEqual(CustomTransportControls.LoadEnterPictureInPictureText(), CustomTransportControls.LoadExitPictureInPictureText());

			context.ClickPictureInPicture();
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
		await InvokeOnMainThreadAsync(view.Dispose);

		Assert.Equal(2, changes.Count);
		Assert.Equal(MediaElementScreenState.PictureInPicture, changes[1].PreviousState);
		Assert.Equal(MediaElementScreenState.Default, changes[1].NewState);
	}

	[DllImport("user32.dll", EntryPoint = "PostMessageW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool PostMessage(nint windowHandle, uint message, nint wParam, nint lParam);
}
