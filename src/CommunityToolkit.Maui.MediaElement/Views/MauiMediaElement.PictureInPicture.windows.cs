using System.ComponentModel;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace CommunityToolkit.Maui.Core.Views;

public partial class MauiMediaElement
{
	/// <summary>
	/// Gives the view the media element whose picture-in-picture setting and video size decide whether the PiP button shows.
	/// </summary>
	internal void ConnectMediaElement(MediaElement element)
	{
		DisconnectMediaElement();

		mediaElement = element;
		element.PropertyChanged += OnMediaElementPropertyChanged;
		RefreshPictureInPictureButton();
	}

	internal void DisconnectMediaElement()
	{
		if (mediaElement is not null)
		{
			mediaElement.PropertyChanged -= OnMediaElementPropertyChanged;
			mediaElement = null;
		}

		RefreshPictureInPictureButton();
	}

	// Compact overlay keeps the window's top-left corner, which is the corner of the screen when picture-in-picture starts from full screen
	static void MoveWindowToBottomRightCornerOfDisplay(AppWindow appWindow)
	{
		var workArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Nearest).WorkArea;

		appWindow.Move(new Windows.Graphics.PointInt32(
			workArea.X + workArea.Width - appWindow.Size.Width,
			workArea.Y + workArea.Height - appWindow.Size.Height));
	}

	void OnLoaded(object sender, RoutedEventArgs e) => RefreshPictureInPictureButton();

	void OnMediaElementPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is not (nameof(MediaElement.ShouldAllowPictureInPicture) or nameof(MediaElement.MediaWidth) or nameof(MediaElement.MediaHeight)))
		{
			return;
		}

		// None once the app closed its last window, which the player and its events outlive for a moment: the button is gone too
		if (DispatcherQueue is not Microsoft.UI.Dispatching.DispatcherQueue dispatcherQueue)
		{
			return;
		}

		// MediaManager changes the video size on the UI thread, but other code can change a property on another thread, and the button is a XAML object
		if (dispatcherQueue.HasThreadAccess)
		{
			RefreshPictureInPictureButton();
		}
		else
		{
			dispatcherQueue.TryEnqueue(RefreshPictureInPictureButton);
		}
	}

	// The button stays while picture-in-picture shows, whatever the setting says, so that the user can always leave it
	void RefreshPictureInPictureButton()
	{
		if (customTransportControls is null || isDisposed)
		{
			return;
		}

		var isButtonVisible = screenState is MediaElementScreenState.PictureInPicture
			|| (mediaElement is MediaElement element
				&& element.ShouldAllowPictureInPicture
				&& element.MediaWidth > 0
				&& element.MediaHeight > 0
				&& GetAppWindowOfThisElement() is not null);

		customTransportControls.UpdatePictureInPictureButtonVisibility(isButtonVisible);
	}

	void OnPictureInPictureButtonClick(object sender, RoutedEventArgs e)
	{
		if (GetAppWindowOfThisElement() is not AppWindow appWindow)
		{
			return;
		}

		if (screenState is MediaElementScreenState.PictureInPicture)
		{
			LeavePictureInPicture(appWindow, screenStateBeforePictureInPicture);
		}
		else
		{
			EnterPictureInPicture(appWindow);
		}
	}

	// Windows' picture-in-picture is the compact overlay presenter: the app's whole window shrinks to a small always-on-top window, and the
	// element covers it in a popup constrained to the window, so that the title bar and the caption buttons keep working
	void EnterPictureInPicture(AppWindow appWindow)
	{
		screenStateBeforePictureInPicture = screenState;

		if (fullScreenGrid.Children.Contains(mediaPlayerElement))
		{
			// The navigation bar stays hidden and the presenter of before full screen stays saved: the PiP button returns to full screen
			popup.IsOpen = false;
			popup.Child = null;
			fullScreenGrid.Children.Clear();
			customTransportControls?.UpdateFullScreenButtonIcon(isElementShownFullScreen: false);
		}
		else
		{
			Children.Clear();
		}

		if (appWindow.Presenter.Kind is AppWindowPresenterKind.CompactOverlay)
		{
			windowPresenterBeforePictureInPicture = null;
		}
		else
		{
			windowPresenterBeforePictureInPicture = appWindow.Presenter;
			LiftMinimumSizeOfWindow(appWindow);
			var compactOverlayPresenter = CompactOverlayPresenter.Create();
			compactOverlayPresenter.InitialSize = CompactOverlaySize.Medium;
			appWindow.SetPresenter(compactOverlayPresenter);
			MoveWindowToBottomRightCornerOfDisplay(appWindow);
		}

		pictureInPicturePopup.XamlRoot = XamlRoot;
		pictureInPicturePopup.HorizontalOffset = 0;
		pictureInPicturePopup.VerticalOffset = 0;
		pictureInPicturePopup.Child = mediaPlayerElement;
		pictureInPicturePopup.IsOpen = true;

		// Sized from the window, not from the display as in full screen: a popup the size of the display would cover the whole screen.
		// XamlRoot.Changed follows the app resizing the small window (the user can't), and a move to a display with another scale.
		pictureInPictureXamlRoot = XamlRoot;
		if (pictureInPictureXamlRoot is not null)
		{
			pictureInPictureXamlRoot.Changed += OnPictureInPictureXamlRootChanged;
			SizeElementToPictureInPictureWindow(pictureInPictureXamlRoot);
		}

		// The window's close button pauses and leaves picture-in-picture instead of closing the window. A cancelled close never reaches MAUI,
		// which only listens to the XAML window's Closed event (issue #3556).
		pictureInPictureAppWindow = appWindow;
		appWindow.Closing += OnAppWindowClosingDuringPictureInPicture;

		customTransportControls?.UpdatePictureInPictureButtonIcon(isElementShownInPictureInPicture: true);
		ReportScreenState(MediaElementScreenState.PictureInPicture);
	}

	// The one way out of picture-in-picture with a window: the PiP button, the full-screen button, the window's close button and Dispose
	void LeavePictureInPicture(AppWindow appWindow, MediaElementScreenState destination)
	{
		MoveElementOutOfPictureInPicture();

		// To the page from a picture-in-picture that started full screen, the window gets the presenter of before full screen back at once
		var presenterToRestore = destination is MediaElementScreenState.Default
			&& screenStateBeforePictureInPicture is MediaElementScreenState.FullScreen
			&& windowPresenterBeforeFullScreen is AppWindowPresenter presenterBeforeFullScreen
				? presenterBeforeFullScreen
				: windowPresenterBeforePictureInPicture;

		// Only if the window is still in compact overlay: the app can have given it another presenter meanwhile, and that one stays.
		// A window that has closed has no presenter: Dispose can run after the window closed during picture-in-picture.
		if (windowPresenterBeforePictureInPicture is not null
			&& presenterToRestore is not null
			&& appWindow.Presenter is AppWindowPresenter currentPresenter
			&& currentPresenter.Kind is AppWindowPresenterKind.CompactOverlay)
		{
			appWindow.SetPresenter(presenterToRestore);
		}

		windowPresenterBeforePictureInPicture = null;
		RestoreMinimumSizeOfWindow();

		switch (destination, screenStateBeforePictureInPicture)
		{
			case (MediaElementScreenState.FullScreen, MediaElementScreenState.FullScreen):
				ShowElementInFullScreenPopup();
				break;

			case (MediaElementScreenState.FullScreen, _):
				Children.Add(mediaPlayerElement);
				EnterFullScreen(appWindow, GetCurrentPageOfWindow(appWindow));
				break;

			default:
				windowPresenterBeforeFullScreen = null;
				MoveElementOutOfFullScreen();
				break;
		}
	}

	// MAUI enforces the app's Window.MinimumWidth and MinimumHeight whatever the presenter is, so the small window would stay that large. Only the
	// limit of the platform window is lifted: the app's own properties, and their bindings, keep their values.
	void LiftMinimumSizeOfWindow(AppWindow appWindow)
	{
		if (GetMauiWindow(appWindow) is Microsoft.Maui.Controls.Window window
			&& (window.MinimumWidth > 0 || window.MinimumHeight > 0)
			&& window.Handler?.PlatformView is Microsoft.UI.Xaml.Window platformWindow)
		{
			platformWindow.UpdateMinimumSize(new Microsoft.Maui.Controls.Window());
			windowWithLiftedMinimumSize = window;
		}
	}

	// Only after the window has its presenter back: UpdateMinimumSize also enlarges a window that is smaller than the minimum
	void RestoreMinimumSizeOfWindow()
	{
		if (windowWithLiftedMinimumSize?.Handler?.PlatformView is Microsoft.UI.Xaml.Window platformWindow)
		{
			platformWindow.UpdateMinimumSize(windowWithLiftedMinimumSize);
		}

		windowWithLiftedMinimumSize = null;
	}

	void MoveElementOutOfPictureInPicture()
	{
		if (pictureInPictureXamlRoot is not null)
		{
			pictureInPictureXamlRoot.Changed -= OnPictureInPictureXamlRootChanged;
			pictureInPictureXamlRoot = null;
		}

		if (pictureInPictureAppWindow is not null)
		{
			pictureInPictureAppWindow.Closing -= OnAppWindowClosingDuringPictureInPicture;
			pictureInPictureAppWindow = null;
		}

		pictureInPicturePopup.IsOpen = false;
		pictureInPicturePopup.Child = null;

		customTransportControls?.UpdatePictureInPictureButtonIcon(isElementShownInPictureInPicture: false);
	}

	void OnPictureInPictureXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args) => SizeElementToPictureInPictureWindow(sender);

	void SizeElementToPictureInPictureWindow(XamlRoot xamlRoot)
	{
		mediaPlayerElement.Width = xamlRoot.Size.Width;
		mediaPlayerElement.Height = xamlRoot.Size.Height;
	}

	void OnAppWindowClosingDuringPictureInPicture(AppWindow sender, AppWindowClosingEventArgs args)
	{
		args.Cancel = true;
		LeavePictureInPicture(sender, MediaElementScreenState.Default);
		mediaPlayerElement.MediaPlayer?.Pause();
		fullScreenEventManager.HandleEvent(this, EventArgs.Empty, nameof(PictureInPictureClosed));
	}
}