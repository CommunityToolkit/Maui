using System.Reflection;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// The scenarios use .NET MAUI's own navigation of a Shell that is the root page of a Window: the platform files of PopupDismissedByNavigationTests host that Window.
// A popup shown with Shell.ShowPopupAsync is a Shell route, which .NET MAUI pushes onto the NavigationPage when the Shell shows a modal NavigationPage.
static class PopupDismissedByNavigationScenarios
{
	const int timeout = 5000;

	public static Shell CreateShell(out ContentPage firstPage)
	{
		firstPage = new ContentPage { Title = "First" };

		return new Shell
		{
			Items =
			{
				new ShellContent { Route = "first", Content = firstPage },
				new ShellContent { Route = "second", Content = new ContentPage { Title = "Second" } },
			}
		};
	}

	// Two popups on top of a modal NavigationPage were never closed: CloseAsync popped the whole NavigationPage, and ShowPopupAsync never completed.
	public static async Task CloseTwoPopupsOneAfterTheOther(Shell shell, bool closeWithClosePopupAsync, Func<NavigationPage, int?, Task> checkPlatformState)
	{
		var modalNavigationPage = new NavigationPage(new ContentPage { Title = "Modal" });
		await shell.Navigation.PushModalAsync(modalNavigationPage, false);
		// null: the platform state before any popup is shown
		await checkPlatformState(modalNavigationPage, null);

		var lowerPopup = CreatePopup("Lower");
		var upperPopup = CreatePopup("Upper");
		var lowerTask = shell.ShowPopupAsync(lowerPopup, CreateOptions(), token: CancellationToken.None);
		await AssertionExtensions.AssertEventually(() => CountPopupPages(modalNavigationPage) == 1, timeout: timeout, message: "The lower popup was never shown.");
		var upperTask = shell.ShowPopupAsync(upperPopup, CreateOptions(), token: CancellationToken.None);
		await AssertionExtensions.AssertEventually(() => CountPopupPages(modalNavigationPage) == 2, timeout: timeout, message: "The upper popup was never shown.");

		await Close(shell, upperPopup, closeWithClosePopupAsync);
		await upperTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		Assert.Equal(1, CountPopupPages(modalNavigationPage));
		Assert.Equal(2, modalNavigationPage.Navigation.NavigationStack.Count());
		await checkPlatformState(modalNavigationPage, 2);

		await Close(shell, lowerPopup, closeWithClosePopupAsync);
		await lowerTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		Assert.Equal(0, CountPopupPages(modalNavigationPage));
		Assert.Single(modalNavigationPage.Navigation.NavigationStack);
		Assert.Same(modalNavigationPage, Assert.Single(shell.Navigation.ModalStack));
		await checkPlatformState(modalNavigationPage, 1);

		// Closing the popups must leave Shell able to navigate: it neither throws nor keeps the routes of the closed popups
		await shell.GoToAsync("..").WaitAsync(TimeSpan.FromMilliseconds(timeout));
		Assert.Empty(shell.Navigation.ModalStack);
		Assert.DoesNotContain("PopupPage", shell.CurrentState.Location.OriginalString, StringComparison.Ordinal);
	}

	// Shell's GoToAsync("..") pops the PopupPage from the modal NavigationPage with ModalStack[^1].Navigation.PopAsync, which raises no Window.ModalPopped
	public static async Task CompleteWhenShellPopsThePopupFromTheModalNavigationPage(Shell shell, bool isOpenedRaised = true)
	{
		var modalNavigationPage = new NavigationPage(new ContentPage { Title = "Modal" });
		await shell.Navigation.PushModalAsync(modalNavigationPage, false);
		var popup = CreatePopup("Popup");
		var closedCount = 0;
		var hasOpened = false;
		popup.Closed += (_, _) => closedCount++;
		popup.Opened += (_, _) => hasOpened = true;

		var showPopupTask = shell.ShowPopupAsync(popup, CreateOptions(), token: CancellationToken.None);
		await AssertionExtensions.AssertEventually(() => CountPopupPages(modalNavigationPage) == 1 && (hasOpened || !isOpenedRaised), timeout: timeout, message: "The popup was never shown.");

		await shell.GoToAsync("..");
		var result = await showPopupTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.DoesNotContain("PopupPage", shell.CurrentState.Location.OriginalString, StringComparison.Ordinal);
		Assert.Same(modalNavigationPage, Assert.Single(shell.Navigation.ModalStack));
		Assert.Single(modalNavigationPage.Navigation.NavigationStack);
	}

