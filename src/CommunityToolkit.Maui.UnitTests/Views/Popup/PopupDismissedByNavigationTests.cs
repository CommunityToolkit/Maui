using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Controls.Platform;
using Xunit;
using Application = Microsoft.Maui.Controls.Application;
using NavigationPage = Microsoft.Maui.Controls.NavigationPage;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopupDismissedByNavigationTests : BaseViewTest
{
	public enum NavigationPageRemoval
	{
		PopAsync,
		RemovePage,
		PopToRootAsync
	}

	public enum CloseAsyncTurn
	{
		AfterTheRemoval,
		DuringTheRemoval,
		AfterWaitingThroughTheRemoval
	}

	public enum NavigationCancellation
	{
		WindowModalPopping,
		ApplicationModalPopping,
		ShellNavigating
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public async Task ShowPopupAsync_ShouldCompleteAsDismissedAndRaiseClosedOnce_WhenModalIsPoppedWithoutCloseAsync(RootPageType rootPageType)
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));

		// Act
		await navigation.PopModalAsync(false);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);

		// Act
		var closeResult = await popupPage.CloseAsync(new PopupResult(false), TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(result, closeResult);
		Assert.Equal(1, closedCount);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_ShouldCompleteAsDismissed_WhenShellSwitchesToAnotherShellElement()
	{
		var shell = new Shell();
		shell.Items.Add(new ShellContent { Route = "first", Content = new ContentPage() });
		shell.Items.Add(new ShellContent { Route = "second", Content = new ContentPage() });
		var window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");
		window.Page = shell;
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;

		var showPopupTask = shell.ShowPopupAsync(popup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);
		for (var i = 0; i < 100 && shell.Navigation.ModalStack.Count == 0; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.Single(shell.Navigation.ModalStack);

		await shell.GoToAsync("//second");
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Empty(shell.Navigation.ModalStack);
		Assert.Equal(1, closedCount);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_ShouldCompleteBothPopupsAsDismissed_WhenTheModalStackIsPoppedWithoutCloseAsync()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var closedCounts = new int[2];
		var lowerPopup = new Popup();
		var upperPopup = new Popup();
		lowerPopup.Closed += (_, _) => closedCounts[0]++;
		upperPopup.Closed += (_, _) => closedCounts[1]++;

		var lowerTask = navigation.ShowPopupAsync(lowerPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var upperTask = navigation.ShowPopupAsync(upperPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		Assert.Equal(2, navigation.ModalStack.Count);

		await navigation.PopModalAsync(false);
		await navigation.PopModalAsync(false);
		await Task.WhenAll(lowerTask, upperTask).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.Equal([1, 1], closedCounts);
	}

	[Fact]
	public async Task ShowPopupAsync_ShouldCompleteAsDismissed_WhenModalNavigationPageContainingThePopupIsPopped()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popupPage = new PopupPage(new Popup(), PopupOptions.Empty);
		var closedCount = 0;
		popupPage.PopupClosed += (_, _) => closedCount++;
		var modalNavigationPage = new NavigationPage(popupPage);

		await navigation.PushModalAsync(modalNavigationPage, false);
		await navigation.PopModalAsync(false);

		Assert.Equal(1, closedCount);
	}

	[Fact]
	public async Task PopupClosed_ShouldNotBeRaisedByTheModalPopOfAnotherPage()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popupPage = new PopupPage(new Popup(), PopupOptions.Empty);
		var closedCount = 0;
		popupPage.PopupClosed += (_, _) => closedCount++;

		await navigation.PushModalAsync(popupPage, false);
		await navigation.PushModalAsync(new ContentPage(), false);
		await navigation.PopModalAsync(false);

		Assert.Equal(0, closedCount);
		Assert.Same(popupPage, Assert.Single(navigation.ModalStack));
	}

	// The Android QA walk found two popups, shown with IPopupService.ShowPopupAsync<T>(Shell.Current) on top of a modal NavigationPage, that could not be closed.
	// With a Shell as the root page, .NET MAUI pushes a page that is shown modally on top of a modal NavigationPage onto the navigation stack of that NavigationPage.
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	public async Task CloseAsync_ShouldCloseTwoPopupsOneAfterTheOther_WhenTheyAreShownOnTopOfAModalNavigationPage(RootPageType rootPageType)
	{
		var shown = await ShowTwoPopupsOnTopOfAModalNavigationPageAsync(rootPageType);
		var (navigation, modalNavigationPage, lowerPopup, upperPopup, lowerTask, upperTask) = shown;

		await upperPopup.CloseAsync(TestContext.Current.CancellationToken);
		await upperTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		Assert.Equal(1, CountPopupPages(navigation, modalNavigationPage));

		await lowerPopup.CloseAsync(TestContext.Current.CancellationToken);
		await lowerTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.Equal(0, CountPopupPages(navigation, modalNavigationPage));
		Assert.Same(modalNavigationPage, Assert.Single(navigation.ModalStack));
	}

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	public async Task ClosePopupAsync_ShouldCloseTwoPopupsOneAfterTheOther_WhenTheyAreShownOnTopOfAModalNavigationPage(RootPageType rootPageType)
	{
		var (navigation, modalNavigationPage, _, _, lowerTask, upperTask) = await ShowTwoPopupsOnTopOfAModalNavigationPageAsync(rootPageType);

		await navigation.ClosePopupAsync(TestContext.Current.CancellationToken);
		await upperTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await navigation.ClosePopupAsync(TestContext.Current.CancellationToken);
		await lowerTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.Equal(0, CountPopupPages(navigation, modalNavigationPage));
		Assert.Same(modalNavigationPage, Assert.Single(navigation.ModalStack));
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsyncOfValueType_ShouldCompleteAsDismissedAndThrowOnResult_WhenModalIsPoppedWithoutCloseAsync()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);

		var showPopupTask = navigation.ShowPopupAsync<int>(new Popup<int>(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		await navigation.PopModalAsync(false);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Throws<PopupResultException>(() => result.Result);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsyncOfReferenceType_ShouldCompleteAsDismissedWithNullResult_WhenModalIsPoppedWithoutCloseAsync()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);

		var showPopupTask = navigation.ShowPopupAsync<string>(new Popup<string>(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		await navigation.PopModalAsync(false);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Null(result.Result);
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task ShowPopupAsync_ShouldCompleteAsDismissedAndRaiseClosedOnce_WhenShellPopsThePopupFromTheModalNavigationPage()
	{
		var (navigation, modalNavigationPage, _, task, closedCount) = await ShowOnePopupOnTopOfAModalNavigationPageAsync(RootPageType.Shell);
		var shell = Assert.IsType<Shell>(Application.Current?.Windows[0].Page);

		await shell.GoToAsync("..");
		var result = await task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount());
		Assert.Empty(navigation.ModalStack.OfType<PopupPage>());

		// GoToAsync("..") pops one page: the PopupPage leaves the modal NavigationPage, and the NavigationPage stays on the modal stack
		Assert.Same(modalNavigationPage, Assert.Single(navigation.ModalStack));
		Assert.Single(modalNavigationPage.Navigation.NavigationStack);
	}

	// PopAsync, RemovePage and PopToRootAsync each remove the PopupPage from the NavigationPage without raising Window.ModalPopped
	[Theory]
	[InlineData(NavigationPageRemoval.PopAsync)]
	[InlineData(NavigationPageRemoval.RemovePage)]
	[InlineData(NavigationPageRemoval.PopToRootAsync)]
	public async Task PopupClosed_ShouldBeRaisedOnce_WhenPopupIsRemovedFromAModalNavigationPageByOtherCode(NavigationPageRemoval removal)
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popupPage = new PopupPage(new Popup(), PopupOptions.Empty);
		var closedCount = 0;
		popupPage.PopupClosed += (_, _) => closedCount++;
		var modalNavigationPage = new NavigationPage(new ContentPage());
		await navigation.PushModalAsync(modalNavigationPage, false);
		await modalNavigationPage.Navigation.PushAsync(popupPage, false);
		RaiseNavigatedTo(popupPage);

		await RemoveFromNavigationPageAsync(modalNavigationPage, popupPage, removal);

		Assert.Equal(1, closedCount);
	}

	// A NavigationPage without a handler raises no NavigatedTo on a pushed page, as a Shell does in a Window without a handler, so the removal comes before any NavigatedTo
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task PopupClosed_ShouldBeRaisedOnce_WhenNavigationRemovesThePopupPageBeforeNavigatedTo()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popupPage = new PopupPage(new Popup(), PopupOptions.Empty);
		var closedCount = 0;
		popupPage.PopupClosed += (_, _) => closedCount++;
		var modalNavigationPage = new NavigationPage(new ContentPage());
		await navigation.PushModalAsync(modalNavigationPage, false);

		await popupPage.ShowAsync(new PushesIntoNavigationPage(modalNavigationPage), TestContext.Current.CancellationToken);
		Assert.Equal(0, closedCount);
		await modalNavigationPage.Navigation.PopAsync(false);

		Assert.Equal(1, closedCount);
	}

	// MockDispatcher runs an action synchronously, which would hide whether the result is raised from inside the navigation that removed the PopupPage
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_ShouldRaiseClosedAfterTheNavigationThatRemovedThePopupPageHasFinished()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);

		await navigation.PopModalAsync(false);

		Assert.Equal(0, closedCount);
		Assert.False(showPopupTask.IsCompleted);

		while (dispatchedActions.TryDequeue(out var action))
		{
			action();
		}

		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
	}

	// Outside a Shell, .NET MAUI raises the NavigatedFrom and NavigatedTo of a modal pop right after Window.ModalPopped, for the page that is on top by then.
	// A Closed handler that ran inside ModalPopped and showed another popup would give that popup the NavigatedTo of the removal, and the page below none
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_ShouldLetThePageBelowReceiveNavigatedTo_WhenAClosedHandlerShowsAnotherPopupAfterNavigationRemovedThePopupPage()
	{
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new QueueingDispatcherProvider(dispatchedActions));
		var navigation = SetRootPage(RootPageType.ContentPage);
		var rootPage = Application.Current?.Windows[0].Page ?? throw new InvalidOperationException("Unable to locate the root page");
		var firstPopup = new Popup();
		var secondPopup = new Popup();
		Task<IPopupResult>? secondShowPopupTask = null;
		firstPopup.Closed += (_, _) => secondShowPopupTask = navigation.ShowPopupAsync(secondPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var firstShowPopupTask = navigation.ShowPopupAsync(firstPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var rootPageNavigatedToCount = 0;
		rootPage.NavigatedTo += (_, _) => rootPageNavigatedToCount++;

		await navigation.PopModalAsync(false);
		while (dispatchedActions.TryDequeue(out var action))
		{
			action();
		}

		await firstShowPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		Assert.Equal(1, rootPageNavigatedToCount);
		Assert.NotNull(secondShowPopupTask);
		Assert.Single(navigation.ModalStack.OfType<PopupPage>());
	}

	// .NET MAUI (dotnet/maui#41256) drops a page that the app pushes in Appearing while a modal page closes: once the platform is ready again, the page leaves the ModalStack without ModalPopped.
	// The .NET MAUI release that fixes it keeps the popup open until CloseAsync, so the test doesn't assert which of the two closed the popup
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(RootPageType.Shell, CloseAsyncTurn.AfterTheRemoval)]
	[InlineData(RootPageType.Shell, CloseAsyncTurn.DuringTheRemoval)]
	[InlineData(RootPageType.Shell, CloseAsyncTurn.AfterWaitingThroughTheRemoval)]
	[InlineData(RootPageType.ContentPage, CloseAsyncTurn.AfterTheRemoval)]
	[InlineData(RootPageType.ContentPage, CloseAsyncTurn.DuringTheRemoval)]
	[InlineData(RootPageType.ContentPage, CloseAsyncTurn.AfterWaitingThroughTheRemoval)]
	[InlineData(RootPageType.NavigationPage, CloseAsyncTurn.AfterTheRemoval)]
	[InlineData(RootPageType.NavigationPage, CloseAsyncTurn.DuringTheRemoval)]
	[InlineData(RootPageType.NavigationPage, CloseAsyncTurn.AfterWaitingThroughTheRemoval)]
	public Task CloseAsync_ShouldCompleteAndRaiseClosedOnce_WhenThePopupIsShownInAppearingWhileAModalPageCloses(RootPageType rootPageType, CloseAsyncTurn closeAsyncTurn) =>
		RunOnUIThreadAsync(async () =>
		{
			// Arrange
			var navigation = SetRootPage(rootPageType);
			var window = GetFirstWindow();
			var platform = UsePlatformThatPresentsModalPagesSlowly(window);
			var visiblePage = window.Page switch
			{
				Shell shell => shell.CurrentPage,
				NavigationPage navigationPage => navigationPage.CurrentPage,
				_ => Assert.IsType<ContentPage>(window.Page)
			};
			var popup = new Popup();
			var closedCount = 0;
			popup.Closed += (_, _) => closedCount++;
			await navigation.PushModalAsync(new ContentPage(), false);
			platform.FinishPresenting();
			Task<IPopupResult>? showPopupTask = null;
			visiblePage.Appearing += (_, _) => showPopupTask ??= navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
			var navigationSemaphore = GetNavigationSemaphore();
			await navigation.PopModalAsync(false);
			await WaitForSinglePopupPageAsync(navigation);

			// Act
			Task closeTask;
			var canOtherPopupsNavigate = true;
			if (closeAsyncTurn is CloseAsyncTurn.AfterTheRemoval)
			{
				platform.FinishPresenting();
				closeTask = popup.CloseAsync(TestContext.Current.CancellationToken);
			}
			else
			{
				await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
				closeTask = popup.CloseAsync(TestContext.Current.CancellationToken);
				var dismissalSource = closeAsyncTurn is CloseAsyncTurn.DuringTheRemoval ? platform.HoldDismissals() : null;
				platform.FinishPresenting();
				var didDotNetMauiDropThePopup = navigation.ModalStack.Count == 0;
				navigationSemaphore.Release();

				// The semaphore is handed to its waiters in order, so this gets it only once CloseAsync had its turn and gave it back.
				// A CloseAsync that closes the popup itself, because .NET MAUI kept it open, rightly keeps the semaphore until the dismissal
				if (didDotNetMauiDropThePopup)
				{
					canOtherPopupsNavigate = await navigationSemaphore.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
					if (canOtherPopupsNavigate)
					{
						navigationSemaphore.Release();
					}
				}

				dismissalSource?.SetResult();
			}

			await closeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
			await (showPopupTask ?? throw new InvalidOperationException("The visible page never appeared.")).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

			// Assert
			Assert.True(canOtherPopupsNavigate);
			Assert.Equal(1, closedCount);
			Assert.Empty(navigation.ModalStack);
			Assert.Equal(1, navigationSemaphore.CurrentCount);
		});

	// A CloseAsync that waited while navigation removed its PopupPage must not pop the page that is on top of the navigation stack by then
	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task CloseAsync_ShouldPopNothingAndReturnTheDismissedResult_WhenNavigationRemovesThePopupPageWhileItWaitsForOtherNavigation()
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
		var navigationSemaphore = GetNavigationSemaphore();
		var otherPage = new ContentPage();

		// Act
		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		Task<IPopupResult> closeTask;
		try
		{
			closeTask = popupPage.CloseAsync(new PopupResult(false), CancellationToken.None);
			await navigation.PopModalAsync(false);
			await navigation.PushModalAsync(otherPage, false);
		}
		finally
		{
			navigationSemaphore.Release();
		}

		var closeResult = await closeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(result, closeResult);
		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Same(otherPage, Assert.Single(navigation.ModalStack));
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task CloseAsync_ShouldRaiseClosedOnce_WhenThePopupIsInAModalNavigationPage()
	{
		var (_, _, popup, task, closedCount) = await ShowOnePopupOnTopOfAModalNavigationPageAsync(RootPageType.Shell);

		await popup.CloseAsync(TestContext.Current.CancellationToken);
		var result = await task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount());
	}

	// ModalPopped reports the NavigationPage, not the PopupPage, when CloseAsync pops a NavigationPage whose only page is the popup
	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(RootPageType.ContentPage, false)]
	[InlineData(RootPageType.ContentPage, true)]
	[InlineData(RootPageType.Shell, false)]
	[InlineData(RootPageType.Shell, true)]
	public async Task CloseAsync_ShouldComplete_WhenThePopupPageIsTheOnlyPageOfAModalNavigationPage(RootPageType rootPageType, bool closeWithClosePopupAsync)
	{
		var navigation = SetRootPage(rootPageType);
		var popupPage = new PopupPage(new Popup(), PopupOptions.Empty);
		var closedCount = 0;
		popupPage.PopupClosed += (_, _) => closedCount++;
		await navigation.PushModalAsync(new NavigationPage(popupPage), false);

		await (closeWithClosePopupAsync
			? navigation.ClosePopupAsync(TestContext.Current.CancellationToken)
			: popupPage.CloseAsync(new PopupResult(false), TestContext.Current.CancellationToken)).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.Equal(1, closedCount);
		Assert.Empty(navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);
	}

	// A second tap while another popup operation holds the semaphore queues a second CloseAsync, which finds its page already closed and must not crash the async void command
	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task TapOutsideOfPopup_ShouldNotThrow_WhenAnEarlierTapAlreadyClosedThePopupWhileItWaitedForOtherNavigation()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
		var navigationSemaphore = GetNavigationSemaphore();
		var uiThread = new SingleThreadedSynchronizationContext();
		var originalSynchronizationContext = SynchronizationContext.Current;

		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		try
		{
			// The async void command lambda captures the SynchronizationContext that is current when the command executes
			SynchronizationContext.SetSynchronizationContext(uiThread);
			try
			{
				Assert.True(popupPage.TryExecuteTapOutsideOfPopupCommand());
				Assert.True(popupPage.TryExecuteTapOutsideOfPopupCommand());
			}
			finally
			{
				SynchronizationContext.SetSynchronizationContext(originalSynchronizationContext);
			}
		}
		finally
		{
			navigationSemaphore.Release();
		}

		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		Assert.True(result.WasDismissedByTappingOutsideOfPopup);

		// The queued second CloseAsync runs after the first one released the semaphore
		await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);

		Assert.Equal(1, closedCount);
		Assert.Empty(uiThread.UnhandledExceptions);
		Assert.Equal(1, navigationSemaphore.CurrentCount);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_ShouldCompleteAsDismissedAndRaiseClosedOnce_WhenThePageOfTheWindowIsReplaced()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");

		window.Page = new ContentPage();
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_ShouldReleasePopupPageAndPopup_WhenModalIsPoppedWithoutCloseAsync()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);

		var (showPopupTask, popupReference, popupPageReference) = await ShowAndDismissWithoutKeepingReferencesAsync(navigation);
		await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		for (var i = 0; i < 10 && (popupReference.IsAlive || popupPageReference.IsAlive); i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.False(popupPageReference.IsAlive);
		Assert.False(popupReference.IsAlive);
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task CloseAsync_ShouldNotLoseTheDismissal_WhenNavigationRemovesThePopupPageWhileItWaitsForOtherNavigation()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
		var navigationSemaphore = GetNavigationSemaphore();
		using var closeCancellationTokenSource = new CancellationTokenSource();

		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		Task closeTask;
		try
		{
			closeTask = popupPage.CloseAsync(new PopupResult(false), closeCancellationTokenSource.Token);
			await navigation.PopModalAsync(false);
			closeCancellationTokenSource.Cancel();

			// SemaphoreSlim observes the cancellation of a pending WaitAsync asynchronously; releasing before it does would hand the semaphore to the canceled CloseAsync
			await Task.WhenAny(closeTask, Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
		}
		finally
		{
			navigationSemaphore.Release();
		}

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => closeTask);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
	}

	// A regression guard: MockDispatcher runs the dispatched raise synchronously, so this test cannot tell a dispatched raise from a synchronous one
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_ShouldLetAClosedHandlerShowAnotherPopup_WhenShellSwitchesToAnotherShellElement()
	{
		var shell = new Shell();
		shell.Items.Add(new ShellContent { Route = "first", Content = new ContentPage() });
		shell.Items.Add(new ShellContent { Route = "second", Content = new ContentPage() });
		var window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");
		window.Page = shell;
		var popup = new Popup();
		var secondPopup = new Popup();
		Task<IPopupResult>? secondShowPopupTask = null;
		popup.Closed += (_, _) => secondShowPopupTask = shell.ShowPopupAsync(secondPopup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);

		var showPopupTask = shell.ShowPopupAsync(popup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);
		for (var i = 0; i < 100 && shell.Navigation.ModalStack.Count == 0; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		await shell.GoToAsync("//second");
		await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		for (var i = 0; i < 200 && shell.Navigation.ModalStack.OfType<PopupPage>().Count() != 1; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.NotNull(secondShowPopupTask);
		Assert.Single(shell.Navigation.ModalStack.OfType<PopupPage>());
	}

	// PopModalAsync pops the page on top of the navigation stack: a CloseAsync that waited while another popup was shown above its PopupPage must not pop that popup
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(RootPageType.ContentPage, false)]
	[InlineData(RootPageType.ContentPage, true)]
	[InlineData(RootPageType.NavigationPage, false)]
	[InlineData(RootPageType.NavigationPage, true)]
	[InlineData(RootPageType.Shell, false)]
	[InlineData(RootPageType.Shell, true)]
	public async Task CloseAsync_ShouldThrowPopupBlockedExceptionAndPopNothing_WhenAnotherPopupIsShownWhileItWaitsForOtherNavigation(RootPageType rootPageType, bool closeWithClosePopupAsync)
	{
		var navigation = SetRootPage(rootPageType);
		var lowerPopup = new Popup();
		var upperPopup = new Popup();
		var closedCounts = new int[2];
		lowerPopup.Closed += (_, _) => closedCounts[0]++;
		upperPopup.Closed += (_, _) => closedCounts[1]++;
		var lowerTask = navigation.ShowPopupAsync(lowerPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var lowerPopupPage = Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
		var navigationSemaphore = GetNavigationSemaphore();

		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		Task<IPopupResult> upperTask;
		Task closeTask;
		try
		{
			// The semaphore is handed to its waiters in order, so the upper popup is pushed before CloseAsync runs
			upperTask = navigation.ShowPopupAsync(upperPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
			closeTask = closeWithClosePopupAsync
				? navigation.ClosePopupAsync(CancellationToken.None)
				: lowerPopupPage.CloseAsync(new PopupResult(false), CancellationToken.None);
		}
		finally
		{
			navigationSemaphore.Release();
		}

		await Assert.ThrowsAsync<PopupBlockedException>(() => closeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
		Assert.Equal(2, navigation.ModalStack.Count);
		Assert.Same(lowerPopupPage, navigation.ModalStack[0]);
		Assert.IsType<PopupPage>(navigation.ModalStack[1]);
		Assert.Equal([0, 0], closedCounts);
		Assert.False(lowerTask.IsCompleted);
		Assert.False(upperTask.IsCompleted);
		Assert.Equal(1, navigationSemaphore.CurrentCount);

		await upperPopup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await upperTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await lowerPopup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		var lowerResult = await lowerTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.False(lowerResult.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal([1, 1], closedCounts);
		Assert.Empty(navigation.ModalStack);
	}

	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task CloseAsync_ShouldThrowPopupBlockedExceptionAndPopNothing_WhenOtherCodePushesAModalPageWhileItWaitsForOtherNavigation()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
		var navigationSemaphore = GetNavigationSemaphore();
		var otherPage = new ContentPage();

		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		Task closeTask;
		try
		{
			closeTask = popupPage.CloseAsync(new PopupResult(false), CancellationToken.None);
			await navigation.PushModalAsync(otherPage, false);
		}
		finally
		{
			navigationSemaphore.Release();
		}

		await Assert.ThrowsAsync<PopupBlockedException>(() => closeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
		Assert.Equal(2, navigation.ModalStack.Count);
		Assert.Same(popupPage, navigation.ModalStack[0]);
		Assert.Same(otherPage, navigation.ModalStack[1]);
		Assert.Equal(0, closedCount);
		Assert.False(showPopupTask.IsCompleted);
		Assert.Equal(1, navigationSemaphore.CurrentCount);

		await navigation.PopModalAsync(false);
		await popup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
	}

	// Shell.ShowPopupAsync pushes the popup with Shell.GoToAsync, which adds it to the ModalStack only after awaiting, while ShowAsync holds the semaphore
	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task CloseAsync_ShouldThrowPopupBlockedExceptionAndPopNothing_WhenShellShowsAnotherPopupWhileItWaitsForOtherNavigation()
	{
		var navigation = SetRootPage(RootPageType.Shell);
		var shell = Assert.IsType<Shell>(Application.Current?.Windows[0].Page);
		var lowerPopup = new Popup();
		var upperPopup = new Popup();
		var closedCounts = new int[2];
		lowerPopup.Closed += (_, _) => closedCounts[0]++;
		upperPopup.Closed += (_, _) => closedCounts[1]++;
		var lowerTask = shell.ShowPopupAsync(lowerPopup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);
		for (var i = 0; i < 200 && navigation.ModalStack.Count == 0; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		var lowerPopupPage = Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
		var navigationSemaphore = GetNavigationSemaphore();

		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		Task<IPopupResult> upperTask;
		Task closeTask;
		try
		{
			upperTask = shell.ShowPopupAsync(upperPopup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);
			closeTask = lowerPopup.CloseAsync(CancellationToken.None);
		}
		finally
		{
			navigationSemaphore.Release();
		}

		await Assert.ThrowsAsync<PopupBlockedException>(() => closeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
		Assert.Equal(2, navigation.ModalStack.Count);
		Assert.Same(lowerPopupPage, navigation.ModalStack[0]);
		Assert.Equal([0, 0], closedCounts);
		Assert.False(lowerTask.IsCompleted);
		Assert.False(upperTask.IsCompleted);
		Assert.Equal(1, navigationSemaphore.CurrentCount);

		await shell.ClosePopupAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await upperTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await shell.ClosePopupAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		var lowerResult = await lowerTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.False(lowerResult.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal([1, 1], closedCounts);
		Assert.Empty(navigation.ModalStack);
	}

	// With a Shell as the root page, both popups are pushed onto the navigation stack of the modal NavigationPage, where CloseAsync pops with PopAsync
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CloseAsync_ShouldThrowPopupBlockedExceptionAndPopNothing_WhenAnotherPopupIsShownInTheModalNavigationPageWhileItWaitsForOtherNavigation(bool closeWithClosePopupAsync)
	{
		var (navigation, modalNavigationPage, lowerPopup, lowerTask, lowerClosedCount) = await ShowOnePopupOnTopOfAModalNavigationPageAsync(RootPageType.Shell);
		var upperPopup = new Popup();
		var upperClosedCount = 0;
		upperPopup.Closed += (_, _) => upperClosedCount++;
		var navigationSemaphore = GetNavigationSemaphore();

		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		Task<IPopupResult> upperTask;
		Task closeTask;
		try
		{
			upperTask = navigation.ShowPopupAsync(upperPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
			closeTask = closeWithClosePopupAsync
				? navigation.ClosePopupAsync(CancellationToken.None)
				: lowerPopup.CloseAsync(CancellationToken.None);
		}
		finally
		{
			navigationSemaphore.Release();
		}

		await Assert.ThrowsAsync<PopupBlockedException>(() => closeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
		Assert.Equal(2, CountPopupPages(navigation, modalNavigationPage));
		Assert.Equal(0, lowerClosedCount());
		Assert.Equal(0, upperClosedCount);
		Assert.False(lowerTask.IsCompleted);
		Assert.False(upperTask.IsCompleted);
		Assert.Equal(1, navigationSemaphore.CurrentCount);

		await upperPopup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await upperTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await lowerPopup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		var lowerResult = await lowerTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.False(lowerResult.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(0, CountPopupPages(navigation, modalNavigationPage));
		Assert.Same(modalNavigationPage, Assert.Single(navigation.ModalStack));
	}

	// The tap command runs as async void: a tap whose CloseAsync finds another popup on top must neither pop that popup nor crash the app
	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task TapOutsideOfPopup_ShouldNotThrowAndPopNothing_WhenAnotherPopupIsShownWhileTheTapWaitsForOtherNavigation()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var lowerPopup = new Popup();
		var upperPopup = new Popup();
		var closedCounts = new int[2];
		lowerPopup.Closed += (_, _) => closedCounts[0]++;
		upperPopup.Closed += (_, _) => closedCounts[1]++;
		var lowerTask = navigation.ShowPopupAsync(lowerPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var lowerPopupPage = Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
		var navigationSemaphore = GetNavigationSemaphore();
		var uiThread = new SingleThreadedSynchronizationContext();
		var originalSynchronizationContext = SynchronizationContext.Current;

		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		Task<IPopupResult> upperTask;
		try
		{
			upperTask = navigation.ShowPopupAsync(upperPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);

			// The async void command lambda captures the SynchronizationContext that is current when the command executes
			SynchronizationContext.SetSynchronizationContext(uiThread);
			try
			{
				Assert.True(lowerPopupPage.TryExecuteTapOutsideOfPopupCommand());
			}
			finally
			{
				SynchronizationContext.SetSynchronizationContext(originalSynchronizationContext);
			}
		}
		finally
		{
			navigationSemaphore.Release();
		}

		// The semaphore is handed to its waiters in order, so this wait ends once the CloseAsync of the tap has released it
		Assert.True(await navigationSemaphore.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
		navigationSemaphore.Release();
		await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);

		Assert.Empty(uiThread.UnhandledExceptions);
		Assert.Equal(2, navigation.ModalStack.Count);
		Assert.Same(lowerPopupPage, navigation.ModalStack[0]);
		Assert.Equal([0, 0], closedCounts);
		Assert.False(lowerTask.IsCompleted);
		Assert.False(upperTask.IsCompleted);

		await upperPopup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await upperTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await lowerPopup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await lowerTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		Assert.Equal([1, 1], closedCounts);
	}

	// .NET MAUI's NavigationPage on iOS and Mac Catalyst cancels a PopAsync that waited for a navigation that failed (TaskCanceledException), and CloseAsync lets an
	// OperationCanceledException through; the tap command runs as async void, so it must not let that reach the app, and the popup it could not close must stay usable
	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task TapOutsideOfPopup_ShouldNotThrowAndKeepThePopupOpen_WhenNavigationCancelsThePop()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
		var uiThread = new SingleThreadedSynchronizationContext();

		// PopModalAsync raises Window.ModalPopping before it removes the page, so an exception of the handler is an exception of PopModalAsync
		window.ModalPopping += CancelPop;
		try
		{
			TapOutsideOfPopupOn(uiThread, popupPage);
			await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);
		}
		finally
		{
			window.ModalPopping -= CancelPop;
		}

		Assert.Empty(uiThread.UnhandledExceptions);
		Assert.Same(popupPage, Assert.Single(navigation.ModalStack));
		Assert.False(showPopupTask.IsCompleted);
		Assert.Equal(0, closedCount);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);

		TapOutsideOfPopupOn(uiThread, popupPage);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(navigation.ModalStack);
		Assert.Empty(uiThread.UnhandledExceptions);

		static void CancelPop(object? sender, ModalPoppingEventArgs e) => throw new TaskCanceledException();
	}

	// A Window.ModalPopping or Application.ModalPopping handler that sets Cancel, or a Shell.Navigating handler that cancels, makes .NET MAUI return from the pop without popping
	// and without an exception; CloseAsync must not wait for a pop that never comes while it holds the semaphore that every popup of the app needs
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(RootPageType.ContentPage, NavigationCancellation.WindowModalPopping, false)]
	[InlineData(RootPageType.ContentPage, NavigationCancellation.WindowModalPopping, true)]
	[InlineData(RootPageType.ContentPage, NavigationCancellation.ApplicationModalPopping, false)]
	[InlineData(RootPageType.NavigationPage, NavigationCancellation.WindowModalPopping, false)]
	[InlineData(RootPageType.Shell, NavigationCancellation.WindowModalPopping, false)]
	[InlineData(RootPageType.Shell, NavigationCancellation.ShellNavigating, false)]
	[InlineData(RootPageType.Shell, NavigationCancellation.ShellNavigating, true)]
	public async Task CloseAsync_ShouldThrowOperationCanceledExceptionAndKeepThePopupOpen_WhenTheAppCancelsThePop(RootPageType rootPageType, NavigationCancellation cancellation, bool closeWithClosePopupAsync)
	{
		var navigation = SetRootPage(rootPageType);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = await WaitForSinglePopupPageAsync(navigation);

		using (new NavigationCanceler(cancellation))
		{
			var closeTask = closeWithClosePopupAsync
				? navigation.ClosePopupAsync(CancellationToken.None)
				: popup.CloseAsync(CancellationToken.None);

			await Assert.ThrowsAsync<OperationCanceledException>(() => closeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
		}

		Assert.Same(popupPage, Assert.Single(navigation.ModalStack));
		Assert.Single(popupPage.Content.TapGestureGestureOverlay.GestureRecognizers);
		Assert.False(showPopupTask.IsCompleted);
		Assert.Equal(0, closedCount);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);

		await popup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(navigation.ModalStack);
	}

	// PopModalAsync removes the whole modal NavigationPage of a PopupPage that is its only page, so ModalPopping reports the NavigationPage
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(RootPageType.ContentPage, NavigationCancellation.WindowModalPopping)]
	[InlineData(RootPageType.Shell, NavigationCancellation.WindowModalPopping)]
	[InlineData(RootPageType.Shell, NavigationCancellation.ShellNavigating)]
	public async Task CloseAsync_ShouldThrowOperationCanceledExceptionAndKeepThePopupOpen_WhenTheAppCancelsThePopOfTheModalNavigationPageThatContainsOnlyThePopup(RootPageType rootPageType, NavigationCancellation cancellation)
	{
		var navigation = SetRootPage(rootPageType);
		var popupPage = new PopupPage(new Popup(), PopupOptions.Empty);
		var closedCount = 0;
		popupPage.PopupClosed += (_, _) => closedCount++;
		var modalNavigationPage = new NavigationPage(popupPage);
		await navigation.PushModalAsync(modalNavigationPage, false);

		using (new NavigationCanceler(cancellation))
		{
			await Assert.ThrowsAsync<OperationCanceledException>(() => popupPage.CloseAsync(new PopupResult(false), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
		}

		Assert.Same(modalNavigationPage, Assert.Single(navigation.ModalStack));
		Assert.Equal(0, closedCount);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);

		await popupPage.CloseAsync(new PopupResult(false), TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.Equal(1, closedCount);
		Assert.Empty(navigation.ModalStack);
	}

	// The tap command and the Back button run as async void: a pop that the app cancels must neither crash the app nor leave the popup unusable
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(RootPageType.ContentPage, NavigationCancellation.WindowModalPopping)]
	[InlineData(RootPageType.ContentPage, NavigationCancellation.ApplicationModalPopping)]
	[InlineData(RootPageType.Shell, NavigationCancellation.ShellNavigating)]
	public async Task TapOutsideOfPopup_ShouldNotThrowAndKeepThePopupOpen_WhenTheAppCancelsThePop(RootPageType rootPageType, NavigationCancellation cancellation)
	{
		var navigation = SetRootPage(rootPageType);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = await WaitForSinglePopupPageAsync(navigation);
		var uiThread = new SingleThreadedSynchronizationContext();

		using (new NavigationCanceler(cancellation))
		{
			TapOutsideOfPopupOn(uiThread, popupPage);
			await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);
		}

		Assert.Empty(uiThread.UnhandledExceptions);
		Assert.Same(popupPage, Assert.Single(navigation.ModalStack));
		Assert.False(showPopupTask.IsCompleted);
		Assert.Equal(0, closedCount);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);

		TapOutsideOfPopupOn(uiThread, popupPage);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(navigation.ModalStack);
		Assert.Empty(uiThread.UnhandledExceptions);
	}

	// A Shell.Navigating handler that cancels makes Shell.GoToAsync, and a PushModalAsync that a Shell sends through it, return without pushing and without an exception;
	// ShowPopupAsync must not wait for a popup that is never displayed
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ShowPopupAsync_ShouldThrowOperationCanceledExceptionAndShowNothing_WhenShellNavigatingCancelsThePush(bool showWithShellRoute)
	{
		var navigation = SetRootPage(RootPageType.Shell);
		var shell = Assert.IsType<Shell>(Application.Current?.Windows[0].Page);
		var popup = new Popup();
		var openedCount = 0;
		var closedCount = 0;
		popup.Opened += (_, _) => openedCount++;
		popup.Closed += (_, _) => closedCount++;

		using (new NavigationCanceler(NavigationCancellation.ShellNavigating))
		{
			var showPopupTask = showWithShellRoute
				? shell.ShowPopupAsync(popup, PopupOptions.Empty, token: TestContext.Current.CancellationToken)
				: navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);

			await Assert.ThrowsAsync<OperationCanceledException>(() => showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
		}

		Assert.Empty(navigation.ModalStack);
		Assert.Equal(0, openedCount);
		Assert.Equal(0, closedCount);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);

		var nextPopup = new Popup();
		var nextShowPopupTask = navigation.ShowPopupAsync(nextPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		await WaitForSinglePopupPageAsync(navigation);
		await nextPopup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		var result = await nextShowPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Empty(navigation.ModalStack);
	}

	// ShowPopup returns before the popup is displayed, so nothing could catch the exception of a push that a Shell.Navigating handler canceled
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ShowPopup_ShouldNotThrowAndShowNothing_WhenShellNavigatingCancelsThePush(bool showWithShellRoute)
	{
		var navigation = SetRootPage(RootPageType.Shell);
		var shell = Assert.IsType<Shell>(Application.Current?.Windows[0].Page);
		var uiThread = new SingleThreadedSynchronizationContext();

		using (new NavigationCanceler(NavigationCancellation.ShellNavigating))
		{
			RunOn(uiThread, () =>
			{
				if (showWithShellRoute)
				{
					shell.ShowPopup(new Popup(), PopupOptions.Empty);
				}
				else
				{
					navigation.ShowPopup(new Popup(), PopupOptions.Empty);
				}
			});
			await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);
		}

		Assert.Empty(uiThread.UnhandledExceptions);
		Assert.Empty(navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);
	}

	// A static IPopupOptions (PopupOptions.Empty) outlives the PopupPage that subscribes to it, and Shell routing keeps the route of the popup until ShowPopupAsync ends.
	// Shell.ShowPopupAsync only: when it is canceled, a PushModalAsync that a Shell sends through Shell.GoToAsync leaves the page in the static implicit routes of .NET MAUI until the next Shell navigation completes
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task ShowPopupAsync_ShouldReleasePopupPageAndPopup_WhenShellNavigatingCancelsThePushOfShellShowPopupAsync()
	{
		SetRootPage(RootPageType.Shell);
		var shell = Assert.IsType<Shell>(Application.Current?.Windows[0].Page);

		Task<IPopupResult> showPopupTask;
		WeakReference popupReference;
		WeakReference popupPageReference;
		using (new NavigationCanceler(NavigationCancellation.ShellNavigating))
		{
			(showPopupTask, popupReference, popupPageReference) = ShowWithoutKeepingReferences(shell);
			await Assert.ThrowsAsync<OperationCanceledException>(() => showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
		}

		for (var i = 0; i < 10 && (popupReference.IsAlive || popupPageReference.IsAlive); i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.False(popupPageReference.IsAlive);
		Assert.False(popupReference.IsAlive);
	}

	// A page that is not in a Window yet keeps a modal page pushed on it, without a Parent, and .NET MAUI pushes that modal page once the page is attached: the push was not canceled
	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ShowPopupAsync_ShouldDisplayThePopupOnceThePageIsAttached_WhenThePageIsNotInAWindowYet(bool attachWithPushAsync)
	{
		var page = new ContentPage();
		var attachAsync = PrepareToAttach(page, attachWithPushAsync);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;

		var showPopupTask = page.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		await attachAsync();
		var window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");
		var popupPage = await WaitForSinglePopupPageAsync(window.Navigation);

		Assert.False(showPopupTask.IsCompleted);
		Assert.Single(popupPage.Content.TapGestureGestureOverlay.GestureRecognizers);

		var uiThread = new SingleThreadedSynchronizationContext();
		TapOutsideOfPopupOn(uiThread, popupPage);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(window.Navigation.ModalStack);
		Assert.Empty(uiThread.UnhandledExceptions);
	}

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ShowPopup_ShouldDisplayThePopupOnceThePageIsAttached_WhenThePageIsNotInAWindowYet(bool attachWithPushAsync)
	{
		var page = new ContentPage();
		var attachAsync = PrepareToAttach(page, attachWithPushAsync);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var uiThread = new SingleThreadedSynchronizationContext();

		RunOn(uiThread, () => page.ShowPopup(popup, PopupOptions.Empty));
		await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);
		await attachAsync();
		var window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");
		var popupPage = await WaitForSinglePopupPageAsync(window.Navigation);

		Assert.Single(popupPage.Content.TapGestureGestureOverlay.GestureRecognizers);

		await popup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);

		Assert.Equal(1, closedCount);
		Assert.Empty(window.Navigation.ModalStack);
		Assert.Empty(uiThread.UnhandledExceptions);
	}

	// A Shell that is not in a Window yet keeps the PopupPage of Shell.ShowPopupAsync on its ModalStack, without a Parent, and pushes it once the Shell is attached
	[Fact(Timeout = (int)TestDuration.Long)]
	public async Task ShowPopupAsync_ShouldDisplayThePopupOnceTheShellIsAttached_WhenTheShellIsNotInAWindowYet()
	{
		var window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");
		window.Page = new ContentPage();
		var shell = new Shell();
		shell.Items.Add(new ContentPage());
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;

		var showPopupTask = shell.ShowPopupAsync(popup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);
		window.Page = shell;
		var popupPage = await WaitForSinglePopupPageAsync(window.Navigation);

		Assert.False(showPopupTask.IsCompleted);
		Assert.Single(popupPage.Content.TapGestureGestureOverlay.GestureRecognizers);

		var uiThread = new SingleThreadedSynchronizationContext();
		TapOutsideOfPopupOn(uiThread, popupPage);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		await uiThread.WaitUntilIdleAsync(TestContext.Current.CancellationToken);

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(window.Navigation.ModalStack);
		Assert.Empty(uiThread.UnhandledExceptions);
	}

	protected override async ValueTask DisposeAsyncCore()
	{
		try
		{
			await base.DisposeAsyncCore();
		}
		finally
		{
			ReleaseNavigationSemaphoreHeldByCloseAsyncThatNeverCompleted();
		}
	}

	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public async Task TryShowPopupAsync_ShouldReturnDismissedPopupResult_WhenModalIsPoppedWithoutCloseAsync(RootPageType rootPageType)
	{
		var navigation = SetRootPage(rootPageType);

		var showPopupTask = navigation.TryShowPopupAsync<string>(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));

		await navigation.PopModalAsync(false);
		var resultOrException = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.True(Assert.IsType<IPopupResult<string>>(resultOrException.Value, exactMatch: false).WasDismissedByTappingOutsideOfPopup);
	}

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TryShowPopupAsync_ShouldReturnOperationCanceledExceptionAndShowNothing_WhenShellNavigatingCancelsThePush(bool showWithShellRoute)
	{
		var navigation = SetRootPage(RootPageType.Shell);
		var shell = Assert.IsType<Shell>(Application.Current?.Windows[0].Page);

		PopupResultOrException resultOrException;
		using (new NavigationCanceler(NavigationCancellation.ShellNavigating))
		{
			var showPopupTask = showWithShellRoute
				? shell.TryShowPopupAsync(new Popup(), PopupOptions.Empty, token: TestContext.Current.CancellationToken)
				: navigation.TryShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
			resultOrException = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		}

		Assert.IsType<OperationCanceledException>(resultOrException.Value, exactMatch: false);
		Assert.Empty(navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);
	}

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(RootPageType.ContentPage, NavigationCancellation.WindowModalPopping)]
	[InlineData(RootPageType.Shell, NavigationCancellation.ShellNavigating)]
	public async Task TryClosePopupAsync_ShouldReturnOperationCanceledExceptionAndKeepThePopupOpen_WhenTheAppCancelsThePop(RootPageType rootPageType, NavigationCancellation cancellation)
	{
		var navigation = SetRootPage(rootPageType);
		var showPopupTask = navigation.TryShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = await WaitForSinglePopupPageAsync(navigation);

		PopupResultOrException closeResultOrException;
		using (new NavigationCanceler(cancellation))
		{
			closeResultOrException = await navigation.TryClosePopupAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		}

		Assert.IsType<OperationCanceledException>(closeResultOrException.Value, exactMatch: false);
		Assert.Same(popupPage, Assert.Single(navigation.ModalStack));
		Assert.False(showPopupTask.IsCompleted);

		var finalClose = await navigation.TryClosePopupAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		Assert.IsType<IPopupResult>(finalClose.Value, exactMatch: false);
		Assert.IsType<IPopupResult>((await showPopupTask).Value, exactMatch: false);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task TryClosePopupAsync_ShouldReturnPopupNotFoundException_WhenPopupIsAlreadyClosed()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var showPopupTask = navigation.TryShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		await WaitForSinglePopupPageAsync(navigation);

		var firstClose = await navigation.TryClosePopupAsync(TestContext.Current.CancellationToken);
		var secondClose = await navigation.TryClosePopupAsync(TestContext.Current.CancellationToken);

		Assert.IsType<IPopupResult>(firstClose.Value, exactMatch: false);
		Assert.IsType<PopupNotFoundException>(secondClose.Value);
		Assert.IsType<IPopupResult>((await showPopupTask).Value, exactMatch: false);
	}

	[Theory(Timeout = (int)TestDuration.Long)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.Shell)]
	public async Task TryClosePopupAsync_ShouldReturnTheSameResultFromBothCalls_WhenCalledTwiceConcurrently(RootPageType rootPageType)
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var showPopupTask = navigation.TryShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		await WaitForSinglePopupPageAsync(navigation);
		var navigationSemaphore = GetNavigationSemaphore();
		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		var firstCloseTask = navigation.TryClosePopupAsync(TestContext.Current.CancellationToken);
		var secondCloseTask = navigation.TryClosePopupAsync(TestContext.Current.CancellationToken);

		// Act
		navigationSemaphore.Release();
		var resultsOrExceptions = await Task.WhenAll(firstCloseTask, secondCloseTask).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		// Assert
		var result = (await showPopupTask).Value;
		Assert.IsType<IPopupResult>(result, exactMatch: false);
		Assert.All(resultsOrExceptions, resultOrException => Assert.Same(result, resultOrException.Value));
		Assert.Empty(navigation.ModalStack);
	}

	// MAUI leaves a removed PopupPage connected on some paths, and destroying its window disposes the services that its handlers and the Popup's handlers use
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_ShouldDisconnectThePopupPageAndThePopup_WhenThePopupIsOpen()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var window = GetFirstWindow();
		var popupContent = new ContentView();
		var popup = new Popup { Content = popupContent };
		var popupPage = new PopupPage(popup, new PopupOptions());
		await popupPage.ShowAsync(navigation, TestContext.Current.CancellationToken);
		var border = popupPage.Content.PopupBorder;
		CreateViewHandler<MockPageHandler>(popupPage);
		CreateViewHandler<MockPageHandler>(popupPage.Content);
		CreateViewHandler<MockPageHandler>(popupPage.Content.TapGestureGestureOverlay);
		CreateViewHandler<MockPageHandler>(border);
		CreateViewHandler<MockPageHandler>(popup);
		CreateViewHandler<MockPageHandler>(popupContent);
		var shadow = border.Shadow;

		((IWindow)window).Destroying();

		Assert.Null(popupPage.Handler);
		Assert.Null(popupPage.Content.Handler);
		Assert.Null(popupPage.Content.TapGestureGestureOverlay.Handler);
		Assert.Null(border.Handler);
		Assert.Null(popup.Handler);
		Assert.Null(popupContent.Handler);
		Assert.Same(shadow, border.Shadow);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_ShouldKeepTheHandlersOfThePopup_WhenItsDisconnectPolicyIsManual()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var window = GetFirstWindow();
		var popupContent = new ContentView();
		var popup = new Popup { Content = popupContent };
		HandlerProperties.SetDisconnectPolicy(popup, HandlerDisconnectPolicy.Manual);
		var popupPage = new PopupPage(popup, new PopupOptions());
		await popupPage.ShowAsync(navigation, TestContext.Current.CancellationToken);
		CreateViewHandler<MockPageHandler>(popupPage.Content.PopupBorder);
		var popupHandler = CreateViewHandler<MockPageHandler>(popup);
		var popupContentHandler = CreateViewHandler<MockPageHandler>(popupContent);

		((IWindow)window).Destroying();

		Assert.Null(popupPage.Content.PopupBorder.Handler);
		Assert.Same(popupHandler, popup.Handler);
		Assert.Same(popupContentHandler, popupContent.Handler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_ShouldDisconnectThePopupBorderAndThePopup_WhenThePageOfTheWindowReplacedThePopup()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var window = GetFirstWindow();
		var popup = new Popup();
		var showPopupTask = navigation.ShowPopupAsync(popup, new PopupOptions(), TestContext.Current.CancellationToken);
		var popupPage = await WaitForSinglePopupPageAsync(navigation);
		var border = popupPage.Content.PopupBorder;
		var borderHandler = CreateViewHandler<MockPageHandler>(border);
		var popupHandler = CreateViewHandler<MockPageHandler>(popup);

		window.Page = new ContentPage();
		await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		Assert.Same(borderHandler, border.Handler);
		Assert.Same(popupHandler, popup.Handler);

		((IWindow)window).Destroying();

		Assert.Null(border.Handler);
		Assert.Null(popup.Handler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_ShouldDisconnectThePopupBorderAndThePopup_WhenShellSwitchesToAnotherShellElement()
	{
		var shell = SetRootPageToShellWithTwoItems();
		var window = GetFirstWindow();
		var popup = new Popup();
		var showPopupTask = shell.ShowPopupAsync(popup, new PopupOptions(), token: TestContext.Current.CancellationToken);
		var popupPage = await WaitForSinglePopupPageAsync(shell.Navigation);
		var border = popupPage.Content.PopupBorder;
		var borderHandler = CreateViewHandler<MockPageHandler>(border);
		var popupHandler = CreateViewHandler<MockPageHandler>(popup);

		await shell.GoToAsync("//second");
		await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		Assert.Same(borderHandler, border.Handler);
		Assert.Same(popupHandler, popup.Handler);

		((IWindow)window).Destroying();

		Assert.Null(border.Handler);
		Assert.Null(popup.Handler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task CloseAsync_ShouldKeepThePopupUnchanged_WhenShellThrowsArgumentExceptionAndThePopupStaysOnTheModalStack()
	{
		var navigation = SetRootPage(RootPageType.Shell);
		var window = GetFirstWindow();
		var shell = Assert.IsType<Shell>(window.Page);
		var popup = new Popup();
		var showPopupTask = navigation.ShowPopupAsync(popup, new PopupOptions(), TestContext.Current.CancellationToken);
		var popupPage = await WaitForSinglePopupPageAsync(navigation);
		var border = popupPage.Content.PopupBorder;
		var borderHandler = CreateViewHandler<MockPageHandler>(border);
		var popupHandler = CreateViewHandler<MockPageHandler>(popup);
		var shadow = border.Shadow;
		var shape = border.StrokeShape;

		shell.Navigating += ThrowArgumentException;
		try
		{
			await popup.CloseAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		}
		finally
		{
			shell.Navigating -= ThrowArgumentException;
		}

		Assert.Contains(popupPage, navigation.ModalStack);
		Assert.Same(borderHandler, border.Handler);
		Assert.Same(popupHandler, popup.Handler);
		Assert.Same(shadow, border.Shadow);
		Assert.Same(shape, border.StrokeShape);

		((IWindow)window).Destroying();

		Assert.Null(border.Handler);
		Assert.Null(popup.Handler);
		await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		static void ThrowArgumentException(object? sender, ShellNavigatingEventArgs e) => throw new ArgumentException("Shell cannot navigate");
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_ShouldNotDisconnectThePopup_WhenTheAppCanceledThePush()
	{
		SetRootPage(RootPageType.Shell);
		var window = GetFirstWindow();
		var shell = Assert.IsType<Shell>(window.Page);
		var popup = new Popup();
		var popupPage = new PopupPage(popup, new PopupOptions());

		using (new NavigationCanceler(NavigationCancellation.ShellNavigating))
		{
			await Assert.ThrowsAsync<OperationCanceledException>(() => popupPage.ShowAsync(shell.Navigation, TestContext.Current.CancellationToken));
		}

		var border = popupPage.Content.PopupBorder;
		var borderHandler = CreateViewHandler<MockPageHandler>(border);
		var popupHandler = CreateViewHandler<MockPageHandler>(popup);

		((IWindow)window).Destroying();

		Assert.Same(borderHandler, border.Handler);
		Assert.Same(popupHandler, popup.Handler);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_ShouldOnlyDisconnectThePopupsOfThatWindow()
	{
		SetRootPage(RootPageType.ContentPage);
		var application = Application.Current ?? throw new InvalidOperationException("Unable to locate Application");
		var firstWindow = GetFirstWindow();
		var secondWindow = new Window(new ContentPage());
		application.OpenWindow(secondWindow);
		var popup = new Popup();
		var popupPage = new PopupPage(popup, new PopupOptions());
		await popupPage.ShowAsync(secondWindow.Page?.Navigation ?? throw new InvalidOperationException("Unable to locate Navigation page"), TestContext.Current.CancellationToken);
		var border = popupPage.Content.PopupBorder;
		var borderHandler = CreateViewHandler<MockPageHandler>(border);
		var popupHandler = CreateViewHandler<MockPageHandler>(popup);

		((IWindow)firstWindow).Destroying();

		Assert.Same(borderHandler, border.Handler);
		Assert.Same(popupHandler, popup.Handler);

		((IWindow)secondWindow).Destroying();

		Assert.Null(border.Handler);
		Assert.Null(popup.Handler);
	}

	// A regression check, not a proof of the Window.Destroying hook: .NET MAUI disconnects a page when PopModalAsync pops it, so this passes without the hook too
	[Theory(Timeout = (int)TestDuration.Short)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public async Task WindowDestroying_ShouldDisconnectThePopup_WhenModalIsPoppedWithoutCloseAsync(RootPageType rootPageType)
	{
		var navigation = SetRootPage(rootPageType);
		var window = GetFirstWindow();
		var popup = new Popup();
		var showPopupTask = navigation.ShowPopupAsync(popup, new PopupOptions(), TestContext.Current.CancellationToken);
		var popupPage = await WaitForSinglePopupPageAsync(navigation);
		var border = popupPage.Content.PopupBorder;
		CreateViewHandler<MockPageHandler>(border);
		CreateViewHandler<MockPageHandler>(popup);

		await navigation.PopModalAsync();
		await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		((IWindow)window).Destroying();

		Assert.Null(border.Handler);
		Assert.Null(popup.Handler);
	}

	// A regression check for showing the Popup again, not a proof of the Window.Destroying hook: it creates no handlers, so it passes without the hook too
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_ShouldLetTheSamePopupBeShownInAnotherWindow()
	{
		const string expectedResult = "Closed";
		var navigation = SetRootPage(RootPageType.ContentPage);
		var application = Application.Current ?? throw new InvalidOperationException("Unable to locate Application");
		var firstWindow = GetFirstWindow();
		var popup = new Popup<string>();
		var firstShowPopupTask = navigation.ShowPopupAsync<string>(popup, new PopupOptions(), TestContext.Current.CancellationToken);
		await WaitForSinglePopupPageAsync(navigation);
		await popup.CloseAsync(expectedResult, TestContext.Current.CancellationToken);
		await firstShowPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		((IWindow)firstWindow).Destroying();

		var secondWindow = new Window(new ContentPage());
		application.OpenWindow(secondWindow);
		var secondNavigation = secondWindow.Page?.Navigation ?? throw new InvalidOperationException("Unable to locate Navigation page");
		var secondShowPopupTask = secondNavigation.ShowPopupAsync<string>(popup, new PopupOptions(), TestContext.Current.CancellationToken);
		var secondPopupPage = await WaitForSinglePopupPageAsync(secondNavigation);
		await popup.CloseAsync(expectedResult, TestContext.Current.CancellationToken);
		var result = await secondShowPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		Assert.Equal(expectedResult, result.Result);
		Assert.Same(popup, secondPopupPage.Content.PopupBorder.Content);
	}

	// The first window's Border still lists the Popup as a logical child, but the Popup's handler belongs to the window that shows it now
	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_ShouldKeepTheHandlerOfThePopup_WhenAnotherWindowShowsTheSamePopup()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);
		var application = Application.Current ?? throw new InvalidOperationException("Unable to locate Application");
		var firstWindow = GetFirstWindow();
		var popup = new Popup();
		var firstShowPopupTask = navigation.ShowPopupAsync(popup, new PopupOptions(), TestContext.Current.CancellationToken);
		var firstPopupPage = await WaitForSinglePopupPageAsync(navigation);
		CreateViewHandler<MockPageHandler>(firstPopupPage.Content.PopupBorder);
		CreateViewHandler<MockPageHandler>(popup);
		firstWindow.Page = new ContentPage();
		await firstShowPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

		var secondWindow = new Window(new ContentPage());
		application.OpenWindow(secondWindow);
		var secondNavigation = secondWindow.Page?.Navigation ?? throw new InvalidOperationException("Unable to locate Navigation page");
		var secondShowPopupTask = secondNavigation.ShowPopupAsync(popup, new PopupOptions(), TestContext.Current.CancellationToken);
		await WaitForSinglePopupPageAsync(secondNavigation);
		var popupHandlerOfSecondWindow = CreateViewHandler<MockPageHandler>(popup);

		((IWindow)firstWindow).Destroying();

		Assert.Null(firstPopupPage.Content.PopupBorder.Handler);
		Assert.Same(popupHandlerOfSecondWindow, popup.Handler);

		await popup.CloseAsync(TestContext.Current.CancellationToken);
		await secondShowPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
	}

	[Fact(Timeout = (int)TestDuration.Short)]
	public async Task WindowDestroying_ShouldDisconnectThePopup_WhenItsPopupPageWasCollected()
	{
		var shell = SetRootPageToShellWithTwoItems();
		var window = GetFirstWindow();
		var popup = new Popup();
		var popupHandler = CreateViewHandler<MockPageHandler>(popup);

		var popupPageReference = await ShowAndSwitchShellItemWithoutKeepingThePopupPageAsync(shell, popup);

		for (var i = 0; i < 10 && popupPageReference.IsAlive; i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.False(popupPageReference.IsAlive);
		Assert.Same(popupHandler, popup.Handler);

		((IWindow)window).Destroying();

		Assert.Null(popup.Handler);
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task ShowPopupAsync_ShouldReleasePopupPageAndPopup_WhenThePopupIsClosedAndItsWindowStaysOpen()
	{
		var navigation = SetRootPage(RootPageType.ContentPage);

		var (popupReference, popupPageReference) = await ShowAndCloseWithoutKeepingReferencesAsync(navigation);

		for (var i = 0; i < 10 && (popupReference.IsAlive || popupPageReference.IsAlive); i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.False(popupPageReference.IsAlive);
		Assert.False(popupReference.IsAlive);
	}

	// Not inlined, so that no local of the test keeps the PopupPage alive
	[MethodImpl(MethodImplOptions.NoInlining)]
	static async Task<WeakReference> ShowAndSwitchShellItemWithoutKeepingThePopupPageAsync(Shell shell, Popup popup)
	{
		var showPopupTask = shell.ShowPopupAsync(popup, new PopupOptions(), token: TestContext.Current.CancellationToken);
		var popupPageReference = new WeakReference(await WaitForSinglePopupPageAsync(shell.Navigation));

		await shell.GoToAsync("//second");
		await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		return popupPageReference;
	}

	// Not inlined, so that no local of the test keeps the PopupPage or the Popup alive
	[MethodImpl(MethodImplOptions.NoInlining)]
	static async Task<(WeakReference PopupReference, WeakReference PopupPageReference)> ShowAndCloseWithoutKeepingReferencesAsync(INavigation navigation)
	{
		var popup = new Popup();
		var showPopupTask = navigation.ShowPopupAsync(popup, new PopupOptions(), TestContext.Current.CancellationToken);
		var popupPageReference = new WeakReference(await WaitForSinglePopupPageAsync(navigation));
		CreateViewHandler<MockPageHandler>(popup);

		await popup.CloseAsync(TestContext.Current.CancellationToken);
		await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
		return (new WeakReference(popup), popupPageReference);
	}

	static Shell SetRootPageToShellWithTwoItems()
	{
		var shell = new Shell();
		shell.Items.Add(new ShellContent { Route = "first", Content = new ContentPage() });
		shell.Items.Add(new ShellContent { Route = "second", Content = new ContentPage() });
		GetFirstWindow().Page = shell;
		return shell;
	}

	// A CloseAsync that never completes keeps the static semaphore of PopupPage, so every popup test that ran after a failed one would fail in its own arrange step
	static void ReleaseNavigationSemaphoreHeldByCloseAsyncThatNeverCompleted()
	{
		var navigationSemaphore = GetNavigationSemaphore();
		if (navigationSemaphore.CurrentCount == 0)
		{
			navigationSemaphore.Release();
		}
	}

	static SemaphoreSlim GetNavigationSemaphore() =>
		(SemaphoreSlim?)typeof(PopupPage).GetField("navigationSemaphoreSlim", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null)
		?? throw new InvalidOperationException("PopupPage.navigationSemaphoreSlim was not found");

	// The async void command lambda captures the SynchronizationContext that is current when the command executes
	static void TapOutsideOfPopupOn(SynchronizationContext uiThread, PopupPage popupPage) => RunOn(uiThread, () => Assert.True(popupPage.TryExecuteTapOutsideOfPopupCommand()));

	// .NET MAUI's modal navigation is not thread-safe: without a UI thread, its continuations would run on several threads at once.
	// RunOnUIThread would never return, because it waits for every async void method, and a NavigationPage with a mocked handler starts one that never ends
	static async Task RunOnUIThreadAsync(Func<Task> runTest)
	{
		var uiThread = new SingleThreadedSynchronizationContext();
		var startedSource = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
		uiThread.Post(_ => startedSource.SetResult(runTest()), null);

		await startedSource.Task.Unwrap();
		Assert.Empty(uiThread.UnhandledExceptions);
	}

	// An async void method captures the SynchronizationContext that is current when it starts, and posts its exception there
	static void RunOn(SynchronizationContext uiThread, Action action)
	{
		var originalSynchronizationContext = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(uiThread);
		try
		{
			action();
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(originalSynchronizationContext);
		}
	}

	PlatformThatPresentsModalPagesSlowly UsePlatformThatPresentsModalPagesSlowly(Window window)
	{
		var platform = new PlatformThatPresentsModalPagesSlowly();
		CreateViewHandler<MockPageHandler>(window.Page ?? throw new InvalidOperationException("The Window has no page"));
		window.Handler = new WindowHandlerWithModalNavigationPlatform(ServiceProvider, platform);
		return platform;
	}

	static Window GetFirstWindow() => Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");

	// A Shell pushes a popup only after awaiting, so the PopupPage is not on the ModalStack yet when ShowPopupAsync returns its Task
	static async Task<PopupPage> WaitForSinglePopupPageAsync(INavigation navigation)
	{
		for (var i = 0; i < 200 && navigation.ModalStack.Count == 0; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		return Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
	}

	// Not inlined, so that no local of the test keeps the PopupPage or the Popup alive; the PopupPage is never pushed, so it is found through the parents of the Popup
	[MethodImpl(MethodImplOptions.NoInlining)]
	static (Task<IPopupResult> ShowPopupTask, WeakReference PopupReference, WeakReference PopupPageReference) ShowWithoutKeepingReferences(Shell shell)
	{
		var popup = new Popup();
		var showPopupTask = shell.ShowPopupAsync(popup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);

		Element? popupPage = popup;
		while (popupPage is not null and not PopupPage)
		{
			popupPage = popupPage.Parent;
		}

		return (showPopupTask, new WeakReference(popup), new WeakReference(popupPage ?? throw new InvalidOperationException("The PopupPage of the Popup was not found")));
	}

	// The root page must not contain page, so that page stays outside the Window until the returned attach runs
	static Func<Task> PrepareToAttach(ContentPage page, bool attachWithPushAsync)
	{
		var window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");

		if (attachWithPushAsync)
		{
			var navigationPage = new NavigationPage(new ContentPage());
			window.Page = navigationPage;
			return () => navigationPage.PushAsync(page, false);
		}

		window.Page = new ContentPage();
		return () =>
		{
			window.Page = page;
			return Task.CompletedTask;
		};
	}

	static Task RemoveFromNavigationPageAsync(NavigationPage navigationPage, PopupPage popupPage, NavigationPageRemoval removal)
	{
		switch (removal)
		{
			case NavigationPageRemoval.PopAsync:
				return navigationPage.Navigation.PopAsync(false);
			case NavigationPageRemoval.RemovePage:
				navigationPage.Navigation.RemovePage(popupPage);
				return Task.CompletedTask;
			case NavigationPageRemoval.PopToRootAsync:
				return navigationPage.Navigation.PopToRootAsync(false);
			default:
				throw new NotSupportedException($"{removal} is not supported");
		}
	}

	// The unit test environment has no NavigationPage handler, so PushAsync does not raise NavigatedTo, which starts the observation of the PopupPage.
	// The constructors of the event arguments are internal to .NET MAUI, and PopupPage does not read them
	static void RaiseNavigatedTo(PopupPage popupPage)
	{
		var onNavigatedTo = typeof(Page).GetMethod("OnNavigatedTo", BindingFlags.Instance | BindingFlags.NonPublic)
			?? throw new InvalidOperationException("Page.OnNavigatedTo was not found");
		onNavigatedTo.Invoke(popupPage, [RuntimeHelpers.GetUninitializedObject(typeof(NavigatedToEventArgs))]);
	}

	// Not inlined, so that no local of the test keeps the PopupPage or the Popup alive
	[MethodImpl(MethodImplOptions.NoInlining)]
	static async Task<(Task<IPopupResult> ShowPopupTask, WeakReference PopupReference, WeakReference PopupPageReference)> ShowAndDismissWithoutKeepingReferencesAsync(INavigation navigation)
	{
		var popup = new Popup();
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPageReference = new WeakReference(Assert.Single(navigation.ModalStack));

		await navigation.PopModalAsync(false);
		return (showPopupTask, new WeakReference(popup), popupPageReference);
	}

	static async Task<(INavigation Navigation, NavigationPage ModalNavigationPage, Popup Popup, Task<IPopupResult> ShowPopupTask, Func<int> ClosedCount)> ShowOnePopupOnTopOfAModalNavigationPageAsync(RootPageType rootPageType)
	{
		var navigation = SetRootPage(rootPageType);
		var modalNavigationPage = new NavigationPage(new ContentPage());
		await navigation.PushModalAsync(modalNavigationPage, false);

		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);

		for (var i = 0; i < 200 && CountPopupPages(navigation, modalNavigationPage) < 1; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.Equal(1, CountPopupPages(navigation, modalNavigationPage));
		return (navigation, modalNavigationPage, popup, showPopupTask, () => closedCount);
	}

	static async Task<(INavigation Navigation, NavigationPage ModalNavigationPage, Popup LowerPopup, Popup UpperPopup, Task<IPopupResult> LowerTask, Task<IPopupResult> UpperTask)> ShowTwoPopupsOnTopOfAModalNavigationPageAsync(RootPageType rootPageType)
	{
		var navigation = SetRootPage(rootPageType);
		var modalNavigationPage = new NavigationPage(new ContentPage());
		await navigation.PushModalAsync(modalNavigationPage, false);

		var lowerPopup = new Popup();
		var upperPopup = new Popup();
		var lowerTask = navigation.ShowPopupAsync(lowerPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var upperTask = navigation.ShowPopupAsync(upperPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);

		for (var i = 0; i < 200 && CountPopupPages(navigation, modalNavigationPage) < 2; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.Equal(2, CountPopupPages(navigation, modalNavigationPage));
		return (navigation, modalNavigationPage, lowerPopup, upperPopup, lowerTask, upperTask);
	}

	static int CountPopupPages(INavigation navigation, NavigationPage modalNavigationPage) =>
		navigation.ModalStack.OfType<PopupPage>().Count() + modalNavigationPage.Navigation.NavigationStack.OfType<PopupPage>().Count();

	// Pushes the PopupPage into the modal NavigationPage the way .NET MAUI does for a popup shown on top of one, which raises no NavigatedTo in the unit test environment
	sealed class PushesIntoNavigationPage(NavigationPage navigationPage) : INavigation
	{
		readonly INavigation navigation = navigationPage.Navigation;

		public IReadOnlyList<Page> NavigationStack => navigation.NavigationStack;

		public IReadOnlyList<Page> ModalStack => navigation.ModalStack;

		public void InsertPageBefore(Page page, Page before) => navigation.InsertPageBefore(page, before);

		public Task<Page> PopAsync() => navigation.PopAsync();

		public Task<Page> PopAsync(bool animated) => navigation.PopAsync(animated);

		public Task<Page> PopModalAsync() => navigation.PopModalAsync();

		public Task<Page> PopModalAsync(bool animated) => navigation.PopModalAsync(animated);

		public Task PopToRootAsync() => navigation.PopToRootAsync();

		public Task PopToRootAsync(bool animated) => navigation.PopToRootAsync(animated);

		public Task PushAsync(Page page) => navigation.PushAsync(page);

		public Task PushAsync(Page page, bool animated) => navigation.PushAsync(page, animated);

		public Task PushModalAsync(Page page) => navigation.PushAsync(page);

		public Task PushModalAsync(Page page, bool animated) => navigation.PushAsync(page, animated);

		public void RemovePage(Page page) => navigation.RemovePage(page);
	}

	// Cancels every navigation the way the handler of an app does, until it is disposed
	sealed class NavigationCanceler : IDisposable
	{
		readonly NavigationCancellation cancellation;
		readonly Application application;
		readonly Window window;
		readonly Shell? shell;

		public NavigationCanceler(NavigationCancellation cancellation)
		{
			this.cancellation = cancellation;
			application = Application.Current ?? throw new InvalidOperationException("Unable to locate Application");
			window = application.Windows[0];
			shell = window.Page as Shell;

			switch (cancellation)
			{
				case NavigationCancellation.WindowModalPopping:
					window.ModalPopping += CancelPop;
					break;
				case NavigationCancellation.ApplicationModalPopping:
					application.ModalPopping += CancelPop;
					break;
				case NavigationCancellation.ShellNavigating:
					(shell ?? throw new InvalidOperationException("The root page is not a Shell")).Navigating += CancelShellNavigation;
					break;
				default:
					throw new NotSupportedException($"{cancellation} is not supported");
			}
		}

		public void Dispose()
		{
			switch (cancellation)
			{
				case NavigationCancellation.WindowModalPopping:
					window.ModalPopping -= CancelPop;
					break;
				case NavigationCancellation.ApplicationModalPopping:
					application.ModalPopping -= CancelPop;
					break;
				case NavigationCancellation.ShellNavigating when shell is not null:
					shell.Navigating -= CancelShellNavigation;
					break;
			}
		}

		static void CancelPop(object? sender, ModalPoppingEventArgs e) => e.Cancel = true;

		static void CancelShellNavigation(object? sender, ShellNavigatingEventArgs e) => e.Cancel();
	}

	// Android and Windows report that they are ready for the next modal navigation only once the page they present has loaded, and .NET MAUI synchronizes its ModalStack with the platform then
	sealed class PlatformThatPresentsModalPagesSlowly : IModalNavigationPlatformFactory, IModalNavigationPlatform
	{
		IModalNavigationHost? host;
		Task dismissalTask = Task.CompletedTask;

		public bool IsReady { get; private set; } = true;

		public IModalNavigationPlatform CreateModalNavigationPlatform(IModalNavigationHost host)
		{
			this.host = host;
			return this;
		}

		public Task PushModalAsync(Page modal, bool animated)
		{
			IsReady = false;
			return Task.CompletedTask;
		}

		public Task PopModalAsync(Page modal, bool animated) => dismissalTask;

		public TaskCompletionSource HoldDismissals()
		{
			var dismissalSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			dismissalTask = dismissalSource.Task;
			return dismissalSource;
		}

		public void FinishPresenting()
		{
			IsReady = true;
			(host ?? throw new InvalidOperationException(".NET MAUI never asked for the platform")).RequestSync();
		}

		public void PageAttached()
		{
		}

		public void Dispose()
		{
		}
	}

	sealed class WindowHandlerWithModalNavigationPlatform(IServiceProvider services, IModalNavigationPlatformFactory modalNavigationPlatformFactory) : IElementHandler, IMauiContext, IServiceProvider
	{
		public object? PlatformView => null;

		public IElement? VirtualView { get; private set; }

		public IMauiContext MauiContext => this;

		public IServiceProvider Services => this;

		public IMauiHandlersFactory Handlers { get; } = services.GetRequiredService<IMauiHandlersFactory>();

		public object? GetService(Type serviceType) => serviceType == typeof(IModalNavigationPlatformFactory) ? modalNavigationPlatformFactory : services.GetService(serviceType);

		public void SetVirtualView(IElement view) => VirtualView = view;

		public void SetMauiContext(IMauiContext mauiContext)
		{
		}

		public void UpdateValue(string property)
		{
		}

		public void Invoke(string command, object? args = null)
		{
		}

		public void DisconnectHandler()
		{
		}
	}

	// Runs the posted callbacks one at a time, in order, like a UI thread: a continuation that is queued by a Release of the semaphore cannot run before the code that called Release has finished
	sealed class SingleThreadedSynchronizationContext : SynchronizationContext
	{
		readonly Lock gate = new();
		readonly Queue<(SendOrPostCallback Callback, object? State)> callbacks = new();
		bool isRunning;

		public ConcurrentQueue<Exception> UnhandledExceptions { get; } = new();

		public override void Post(SendOrPostCallback d, object? state)
		{
			lock (gate)
			{
				callbacks.Enqueue((d, state));
				if (isRunning)
				{
					return;
				}

				isRunning = true;
			}

			ThreadPool.QueueUserWorkItem(_ => Drain());
		}

		public async Task WaitUntilIdleAsync(CancellationToken token)
		{
			while (true)
			{
				lock (gate)
				{
					if (!isRunning)
					{
						return;
					}
				}

				await Task.Delay(10, token);
			}
		}

		void Drain()
		{
			SetSynchronizationContext(this);

			while (true)
			{
				(SendOrPostCallback Callback, object? State) next;
				lock (gate)
				{
					if (!callbacks.TryDequeue(out next))
					{
						isRunning = false;
						return;
					}
				}

				try
				{
					next.Callback(next.State);
				}
				catch (Exception ex)
				{
					UnhandledExceptions.Enqueue(ex);
				}
			}
		}
	}
}