using System.Reflection;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Primitives;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Markup;
using Application = Microsoft.Maui.Controls.Application;
using Grid = Microsoft.UI.Xaml.Controls.Grid;
using Page = Microsoft.Maui.Controls.Page;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The user-interface element that represents the <see cref="MediaElement"/> on Windows.
/// </summary>
public partial class MauiMediaElement : Grid, IDisposable
{
	readonly WeakEventManager fullScreenEventManager = new();
	readonly Popup popup = new();
	readonly Grid fullScreenGrid = new();

	// Picture-in-picture needs a popup of its own: the full-screen popup isn't constrained to the window, and in a compact overlay window it
	// becomes a separate always-on-top window over the title bar, which then can't be dragged and whose close button can't be clicked. WinUI
	// refuses to change ShouldConstrainToRootBounds on a popup that was ever opened, so the full-screen popup can't be reused (issue #3556).
	readonly Popup pictureInPicturePopup = new() { ShouldConstrainToRootBounds = true };
	readonly MediaPlayerElement mediaPlayerElement;
	readonly CustomTransportControls? customTransportControls;
	bool doesNavigationBarExistBeforeFullScreen;
	bool didPageSetNavigationBarVisibility;
	Page? pageWithHiddenNavigationBar;
	bool isDisposed;
	MediaElement? mediaElement;
	MediaElementScreenState screenState = MediaElementScreenState.Default;

	MediaElementScreenState screenStateBeforePictureInPicture = MediaElementScreenState.Default;

	// Null unless the PiP button replaced the window's presenter: a window that the app put in compact overlay itself stays in it. As for full
	// screen, the presenter itself is kept, so that the window returns to its size and position.
	AppWindowPresenter? windowPresenterBeforePictureInPicture;

	// Null unless the app gave its window a minimum size, which picture-in-picture lifts
	Microsoft.Maui.Controls.Window? windowWithLiftedMinimumSize;

	// Set while picture-in-picture shows: the window whose close button and size the element follows
	AppWindow? pictureInPictureAppWindow;
	XamlRoot? pictureInPictureXamlRoot;

	// Null unless the button itself made the window full screen: a window that the app made full screen (a kiosk app, its own full-screen key)
	// stays full screen when the element leaves it. The presenter itself is kept, not its kind: SetPresenter(kind) applies the window's default
	// presenter or a new one, which would drop the settings of a presenter the app applied (no resizing, a minimum size, a compact overlay size).
	AppWindowPresenter? windowPresenterBeforeFullScreen;

	/// <summary>
	/// Initializes a new instance of the <see cref="MauiMediaElement"/> class.
	/// </summary>
	/// <param name="mediaPlayerElement"></param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="mediaPlayerElement"/> is <see langword="null"/>.</exception>
	public MauiMediaElement(MediaPlayerElement mediaPlayerElement)
	{
		ArgumentNullException.ThrowIfNull(mediaPlayerElement);

		LoadResourceDictionary();
		this.mediaPlayerElement = mediaPlayerElement;
		customTransportControls = SetTransportControls();
		Children.Add(this.mediaPlayerElement);

		// The PiP button needs the element's window, which is known once the element is loaded
		Loaded += OnLoaded;
	}

	/// <summary>
	/// Finalizer
	/// </summary>
	~MauiMediaElement() => Dispose(false);

