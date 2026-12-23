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

	bool shouldPauseWhenVideoStarts;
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
				page.NavigatedTo -= OnPageNavigatedTo;
				coveredOrHiddenPages.Remove(page);
			}

			foreach (var page in pages.Except(observedPages).ToList())
			{
				page.NavigatedFrom += OnPageNavigatedFrom;
				page.NavigatedTo += OnPageNavigatedTo;
			}

			observedPages.Clear();
			observedPages.AddRange(pages);
			ForgetNavigationWhenPageIsShown();
		}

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

	public void OnMediaChanged()
	{
		if (!IsPageCoveredOrHidden)
		{
			return;
		}

		// Windows reports the size of the video on a worker thread
		if (mediaElement.Dispatcher.IsDispatchRequired)
		{
			mediaElement.Dispatcher.Dispatch(PauseVideoThatStarts);
		}
		else
		{
			PauseVideoThatStarts();
		}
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

	void OnPageNavigatedFrom(object? sender, NavigatedFromEventArgs e)
	{
		// Shell also raises NavigatedFrom on the page that stays on top when a page below it is inserted or removed
		if (sender is not Page page || ReferenceEquals(e.DestinationPage, page) || IsToolkitPopup(e.DestinationPage))
		{
			return;
		}

		coveredOrHiddenPages.Add(page);
		ApplyNavigation();
	}

	void OnPageNavigatedTo(object? sender, NavigatedToEventArgs e)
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
			// Whether media that is still opening has video isn't known yet
			shouldPauseWhenVideoStarts = !HasVideo;

			if (HasVideo)
			{
				mediaElement.Pause();
			}
		}

		ReturnToPageFromFullScreen();
	}

	void StopPoppedMedia()
	{
		if (isPopHandled)
		{
			return;
		}

		isPopHandled = true;

		if (MediaElementOptions.ShouldPauseOnNavigation)
		{
			shouldPauseWhenVideoStarts = !HasVideo;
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

	void PauseVideoThatStarts()
	{
		if (!IsPageCoveredOrHidden || !MediaElementOptions.ShouldPauseOnNavigation || mediaElement.FullScreenState is MediaElementScreenState.PictureInPicture)
		{
			return;
		}

		if (!HasVideo)
		{
			shouldPauseWhenVideoStarts = true;
			return;
		}

		// Not when the size arrives: iOS starts ShouldAutoPlay after it has reported the size, which would undo an earlier pause
		if (shouldPauseWhenVideoStarts && mediaElement.CurrentState is (MediaElementState.Playing or MediaElementState.Buffering))
		{
			shouldPauseWhenVideoStarts = false;
			mediaElement.Pause();
		}
	}
}