	public static async Task CompleteWhenShellSwitchesToAnotherShellElement(Shell shell, bool isOpenedRaised = true)
	{
		var popup = CreatePopup("Popup");
		var closedCount = 0;
		var hasOpened = false;
		popup.Closed += (_, _) => closedCount++;
		popup.Opened += (_, _) => hasOpened = true;

		// Opened is raised when .NET MAUI reports that the PopupPage was navigated to. A Window without a handler never reports it, and the removal must be observed regardless
		var showPopupTask = shell.ShowPopupAsync(popup, CreateOptions(), token: CancellationToken.None);
		await AssertionExtensions.AssertEventually(() => shell.Navigation.ModalStack.OfType<PopupPage>().Count() == 1 && (hasOpened || !isOpenedRaised), timeout: timeout, message: "The popup was never shown.");

		await shell.GoToAsync("//second");
		var result = await showPopupTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(shell.Navigation.ModalStack);
	}

	public static async Task CompleteWhenOtherCodePopsTheModalPage(Shell shell)
	{
		var popup = CreatePopup("Popup");
		var closedCount = 0;
		var hasOpened = false;
		popup.Closed += (_, _) => closedCount++;
		popup.Opened += (_, _) => hasOpened = true;

		// Opened is raised when .NET MAUI reports that the PopupPage was navigated to, which is when the popup starts to watch for its removal by navigation
		var showPopupTask = shell.ShowPopupAsync(popup, CreateOptions(), token: CancellationToken.None);
		await AssertionExtensions.AssertEventually(() => shell.Navigation.ModalStack.OfType<PopupPage>().Count() == 1 && hasOpened, timeout: timeout, message: "The popup was never shown.");

		await shell.Navigation.PopModalAsync(false);
		var result = await showPopupTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));

		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(shell.Navigation.ModalStack);
	}

	// A CloseAsync that waited while ShowAsync pushed another popup above its popup popped that popup, and then waited forever for its own pop while it held the semaphore
	public static async Task CloseThatWaitedWhileAnotherPopupWasShownThrowsPopupBlockedException(Shell shell, bool onTopOfAModalNavigationPage)
	{
		NavigationPage? modalNavigationPage = null;
		if (onTopOfAModalNavigationPage)
		{
			modalNavigationPage = new NavigationPage(new ContentPage { Title = "Modal" });
			await shell.Navigation.PushModalAsync(modalNavigationPage, false);
		}

		int CountShownPopupPages() => modalNavigationPage is null
			? shell.Navigation.ModalStack.OfType<PopupPage>().Count()
			: CountPopupPages(modalNavigationPage);

		var lowerPopup = CreatePopup("Lower");
		var upperPopup = CreatePopup("Upper");
		var lowerTask = shell.ShowPopupAsync(lowerPopup, CreateOptions(), token: CancellationToken.None);
		await AssertionExtensions.AssertEventually(() => CountShownPopupPages() == 1, timeout: timeout, message: "The lower popup was never shown.");

		var navigationSemaphore = GetNavigationSemaphore();
		Assert.True(await navigationSemaphore.WaitAsync(timeout));
		Task<IPopupResult> upperTask;
		Task closeTask;
		try
		{
			// The semaphore is handed to its waiters in order, so ShowAsync pushes the upper popup before CloseAsync runs
			upperTask = shell.ShowPopupAsync(upperPopup, CreateOptions(), token: CancellationToken.None);
			closeTask = lowerPopup.CloseAsync();
		}
		finally
		{
			navigationSemaphore.Release();
		}

		await Assert.ThrowsAsync<PopupBlockedException>(() => closeTask.WaitAsync(TimeSpan.FromMilliseconds(timeout)));
		await AssertionExtensions.AssertEventually(() => CountShownPopupPages() == 2, timeout: timeout, message: "The upper popup was never shown.");
		Assert.False(lowerTask.IsCompleted);
		Assert.False(upperTask.IsCompleted);
		Assert.Equal(1, navigationSemaphore.CurrentCount);

		await Close(shell, upperPopup, closeWithClosePopupAsync: false);
		await upperTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		await Close(shell, lowerPopup, closeWithClosePopupAsync: false);
		var lowerResult = await lowerTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));

		Assert.False(lowerResult.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(0, CountShownPopupPages());
	}

	// Disappearing is raised once .NET MAUI has taken the PopupPage off the ModalStack and before the platform has dismissed it: the moment in which the second tap on a close button arrives
	public static async Task CloseCalledAgainWhileAndAfterThePopupClosesCompletes(Page rootPage, bool closeWithClosePopupAsync, bool isOpenedRaised = true)
	{
		// Arrange
		var popup = CreatePopup("Popup");
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var (showPopupTask, popupPage) = await ShowPopupAndWaitUntilShownAsync(rootPage, popup, isOpenedRaised);
		var wasPopupOnModalStackAtSecondClose = true;
		Task? secondCloseTask = null;
		popupPage.Disappearing += (_, _) =>
		{
			wasPopupOnModalStackAtSecondClose = rootPage.Navigation.ModalStack.Contains(popupPage);
			secondCloseTask ??= Close(rootPage, popup, closeWithClosePopupAsync);
		};

		// Act
		await Close(rootPage, popup, closeWithClosePopupAsync);
		await (secondCloseTask ?? throw new InvalidOperationException("The PopupPage never disappeared."));
		await Close(rootPage, popup, closeWithClosePopupAsync: false);

		// Assert
		var result = await showPopupTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		Assert.False(wasPopupOnModalStackAtSecondClose);
		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(rootPage.Navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);
	}

	public static async Task ClosePopupAsyncCalledAgainWhileThePopupClosesKeepsThePopupBelowOpen(Page rootPage, bool isOpenedRaised = true)
	{
		// Arrange
		var lowerPopup = CreatePopup("Lower");
		var upperPopup = CreatePopup("Upper");
		var (lowerTask, lowerPopupPage) = await ShowPopupAndWaitUntilShownAsync(rootPage, lowerPopup, isOpenedRaised);
		var (upperTask, upperPopupPage) = await ShowPopupAndWaitUntilShownAsync(rootPage, upperPopup, isOpenedRaised);
		Page? topModalPageAtSecondClose = null;
		Task? secondCloseTask = null;
		upperPopupPage.Disappearing += (_, _) =>
		{
			topModalPageAtSecondClose ??= rootPage.Navigation.ModalStack[^1];
			secondCloseTask ??= Close(rootPage, upperPopup, closeWithClosePopupAsync: true);
		};

		// Act
		await Close(rootPage, upperPopup, closeWithClosePopupAsync: true);
		await (secondCloseTask ?? throw new InvalidOperationException("The PopupPage never disappeared."));

		// Assert
		await upperTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		Assert.Same(lowerPopupPage, topModalPageAtSecondClose);
		Assert.Same(lowerPopupPage, Assert.Single(rootPage.Navigation.ModalStack));
		Assert.False(lowerTask.IsCompleted);

		// Act
		await Close(rootPage, lowerPopup, closeWithClosePopupAsync: true);

		// Assert
		await lowerTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		Assert.Empty(rootPage.Navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);
	}

	public static async Task CloseCalledWhileShellNavigationRemovesThePopupCompletes(Shell shell, bool isOpenedRaised = true)
	{
		// Arrange
		var popup = CreatePopup("Popup");
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var (showPopupTask, popupPage) = await ShowPopupAndWaitUntilShownAsync(shell, popup, isOpenedRaised);
		var wasPopupOnModalStackAtClose = true;
		Task? closeTask = null;
		popupPage.Disappearing += (_, _) =>
		{
			wasPopupOnModalStackAtClose = shell.Navigation.ModalStack.Contains(popupPage);
			closeTask ??= Close(shell, popup, closeWithClosePopupAsync: false);
		};

		// Act
		await shell.GoToAsync("//second").WaitAsync(TimeSpan.FromMilliseconds(timeout));
		await (closeTask ?? throw new InvalidOperationException("The PopupPage never disappeared."));

		// Assert
		var result = await showPopupTask.WaitAsync(TimeSpan.FromMilliseconds(timeout));
		Assert.False(wasPopupOnModalStackAtClose);
		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		await AssertionExtensions.AssertEventually(() => closedCount == 1, timeout: timeout, message: "Popup.Closed was not raised once.");
		Assert.Empty(shell.Navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);
	}

	// .NET MAUI (dotnet/maui#41256) drops a page that the app pushes in Appearing while a modal page closes: the page leaves the ModalStack without ModalPopped.
	// The .NET MAUI release that fixes it keeps the popup open until CloseAsync, so the scenario doesn't assert which of the two closed the popup
	public static async Task CloseOfAPopupShownInAppearingWhileAModalPageClosesCompletes(ContentPage page, bool closeWhenOpened)
	{
		// Arrange
		var modalPage = new ContentPage { Title = "Modal", Content = new Label { Text = "Modal" } };
		await page.Navigation.PushModalAsync(modalPage, false);
		await modalPage.OnLoadedAsync(TimeSpan.FromMilliseconds(timeout));
		var popup = CreatePopup("Busy");
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		Task<IPopupResult>? showPopupTask = null;
		Task? closeTask = null;
		page.Appearing += (_, _) => showPopupTask ??= page.ShowPopupAsync(popup, CreateOptions(), CancellationToken.None);
		popup.Opened += (_, _) => closeTask ??= closeWhenOpened ? popup.CloseAsync() : CloseOnceThePopupHadTimeToLoadAsync(popup);

		// Act
		await page.Navigation.PopModalAsync(false);
		await AssertionExtensions.AssertEventually(() => closeTask is not null, timeout: timeout, message: "The popup was never opened.");
		await (closeTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromMilliseconds(timeout));
		await (showPopupTask ?? throw new InvalidOperationException("The page never appeared.")).WaitAsync(TimeSpan.FromMilliseconds(timeout));

		// Assert
		Assert.Equal(1, closedCount);
		Assert.Empty(page.Navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);

		static async Task CloseOnceThePopupHadTimeToLoadAsync(Popup popup)
		{
			await Task.Delay(1000);
			await popup.CloseAsync();
		}
	}

	// An app shows a loading popup and its work finishes at once: the popup still waits for another popup to open, or for the modal page that shows it in Disappearing to close
	public static async Task CloseBeforeThePopupHasOpenedClosesItOnceItHasOpened(Page rootPage, bool showWhileAModalPageCloses, bool closeWithClosePopupAsync)
	{
		// Arrange
		var popup = CreatePopup("Loading");
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var wasPopupOnModalStackAtClose = true;
		Task<IPopupResult>? showPopupTask = null;
		Task? closeTask = null;

		// Act
		if (showWhileAModalPageCloses)
		{
			var modalPage = new ContentPage { Title = "Modal", Content = new Label { Text = "Modal" } };
			await rootPage.Navigation.PushModalAsync(modalPage, false);
			await modalPage.OnLoadedAsync(TimeSpan.FromMilliseconds(timeout));
			modalPage.Disappearing += (_, _) => ShowAndClose(modalPage);
			await rootPage.Navigation.PopModalAsync(false);
		}
		else
		{
			// Another popup holds the semaphore while it opens
			var navigationSemaphore = GetNavigationSemaphore();
			Assert.True(await navigationSemaphore.WaitAsync(timeout));
			try
			{
				ShowAndClose(rootPage);
			}
			finally
			{
				navigationSemaphore.Release();
			}
		}

		await (closeTask ?? throw new InvalidOperationException("The modal page never disappeared."));

		// Assert
		var result = await (showPopupTask ?? throw new InvalidOperationException("The modal page never disappeared.")).WaitAsync(TimeSpan.FromMilliseconds(timeout));
		Assert.False(wasPopupOnModalStackAtClose);
		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(rootPage.Navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);

		void ShowAndClose(Page page)
		{
			showPopupTask = page.ShowPopupAsync(popup, CreateOptions(), CancellationToken.None);
			wasPopupOnModalStackAtClose = rootPage.Navigation.ModalStack.OfType<PopupPage>().Any();
			closeTask = Close(page, popup, closeWithClosePopupAsync);
		}
	}

	// Reflection, because the semaphore is private to PopupPage; it throws so that a trimmed build fails loudly instead of passing for the wrong reason
	internal static SemaphoreSlim GetNavigationSemaphore() =>
		(SemaphoreSlim?)typeof(PopupPage).GetField("navigationSemaphoreSlim", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null)
		?? throw new InvalidOperationException("PopupPage.navigationSemaphoreSlim was not found");

	static async Task<(Task<IPopupResult> ShowPopupTask, PopupPage PopupPage)> ShowPopupAndWaitUntilShownAsync(Page rootPage, Popup popup, bool isOpenedRaised)
	{
		var modalPageCount = rootPage.Navigation.ModalStack.Count;
		var hasOpened = false;
		popup.Opened += (_, _) => hasOpened = true;

		var showPopupTask = rootPage is Shell shell
			? shell.ShowPopupAsync(popup, CreateOptions(), token: CancellationToken.None)
			: rootPage.ShowPopupAsync(popup, CreateOptions(), CancellationToken.None);
		await AssertionExtensions.AssertEventually(() => rootPage.Navigation.ModalStack.Count == modalPageCount + 1 && (hasOpened || !isOpenedRaised), timeout: timeout, message: "The popup was never shown.");

		return (showPopupTask, Assert.IsType<PopupPage>(rootPage.Navigation.ModalStack[^1]));
	}

	// Bounded, because CloseAsync waits for .NET MAUI to confirm that the PopupPage was popped, which never happens when it pops the wrong page
	static Task Close(Page page, Popup popup, bool closeWithClosePopupAsync) =>
		(closeWithClosePopupAsync
			? (Task)page.ClosePopupAsync()
			: popup.CloseAsync()).WaitAsync(TimeSpan.FromMilliseconds(timeout));

	static int CountPopupPages(NavigationPage modalNavigationPage) => modalNavigationPage.Navigation.NavigationStack.OfType<PopupPage>().Count();

	static Popup CreatePopup(string text) => new()
	{
		Padding = 0,
		Content = new Label { Text = text }
	};

	static PopupOptions CreateOptions() => new() { Shape = null };
}