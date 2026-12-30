using System.Reflection;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.UnitTests.Mocks;
using CommunityToolkit.Maui.Views;
using Nito.AsyncEx;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

// A popup waits for the navigation semaphore while another popup opens or closes, so a test that holds the semaphore keeps a popup from opening.
// AsyncContext is single-threaded, like the UI thread of an app.
public class PopupCloseBeforeOpenedTests : BaseViewTest
{
	static readonly TimeSpan completionTimeout = TimeSpan.FromSeconds(2);

	public enum PopupWaitsFor
	{
		AnotherPopup,
		ClosingModalPage
	}

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell, PopupWaitsFor.AnotherPopup)]
	[InlineData(RootPageType.ContentPage, PopupWaitsFor.AnotherPopup)]
	[InlineData(RootPageType.NavigationPage, PopupWaitsFor.AnotherPopup)]
	[InlineData(RootPageType.Shell, PopupWaitsFor.ClosingModalPage)]
	[InlineData(RootPageType.ContentPage, PopupWaitsFor.ClosingModalPage)]
	[InlineData(RootPageType.NavigationPage, PopupWaitsFor.ClosingModalPage)]
	public void CloseAsync_ShouldCloseThePopupOnceItHasOpened_WhenThePopupIsWaitingToOpen(RootPageType rootPageType, PopupWaitsFor popupWaitsFor) => AsyncContext.Run(async () =>
	{
		// Arrange
		var events = new List<string>();
		var popup = new Popup<string>();
		popup.Opened += (_, _) => events.Add(nameof(Popup.Opened));
		popup.Closed += (_, _) => events.Add(nameof(Popup.Closed));

		// Act
		var (window, showPopupTask, closeTask) = await ShowAndCloseBeforeOpenedAsync(
			rootPageType,
			popupWaitsFor,
			page => page.ShowPopupAsync<string>(popup, PopupOptions.Empty, TestContext.Current.CancellationToken),
			_ => popup.CloseAsync("Loaded", TestContext.Current.CancellationToken));
		await closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		var result = await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("Loaded", result.Result);
		Assert.False(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal([nameof(Popup.Opened), nameof(Popup.Closed)], events);
		Assert.Empty(window.Navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);
	});

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(PopupWaitsFor.AnotherPopup)]
	[InlineData(PopupWaitsFor.ClosingModalPage)]
	public void CloseAsync_ShouldCloseAPopupShownWithoutAwaiting_WhenThePopupIsWaitingToOpen(PopupWaitsFor popupWaitsFor) => AsyncContext.Run(async () =>
	{
		// Arrange
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;

		// Act
		var (window, _, closeTask) = await ShowAndCloseBeforeOpenedAsync(
			RootPageType.ContentPage,
			popupWaitsFor,
			page =>
			{
				page.ShowPopup(popup, PopupOptions.Empty);
				return Task.FromResult(true);
			},
			_ => popup.CloseAsync(TestContext.Current.CancellationToken));
		await closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, closedCount);
		Assert.Empty(window.Navigation.ModalStack);
	});

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(PopupWaitsFor.AnotherPopup)]
	[InlineData(PopupWaitsFor.ClosingModalPage)]
	public void CloseAsync_ShouldCompleteEveryCallAndRaiseClosedOnce_WhenThePopupIsWaitingToOpen(PopupWaitsFor popupWaitsFor) => AsyncContext.Run(async () =>
	{
		// Arrange
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;

		// Act
		var (window, showPopupTask, closeTask) = await ShowAndCloseBeforeOpenedAsync(
			RootPageType.ContentPage,
			popupWaitsFor,
			page => page.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken),
			_ => Task.WhenAll(popup.CloseAsync(TestContext.Current.CancellationToken), popup.CloseAsync(TestContext.Current.CancellationToken)));
		await closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, closedCount);
		Assert.Empty(window.Navigation.ModalStack);
	});

	// The Popup still has the PopupPage that showed it the first time as its Parent, and CloseAsync does nothing for a PopupPage that is closed
	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(PopupWaitsFor.AnotherPopup)]
	[InlineData(PopupWaitsFor.ClosingModalPage)]
	public void CloseAsync_ShouldCloseThePopupAgain_WhenAPopupThatWasClosedBeforeIsWaitingToOpen(PopupWaitsFor popupWaitsFor) => AsyncContext.Run(async () =>
	{
		// Arrange
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var navigation = SetRootPage(RootPageType.ContentPage);
		var firstShowPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		await popup.CloseAsync(TestContext.Current.CancellationToken);
		await firstShowPopupTask;

		// Act
		var (window, showPopupTask, closeTask) = await ShowAndCloseBeforeOpenedAsync(
			RootPageType.ContentPage,
			popupWaitsFor,
			page => page.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken),
			_ => popup.CloseAsync(TestContext.Current.CancellationToken));
		await closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, closedCount);
		Assert.Empty(window.Navigation.ModalStack);
	});

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(PopupWaitsFor.AnotherPopup)]
	[InlineData(PopupWaitsFor.ClosingModalPage)]
	public void CloseAsync_ShouldThrowOperationCanceledExceptionAndLetThePopupOpen_WhenItsTokenIsCanceledBeforeThePopupHasOpened(PopupWaitsFor popupWaitsFor) => AsyncContext.Run(async () =>
	{
		// Arrange
		var popup = new Popup();
		var openedSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		popup.Opened += (_, _) => openedSource.TrySetResult();
		using var closeCancellationTokenSource = new CancellationTokenSource();

		// Act
		var (window, showPopupTask, closeTask) = await ShowAndCloseBeforeOpenedAsync(
			RootPageType.ContentPage,
			popupWaitsFor,
			page => page.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken),
			_ =>
			{
				var popupCloseTask = popup.CloseAsync(closeCancellationTokenSource.Token);
				closeCancellationTokenSource.Cancel();
				return popupCloseTask;
			});

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		await openedSource.Task.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.IsType<PopupPage>(Assert.Single(window.Navigation.ModalStack));
		Assert.False(showPopupTask.IsCompleted);

		// Act
		await popup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Empty(window.Navigation.ModalStack);
	});

	// A canceled wait leaves the queue of the semaphore a little later, so the popup that opens can still hand the semaphore to the canceled CloseAsync.
	// The callbacks of a token run in reverse order, so the callback of the test runs first and holds back the cancellation of that wait until CloseAsync has completed.
	[Fact(Timeout = (int)TestDuration.Medium)]
	public void CloseAsync_ShouldThrowOperationCanceledExceptionAndLeaveThePopupOpen_WhenItGetsItsTurnAfterItsTokenIsCanceled() => AsyncContext.Run(async () =>
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var navigationSemaphore = GetNavigationSemaphore();
		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		using var closeCancellationTokenSource = new CancellationTokenSource();
		using var closeCompletedEvent = new ManualResetEventSlim();
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var closeTask = CloseAndSignalAsync();
		var didCloseCompleteBeforeItsWaitWasCanceled = false;
		await using var registration = closeCancellationTokenSource.Token.Register(() =>
		{
			navigationSemaphore.Release();
			didCloseCompleteBeforeItsWaitWasCanceled = closeCompletedEvent.Wait(completionTimeout);
		});

		// Act
		await Task.Factory.StartNew(closeCancellationTokenSource.Cancel, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		Assert.True(didCloseCompleteBeforeItsWaitWasCanceled);
		Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
		Assert.Equal(0, closedCount);
		Assert.False(showPopupTask.IsCompleted);

		// Act
		await popup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Empty(navigation.ModalStack);
		Assert.Equal(1, navigationSemaphore.CurrentCount);

		async Task CloseAndSignalAsync()
		{
			try
			{
				await popup.CloseAsync(closeCancellationTokenSource.Token);
			}
			finally
			{
				closeCompletedEvent.Set();
			}
		}
	});

	// Release hands the semaphore to the waiting call, which continues only when the test awaits, so the token is always canceled in between
	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public void CloseAsync_ShouldThrowOperationCanceledExceptionAndKeepThePopupOpen_WhenItsTokenIsCanceledAsItsWaitForAnotherPopupEnds(RootPageType rootPageType) => AsyncContext.Run(async () =>
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		await WaitForModalStackCountAsync(navigation, 1);
		var navigationSemaphore = GetNavigationSemaphore();
		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		using var closeCancellationTokenSource = new CancellationTokenSource();
		var closeTask = popup.CloseAsync(closeCancellationTokenSource.Token);

		// Act
		navigationSemaphore.Release();
		closeCancellationTokenSource.Cancel();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		Assert.IsType<PopupPage>(Assert.Single(navigation.ModalStack));
		Assert.False(showPopupTask.IsCompleted);
		Assert.Equal(0, closedCount);
		Assert.Equal(1, navigationSemaphore.CurrentCount);

		// Act
		await popup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Equal(1, closedCount);
		Assert.Empty(navigation.ModalStack);
	});

	[Fact(Timeout = (int)TestDuration.Medium)]
	public void ShowPopupAsync_ShouldThrowOperationCanceledExceptionAndShowNothing_WhenItsTokenIsCanceledAsItsWaitForAnotherPopupEnds() => AsyncContext.Run(async () =>
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var navigationSemaphore = GetNavigationSemaphore();
		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		using var showCancellationTokenSource = new CancellationTokenSource();
		var showPopupTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, showCancellationTokenSource.Token);

		// Act
		navigationSemaphore.Release();
		showCancellationTokenSource.Cancel();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		Assert.Empty(navigation.ModalStack);
		Assert.Equal(1, navigationSemaphore.CurrentCount);
	});

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(PopupWaitsFor.AnotherPopup, false)]
	[InlineData(PopupWaitsFor.AnotherPopup, true)]
	[InlineData(PopupWaitsFor.ClosingModalPage, false)]
	[InlineData(PopupWaitsFor.ClosingModalPage, true)]
	public void Close_ShouldThrowPopupNotFoundException_WhenTheShowItWaitsForIsCanceled(PopupWaitsFor popupWaitsFor, bool closeWithClosePopupAsync) => AsyncContext.Run(async () =>
	{
		// Arrange
		var popup = new Popup();
		using var showCancellationTokenSource = new CancellationTokenSource();

		// Act
		var (window, showPopupTask, closeTask) = await ShowAndCloseBeforeOpenedAsync(
			RootPageType.ContentPage,
			popupWaitsFor,
			page => page.ShowPopupAsync(popup, PopupOptions.Empty, showCancellationTokenSource.Token),
			page =>
			{
				Task popupCloseTask = closeWithClosePopupAsync
					? page.ClosePopupAsync(TestContext.Current.CancellationToken)
					: popup.CloseAsync(TestContext.Current.CancellationToken);
				showCancellationTokenSource.Cancel();
				return popupCloseTask;
			});

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<PopupNotFoundException>(() => closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<PopupNotFoundException>(() => popup.CloseAsync(TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<PopupNotFoundException>(() => window.Navigation.ClosePopupAsync(TestContext.Current.CancellationToken));
		Assert.Empty(window.Navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);
	});

	[Fact(Timeout = (int)TestDuration.Medium)]
	public void CloseAsync_ShouldThrowPopupNotFoundException_WhenTheAppCancelsTheShellNavigationThatShowsThePopup() => AsyncContext.Run(async () =>
	{
		// Arrange
		SetRootPage(RootPageType.Shell);
		var shell = Assert.IsType<Shell>(GetFirstWindow().Page);
		var popup = new Popup();
		var navigationSemaphore = GetNavigationSemaphore();
		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		shell.Navigating += (_, e) => e.Cancel();

		// Act
		var showPopupTask = shell.ShowPopupAsync(popup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);
		var closeTask = popup.CloseAsync(TestContext.Current.CancellationToken);
		navigationSemaphore.Release();

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<PopupNotFoundException>(() => closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		Assert.Equal(1, navigationSemaphore.CurrentCount);
	});

	[Fact(Timeout = (int)TestDuration.Medium)]
	public void CloseAsync_ShouldCloseAPopupShownWithShell_WhenAnotherPopupIsStillOpening() => AsyncContext.Run(async () =>
	{
		// Arrange
		SetRootPage(RootPageType.Shell);
		var shell = Assert.IsType<Shell>(GetFirstWindow().Page);
		var firstPopup = new Popup();
		var loadingPopup = new Popup();

		// Act
		var firstShowPopupTask = shell.ShowPopupAsync(firstPopup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);
		var loadingShowPopupTask = shell.ShowPopupAsync(loadingPopup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);
		await loadingPopup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await loadingShowPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(firstPopup, Assert.IsType<PopupPage>(Assert.Single(shell.Navigation.ModalStack)).Content.PopupBorder.Content);
		Assert.False(firstShowPopupTask.IsCompleted);
	});

	[Fact(Timeout = (int)TestDuration.Medium)]
	public void CloseAsync_ShouldCloseThePopup_WhenItIsCalledInOpened() => AsyncContext.Run(async () =>
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup();
		var closeSource = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
		popup.Opened += (_, _) => closeSource.TrySetResult(popup.CloseAsync(TestContext.Current.CancellationToken));

		// Act
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var closeTask = await closeSource.Task.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Empty(navigation.ModalStack);
	});

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell, PopupWaitsFor.AnotherPopup, false)]
	[InlineData(RootPageType.Shell, PopupWaitsFor.AnotherPopup, true)]
	[InlineData(RootPageType.ContentPage, PopupWaitsFor.AnotherPopup, false)]
	[InlineData(RootPageType.ContentPage, PopupWaitsFor.AnotherPopup, true)]
	[InlineData(RootPageType.NavigationPage, PopupWaitsFor.AnotherPopup, false)]
	[InlineData(RootPageType.NavigationPage, PopupWaitsFor.AnotherPopup, true)]
	[InlineData(RootPageType.Shell, PopupWaitsFor.ClosingModalPage, false)]
	[InlineData(RootPageType.Shell, PopupWaitsFor.ClosingModalPage, true)]
	[InlineData(RootPageType.ContentPage, PopupWaitsFor.ClosingModalPage, false)]
	[InlineData(RootPageType.ContentPage, PopupWaitsFor.ClosingModalPage, true)]
	[InlineData(RootPageType.NavigationPage, PopupWaitsFor.ClosingModalPage, false)]
	[InlineData(RootPageType.NavigationPage, PopupWaitsFor.ClosingModalPage, true)]
	public void ClosePopupAsync_ShouldCloseThePopupOnceItHasOpened_WhenThePopupIsWaitingToOpen(RootPageType rootPageType, PopupWaitsFor popupWaitsFor, bool closeWithPopupService) => AsyncContext.Run(async () =>
	{
		// Arrange
		var popupService = ServiceProvider.GetRequiredService<IPopupService>();

		// Act
		var (window, showPopupTask, closeTask) = await ShowAndCloseBeforeOpenedAsync(
			rootPageType,
			popupWaitsFor,
			page => page.ShowPopupAsync<string>(new Label(), PopupOptions.Empty, TestContext.Current.CancellationToken),
			page => closeWithPopupService
				? popupService.ClosePopupAsync(page, "Loaded", TestContext.Current.CancellationToken)
				: page.ClosePopupAsync("Loaded", TestContext.Current.CancellationToken));
		await closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		var result = await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("Loaded", result.Result);
		Assert.Empty(window.Navigation.ModalStack);
	});

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public void ClosePopupAsync_ShouldCloseOnlyTheMostRecentPopup_WhenTwoPopupsAreWaitingToOpenAboveAnOpenPopup(RootPageType rootPageType) => AsyncContext.Run(async () =>
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var openTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		await WaitForModalStackCountAsync(navigation, 1);
		var navigationSemaphore = GetNavigationSemaphore();
		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);

		// Act
		var middleTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		var mostRecentTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		var closeTask = navigation.ClosePopupAsync(TestContext.Current.CancellationToken);
		navigationSemaphore.Release();
		await closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		await mostRecentTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Equal(2, navigation.ModalStack.Count);
		Assert.False(openTask.IsCompleted);
		Assert.False(middleTask.IsCompleted);
	});

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public void ClosePopupAsync_ShouldCloseThePopupThatIsWaitingToOpen_WhenThePreviousPopupIsStillClosing(RootPageType rootPageType) => AsyncContext.Run(async () =>
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var window = GetFirstWindow();
		var loadingTasksSource = new TaskCompletionSource<(Task ShowPopupTask, Task CloseTask)>(TaskCreationOptions.RunContinuationsAsynchronously);
		var previousShowPopupTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		await WaitForModalStackCountAsync(navigation, 1);
		window.ModalPopping += HandleModalPopping;

		// Act
		await navigation.ClosePopupAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		var (loadingShowPopupTask, loadingCloseTask) = await loadingTasksSource.Task.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await loadingCloseTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		await previousShowPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await loadingShowPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Empty(navigation.ModalStack);

		void HandleModalPopping(object? sender, ModalPoppingEventArgs e)
		{
			window.ModalPopping -= HandleModalPopping;
			var showPopupTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
			loadingTasksSource.SetResult((showPopupTask, navigation.ClosePopupAsync(TestContext.Current.CancellationToken)));
		}
	});

	// With a Shell as the root page, .NET MAUI pushes both popups onto the navigation stack of the modal NavigationPage
	[Fact(Timeout = (int)TestDuration.Medium)]
	public void ClosePopupAsync_ShouldCloseOnlyTheMostRecentPopup_WhenItIsWaitingToOpenOnTopOfAModalNavigationPage() => AsyncContext.Run(async () =>
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.Shell);
		var modalNavigationPage = new NavigationPage(new ContentPage());
		await navigation.PushModalAsync(modalNavigationPage, false);
		var lowerTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);

		// Act
		var upperTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		await navigation.ClosePopupAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		await upperTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Single(modalNavigationPage.Navigation.NavigationStack.OfType<PopupPage>());
		Assert.False(lowerTask.IsCompleted);
	});

	[Fact(Timeout = (int)TestDuration.Medium)]
	public void ClosePopupAsync_ShouldThrowPopupNotFoundException_WhenOnlyAPopupOfAnotherWindowIsWaitingToOpen() => AsyncContext.Run(async () =>
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var otherPage = new ContentPage();
		var application = Assert.IsType<MockApplication>(Application.Current);
		application.OpenWindow(new Window { Page = otherPage });
		var navigationSemaphore = GetNavigationSemaphore();
		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		var popup = new Popup();
		var showPopupTask = otherPage.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);

		// Act
		var closeTask = navigation.ClosePopupAsync(TestContext.Current.CancellationToken);
		navigationSemaphore.Release();

		// Assert
		await Assert.ThrowsAsync<PopupNotFoundException>(() => closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		await WaitForModalStackCountAsync(otherPage.Navigation, 1);
		Assert.False(showPopupTask.IsCompleted);
	});

	// PopupOptions.Empty is static and outlives the popup, so a popup that never opens must unsubscribe from it
	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(PopupWaitsFor.AnotherPopup)]
	[InlineData(PopupWaitsFor.ClosingModalPage)]
	public void ShowPopupAsync_ShouldNotKeepThePopupAlive_WhenItIsCanceledBeforeThePopupHasOpened(PopupWaitsFor popupWaitsFor) => AsyncContext.Run(async () =>
	{
		// Arrange & Act
		var popupReference = await CancelShowBeforeOpenedWithoutKeepingThePopupAsync(popupWaitsFor);

		for (var i = 0; i < 20 && popupReference.IsAlive; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		// Assert
		Assert.False(popupReference.IsAlive);
	});

	// Shows a popup that cannot open yet, closes it at once, and then lets it open
	static async Task<(Window Window, Task<TResult> ShowPopupTask, Task CloseTask)> ShowAndCloseBeforeOpenedAsync<TResult>(
		RootPageType rootPageType, PopupWaitsFor popupWaitsFor, Func<Page, Task<TResult>> showPopup, Func<Page, Task> closePopup)
	{
		var navigation = SetRootPage(rootPageType);
		var window = GetFirstWindow();
		var page = window.Page ?? throw new InvalidOperationException("Unable to locate the root page");
		Task<TResult>? showPopupTask = null;
		Task? closeTask = null;

		if (popupWaitsFor is PopupWaitsFor.ClosingModalPage)
		{
			var modalPage = new ContentPage();
			await navigation.PushModalAsync(modalPage, false);
			modalPage.Disappearing += (_, _) => ShowAndClose(modalPage);
			await navigation.PopModalAsync(false);
		}
		else
		{
			var navigationSemaphore = GetNavigationSemaphore();
			await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
			try
			{
				ShowAndClose(page);
			}
			finally
			{
				navigationSemaphore.Release();
			}
		}

		return (window,
			showPopupTask ?? throw new InvalidOperationException("The modal page never disappeared"),
			closeTask ?? throw new InvalidOperationException("The modal page never disappeared"));

		void ShowAndClose(Page presentingPage)
		{
			showPopupTask = showPopup(presentingPage);
			closeTask = closePopup(presentingPage);
		}
	}

	// Not inlined, so that no local of the test keeps the Popup alive
	[MethodImpl(MethodImplOptions.NoInlining)]
	static async Task<WeakReference> CancelShowBeforeOpenedWithoutKeepingThePopupAsync(PopupWaitsFor popupWaitsFor)
	{
		var popup = new Popup();
		using var showCancellationTokenSource = new CancellationTokenSource();
		var (_, showPopupTask, _) = await ShowAndCloseBeforeOpenedAsync(
			RootPageType.ContentPage,
			popupWaitsFor,
			page => page.ShowPopupAsync(popup, PopupOptions.Empty, showCancellationTokenSource.Token),
			_ =>
			{
				showCancellationTokenSource.Cancel();
				return Task.CompletedTask;
			});
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => showPopupTask);

		return new WeakReference(popup);
	}

	static async Task WaitForModalStackCountAsync(INavigation navigation, int modalStackCount)
	{
		// A Shell pushes a popup only after awaiting, so the PopupPage is not on the ModalStack yet when ShowPopupAsync returns its Task
		for (var i = 0; i < 200 && navigation.ModalStack.Count < modalStackCount; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.Equal(modalStackCount, navigation.ModalStack.Count);
	}

	static Window GetFirstWindow() => Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");

	static SemaphoreSlim GetNavigationSemaphore() =>
		(SemaphoreSlim?)typeof(PopupPage).GetField("navigationSemaphoreSlim", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null)
		?? throw new InvalidOperationException("PopupPage.navigationSemaphoreSlim was not found");
}
