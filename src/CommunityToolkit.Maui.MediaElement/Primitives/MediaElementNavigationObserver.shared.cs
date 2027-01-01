using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using Microsoft.Maui.Controls;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// Pauses, stops and takes out of full screen a <see cref="MediaElement"/> whose page is covered, hidden or popped by navigation.
/// </summary>
sealed class MediaElementNavigationObserver(MediaElement mediaElement)
{
	// PopupPage is internal to CommunityToolkit.Maui, which this package doesn't reference
	internal const string PopupPageTypeName = "CommunityToolkit.Maui.Views.PopupPage";

	// The page that contains the element comes first
	readonly List<Page> observedPages = [];
	readonly HashSet<Page> coveredOrHiddenPages = [];

	Shell? observedShell;
	Page? observedPopup;
	Page? pageBelowPopup;
	bool shouldPauseWhenVideoStarts;
	bool isVideoPausedByNavigation;
	bool isPopHandled;

	bool IsPageCoveredOrHidden => coveredOrHiddenPages.Count > 0;

	// NavigationType can't tell: a FlyoutPage reports Replace both for a detail that is gone and for a page pushed inside it. A page that is gone
	// has left its window, while a covered or hidden page is still in it.
	bool IsPagePopped => IsPageCoveredOrHidden && observedPages is [{ Window: null }, ..];

	bool HasVideo => mediaElement.MediaWidth > 0 || mediaElement.MediaHeight > 0;

	public void UpdateObservedPages()
	{
		var pages = GetPagesToObserve();

		if (!pages.SequenceEqual(observedPages))
		{
			foreach (var page in observedPages.Except(pages).ToList())
			{
				page.NavigatedFrom -= OnPageNavigatedFrom;
				page.NavigatedTo -= OnPageShown;
				page.Appearing -= OnPageShown;
				coveredOrHiddenPages.Remove(page);

				if (ReferenceEquals(page, pageBelowPopup))
				{
					StopObservingPopup();
				}
			}

			foreach (var page in pages.Except(observedPages).ToList())
			{
				page.NavigatedFrom += OnPageNavigatedFrom;
				page.NavigatedTo += OnPageShown;

				// MAUI raises Appearing before NavigatedTo when the user comes back, and apps start media in OnAppearing
				page.Appearing += OnPageShown;
			}

			observedPages.Clear();
			observedPages.AddRange(pages);
			ForgetNavigationWhenPageIsShown();
		}

		UpdateObservedShell();

		// MAUI raises no NavigatedFrom on a covered page that is removed: Navigation.RemovePage, or a page between the top page and the root of PopToRootAsync
		if (IsPagePopped)
		{
			StopPoppedMedia();
		}
	}

	public void OnFullScreenStateChanged(MediaElementScreenState previousState, MediaElementScreenState newState)
	{
		// The video kept playing in picture-in-picture, and is now back on a page that the user can't see
		if (previousState is MediaElementScreenState.PictureInPicture && newState is not MediaElementScreenState.PictureInPicture && IsPageCoveredOrHidden)
		{
			ApplyNavigation();
		}
	}

	// On iOS and Mac Catalyst, .NET MAUI disconnects the handlers of a page when Shell switches to another flyout item. When the user comes back,
	// the new handler has just started to load the media again, and ShouldAutoPlay would play it.
	public void OnHandlerChanged()
	{
		if (isVideoPausedByNavigation && mediaElement.Handler is not null)
		{
			mediaElement.Pause();
		}
	}

	public void OnPlayRequested()
	{
		isVideoPausedByNavigation = false;

		// The app plays media that has already opened on a covered page, without ShouldAutoPlay. Media that is still opening pauses once it plays.
		if (mediaElement.CurrentState is MediaElementState.Paused or MediaElementState.Stopped)
		{
			shouldPauseWhenVideoStarts = false;
		}
	}

	public void OnSourceChanged() => isVideoPausedByNavigation = false;