	/// <summary>
	/// Occurs when the element moved into its full-screen or picture-in-picture popup, or back out of it.
	/// </summary>
	internal event EventHandler<FullScreenStateChangedEventArgs> FullScreenStateChanged
	{
		add => fullScreenEventManager.AddEventHandler(value);
		remove => fullScreenEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Occurs when the user closed the picture-in-picture window, which pauses the video.
	/// </summary>
	internal event EventHandler PictureInPictureClosed
	{
		add => fullScreenEventManager.AddEventHandler(value);
		remove => fullScreenEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Gets the presented page.
	/// </summary>
	protected static Page CurrentPage =>
		PageExtensions.GetCurrentPage(Application.Current?.Windows.FirstOrDefault()?.Page ?? throw new InvalidOperationException($"{nameof(Page)} cannot be null."));

	/// <summary>
	/// Releases the managed and unmanaged resources used by the <see cref="MauiMediaElement"/>.
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Releases the managed and unmanaged resources used by the <see cref="MauiMediaElement"/>.
	/// </summary>
	protected virtual void Dispose(bool disposing)
	{
		if (isDisposed)
		{
			return;
		}

		if (disposing)
		{
			// The button is a XAML object: only Dispose(true) may touch it, Dispose(false) runs on the finalizer thread
			if (customTransportControls?.FullScreenButton is not null)
			{
				customTransportControls.FullScreenButton.Click -= OnFullScreenButtonClick;
			}

			if (customTransportControls?.PictureInPictureButton is not null)
			{
				customTransportControls.PictureInPictureButton.Click -= OnPictureInPictureButtonClick;
			}

			Loaded -= OnLoaded;
			DisconnectMediaElement();

			// Disposed while the element is shown full screen or in picture-in-picture (the page was popped and the handler disconnected): its
			// buttons stop working, so nothing else would give the window its presenter back, close the popup over the disposed player or bring
			// the navigation bar back.
			ReturnToPage();

			var mediaPlayer = mediaPlayerElement.MediaPlayer;
			mediaPlayer.Pause();

			// Assigning Source starts an engine load whose async error work item races MediaPlayer.Dispose, an access violation in MFMediaEngine
			var attachedSource = mediaPlayer.Source;
			if (attachedSource is not null)
			{
				mediaPlayer.Source = null;
			}

			mediaPlayerElement.SetMediaPlayer(null);

			// https://learn.microsoft.com/en-us/windows/uwp/audio-video-camera/play-audio-and-video-with-mediaplayer Shows how to dispose the MediaSource
			(attachedSource as Windows.Media.Core.MediaSource)?.Dispose();
			mediaPlayer.Dispose();
		}

		isDisposed = true;
	}

	// The window that hosts the element, not the foreground one: another window of the app (or of another app) is in front when the button is
	// pressed from the keyboard or by assistive technology. The XamlRoot stays set once the element has been in a window, also after it left it.
	AppWindow? GetAppWindowOfThisElement() =>
		XamlRoot?.ContentIslandEnvironment is Microsoft.UI.Content.ContentIslandEnvironment environment && environment.AppWindowId.Value is not 0
			? AppWindow.GetFromWindowId(environment.AppWindowId)
			: null;

	static Microsoft.Maui.Controls.Window? GetMauiWindow(AppWindow appWindow) =>
		Application.Current?.Windows.FirstOrDefault(window => window.Handler?.PlatformView is Microsoft.UI.Xaml.Window platformWindow && platformWindow.AppWindow.Id == appWindow.Id);

	static Page GetCurrentPageOfWindow(AppWindow appWindow) =>
		GetMauiWindow(appWindow)?.Page is Page page
			? PageExtensions.GetCurrentPage(page)
			: CurrentPage;

	void LoadResourceDictionary()
	{
		var assembly = Assembly.GetExecutingAssembly();
		using Stream? stream = assembly.GetManifestResourceStream("ResourceDictionary.windows.xaml");
		if (stream is null)
		{
			return;
		}
		using StreamReader reader = new(stream);
		var xaml = reader.ReadToEnd();
		var resourceDictionary = (Microsoft.UI.Xaml.ResourceDictionary)XamlReader.Load(xaml);
		if (resourceDictionary is null)
		{
			return;
		}
		this.Resources.MergedDictionaries.Add(resourceDictionary);
	}
	void ApplyCustomStyle()
	{
		if (this.Resources.TryGetValue("customTransportcontrols", out object styleObj) &&
			styleObj is Microsoft.UI.Xaml.Style customStyle && mediaPlayerElement is not null && mediaPlayerElement.TransportControls is not null)
		{
			mediaPlayerElement.TransportControls.Style = customStyle;
		}
	}

	CustomTransportControls SetTransportControls()
	{
		mediaPlayerElement.TransportControls.IsEnabled = false;
		var temp = new CustomTransportControls()
		{
			IsZoomButtonVisible = true,
			IsZoomEnabled = true,
			IsVolumeButtonVisible = true,
			IsVolumeEnabled = true,
			IsSeekBarVisible = true,
			IsSeekEnabled = true,
			IsEnabled = true,
			IsRepeatButtonVisible = true,
			IsRepeatEnabled = true,
			IsNextTrackButtonVisible = true,
			IsPreviousTrackButtonVisible = true,
			IsFastForwardButtonVisible = true,
			IsFastForwardEnabled = true,
			IsFastRewindButtonVisible = true,
			IsFastRewindEnabled = true,
			IsPlaybackRateButtonVisible = true,
			IsPlaybackRateEnabled = true,
			IsCompact = false,
		};
		temp.OnTemplateLoaded += (s, e) =>
		{
			if (temp.FullScreenButton is null)
			{
				return;
			}
			temp.FullScreenButton.Click += OnFullScreenButtonClick;
			temp.PictureInPictureButton.Click += OnPictureInPictureButtonClick;
			RefreshPictureInPictureButton();
		};
		mediaPlayerElement.TransportControls = temp;
		ApplyCustomStyle();
		return temp;
	}

	/// <summary>
	/// Shows the video on its page again when it's full screen or in picture-in-picture.
	/// </summary>
	internal void ReturnToPage()
	{
		if (screenState is MediaElementScreenState.PictureInPicture)
		{
			if ((pictureInPictureAppWindow ?? GetAppWindowOfThisElement()) is AppWindow pictureInPictureWindow)
			{
				LeavePictureInPicture(pictureInPictureWindow, MediaElementScreenState.Default);
			}
			else
			{
				MoveElementOutOfPictureInPicture();
				MoveElementOutOfFullScreen();
			}
		}

		// The element's XamlRoot stays set after it left the tree (its page is covered or popped), so its window is still known here
		if (fullScreenGrid.Children.Contains(mediaPlayerElement))
		{
			if (GetAppWindowOfThisElement() is AppWindow appWindow)
			{
				LeaveFullScreen(appWindow);
			}
			else
			{
				MoveElementOutOfFullScreen();
			}
		}
	}

	void OnFullScreenButtonClick(object sender, RoutedEventArgs e)
	{
		// A button that can be pressed is in a window, so its element has one: without a window there is nothing to put in full screen
		if (GetAppWindowOfThisElement() is not AppWindow appWindow)
		{
			return;
		}

		// From picture-in-picture, the full-screen button goes straight to full screen, as one move
		if (screenState is MediaElementScreenState.PictureInPicture)
		{
			LeavePictureInPicture(appWindow, MediaElementScreenState.FullScreen);
			return;
		}

		// The app can also put its window in or out of full screen (a kiosk app, its own full-screen key), so the presenter of the window does not
		// tell where the element is: the click does what the icon offers for the element.
		if (fullScreenGrid.Children.Contains(mediaPlayerElement))
		{
			LeaveFullScreen(appWindow);
		}
		else
		{
			EnterFullScreen(appWindow, GetCurrentPageOfWindow(appWindow));
		}
	}

	void EnterFullScreen(AppWindow appWindow, Page currentPage)
	{
		if (appWindow.Presenter.Kind is AppWindowPresenterKind.FullScreen)
		{
			windowPresenterBeforeFullScreen = null;
		}
		else
		{
			windowPresenterBeforeFullScreen = appWindow.Presenter;
			appWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
		}

		// The page is kept, so the navigation bar comes back on the page it was hidden on, also when another page is current by then.
		// Shell.GetNavBarIsVisible reads only the page's own value, while Shell also uses one set on a parent (its ShellContent, ShellSection,
		// ShellItem or the Shell), so whether the page set one is kept too: a page that had none gets none back, and its parents decide again.
		didPageSetNavigationBarVisibility = currentPage.IsSet(Shell.NavBarIsVisibleProperty);
		doesNavigationBarExistBeforeFullScreen = Shell.GetNavBarIsVisible(currentPage);
		Shell.SetNavBarIsVisible(currentPage, false);
		pageWithHiddenNavigationBar = currentPage;

		ShowElementInFullScreenPopup();
	}

	void ShowElementInFullScreenPopup()
	{
		var displayInfo = DeviceDisplay.Current.MainDisplayInfo;
		mediaPlayerElement.Width = displayInfo.Width / displayInfo.Density;
		mediaPlayerElement.Height = displayInfo.Height / displayInfo.Density;

		Children.Clear();
		fullScreenGrid.Children.Add(mediaPlayerElement);

		popup.XamlRoot = mediaPlayerElement.XamlRoot;
		popup.HorizontalOffset = 0;
		popup.VerticalOffset = 0;
		popup.ShouldConstrainToRootBounds = false;
		popup.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
		popup.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center;
		popup.Child = fullScreenGrid;

		if (!popup.IsOpen)
		{
			popup.IsOpen = true;
		}

		customTransportControls?.UpdateFullScreenButtonIcon(isElementShownFullScreen: true);
		ReportScreenState(MediaElementScreenState.FullScreen);
	}

	// The one way the element leaves full screen, for the button and for Dispose. The presenter comes back only if the button replaced it and the
	// window is still full screen: the app can have given it another presenter (a compact overlay, a kiosk's own) meanwhile, and that one stays.
	void LeaveFullScreen(AppWindow appWindow)
	{
		if (windowPresenterBeforeFullScreen is AppWindowPresenter presenterToRestore && appWindow.Presenter.Kind is AppWindowPresenterKind.FullScreen)
		{
			appWindow.SetPresenter(presenterToRestore);
		}

		windowPresenterBeforeFullScreen = null;

		MoveElementOutOfFullScreen();
	}

	void MoveElementOutOfFullScreen()
	{
		if (pageWithHiddenNavigationBar is Page page)
		{
			if (didPageSetNavigationBarVisibility)
			{
				Shell.SetNavBarIsVisible(page, doesNavigationBarExistBeforeFullScreen);
			}
			else
			{
				page.ClearValue(Shell.NavBarIsVisibleProperty);
			}

			pageWithHiddenNavigationBar = null;
		}

		popup.IsOpen = false;
		popup.Child = null;
		fullScreenGrid.Children.Clear();
		Children.Add(mediaPlayerElement);

		var parent = mediaPlayerElement.Parent as FrameworkElement;
		mediaPlayerElement.Width = parent?.Width ?? mediaPlayerElement.Width;
		mediaPlayerElement.Height = parent?.Height ?? mediaPlayerElement.Height;

		customTransportControls?.UpdateFullScreenButtonIcon(isElementShownFullScreen: false);
		ReportScreenState(MediaElementScreenState.Default);
	}

	void ReportScreenState(MediaElementScreenState newState)
	{
		if (newState == screenState)
		{
			return;
		}

		var previousState = screenState;
		screenState = newState;
		RefreshPictureInPictureButton();
		fullScreenEventManager.HandleEvent(this, new FullScreenStateChangedEventArgs(previousState, newState), nameof(FullScreenStateChanged));
	}
}