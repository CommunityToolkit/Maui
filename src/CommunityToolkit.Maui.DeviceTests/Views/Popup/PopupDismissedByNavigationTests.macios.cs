using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Maui.Views;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopupDismissedByNavigationTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task TwoPopupsOnTopOfAModalNavigationPageCloseOneAfterTheOther(bool closeWithClosePopupAsync) =>
		RunInShellAsync((shell, host) =>
		{
			UIViewController? viewControllerOfTheModalNavigationPage = null;

			// A closed popup must leave the modal NavigationPage as the view controller on top, as it was before the popups were shown, and must have left its native navigation controller.
			// The popups are pushed into the NavigationPage and not presented, so only the depth of the native navigation controller shows whether a popup's view controller is gone.
			return PopupDismissedByNavigationScenarios.CloseTwoPopupsOneAfterTheOther(shell, closeWithClosePopupAsync, async (modalNavigationPage, expectedDepth) =>
			{
				if (expectedDepth is not int depth)
				{
					viewControllerOfTheModalNavigationPage = GetDeepestPresentedViewController(host.PlatformWindow);
					return;
				}

				await AssertionExtensions.AssertEventually(() => ReferenceEquals(GetDeepestPresentedViewController(host.PlatformWindow), viewControllerOfTheModalNavigationPage),
					timeout: 5000, message: "The view controller of the modal NavigationPage is not the one on top.");

				var navigationController = FindNavigationController((modalNavigationPage.Handler as IPlatformViewHandler)?.ViewController)
					?? throw new InvalidOperationException("The modal NavigationPage has no UINavigationController.");
				await AssertionExtensions.AssertEventually(() => navigationController.ViewControllers?.Length == depth,
					timeout: 5000, message: $"The native navigation controller of the modal NavigationPage does not hold {depth} view controllers.");
			});
		});

	[Fact]
	public Task ShowPopupAsyncCompletesWhenShellPopsThePopupFromTheModalNavigationPage() =>
		RunInShellAsync((shell, _) => PopupDismissedByNavigationScenarios.CompleteWhenShellPopsThePopupFromTheModalNavigationPage(shell));

	[Fact]
	public Task ShowPopupAsyncCompletesWhenShellSwitchesToAnotherShellElement() =>
		RunInShellAsync((shell, _) => PopupDismissedByNavigationScenarios.CompleteWhenShellSwitchesToAnotherShellElement(shell));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task CloseThatWaitedWhileAnotherPopupWasShownThrowsPopupBlockedException(bool onTopOfAModalNavigationPage) =>
		RunInShellAsync((shell, _) => PopupDismissedByNavigationScenarios.CloseThatWaitedWhileAnotherPopupWasShownThrowsPopupBlockedException(shell, onTopOfAModalNavigationPage));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task CloseCalledAgainWhileAndAfterThePopupClosesCompletes(bool closeWithClosePopupAsync) =>
		RunInShellAsync((shell, _) => PopupDismissedByNavigationScenarios.CloseCalledAgainWhileAndAfterThePopupClosesCompletes(shell, closeWithClosePopupAsync));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task CloseCalledAgainWhileAndAfterThePopupClosesCompletesWithoutAShell(bool closeWithClosePopupAsync) =>
		RunInContentPageAsync(page => PopupDismissedByNavigationScenarios.CloseCalledAgainWhileAndAfterThePopupClosesCompletes(page, closeWithClosePopupAsync));

	[Fact]
	public Task ClosePopupAsyncCalledAgainWhileThePopupClosesKeepsThePopupBelowOpen() =>
		RunInShellAsync((shell, _) => PopupDismissedByNavigationScenarios.ClosePopupAsyncCalledAgainWhileThePopupClosesKeepsThePopupBelowOpen(shell));

	[Fact]
	public Task ClosePopupAsyncCalledAgainWhileThePopupClosesKeepsThePopupBelowOpenWithoutAShell() =>
		RunInContentPageAsync(page => PopupDismissedByNavigationScenarios.ClosePopupAsyncCalledAgainWhileThePopupClosesKeepsThePopupBelowOpen(page));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task CloseOfAPopupShownInAppearingWhileAModalPageClosesCompletes(bool closeWhenOpened) =>
		RunInContentPageAsync(page => PopupDismissedByNavigationScenarios.CloseOfAPopupShownInAppearingWhileAModalPageClosesCompletes(page, closeWhenOpened));

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public Task CloseBeforeThePopupHasOpenedClosesItOnceItHasOpened(bool showWhileAModalPageCloses, bool closeWithClosePopupAsync) =>
		RunInShellAsync((shell, _) => PopupDismissedByNavigationScenarios.CloseBeforeThePopupHasOpenedClosesItOnceItHasOpened(shell, showWhileAModalPageCloses, closeWithClosePopupAsync));

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public Task CloseBeforeThePopupHasOpenedClosesItOnceItHasOpenedWithoutAShell(bool showWhileAModalPageCloses, bool closeWithClosePopupAsync) =>
		RunInContentPageAsync(page => PopupDismissedByNavigationScenarios.CloseBeforeThePopupHasOpenedClosesItOnceItHasOpened(page, showWhileAModalPageCloses, closeWithClosePopupAsync));

	[Fact]
	public Task CloseCalledWhileShellNavigationRemovesThePopupCompletes() =>
		RunInShellAsync((shell, _) => PopupDismissedByNavigationScenarios.CloseCalledWhileShellNavigationRemovesThePopupCompletes(shell));

	[Fact]
	public Task ShowPopupAsyncCompletesWhenOtherCodePopsTheModalPage() =>
		RunInShellAsync((shell, _) => PopupDismissedByNavigationScenarios.CompleteWhenOtherCodePopsTheModalPage(shell));

	[Fact]
	public Task ShowPopupAsyncCompletesWhenThePageOfTheWindowIsReplaced() =>
		RunInShellAsync(async (shell, host) =>
		{
			var popup = new Popup();
			var closedCount = 0;
			var hasOpened = false;
			popup.Closed += (_, _) => closedCount++;
			popup.Opened += (_, _) => hasOpened = true;

			var showPopupTask = shell.ShowPopupAsync(popup, new PopupOptions { Shape = null }, token: CancellationToken.None);
			await AssertionExtensions.AssertEventually(() => shell.Navigation.ModalStack.OfType<PopupPage>().Count() == 1 && hasOpened, timeout: 5000, message: "The popup was never shown.");

			host.Window.Page = new ContentPage();
			var result = await showPopupTask.WaitAsync(TimeSpan.FromSeconds(5));

			Assert.True(result.WasDismissedByTappingOutsideOfPopup);
			Assert.Equal(1, closedCount);
		});

	// A regression guard: with a Shell as the root page, .NET MAUI raises no NavigatedTo from its modal stack, so this test passes with a synchronous raise too.
	// The unit test with a ContentPage root and a queueing dispatcher proves why the raise is dispatched.
	// The Closed handler of a popup that navigation removed shows another popup right away, and that popup must be shown on top of the page .NET MAUI has finished removing
	[Fact]
	public Task ClosedHandlerOfAPopupRemovedByNavigationCanShowAnotherPopup() =>
		RunInShellAsync(async (shell, host) =>
		{
			var firstPopup = new Popup();
			var secondPopup = new Popup();
			var hasFirstOpened = false;
			var hasSecondOpened = false;
			Task<IPopupResult>? secondShowPopupTask = null;
			firstPopup.Opened += (_, _) => hasFirstOpened = true;
			secondPopup.Opened += (_, _) => hasSecondOpened = true;
			firstPopup.Closed += (_, _) => secondShowPopupTask = shell.ShowPopupAsync(secondPopup, new PopupOptions { Shape = null }, token: CancellationToken.None);

			var firstShowPopupTask = shell.ShowPopupAsync(firstPopup, new PopupOptions { Shape = null }, token: CancellationToken.None);
			await AssertionExtensions.AssertEventually(() => hasFirstOpened, timeout: 5000, message: "The first popup was never shown.");

			await shell.GoToAsync("//second");
			await firstShowPopupTask.WaitAsync(TimeSpan.FromSeconds(5));
			await AssertionExtensions.AssertEventually(() => hasSecondOpened, timeout: 5000, message: "The popup shown by the Closed handler was never shown.");

			Assert.Single(shell.Navigation.ModalStack.OfType<PopupPage>());
			Assert.NotSame(host.PlatformWindow.RootViewController, GetDeepestPresentedViewController(host.PlatformWindow));

			await shell.ClosePopupAsync().WaitAsync(TimeSpan.FromSeconds(5));
			await (secondShowPopupTask ?? throw new InvalidOperationException("The Closed handler did not show a popup.")).WaitAsync(TimeSpan.FromSeconds(5));
		});

	static UINavigationController? FindNavigationController(UIViewController? viewController)
	{
		if (viewController is UINavigationController navigationController)
		{
			return navigationController;
		}

		return viewController?.ChildViewControllers.Select(FindNavigationController).FirstOrDefault(static found => found is not null);
	}
}