	public void OnMediaChanged()
	{
		var state = mediaElement.CurrentState;

		// The user can also play the video with the playback controls
		if (state is MediaElementState.Playing)
		{
			isVideoPausedByNavigation = false;
		}

		if (!IsPageCoveredOrHidden)
		{
			return;
		}

		// Always dispatched: MAUI calls the OnAppearing() override of a page, where apps start media, before it raises Appearing. Windows also reports
		// the size and the states of a video on a worker thread. The next state can replace this one before the dispatch runs.
		mediaElement.Dispatcher.Dispatch(() => PauseVideoThatStarts(state));
	}

	static bool IsSelectedInShell(Page page)
	{
		Element element = page;
		while (element is not Shell && element.Parent is Element parent)
		{
			var isSelected = (parent, element) switch
			{
				(ShellSection section, ShellContent content) => ReferenceEquals(section.CurrentItem, content),
				(ShellItem item, ShellSection section) => ReferenceEquals(item.CurrentItem, section),
				(Shell shell, ShellItem item) => ReferenceEquals(shell.CurrentItem, item),
				_ => true
			};

			if (!isSelected)
			{
				return false;
			}

			element = parent;
		}

		return true;
	}

	static bool IsToolkitPopup(Page? page)
	{
		for (var type = page?.GetType(); type is not null; type = type.BaseType)
		{
			if (type.FullName is PopupPageTypeName)
			{
				return true;
			}
		}

		return false;
	}

	List<Page> GetPagesToObserve()
	{
		if (!mediaElement.TryFindParent<Page>(out var containingPage))
		{
			return [];
		}

		List<Page> pages = [containingPage];

		// Every other container passes its navigation on to its current page, but a FlyoutPage doesn't tell its Detail about a modal page or a tab switch
		Element child = containingPage;
		while (child.TryFindParent<FlyoutPage>(out var flyoutPage))
		{
			pages.Add(flyoutPage);
			child = flyoutPage;
		}

		return pages;
	}

	void UpdateObservedShell()
	{
		var containingPage = observedPages.FirstOrDefault();
		Shell? shell = null;

		// An app can keep a Shell that it takes out of the window. That Shell can remove the page later, which changes neither the Parent nor the
		// Window of the MediaElement, so a subscription that is still there then would never end.
		if (containingPage?.Window is not null)
		{
			containingPage.TryFindParent(out shell);
		}

		if (ReferenceEquals(shell, observedShell))
		{
			return;
		}

		observedShell?.Navigated -= OnShellNavigated;
		shell?.Navigated += OnShellNavigated;

		// When an app sets CurrentItem, Shell can remove a page that it created from the app's services without raising NavigatedFrom on it
		if (observedShell is not null && containingPage is { Parent: null, Window: null })
		{
			coveredOrHiddenPages.Add(containingPage);
		}

		observedShell = shell;
	}

	// MAUI raises NavigatedFrom on the hidden page when the user switches or the app calls GoToAsync, but not always when the app sets
	// Shell.CurrentItem, and never when it sets the CurrentItem of a TabBar. A page pushed inside a tab doesn't even get Disappearing then.
	void OnShellNavigated(object? sender, ShellNavigatedEventArgs e)
	{
		if (observedPages is not [Page containingPage, ..])
		{
			return;
		}

		if (ReferenceEquals(observedShell?.CurrentPage, containingPage))
		{
			OnPageShown(containingPage, e);
		}
		else if (!IsSelectedInShell(containingPage))
		{
			OnPageCoveredOrHidden(containingPage);
		}
	}

	void OnPageNavigatedFrom(object? sender, NavigatedFromEventArgs e)
	{
		// Shell also raises NavigatedFrom on the page that stays on top when a page below it is inserted or removed
		if (sender is not Page page || ReferenceEquals(e.DestinationPage, page))
		{
			return;
		}

		if (e.DestinationPage is Page popup && IsToolkitPopup(popup))
		{
			ObservePopup(popup, page);
			return;
		}

		OnPageCoveredOrHidden(page);
	}

	// MAUI raises the NavigatedFrom of a page that opens over a popup on the popup, and nothing on the page below the popup
	void ObservePopup(Page popup, Page pageBelow)
	{
		StopObservingPopup();

		popup.NavigatedFrom += OnPopupNavigatedFrom;
		popup.NavigatedTo += OnPopupShown;
		observedPopup = popup;
		pageBelowPopup = pageBelow;
	}

