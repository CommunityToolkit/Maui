using System.Reflection;
using System.Runtime.InteropServices;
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
	readonly Popup popup = new();
	readonly Grid fullScreenGrid = new();
	readonly MediaPlayerElement mediaPlayerElement;
	readonly CustomTransportControls? customTransportControls;
	bool doesNavigationBarExistBeforeFullScreen;
	Page? pageWithHiddenNavigationBar;
	bool isDisposed;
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
	}

	/// <summary>
	/// Finalizer
	/// </summary>
	~MauiMediaElement() => Dispose(false);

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

	[LibraryImport("user32.dll")]
	internal static partial IntPtr GetForegroundWindow();

	/// <summary>
	/// Safely gets the foreground window handle, returning null if no foreground window exists.
	/// </summary>
	internal static IntPtr? TryGetForegroundWindow()
	{
		var hwnd = GetForegroundWindow();
		return hwnd == IntPtr.Zero ? null : hwnd;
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

			// Disposed while the element is shown full screen (the page was popped and the handler disconnected): its button stops working, so
			// nothing else would take the window out of full screen, close the popup over the disposed player or bring the navigation bar back.
			// The element's XamlRoot stays set after it left the tree, so its window is still known here.
			if (fullScreenGrid.Children.Contains(mediaPlayerElement))
			{
				if (GetAppWindowOfThisElement() is AppWindow appWindow && appWindow.Presenter.Kind is AppWindowPresenterKind.FullScreen)
				{
					appWindow.SetPresenter(AppWindowPresenterKind.Default);
				}

				MoveElementOutOfFullScreen();
			}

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

	static AppWindow GetAppWindowForCurrentWindow()
	{
		var windowHandle = TryGetForegroundWindow() ?? throw new InvalidOperationException("No foreground window found.");
		var id = Win32Interop.GetWindowIdFromWindow(windowHandle);
		return AppWindow.GetFromWindowId(id);
	}

	// The foreground window can be another one than this element's: another window of the app (or of another app) is in front when the
	// button is pressed from the keyboard or by assistive technology.
	AppWindow? GetAppWindowOfThisElement() =>
		XamlRoot?.ContentIslandEnvironment is Microsoft.UI.Content.ContentIslandEnvironment environment && environment.AppWindowId.Value is not 0
			? AppWindow.GetFromWindowId(environment.AppWindowId)
			: null;

	static Page GetCurrentPageOfWindow(AppWindow appWindow) =>
		Application.Current?.Windows.FirstOrDefault(window => window.Handler?.PlatformView is Microsoft.UI.Xaml.Window platformWindow && platformWindow.AppWindow.Id == appWindow.Id)?.Page is Page page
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
		};
		mediaPlayerElement.TransportControls = temp;
		ApplyCustomStyle();
		return temp;
	}

	void OnFullScreenButtonClick(object sender, RoutedEventArgs e)
	{
		var appWindow = GetAppWindowOfThisElement() ?? GetAppWindowForCurrentWindow();

		// The window can also enter or leave full screen without this button (F11, the app, the user), so the element, the navigation bar and
		// the icon of the button are only changed when they are not already as the new presenter needs them.
		var isElementInFullScreenPopup = fullScreenGrid.Children.Contains(mediaPlayerElement);

		if (appWindow.Presenter.Kind is AppWindowPresenterKind.FullScreen)
		{
			appWindow.SetPresenter(AppWindowPresenterKind.Default);

			if (!isElementInFullScreenPopup)
			{
				return;
			}

			MoveElementOutOfFullScreen();
		}
		else
		{
			appWindow.SetPresenter(AppWindowPresenterKind.FullScreen);

			// The window left full screen without this button while the element was shown full screen: the element is still in the popup,
			// and the navigation bar is still hidden, so its saved state must stay
			if (isElementInFullScreenPopup)
			{
				return;
			}

			// The page is kept, so the navigation bar comes back on the page it was hidden on, also when another page is current by then
			var currentPage = GetCurrentPageOfWindow(appWindow);
			doesNavigationBarExistBeforeFullScreen = Shell.GetNavBarIsVisible(currentPage);
			Shell.SetNavBarIsVisible(currentPage, false);
			pageWithHiddenNavigationBar = currentPage;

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
		}
	}

	void MoveElementOutOfFullScreen()
	{
		if (pageWithHiddenNavigationBar is Page page)
		{
			Shell.SetNavBarIsVisible(page, doesNavigationBarExistBeforeFullScreen);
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
	}
}