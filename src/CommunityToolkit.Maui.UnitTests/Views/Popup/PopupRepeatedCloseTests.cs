using System.Reflection;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

// .NET MAUI takes a page off the ModalStack and raises its Disappearing event before the platform dismisses the page and CloseAsync completes.
// The tests that close a popup again while it closes do it in Disappearing: the same moment in which an app handles the second tap on a close button.
public class PopupRepeatedCloseTests : BaseViewTest
{
	static readonly TimeSpan completionTimeout = TimeSpan.FromSeconds(5);

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public async Task CloseAsync_ShouldCompleteAndRaiseClosedOnce_WhenThePopupIsAlreadyClosing(RootPageType rootPageType)
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = await WaitForTopPopupPageAsync(navigation);
		var wasPopupOnModalStackAtSecondClose = true;
		var secondCloseTask = RunWhenDisappearing(popupPage, () =>
		{
			wasPopupOnModalStackAtSecondClose = navigation.ModalStack.Contains(popupPage);
			return popup.CloseAsync(CancellationToken.None);
		});

		// Act
		await popup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await secondCloseTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(wasPopupOnModalStackAtSecondClose);
		Assert.False((await showPopupTask).WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);
	}

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public async Task CloseAsync_ShouldDoNothing_WhenThePopupIsAlreadyClosed(RootPageType rootPageType)
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		await WaitForTopPopupPageAsync(navigation);
		await popup.CloseAsync(TestContext.Current.CancellationToken);
		await showPopupTask;
		var pageShownAfterThePopup = new ContentPage();
		await navigation.PushModalAsync(pageShownAfterThePopup, false);

		// Act
		await popup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, closedCount);
		Assert.Same(pageShownAfterThePopup, Assert.Single(navigation.ModalStack));
	}

	// An app that shows a popup while it is busy closes it when the work is done, although the user may have dismissed it before
	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task CloseAsync_ShouldKeepTheDismissedResult_WhenTheUserAlreadyTappedOutsideOfThePopup()
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup<string>();
		var showPopupTask = navigation.ShowPopupAsync<string>(popup, new PopupOptions(), TestContext.Current.CancellationToken);
		var popupPage = await WaitForTopPopupPageAsync(navigation);
		Assert.True(popupPage.TryExecuteTapOutsideOfPopupCommand());

		// Act
		await popup.CloseAsync("Done", TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		var result = await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Null(result.Result);
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task CloseAsync_ShouldReturnTheResultOfTheFirstCall_WhenItIsCalledAgainWithAnotherResult()
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup<string>();
		var showPopupTask = navigation.ShowPopupAsync<string>(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = await WaitForTopPopupPageAsync(navigation);
		var secondCloseTask = RunWhenDisappearing(popupPage, () => popup.CloseAsync("Second", CancellationToken.None));

		// Act
		await popup.CloseAsync("First", TestContext.Current.CancellationToken);
		await secondCloseTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await popup.CloseAsync("Third", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("First", (await showPopupTask).Result);
	}

	// Both calls wait for the semaphore, and no UI thread keeps the second one from running as soon as the first one releases it
	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task CloseAsync_ShouldCompleteEveryCallAndRaiseClosedOnce_WhenTheCallsWaitForOtherNavigation()
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var navigationSemaphore = GetNavigationSemaphore();

		for (var i = 0; i < 100; i++)
		{
			var popup = new Popup();
			var closedCount = 0;
			popup.Closed += (_, _) => Interlocked.Increment(ref closedCount);
			var showPopupTask = navigation.ShowPopupAsync(popup, new PopupOptions(), TestContext.Current.CancellationToken);
			await WaitForTopPopupPageAsync(navigation);
			await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
			var firstCloseTask = popup.CloseAsync(CancellationToken.None);
			var secondCloseTask = popup.CloseAsync(CancellationToken.None);

			// Act
			navigationSemaphore.Release();
			await Task.WhenAll(firstCloseTask, secondCloseTask).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

			// Assert
			await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
			Assert.Equal(1, closedCount);
			Assert.Empty(navigation.ModalStack);
		}
	}

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	public async Task CloseAsync_ShouldKeepThePopupBelowOpen_WhenThePopupAboveIsAlreadyClosing(RootPageType rootPageType)
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var lowerPopup = new Popup();
		var upperPopup = new Popup();
		var lowerTask = navigation.ShowPopupAsync(lowerPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var lowerPopupPage = await WaitForTopPopupPageAsync(navigation);
		var upperTask = navigation.ShowPopupAsync(upperPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var upperPopupPage = await WaitForTopPopupPageAsync(navigation, modalStackCount: 2);
		var secondCloseTask = RunWhenDisappearing(upperPopupPage, () => upperPopup.CloseAsync(CancellationToken.None));

		// Act
		await upperPopup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await secondCloseTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await upperPopup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		await upperTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Same(lowerPopupPage, Assert.Single(navigation.ModalStack));
		Assert.False(lowerTask.IsCompleted);
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task CloseAsync_ShouldCloseThePopup_WhenTheAppCanceledAnEarlierCloseThatItWaitedFor()
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");
		var popup = new Popup();
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		await WaitForTopPopupPageAsync(navigation);
		var navigationSemaphore = GetNavigationSemaphore();
		await navigationSemaphore.WaitAsync(TestContext.Current.CancellationToken);
		var firstCloseTask = popup.CloseAsync(CancellationToken.None);
		var secondCloseTask = popup.CloseAsync(CancellationToken.None);
		window.ModalPopping += CancelFirstPop;

		// Act
		navigationSemaphore.Release();

		// Assert
		await Assert.ThrowsAsync<OperationCanceledException>(() => firstCloseTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		await secondCloseTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Empty(navigation.ModalStack);

		void CancelFirstPop(object? sender, ModalPoppingEventArgs e)
		{
			window.ModalPopping -= CancelFirstPop;
			e.Cancel = true;
		}
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task CloseAsync_ShouldCloseThePopupAgain_WhenItIsShownAgainAfterItClosed()
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;

		for (var expectedClosedCount = 1; expectedClosedCount <= 2; expectedClosedCount++)
		{
			var showPopupTask = navigation.ShowPopupAsync(popup, new PopupOptions(), TestContext.Current.CancellationToken);
			await WaitForTopPopupPageAsync(navigation);

			// Act
			await popup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

			// Assert
			await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
			Assert.Empty(navigation.ModalStack);
			Assert.Equal(expectedClosedCount, closedCount);
		}
	}

	// An Element holds its Parent weakly, so an app that keeps a closed popup does not keep its PopupPage
	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task CloseAsync_ShouldDoNothing_WhenThePopupPageOfTheClosedPopupWasCollected()
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup<string>();
		var popupPageReference = await ShowAndCloseWithoutKeepingThePopupPageAsync(navigation, popup);

		for (var i = 0; i < 10 && popupPageReference.IsAlive; i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.False(popupPageReference.IsAlive);

		// Act
		var closeTask = popup.CloseAsync(token: TestContext.Current.CancellationToken);
		var closeWithResultTask = popup.CloseAsync("Done", TestContext.Current.CancellationToken);

		// Assert
		Assert.True(closeTask.IsCompletedSuccessfully);
		Assert.True(closeWithResultTask.IsCompletedSuccessfully);
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => popup.CloseAsync(token: new CancellationToken(true)));
	}

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public async Task ClosePopupAsync_ShouldReturnTheResultOfTheFirstCall_WhenThePopupIsAlreadyClosing(RootPageType rootPageType)
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var showPopupTask = navigation.ShowPopupAsync<string>(new Popup<string>(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = await WaitForTopPopupPageAsync(navigation);
		Task<IPopupResult<string>>? secondCloseTask = null;
		Task<IPopupResult>? thirdCloseTask = null;
		var closesAgainTask = RunWhenDisappearing(popupPage, () =>
		{
			secondCloseTask = navigation.ClosePopupAsync("Second", CancellationToken.None);
			thirdCloseTask = popupPage.ClosePopupAsync(CancellationToken.None);
			return Task.WhenAll(secondCloseTask, thirdCloseTask);
		});

		// Act
		var firstResult = await navigation.ClosePopupAsync("First", TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await closesAgainTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(secondCloseTask);
		Assert.NotNull(thirdCloseTask);
		Assert.Equal("First", firstResult.Result);
		Assert.Equal("First", (await secondCloseTask).Result);
		Assert.Same(await secondCloseTask, await thirdCloseTask);
		Assert.Equal("First", (await showPopupTask).Result);
		Assert.Empty(navigation.ModalStack);
	}

	// .NET MAUI pushes a popup shown on top of a modal NavigationPage into that NavigationPage, which stays on the ModalStack when the popup closes
	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Close_ShouldCompleteAndKeepTheModalNavigationPage_WhenThePopupInsideItIsAlreadyClosing(bool closeWithClosePopupAsync)
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.Shell);
		var modalNavigationPage = new NavigationPage(new ContentPage());
		await navigation.PushModalAsync(modalNavigationPage, false);
		var shell = Assert.IsType<Shell>(Application.Current?.Windows[0].Page);
		var popup = new Popup();
		var showPopupTask = shell.ShowPopupAsync(popup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);
		for (var i = 0; i < 200 && modalNavigationPage.CurrentPage is not PopupPage; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.IsType<PopupPage>(modalNavigationPage.CurrentPage);
		var secondCloseSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		modalNavigationPage.ChildRemoved += HandleChildRemoved;

		// Act
		await Close().WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await secondCloseSource.Task.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.False((await showPopupTask).WasDismissedByTappingOutsideOfPopup);
		Assert.Same(modalNavigationPage, Assert.Single(navigation.ModalStack));
		Assert.Single(modalNavigationPage.Navigation.NavigationStack);

		Task Close() => closeWithClosePopupAsync ? navigation.ClosePopupAsync(CancellationToken.None) : popup.CloseAsync(CancellationToken.None);

		async void HandleChildRemoved(object? sender, ElementEventArgs e)
		{
			modalNavigationPage.ChildRemoved -= HandleChildRemoved;
			await CompleteAsync(secondCloseSource, Close);
		}
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task ClosePopupAsync_ShouldThrowPopupNotFoundException_WhenOnlyThePopupOfAnotherWindowIsClosing()
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var pageOfOtherWindow = new ContentPage();
		Application.Current?.OpenWindow(new Window(pageOfOtherWindow));
		var showPopupTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = await WaitForTopPopupPageAsync(navigation);
		var closeInOtherWindowTask = RunWhenDisappearing(popupPage, () => pageOfOtherWindow.ClosePopupAsync(CancellationToken.None));

		// Act
		await navigation.ClosePopupAsync(TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAsync<PopupNotFoundException>(() => closeInOtherWindowTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		await showPopupTask;
	}

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public async Task ClosePopupAsync_ShouldKeepThePopupBelowOpen_WhenThePopupAboveIsAlreadyClosing(RootPageType rootPageType)
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var lowerTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		var lowerPopupPage = await WaitForTopPopupPageAsync(navigation);
		var upperTask = navigation.ShowPopupAsync<string>(new Popup<string>(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		var upperPopupPage = await WaitForTopPopupPageAsync(navigation, modalStackCount: 2);
		Task<IPopupResult<string>>? secondCloseTask = null;
		var closesAgainTask = RunWhenDisappearing(upperPopupPage, () => secondCloseTask = navigation.ClosePopupAsync("Second", CancellationToken.None));

		// Act
		await navigation.ClosePopupAsync("First", TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		await closesAgainTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(secondCloseTask);
		Assert.Equal("First", (await secondCloseTask).Result);
		Assert.Equal("First", (await upperTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken)).Result);
		Assert.Same(lowerPopupPage, Assert.Single(navigation.ModalStack));
		Assert.False(lowerTask.IsCompleted);

		// Act
		await navigation.ClosePopupAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		await lowerTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Empty(navigation.ModalStack);
	}

	// An app closes an edit popup as soon as the "Discard changes?" popup above it has closed
	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public async Task ClosePopupAsync_ShouldCloseThePopupBelow_WhenCalledInTheClosedEventOfThePopupAbove(RootPageType rootPageType)
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var lowerTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		await WaitForTopPopupPageAsync(navigation);
		var upperPopup = new Popup();
		Task? closeLowerTask = null;
		upperPopup.Closed += (_, _) => closeLowerTask = navigation.ClosePopupAsync(CancellationToken.None);
		var upperTask = navigation.ShowPopupAsync(upperPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		await WaitForTopPopupPageAsync(navigation, modalStackCount: 2);

		// Act
		await navigation.ClosePopupAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(closeLowerTask);
		await Task.WhenAll(closeLowerTask, lowerTask, upperTask).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.Empty(navigation.ModalStack);
	}

	// CloseAsync reports the popup as closed when Shell throws an ArgumentException, although the PopupPage may still be on the ModalStack
	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task ClosePopupAsync_ShouldComplete_WhenTheClosedPopupIsStillOnTheModalStack()
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.Shell);
		var shell = Assert.IsType<Shell>(Application.Current?.Windows[0].Page);
		var popup = new Popup();
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = await WaitForTopPopupPageAsync(navigation);
		shell.Navigating += ThrowArgumentException;
		await popup.CloseAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		shell.Navigating -= ThrowArgumentException;
		Assert.Contains(popupPage, navigation.ModalStack);

		// Act
		var result = await navigation.ClosePopupAsync(TestContext.Current.CancellationToken).WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(await showPopupTask, result);

		static void ThrowArgumentException(object? sender, ShellNavigatingEventArgs e) => throw new ArgumentException("Shell cannot navigate");
	}

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	[InlineData(RootPageType.NavigationPage)]
	public async Task CloseAsync_ShouldWaitUntilThePopupHasClosed_WhenNavigationIsAlreadyRemovingThePopup(RootPageType rootPageType)
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var popup = new Popup();
		var closedCount = 0;
		popup.Closed += (_, _) => closedCount++;
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = await WaitForTopPopupPageAsync(navigation);
		var wasPopupOnModalStackAtClose = true;
		var didCloseWait = false;
		var closeTask = RunWhenDisappearing(popupPage, () =>
		{
			wasPopupOnModalStackAtClose = navigation.ModalStack.Contains(popupPage);
			var popupCloseTask = popup.CloseAsync(CancellationToken.None);
			didCloseWait = !popupCloseTask.IsCompleted;
			return popupCloseTask;
		});

		// Act
		await navigation.PopModalAsync(false);
		await closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		var result = await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);
		Assert.False(wasPopupOnModalStackAtClose);
		Assert.True(didCloseWait);
		Assert.True(result.WasDismissedByTappingOutsideOfPopup);
		Assert.Equal(1, closedCount);
		Assert.Empty(navigation.ModalStack);
		Assert.Equal(1, GetNavigationSemaphore().CurrentCount);
	}

	[Theory(Timeout = (int)TestDuration.Medium)]
	[InlineData(RootPageType.Shell)]
	[InlineData(RootPageType.ContentPage)]
	public async Task CloseAsync_ShouldKeepThePopupBelowOpen_WhenNavigationIsAlreadyRemovingThePopupAbove(RootPageType rootPageType)
	{
		// Arrange
		var navigation = SetRootPage(rootPageType);
		var lowerTask = navigation.ShowPopupAsync(new Popup(), PopupOptions.Empty, TestContext.Current.CancellationToken);
		var lowerPopupPage = await WaitForTopPopupPageAsync(navigation);
		var upperPopup = new Popup();
		var upperTask = navigation.ShowPopupAsync(upperPopup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var upperPopupPage = await WaitForTopPopupPageAsync(navigation, modalStackCount: 2);
		var closeTask = RunWhenDisappearing(upperPopupPage, () => upperPopup.CloseAsync(CancellationToken.None));

		// Act
		await navigation.PopModalAsync(false);
		await closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.True((await upperTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken)).WasDismissedByTappingOutsideOfPopup);
		Assert.Same(lowerPopupPage, Assert.Single(navigation.ModalStack));
		Assert.False(lowerTask.IsCompleted);
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task CloseAsync_ShouldComplete_WhenShellIsAlreadyNavigatingToAnotherRoute()
	{
		// Arrange
		var shell = new Shell
		{
			Items =
			{
				new ShellContent { Route = "first", Content = new ContentPage() },
				new ShellContent { Route = "second", Content = new ContentPage() }
			}
		};
		var window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");
		window.Page = shell;
		var popup = new Popup();
		var showPopupTask = shell.ShowPopupAsync(popup, PopupOptions.Empty, token: TestContext.Current.CancellationToken);
		var popupPage = await WaitForTopPopupPageAsync(shell.Navigation);
		var closeTask = RunWhenDisappearing(popupPage, () => popup.CloseAsync(CancellationToken.None));

		// Act
		await shell.GoToAsync("//second");
		await closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken);

		// Assert
		Assert.True((await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken)).WasDismissedByTappingOutsideOfPopup);
		Assert.Empty(shell.Navigation.ModalStack);
	}

	[Fact(Timeout = (int)TestDuration.Medium)]
	public async Task CloseAsync_ShouldThrowOperationCanceledException_WhenItsTokenIsCanceledWhileNavigationRemovesThePopup()
	{
		// Arrange
		var navigation = SetRootPage(RootPageType.ContentPage);
		var popup = new Popup();
		var showPopupTask = navigation.ShowPopupAsync(popup, PopupOptions.Empty, TestContext.Current.CancellationToken);
		var popupPage = await WaitForTopPopupPageAsync(navigation);
		using var cancellationTokenSource = new CancellationTokenSource();
		var closeTask = RunWhenDisappearing(popupPage, () =>
		{
			var popupCloseTask = popup.CloseAsync(cancellationTokenSource.Token);
			cancellationTokenSource.Cancel();
			return popupCloseTask;
		});

		// Act
		await navigation.PopModalAsync(false);

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => closeTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken));
		Assert.True((await showPopupTask.WaitAsync(completionTimeout, TestContext.Current.CancellationToken)).WasDismissedByTappingOutsideOfPopup);
	}

	static async Task<PopupPage> WaitForTopPopupPageAsync(INavigation navigation, int modalStackCount = 1)
	{
		// A Shell pushes a popup only after awaiting, so the PopupPage is not on the ModalStack yet when ShowPopupAsync returns its Task
		for (var i = 0; i < 200 && navigation.ModalStack.Count < modalStackCount; i++)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		Assert.Equal(modalStackCount, navigation.ModalStack.Count);
		return Assert.IsType<PopupPage>(navigation.ModalStack[^1]);
	}

	static Task RunWhenDisappearing(PopupPage popupPage, Func<Task> closeAgain)
	{
		var closeAgainSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		popupPage.Disappearing += HandleDisappearing;
		return closeAgainSource.Task;

		async void HandleDisappearing(object? sender, EventArgs e)
		{
			popupPage.Disappearing -= HandleDisappearing;
			await CompleteAsync(closeAgainSource, closeAgain);
		}
	}

	static async Task CompleteAsync(TaskCompletionSource source, Func<Task> closeAgain)
	{
		try
		{
			await closeAgain();
			source.SetResult();
		}
		catch (Exception exception)
		{
			source.SetException(exception);
		}
	}

	// Not inlined, so that no local of the test keeps the PopupPage alive
	[MethodImpl(MethodImplOptions.NoInlining)]
	static async Task<WeakReference> ShowAndCloseWithoutKeepingThePopupPageAsync(INavigation navigation, Popup popup)
	{
		var showPopupTask = navigation.ShowPopupAsync(popup, new PopupOptions(), TestContext.Current.CancellationToken);
		var popupPageReference = new WeakReference(await WaitForTopPopupPageAsync(navigation));

		await popup.CloseAsync(TestContext.Current.CancellationToken);
		await showPopupTask;
		return popupPageReference;
	}

	static SemaphoreSlim GetNavigationSemaphore() =>
		(SemaphoreSlim?)typeof(PopupPage).GetField("navigationSemaphoreSlim", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null)
		?? throw new InvalidOperationException("PopupPage.navigationSemaphoreSlim was not found");
}