	void StopObservingPopup()
	{
		observedPopup?.NavigatedFrom -= OnPopupNavigatedFrom;
		observedPopup?.NavigatedTo -= OnPopupShown;
		observedPopup = pageBelowPopup = null;
	}

	void OnPopupNavigatedFrom(object? sender, NavigatedFromEventArgs e)
	{
		if (pageBelowPopup is not Page page)
		{
			return;
		}

		if (e.DestinationPage is Page popup && IsToolkitPopup(popup))
		{
			ObservePopup(popup, page);
		}
		else if (e.NavigationType is NavigationType.Push)
		{
			OnPageCoveredOrHidden(page);
		}
		else
		{
			StopObservingPopup();
		}
	}

	void OnPopupShown(object? sender, NavigatedToEventArgs e) => OnPageShown(pageBelowPopup, e);

	void OnPageCoveredOrHidden(Page page)
	{
		// Shell raises Navigated and then NavigatedFrom for the same switch
		if (coveredOrHiddenPages.Add(page) || IsPagePopped)
		{
			ApplyNavigation();
		}
	}

	void OnPageShown(object? sender, EventArgs e)
	{
		if (sender is Page page)
		{
			coveredOrHiddenPages.Remove(page);
			ForgetNavigationWhenPageIsShown();
		}
	}

	void ForgetNavigationWhenPageIsShown()
	{
		if (!IsPageCoveredOrHidden)
		{
			shouldPauseWhenVideoStarts = false;
			isPopHandled = false;
		}
	}

	void ApplyNavigation()
	{
		if (IsPagePopped)
		{
			StopPoppedMedia();
			return;
		}

		// The user chose to keep watching while using the rest of the app
		if (mediaElement.FullScreenState is MediaElementScreenState.PictureInPicture)
		{
			return;
		}

		if (MediaElementOptions.ShouldPauseOnNavigation)
		{
			// Whether media that is still opening has video isn't known yet.
			// Stopped media has nothing to open, and Android gives it no size.
			shouldPauseWhenVideoStarts = mediaElement.CurrentState is MediaElementState.Opening
				|| (!HasVideo && mediaElement.CurrentState is not MediaElementState.Stopped);

			if (!shouldPauseWhenVideoStarts && HasVideo)
			{
				PauseVideo();
			}
		}

		ReturnToPageFromFullScreen();
	}

	void PauseVideo()
	{
		mediaElement.Pause();
		isVideoPausedByNavigation = true;
	}

	void StopPoppedMedia()
	{
		if (isPopHandled)
		{
			return;
		}

		isPopHandled = true;
		isVideoPausedByNavigation = false;

		if (MediaElementOptions.ShouldPauseOnNavigation)
		{
			shouldPauseWhenVideoStarts = false;

			// Android starts media that is still loading after a Stop(), but not after a Pause()
			if (mediaElement.CurrentState is MediaElementState.Opening)
			{
				mediaElement.Pause();
			}

			mediaElement.Stop();
		}

		ReturnToPageFromFullScreen();
	}

	void ReturnToPageFromFullScreen()
	{
		if (mediaElement.FullScreenState is not MediaElementScreenState.Default)
		{
			mediaElement.ReturnToPage();
		}
	}

	void PauseVideoThatStarts(MediaElementState state)
	{
		// Popped media has been stopped: an app that starts it again reuses it on purpose
		if (!IsPageCoveredOrHidden || IsPagePopped || !MediaElementOptions.ShouldPauseOnNavigation || mediaElement.FullScreenState is MediaElementScreenState.PictureInPicture)
		{
			return;
		}

		if (state is MediaElementState.Opening)
		{
			shouldPauseWhenVideoStarts = true;
			return;
		}

		if (shouldPauseWhenVideoStarts && HasVideo && state is (MediaElementState.Playing or MediaElementState.Buffering))
		{
			shouldPauseWhenVideoStarts = false;
			PauseVideo();
		}
	}
}