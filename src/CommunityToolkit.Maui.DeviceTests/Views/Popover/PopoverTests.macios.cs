using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using CoreGraphics;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit.Sdk;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	const double arrowLength = 13;

	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.ViewController?.PresentingViewController is not null;

	static bool IsNativeViewEnabled(Button button) => button.Handler?.PlatformView is UIControl nativeControl
		? nativeControl.Enabled
		: throw new InvalidOperationException("The button has no native control to check.");

	static object? GetNativePopover(PopoverPresenter presenter) => presenter.ViewController;

	static double GetNativePopoverOpacity(PopoverPresenter presenter) => presenter.PresentationController?.ContainerView?.Alpha ?? throw new InvalidOperationException("The popover has no container view.");

	static double GetContentOpacity(Popover popover) => ((popover.Handler?.ContainerView ?? popover.Handler?.PlatformView) as UIView)?.Alpha ?? throw new InvalidOperationException("The popover has no native view.");

	static bool IsShown(object nativePopover) => nativePopover is UIViewController { PresentingViewController: not null };

	// On Mac Catalyst the popover is in its own NSPopover window, and UIKit's window conversion doesn't map it into the anchor's window, so only its size is comparable there
	static Rect GetNativePopoverBoundsInWindow(PopoverPresenter presenter)
	{
		var view = presenter.ViewController?.View ?? throw new InvalidOperationException("The native popover is not shown.");

		// Since iOS 13 the view of a popover includes its arrow, and its safe area is the body
		var bounds = view.ConvertRectToView(view.SafeAreaLayoutGuide.LayoutFrame, null);

		// A body that UIKit can't lay out (a zero preferred size, seen on iOS 15.5) converts to CGRect.Infinite, whose parts are finite doubles
		return bounds.IsInfinite() || bounds.IsNull() ? Rect.Zero : new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
	}

	static Rect GetAnchorBoundsInWindow(View anchor)
	{
		var anchorView = anchor.Handler?.PlatformView as UIView ?? throw new InvalidOperationException("The anchor has no native view.");
		var bounds = anchorView.ConvertRectToView(anchorView.Bounds, null);
		return new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
	}

	static Rect GetWindowBounds(View anchor)
	{
		var window = GetPlatformWindow(anchor);
		return new Rect(window.Bounds.X, window.Bounds.Y, window.Bounds.Width, window.Bounds.Height);
	}

	static UIWindow GetPlatformWindow(VisualElement element) =>
		(element.Handler?.PlatformView as UIView)?.Window ?? throw new InvalidOperationException("The element is not in a window.");

	static UIViewController? GetViewControllerOf(View anchor)
	{
		for (UIResponder? responder = anchor.Handler?.PlatformView as UIView; responder is not null; responder = responder.NextResponder)
		{
			if (responder is UIViewController viewController)
			{
				return viewController;
			}
		}

		return null;
	}

	// The wrapper retains the coordinator; its last release must come from the main thread, not the finalizer thread (dotnet/macios#27420)
	static bool IsATransitionRunning(View anchor)
	{
		using var coordinator = GetViewControllerOf(anchor)?.GetTransitionCoordinator();
		return coordinator is not null;
	}

	// On Mac Catalyst the root view controller is .NET MAUI's WindowViewController around the page, so it is an ancestor of the anchor's view controller
	static string DescribeRunningTransitions(View anchor) =>
		$"the anchor's view controller reports {DescribeRunningTransition(GetViewControllerOf(anchor))} and the root view controller reports {DescribeRunningTransition((anchor.Handler?.PlatformView as UIView)?.Window?.RootViewController)}";

	static string DescribeRunningTransition(UIViewController? viewController)
	{
		using var coordinator = viewController?.GetTransitionCoordinator();
		return coordinator is null ? "no transition" : $"the transition 0x{(nint)coordinator.Handle:x}";
	}

	sealed class PageTransitionRecorder
	{
		IUIViewControllerTransitionCoordinator? transitionOfLoaded;
		bool hasTransitionOfLoadedEnded;
		string reportWhenLoaded = "Loaded was not raised.";
		string reportWhenOpened = "Opened was not raised.";

		public bool WasTransitionRunningWhenLoaded { get; private set; }

		public bool WasTransitionRunningWhenOpened { get; private set; }

		public string Report => $"{reportWhenLoaded} {reportWhenOpened}";

		public void RecordLoaded(View anchor)
		{
			var transitions = DescribeRunningTransitions(anchor);
			transitionOfLoaded = GetViewControllerOf(anchor)?.GetTransitionCoordinator();
			WasTransitionRunningWhenLoaded = transitionOfLoaded is not null;

			// UIKit can call the completion after the transition ends even when it refuses to queue the animation
			var didUIKitQueueAnimation = transitionOfLoaded?.AnimateAlongsideTransition(static _ => { }, _ => hasTransitionOfLoadedEnded = true) ?? false;
			reportWhenLoaded = WasTransitionRunningWhenLoaded
				? $"When Loaded was raised, {transitions}, and UIKit {(didUIKitQueueAnimation ? "queued" : "refused to queue")} an animation alongside the anchor's transition."
				: $"When Loaded was raised, {transitions}.";
		}

		public void RecordOpened(View anchor)
		{
			WasTransitionRunningWhenOpened = IsATransitionRunning(anchor);
			var transitions = DescribeRunningTransitions(anchor);
			reportWhenOpened = WasTransitionRunningWhenLoaded
				? $"When Opened was raised, {transitions}, and UIKit had {(hasTransitionOfLoadedEnded ? "" : "not ")}reported the end of the anchor's transition of Loaded."
				: $"When Opened was raised, {transitions}.";
		}

		// Until this runs, the wrapper keeps the coordinator of Loaded alive, so no later transition reuses its address in the report
		public void ReleaseTransitionOfLoaded()
		{
			transitionOfLoaded?.Dispose();
			transitionOfLoaded = null;
		}
	}

	// The presenter's rule: the safe area of the window, inset by the margins of the presentation controller
	static Rect GetUsableBoundsInWindow(View anchor, UIPopoverPresentationController presentationController)
	{
		var safeArea = GetPlatformWindow(anchor).SafeAreaLayoutGuide.LayoutFrame;
		var margins = presentationController.PopoverLayoutMargins;
		return new Rect(safeArea.X + margins.Left, safeArea.Y + margins.Top, Math.Max(0, safeArea.Width - margins.Left - margins.Right), Math.Max(0, safeArea.Height - margins.Top - margins.Bottom));
	}

	static void AddToMargins(UIPopoverPresentationController presentationController, double left, double right)
	{
		var margins = presentationController.PopoverLayoutMargins;
		presentationController.PopoverLayoutMargins = new UIEdgeInsets(margins.Top, (nfloat)(margins.Left + left), margins.Bottom, (nfloat)(margins.Right + right));
	}

	static void RepositionAsUIKitDoes(UIPopoverPresentationController presentationController)
	{
		// UIKit calls WillRepositionPopover on a rotation or a resize, and changing the margins doesn't, so a test makes the call
		var popoverDelegate = Assert.IsType<UIPopoverPresentationControllerDelegate>(presentationController.Delegate, exactMatch: false);
		var targetRect = presentationController.SourceRect;
		var sourceView = presentationController.SourceView ?? throw new InvalidOperationException("The popover has no source view.");
		popoverDelegate.WillRepositionPopover(presentationController, ref targetRect, ref sourceView);
	}

	static async Task ClosePopoverAsync(Popover popover, Task showTask)
	{
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}

	static Button CreateCenteredAnchor() => new()
	{
		Text = "Anchor",
		WidthRequest = 60,
		HeightRequest = 40,
		HorizontalOptions = LayoutOptions.Center,
		VerticalOptions = LayoutOptions.Center
	};

	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInMauiWindowAsync(page, isPagePresentedModally: false, page, async _ =>
		{
			await HideTheSoftwareKeyboardAsync(page);
			await scenario();
		});

	// An earlier test of the full run can leave the keyboard up, and the popover then correctly keeps out of the area it covers, so the geometry tests would measure a shrunken window
	static async Task HideTheSoftwareKeyboardAsync(ContentPage page)
	{
		if (OperatingSystem.IsMacCatalyst())
		{
			return;
		}

		// On iOS 26.5 the keyboard came back after a popover closed and editing had ended once, so every check ends editing again
		await AssertionExtensions.AssertEventually(() =>
		{
			EndEditingInEveryWindowOfTheScene(page);
			return !IsTheSoftwareKeyboardShown(page);
		}, nativeStateTimeout, message: "Ending editing in every window of the scene did not hide the software keyboard.");

		await MakeUIKitForgetTheEarlierKeyboardAsync(GetPlatformWindow(page));
	}

	// On iOS 26.5 after the other suites, UIKit kept every popover out of the bottom 318 points, with no window, first responder or keyboard on the screen.
	// UIKit forgets a keyboard only when one is shown and hidden again, and it posts the hiding only after the showing has finished
	static async Task MakeUIKitForgetTheEarlierKeyboardAsync(UIWindow window)
	{
		const double inputViewHeight = 100;
		var shownSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var hiddenSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using var shownObserver = UIKeyboard.Notifications.ObserveDidShow((_, _) => shownSource.TrySetResult());
		using var hiddenObserver = UIKeyboard.Notifications.ObserveDidHide((_, _) => hiddenSource.TrySetResult());
		using var inputView = new UIView(new CGRect(0, 0, 0, inputViewHeight));
		using var textField = new UITextField { InputView = inputView };
		window.AddSubview(textField);

		try
		{
			textField.BecomeFirstResponder();
			await Task.WhenAny(shownSource.Task, Task.Delay(nativeStateTimeout));
			textField.ResignFirstResponder();
			await Task.WhenAny(hiddenSource.Task, Task.Delay(nativeStateTimeout));
		}
		finally
		{
			textField.RemoveFromSuperview();
		}
	}

	// For a popover that UIKit makes smaller than the window allows: what else is on the screen, and what UIKit keeps the popover out of
	static string DescribeTheScreen(PopoverPresenter presenter)
	{
		var windows = UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().SelectMany(scene => scene.Windows).Select(window =>
			$"{window.GetType().Name} {window.Frame} level {window.WindowLevel} {(window.IsKeyWindow ? "key " : string.Empty)}{(window.Hidden ? "hidden " : string.Empty)}first responder {FindFirstResponder(window)?.GetType().Name ?? "none"}");
		var containerView = presenter.PresentationController?.ContainerView;
		return $"UIKit's container is {containerView?.Frame} with safe area {containerView?.SafeAreaInsets} and margins {presenter.PresentationController?.PopoverLayoutMargins}. Windows: {string.Join("; ", windows)}.";
	}

	static UIView? FindFirstResponder(UIView view) => view.IsFirstResponder ? view : view.Subviews.Select(FindFirstResponder).FirstOrDefault(responder => responder is not null);

	static void EndEditingInEveryWindowOfTheScene(ContentPage page)
	{
		var window = GetPlatformWindow(page);
		foreach (var sceneWindow in window.WindowScene?.Windows ?? [window])
		{
			sceneWindow.EndEditing(true);
		}
	}

	// Reads no keyboard layout guide: the first read creates the guide of the window, and the popover must be the one that creates it
	static async Task WaitUntilUIKitShowsTheDockedInputViewAsync(ContentPage page, UITextField textField, Func<CGRect> getKeyboardFrameReportedByUIKit)
	{
		try
		{
			await AssertionExtensions.AssertEventually(() => textField.InputView?.Window is not null && getKeyboardFrameReportedByUIKit().Height > 0, nativeStateTimeout);
		}
		catch (XunitException)
		{
			var keyboardFrame = getKeyboardFrameReportedByUIKit();
			throw new XunitException($"The docked input view did not show: the text field {(textField.IsFirstResponder ? "is" : "is not")} the first responder, the input view {(textField.InputView?.Window is null ? "is not" : "is")} in a window, and UIKit's last keyboard frame is {keyboardFrame}.");
		}
	}

	static bool IsTheSoftwareKeyboardShown(ContentPage page)
	{
		var window = GetPlatformWindow(page);
		var rootView = window.RootViewController?.View ?? throw new InvalidOperationException("The window has no root view.");
		// Each test's window is new, so the keyboard layout guide is created here and has a frame only after a layout pass
		var keyboardLayoutGuide = rootView.KeyboardLayoutGuide;
		rootView.SetNeedsLayout();
		rootView.LayoutIfNeeded();
		return keyboardLayoutGuide.LayoutFrame.Height > rootView.SafeAreaInsets.Bottom + 1;
	}

	[Fact]
	public Task SourceRectIsLeftUnset() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		Assert.True(getPresenter().PresentationController?.SourceRect.IsNull() ?? false);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Theory]
	[InlineData(PopoverPlacement.Top)]
	[InlineData(PopoverPlacement.Bottom)]
	[InlineData(PopoverPlacement.Leading)]
	[InlineData(PopoverPlacement.Trailing)]
	[InlineData(PopoverPlacement.Default)]
	public Task OnlyTheArrowOfTheCalculatedSideIsPermitted(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
		var presenter = getPresenter();
		var permittedArrowDirections = presenter.PresentationController?.PermittedArrowDirections;
		var arrowDirection = presenter.PresentationController?.ArrowDirection;
		var side = presenter.CurrentLayout?.Side ?? throw new InvalidOperationException("The presenter has no layout.");
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		var expectedArrowDirections = placement is PopoverPlacement.Default ? UIPopoverArrowDirection.Any : side switch
		{
			PopoverSide.Top => UIPopoverArrowDirection.Down,
			PopoverSide.Bottom => UIPopoverArrowDirection.Up,
			PopoverSide.Left => UIPopoverArrowDirection.Right,
			_ => UIPopoverArrowDirection.Left
		};
		AotSafeAssert.Equal(expectedArrowDirections, permittedArrowDirections);
		if (placement is not PopoverPlacement.Default)
		{
			Skip.If(OperatingSystem.IsMacCatalyst(), "On Mac Catalyst, UIPopoverPresentationController.ArrowDirection reads Unknown once the popover has opened, so the arrow AppKit draws can't be checked.");
			AotSafeAssert.Equal(expectedArrowDirections, arrowDirection);
		}
	});

	[Theory]
	[InlineData(PopoverPlacement.Default)]
	[InlineData(PopoverPlacement.Bottom)]
	public Task WrappingContentThatOnlyFitsBesideTheAnchorOpensThereAtItsFullHeight(PopoverPlacement placement) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var windowBounds = GetWindowBounds(anchor);
		// Too tall for the room above and below the anchor, but complete in the room beside it
		var contentArea = 0.55 * windowBounds.Width * windowBounds.Height;
		var popover = CreatePopover(out var getPresenter, new WrappingAreaView(contentArea));

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });
		var presenter = getPresenter();
		var layout = presenter.CurrentLayout ?? throw new InvalidOperationException("The presenter has no layout.");
		var expectedHeight = contentArea / layout.Bounds.Width;
		var arrowDirection = presenter.PresentationController?.ArrowDirection;

		// UIKit keeps the popover clear of a keyboard that an earlier test left up, and gives it the full height only once that keyboard is gone
		var isShownAtItsFullHeight = OperatingSystem.IsMacCatalyst()
			|| await AssertHelpers.Wait(() => Math.Abs(GetNativePopoverBoundsInWindow(presenter).Height - layout.Bounds.Height) <= 1, nativeStateTimeout);
		var nativeBounds = GetNativePopoverBoundsInWindow(presenter);
		var keyboardGuideHeight = GetPlatformWindow(anchor).RootViewController?.View?.KeyboardLayoutGuide.LayoutFrame.Height;
		var screenDescription = DescribeTheScreen(presenter);
		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");

		// Assert
		Assert.Equal(PopoverSide.Right, layout.Side);
		Assert.True(Math.Abs(layout.Bounds.Height - expectedHeight) <= 1, $"The presenter asked for a height of {layout.Bounds.Height}, not {expectedHeight}, in a window of {windowBounds}.");
		Skip.If(OperatingSystem.IsMacCatalyst(), macCatalystPopoverPositionSkipReason);
		AotSafeAssert.Equal(UIPopoverArrowDirection.Left, arrowDirection);
		Assert.True(isShownAtItsFullHeight, $"UIKit shows the popover at {nativeBounds}, not {layout.Bounds.Height} high, in a window of {windowBounds}. The keyboard layout guide is {keyboardGuideHeight} high. {screenDescription}");
	}, horizontalOptions: LayoutOptions.Start);

	[Fact]
	public Task AnAnchorThatFillsTheWindowGetsNoArrow() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		anchor.WidthRequest = -1;
		anchor.HeightRequest = -1;
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 50, Color = Colors.Red });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		var layout = presenter.CurrentLayout ?? throw new InvalidOperationException("The presenter has no layout.");
		var permittedArrowDirections = presenter.PresentationController?.PermittedArrowDirections;
		var arrowDirection = presenter.PresentationController?.ArrowDirection;
		var preferredContentSize = presenter.ViewController?.PreferredContentSize ?? throw new InvalidOperationException("The native popover is not shown.");
		var nativeBounds = GetNativePopoverBoundsInWindow(presenter);
		var windowBounds = GetWindowBounds(anchor);

		// Assert
		Assert.False(layout.HasArrow, "The popover has a layout with an arrow.");
		AotSafeAssert.Equal((UIPopoverArrowDirection)0, permittedArrowDirections);
		Assert.True(preferredContentSize.Height >= 49, $"The preferred content size is {preferredContentSize.Height} DIPs high, less than its 50 DIPs of content.");
		Assert.True(arrowDirection is null or UIPopoverArrowDirection.Unknown or (UIPopoverArrowDirection)0, $"UIKit reports the arrow direction {arrowDirection} for a popover without an arrow.");
		Assert.True(nativeBounds.Height >= 49, $"UIKit shows the popover {nativeBounds.Height} DIPs high, less than its 50 DIPs of content.");

		// On Mac Catalyst the popover is in its own window, which UIKit can't map into the anchor's
		if (!OperatingSystem.IsMacCatalyst())
		{
			Assert.True(windowBounds.Contains(nativeBounds), $"The popover at {nativeBounds} is outside the window at {windowBounds}.");
		}

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	}, horizontalOptions: LayoutOptions.Fill, verticalOptions: LayoutOptions.Fill);

	[Fact]
	public Task PreferredContentSizeMatchesTheCalculatedLayout() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 120, HeightRequest = 70 });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);

		// Assert
		var presenter = getPresenter();
		var layout = presenter.CurrentLayout ?? throw new InvalidOperationException("The presenter has no layout.");
		var preferredContentSize = presenter.ViewController?.PreferredContentSize ?? throw new InvalidOperationException("The native popover is not shown.");
		Assert.Equal(layout.Bounds.Width, preferredContentSize.Width, 0.5);
		Assert.Equal(layout.Bounds.Height, preferredContentSize.Height, 0.5);

		var nativeBounds = GetNativePopoverBoundsInWindow(presenter);
		Assert.Equal(layout.Bounds.Width, nativeBounds.Width, tolerance: 1.0);
		Assert.Equal(layout.Bounds.Height, nativeBounds.Height, tolerance: 1.0);

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public Task APopoverThatCannotBeDismissedSetsModalInPresentation(bool canBeDismissed) => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { CanBeDismissedByTappingOutsideOfPopover = canBeDismissed });

		// Assert
		var presenter = getPresenter();
		AotSafeAssert.Equal(!canBeDismissed, presenter.ViewController?.ModalInPresentation);
		AotSafeAssert.Equal(canBeDismissed, presenter.PresentationController?.Delegate?.ShouldDismiss(presenter.PresentationController));

		await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
		await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
	});

	[Theory]
	[InlineData(PopoverPlacement.Top)]
	[InlineData(PopoverPlacement.Bottom)]
	public async Task MeasureTheArrowLength(PopoverPlacement placement)
	{
		Skip.If(OperatingSystem.IsMacCatalyst(), macCatalystPopoverPositionSkipReason);

		await RunWithAnchorAsync(async (_, anchor) =>
		{
			// Arrange
			var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = 60 });

			// Act
			var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = placement });

			// Assert
			var popoverBounds = GetNativePopoverBoundsInWindow(getPresenter());
			var anchorBounds = GetAnchorBoundsInWindow(anchor);
			var distance = placement is PopoverPlacement.Bottom ? popoverBounds.Top - anchorBounds.Bottom : anchorBounds.Top - popoverBounds.Bottom;
			Assert.Equal(arrowLength, distance, tolerance: 2.0);

			await WaitForStepAsync(popover.CloseAsync(), "CloseAsync");
			await WaitForStepAsync(showTask, "ShowAsync after CloseAsync");
		});
	}

	[Fact]
	public Task ShowAsyncCanceledDuringAPageTransitionFaultsWithoutShowingThePopover() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var _, new Label { Text = "Popover content" });
		using var cancellationTokenSource = new CancellationTokenSource();
		var rootViewController = GetPlatformWindow(anchor).RootViewController ?? throw new InvalidOperationException("The window has no root view controller.");
		var transitionViewController = new UIViewController();
		var presentationTask = rootViewController.PresentViewControllerAsync(transitionViewController, true);

		try
		{
			using var presentationCoordinator = transitionViewController.GetTransitionCoordinator();
			var wasTransitionRunning = IsATransitionRunning(anchor) || presentationCoordinator is not null;
			Skip.If(!wasTransitionRunning, "No page transition was running before the show, so the cancellation could not reach the wait for the transition.");

			// Act
			var resultOrException = popover.TryShowAsync(anchor, token: cancellationTokenSource.Token);
			await cancellationTokenSource.CancelAsync();
			var result = await WaitForStepAsync(resultOrException, "TryShowAsync");

			// Assert
			Assert.IsType<OperationCanceledException>(result.Value, exactMatch: false);
			Assert.False(popover.IsOpen);
			Assert.Null(transitionViewController.PresentedViewController);
		}
		finally
		{
			// UIKit drops a dismissal requested while the presentation still animates and never calls its completion.
			await WaitForStepAsync(presentationTask, "the presentation of the view controller");
			if (transitionViewController.PresentingViewController is not null)
			{
				await WaitForStepAsync(transitionViewController.DismissViewControllerAsync(true), "the dismissal of the view controller");
			}
		}
	});

	[Fact]
	public async Task ShowAsyncFromTheLoadedEventOfAnAnchorOnAnAnimatedModalPageShowsThePopover()
	{
		// Arrange
		SetupBuilder();
		var rootPage = new ContentPage();
		var anchor = CreateCenteredAnchor();
		var modalPage = new ContentPage { Padding = 0, Content = new Grid { Children = { anchor } } };
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTaskSource = new TaskCompletionSource<Task<IPopoverResult>>(TaskCreationOptions.RunContinuationsAsynchronously);
		var transitionRecorder = new PageTransitionRecorder();
		anchor.Loaded += OnAnchorLoaded;
		popover.Opened += (_, _) => transitionRecorder.RecordOpened(anchor);

		// Act
		await RunInMauiWindowAsync(rootPage, isPagePresentedModally: false, rootPage, host => WaitForStepAsync(RunScenarioAsync(host), "the test", scenarioTimeout));

		// Assert
		Assert.False(transitionRecorder.WasTransitionRunningWhenOpened, $"The popover opened during a page transition. {transitionRecorder.Report}");
		Skip.If(!transitionRecorder.WasTransitionRunningWhenLoaded, $".NET MAUI raised Loaded after the animation of the modal page, so this run didn't show the popover during a transition. {transitionRecorder.Report}");

		async Task RunScenarioAsync(HostedMauiWindow host)
		{
			try
			{
				Task? pushTask = null;
				var showTask = await ShowAndWaitUntilOpenedAsync(popover, () =>
				{
					pushTask = host.Window.Navigation.PushModalAsync(modalPage, true);
					return showTaskSource.Task.Unwrap();
				});

				var presenter = getPresenter();
				await AssertNativePopoverIsShownAsync(presenter, true);
				var presentingViewController = presenter.ViewController?.PresentingViewController;
				Assert.Same(host.PlatformWindow.RootViewController?.PresentedViewController, presentingViewController);

				await ClosePopoverAsync(popover, showTask);
				await WaitForStepAsync(pushTask ?? throw new InvalidOperationException("The modal page was never pushed."), "PushModalAsync");
				await WaitForStepAsync(host.Window.Navigation.PopModalAsync(false), "PopModalAsync");
				modalPage.DisconnectHandlers();
			}
			finally
			{
				transitionRecorder.ReleaseTransitionOfLoaded();
			}
		}

		void OnAnchorLoaded(object? sender, EventArgs e)
		{
			anchor.Loaded -= OnAnchorLoaded;
			transitionRecorder.RecordLoaded(anchor);
			showTaskSource.TrySetResult(popover.ShowAsync(anchor));
		}
	}

	[Fact]
	public async Task ShowAsyncFromTheLoadedEventOfAnAnchorOnAPushedPageShowsThePopoverAfterThePush()
	{
		// Arrange
		SetupBuilder();
		var rootPage = new ContentPage();
		var navigationPage = new NavigationPage(rootPage);
		var anchor = CreateCenteredAnchor();
		var pushedPage = new ContentPage { Padding = 0, Content = new Grid { Children = { anchor } } };
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Popover content" });
		var showTaskSource = new TaskCompletionSource<Task<IPopoverResult>>(TaskCreationOptions.RunContinuationsAsynchronously);
		var transitionRecorder = new PageTransitionRecorder();
		anchor.Loaded += OnAnchorLoaded;
		popover.Opened += (_, _) => transitionRecorder.RecordOpened(anchor);

		// Act
		await RunInMauiWindowAsync(navigationPage, isPagePresentedModally: false, rootPage, _ => WaitForStepAsync(RunScenarioAsync(), "the test", scenarioTimeout));

		// Assert
		Assert.False(transitionRecorder.WasTransitionRunningWhenOpened, $"The popover opened during a page transition. {transitionRecorder.Report}");
		Skip.If(!transitionRecorder.WasTransitionRunningWhenLoaded, $".NET MAUI raised Loaded after the animation of the push, so this run didn't show the popover during a transition. {transitionRecorder.Report}");

		async Task RunScenarioAsync()
		{
			try
			{
				Task? pushTask = null;
				var showTask = await ShowAndWaitUntilOpenedAsync(popover, () =>
				{
					pushTask = navigationPage.PushAsync(pushedPage, true);
					return showTaskSource.Task.Unwrap();
				});

				await AssertNativePopoverIsShownAsync(getPresenter(), true);

				await ClosePopoverAsync(popover, showTask);
				await WaitForStepAsync(pushTask ?? throw new InvalidOperationException("The page was never pushed."), "PushAsync");
				await WaitForStepAsync(navigationPage.PopAsync(false), "PopAsync");
				pushedPage.DisconnectHandlers();
			}
			finally
			{
				transitionRecorder.ReleaseTransitionOfLoaded();
			}
		}

		void OnAnchorLoaded(object? sender, EventArgs e)
		{
			anchor.Loaded -= OnAnchorLoaded;
			transitionRecorder.RecordLoaded(anchor);
			showTaskSource.TrySetResult(popover.ShowAsync(anchor));
		}
	}

	[Fact]
	public Task ThePopoverKeepsItsSideAndShrinksWhenTheUsableAreaShrinks() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const double contentWidth = 100;
		const double roomRightOfAnchorAfterShrinking = 40;
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = contentWidth, HeightRequest = 60 });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Trailing });
		var presenter = getPresenter();
		var presentationController = presenter.PresentationController ?? throw new InvalidOperationException("The native popover is not shown.");
		AotSafeAssert.Equal(PopoverSide.Right, presenter.CurrentLayout?.Side);
		var anchorBounds = GetAnchorBoundsInWindow(anchor);
		var usableBounds = GetUsableBoundsInWindow(anchor, presentationController);

		// Act
		AddToMargins(presentationController, left: 0, right: usableBounds.Right - (anchorBounds.Right + arrowLength + roomRightOfAnchorAfterShrinking));
		RepositionAsUIKitDoes(presentationController);
		await AssertionExtensions.AssertEventually(() => presenter.CurrentLayout?.Bounds.Width <= roomRightOfAnchorAfterShrinking + 0.5, nativeStateTimeout, message: "The presenter did not shrink the popover to the room right of the anchor.");
		var side = presenter.CurrentLayout?.Side;
		var permittedArrowDirections = presentationController.PermittedArrowDirections;
		var bodyBounds = await GetLaidOutPopoverBoundsInWindowAsync(presenter);
		var arrowDirection = presentationController.ArrowDirection;
		await ClosePopoverAsync(popover, showTask);

		// Assert
		AotSafeAssert.Equal(PopoverSide.Right, side);
		Assert.Equal(UIPopoverArrowDirection.Left, permittedArrowDirections);
		Skip.If(OperatingSystem.IsMacCatalyst(), macCatalystPopoverPositionSkipReason);
		Assert.Equal(UIPopoverArrowDirection.Left, arrowDirection);
		Assert.Equal(PopoverSide.Right, GetSideOfAnchor(bodyBounds, anchorBounds));
		Assert.True(bodyBounds.Width <= roomRightOfAnchorAfterShrinking + 1, $"The popover {bodyBounds} is wider than the {roomRightOfAnchorAfterShrinking} DIPs right of the anchor.");
	});

	[Fact]
	public Task WrappingTextBesideTheAnchorGetsTheHeightItNeedsAtTheNarrowedWidth() => RunWithAnchorAsync(horizontalOptions: LayoutOptions.Start, scenario: async (_, anchor) =>
	{
		// Arrange
		const double roomRightOfAnchorAfterShrinking = 60;
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Wraps at a narrow width", LineBreakMode = LineBreakMode.WordWrap });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Trailing });
		var presenter = getPresenter();
		var presentationController = presenter.PresentationController ?? throw new InvalidOperationException("The native popover is not shown.");
		AotSafeAssert.Equal(PopoverSide.Right, presenter.CurrentLayout?.Side);
		var anchorBounds = GetAnchorBoundsInWindow(anchor);
		var usableBounds = GetUsableBoundsInWindow(anchor, presentationController);

		// Act
		AddToMargins(presentationController, left: 0, right: usableBounds.Right - (anchorBounds.Right + arrowLength + roomRightOfAnchorAfterShrinking));
		RepositionAsUIKitDoes(presentationController);
		await AssertionExtensions.AssertEventually(() => presenter.CurrentLayout?.Bounds.Width <= roomRightOfAnchorAfterShrinking + 0.5, nativeStateTimeout, message: "The presenter did not narrow the popover to the room right of the anchor.");
		var layout = presenter.CurrentLayout ?? throw new InvalidOperationException("The presenter has no layout.");
		var usableBoundsAfterShrinking = GetUsableBoundsInWindow(anchor, presentationController);
		var heightAtTheUsableWidth = ((IView)popover).Measure(usableBoundsAfterShrinking.Width, usableBoundsAfterShrinking.Height).Height;
		await ClosePopoverAsync(popover, showTask);

		// Assert
		Assert.True(layout.Bounds.Height > heightAtTheUsableWidth + 0.5, $"The height {layout.Bounds.Height} is still the {heightAtTheUsableWidth} measured at the usable width {usableBoundsAfterShrinking.Width}.");
	});

	[Fact]
	public Task WrappingTextBesideAnAnchorThatMovesGetsTheHeightItNeedsAtTheNarrowedWidth() => RunWithAnchorAsync(horizontalOptions: LayoutOptions.Start, scenario: async (_, anchor) =>
	{
		// Arrange
		const double roomRightOfAnchorAfterMoving = 60;
		var popover = CreatePopover(out var getPresenter, new Label { Text = "Wraps at a narrow width", LineBreakMode = LineBreakMode.WordWrap });
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Trailing });
		var presenter = getPresenter();
		var presentationController = presenter.PresentationController ?? throw new InvalidOperationException("The native popover is not shown.");
		AotSafeAssert.Equal(PopoverSide.Right, presenter.CurrentLayout?.Side);
		var anchorBounds = GetAnchorBoundsInWindow(anchor);
		var usableBounds = GetUsableBoundsInWindow(anchor, presentationController);
		var distanceToMove = usableBounds.Right - (anchorBounds.Right + arrowLength + roomRightOfAnchorAfterMoving);

		// Act
		anchor.Margin = new Thickness(anchor.Margin.Left + distanceToMove, anchor.Margin.Top, anchor.Margin.Right, anchor.Margin.Bottom);
		await AssertionExtensions.AssertEventually(() => GetAnchorBoundsInWindow(anchor).Right >= anchorBounds.Right + distanceToMove - 0.5, nativeStateTimeout, message: "The anchor did not move.");
		var heightAtTheUsableWidth = ((IView)popover).Measure(usableBounds.Width, usableBounds.Height).Height;
		var isShownNarrowerAndTaller = await AssertHelpers.Wait(() =>
		{
			var shownSize = GetShownSize(presenter);
			return shownSize.Width <= roomRightOfAnchorAfterMoving + 1 && shownSize.Height > heightAtTheUsableWidth + 0.5;
		}, nativeStateTimeout);
		var shownSizeAfterMoving = GetShownSize(presenter);
		await ClosePopoverAsync(popover, showTask);

		// Assert
		Assert.True(isShownNarrowerAndTaller, $"The popover is shown at {shownSizeAfterMoving}, not at most {roomRightOfAnchorAfterMoving} wide and taller than the {heightAtTheUsableWidth} measured at the usable width {usableBounds.Width}.");
	});

	// Mac Catalyst shows the popover in its own NSPopover window, whose frame UIKit doesn't map, so there the size handed to AppKit is read
	static Size GetShownSize(PopoverPresenter presenter)
	{
		if (!OperatingSystem.IsMacCatalyst())
		{
			return GetNativePopoverBoundsInWindow(presenter).Size;
		}

		var preferredContentSize = presenter.ViewController?.PreferredContentSize ?? CGSize.Empty;
		return new Size(preferredContentSize.Width, preferredContentSize.Height);
	}

	[Fact]
	public Task APopoverShownWhileTheKeyboardIsUpOpensAboveTheAnchorWhenOnlyThatSideFits()
	{
		Skip.If(OperatingSystem.IsMacCatalyst(), "Mac Catalyst has no software keyboard.");

		SetupBuilder();
		var entry = new Entry { Text = "Anchor", WidthRequest = 200, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
		var page = new ContentPage { Padding = 0, Content = new Grid { Children = { entry } } };

		// The popover must be the first to read the keyboard layout guide of its window, as in an app's first popover, so no helper that hides the keyboard reads it before
		return RunInMauiWindowAsync(page, isPagePresentedModally: false, page, _ => WaitForStepAsync(RunScenarioAsync(), "the test", scenarioTimeout));

		async Task RunScenarioAsync()
		{
			// Arrange
			const double clearance = 20;
			const double dockedInputViewHeight = 260;
			var textField = entry.Handler?.PlatformView as UITextField ?? throw new InvalidOperationException("The Entry has no native text field.");

			// UIKit docks a custom input view like the keyboard, also with a hardware keyboard connected and without the system keyboard's slow first bring-up on CI simulators
			textField.InputView = new UIView(new CGRect(0, 0, 0, dockedInputViewHeight));
			var keyboardFrameReportedByUIKit = CGRect.Empty;
			using var keyboardShownObserver = UIKeyboard.Notifications.ObserveDidShow((_, args) => keyboardFrameReportedByUIKit = args.FrameEnd);
			EndEditingInEveryWindowOfTheScene(page);
			entry.Focus();

			// The keyboard stays up when the test ends: on iOS 26.5 the keyboard layout guide of this window kept the docked input view after editing ended,
			// and the next test starts in a new window that hides the keyboard first
			await WaitUntilUIKitShowsTheDockedInputViewAsync(page, textField, () => keyboardFrameReportedByUIKit);
			var window = GetPlatformWindow(page);
			var rootView = window.RootViewController?.View ?? throw new InvalidOperationException("The window has no root view.");
			var keyboardTop = window.ConvertRectFromCoordinateSpace(keyboardFrameReportedByUIKit, window.Screen.CoordinateSpace).Top;
			var anchorBounds = GetAnchorBoundsInWindow(entry);
			Skip.If(anchorBounds.Bottom > keyboardTop, "The software keyboard covers the centered Entry on this screen.");
			var safeArea = window.SafeAreaLayoutGuide.LayoutFrame;
			var roomBelowAboveTheKeyboard = keyboardTop - anchorBounds.Bottom - arrowLength;
			var roomBelowIgnoringTheKeyboard = safeArea.Bottom - anchorBounds.Bottom - arrowLength - clearance;
			var roomAbove = anchorBounds.Top - safeArea.Top - arrowLength - clearance;
			var contentHeight = Math.Min(roomAbove, roomBelowIgnoringTheKeyboard);
			Skip.If(contentHeight <= roomBelowAboveTheKeyboard + 1, "On this screen no content height fits above the anchor, and below it only when the keyboard is ignored.");
			var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 100, HeightRequest = contentHeight });

			// Act
			var showTask = await ShowAndWaitUntilOpenedAsync(popover, entry, new PopoverOptions { Placement = PopoverPlacement.Bottom });
			var presenter = getPresenter();
			var side = presenter.CurrentLayout?.Side;
			var arrowDirection = presenter.PresentationController?.ArrowDirection;
			var guideHeightOfTheWindow = rootView.KeyboardLayoutGuide.LayoutFrame.Height;
			await ClosePopoverAsync(popover, showTask);

			// Assert
			Skip.If(!OperatingSystem.IsIOSVersionAtLeast(16) && guideHeightOfTheWindow <= rootView.SafeAreaInsets.Bottom + 1, $"On iOS {UIDevice.CurrentDevice.SystemVersion}, UIKit docked the input view at {keyboardFrameReportedByUIKit}, but the keyboard layout guide of the window still reports a height of {guideHeightOfTheWindow}, so a popover can't see the keyboard.");
			Assert.True(side is PopoverSide.Top, $"The popover opened on {side}, not above the anchor. The keyboard layout guide of the window is {guideHeightOfTheWindow} high; UIKit reported the keyboard at {keyboardFrameReportedByUIKit}.");
			AotSafeAssert.Equal(UIPopoverArrowDirection.Down, arrowDirection);
		}
	}

	[Fact]
	public Task ContentThatOutgrowsItsSideKeepsTheSideAndShrinksThePopover() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const double heightBeforeGrowing = 60;
		var box = new BoxView { WidthRequest = 100, HeightRequest = heightBeforeGrowing };
		var popover = CreatePopover(out var getPresenter, box);
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		var presentationController = presenter.PresentationController ?? throw new InvalidOperationException("The native popover is not shown.");
		AotSafeAssert.Equal(PopoverSide.Bottom, presenter.CurrentLayout?.Side);
		var anchorBounds = GetAnchorBoundsInWindow(anchor);
		var usableBounds = GetUsableBoundsInWindow(anchor, presentationController);
		var roomBelowAnchor = usableBounds.Bottom - anchorBounds.Bottom - arrowLength;

		// Act
		box.HeightRequest = roomBelowAnchor + 20;
		await AssertionExtensions.AssertEventually(() => presenter.CurrentLayout?.Bounds.Height >= roomBelowAnchor - 0.5, nativeStateTimeout, message: "The presenter did not grow the popover to the room below the anchor.");
		var layout = presenter.CurrentLayout ?? throw new InvalidOperationException("The presenter has no layout.");
		var permittedArrowDirections = presentationController.PermittedArrowDirections;
		var bodyBounds = await GetLaidOutPopoverBoundsInWindowAsync(presenter);
		var arrowDirection = presentationController.ArrowDirection;
		await ClosePopoverAsync(popover, showTask);

		// Assert
		Assert.Equal(PopoverSide.Bottom, layout.Side);
		Assert.Equal(roomBelowAnchor, layout.Bounds.Height, 0.5);
		Assert.Equal(UIPopoverArrowDirection.Up, permittedArrowDirections);
		Skip.If(OperatingSystem.IsMacCatalyst(), macCatalystPopoverPositionSkipReason);
		Assert.Equal(UIPopoverArrowDirection.Up, arrowDirection);
		Assert.Equal(PopoverSide.Bottom, GetSideOfAnchor(bodyBounds, anchorBounds));
		Assert.True(bodyBounds.Height > heightBeforeGrowing + 1, $"The popover {bodyBounds} did not grow.");
		Assert.True(bodyBounds.Bottom <= usableBounds.Bottom + 1, $"The popover {bodyBounds} goes below the usable area {usableBounds}.");
	});

	static void StartNativeDismissal(PopoverPresenter presenter) =>
		(presenter.ViewController ?? throw new InvalidOperationException("The native popover is not shown.")).DismissViewController(true, null);

	[Fact]
	public Task DismissingThePopoverNativelyCompletesWithDismissedByUser() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var label = new Label { Text = "Popover content" };
		var popover = CreatePopover(out var getPresenter, label);
		var closedCount = 0;
		popover.Closed += (_, _) => closedCount++;
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor);
		var presenter = getPresenter();
		var viewController = presenter.ViewController ?? throw new InvalidOperationException("The native popover is not shown.");
		var presentationController = presenter.PresentationController ?? throw new InvalidOperationException("The native popover is not shown.");

		// Act
		await viewController.DismissViewControllerAsync(true);

		// UIKit calls DidDismiss only after the user dismissed the popover, which a test can't do
		Assert.IsType<UIPopoverPresentationControllerDelegate>(presentationController.Delegate, exactMatch: false).DidDismiss(presentationController);
		var result = await WaitForStepAsync(showTask, "ShowAsync after the native dismissal");

		// Assert
		Assert.Equal(PopoverCloseReason.DismissedByUser, result.CloseReason);
		Assert.True(result.WasDismissedByTappingOutsideOfPopover);
		Assert.False(popover.IsOpen);
		Assert.Null(presenter.ViewController);
		Assert.Equal(1, closedCount);
		Assert.Null(label.Handler);
		await AssertNativePopoverIsShownAsync(presenter, false);
	});

	[Fact]
	public Task ThePopoverIsMeasuredAgainWhenTheUsableAreaShrinks() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var label = new Label { Text = string.Join(' ', Enumerable.Repeat("Popover content that wraps", 6)) };
		var popover = CreatePopover(out var getPresenter, label);
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		var presentationController = presenter.PresentationController ?? throw new InvalidOperationException("The native popover is not shown.");
		var before = await GetLaidOutPopoverBoundsInWindowAsync(presenter);

		// Act
		var marginToAddOnEachSide = (GetUsableBoundsInWindow(anchor, presentationController).Width - (before.Width / 2)) / 2;
		AddToMargins(presentationController, left: marginToAddOnEachSide, right: marginToAddOnEachSide);
		RepositionAsUIKitDoes(presentationController);

		// Assert
		await AssertionExtensions.AssertEventually(() =>
		{
			var after = GetNativePopoverBoundsInWindow(presenter);
			return after.Width <= (before.Width / 2) + 1 && after.Height > before.Height + 1;
		}, nativeStateTimeout, message: $"The popover was not measured again for the narrower usable area, it was {before}.");

		await ClosePopoverAsync(popover, showTask);
	});

	[Fact]
	public Task ContentThatGrowsWhileThePopoverAppearsGrowsThePopover() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const double grownHeight = 150;
		var box = new BoxView { WidthRequest = 100, HeightRequest = 60 };
		var popover = CreatePopover(out var getPresenter, box);

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, () =>
		{
			var pendingShowTask = popover.ShowAsync(anchor);
			box.HeightRequest = grownHeight;
			return pendingShowTask;
		});

		// Assert
		var presenter = getPresenter();
		await AssertionExtensions.AssertEventually(
			() => Math.Abs((presenter.ViewController?.PreferredContentSize.Height ?? 0) - grownHeight) <= 1 && Math.Abs(GetNativePopoverBoundsInWindow(presenter).Height - grownHeight) <= 1,
			nativeStateTimeout,
			message: $"The popover did not grow to {grownHeight} DIPs.");

		await ClosePopoverAsync(popover, showTask);
	});

	[Fact]
	public async Task TheArrowAndTheBodyAreDrawnInThePopoverBackgroundColor()
	{
		Skip.If(OperatingSystem.IsMacCatalyst(), "On Mac Catalyst the popover is an NSPopover outside the window of the anchor, so its pixels are not in the window.");

		await RunWithAnchorAsync(async (_, anchor) =>
		{
			// Arrange
			const double distanceAboveBody = 4;
			const double distanceBesideArrow = 40;
			var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 200, HeightRequest = 100, Color = Colors.Transparent });
			popover.BackgroundColor = Colors.Red;
			var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });

			// Act
			var bodyBounds = await GetLaidOutPopoverBoundsInWindowAsync(getPresenter());
			var anchorBounds = GetAnchorBoundsInWindow(anchor);
			var window = GetPlatformWindow(anchor);
			var didDraw = false;
			var image = new UIGraphicsImageRenderer(window.Bounds.Size, new UIGraphicsImageRendererFormat { Scale = 1, PreferredRange = UIGraphicsImageRendererFormatRange.Standard })
				.CreateImage(_ => didDraw = window.DrawViewHierarchy(window.Bounds, true));
			var (pixels, width, _) = AlertsApple.ReadPixels(image);
			var insideArrow = ReadColor(pixels, width, anchorBounds.Center.X, bodyBounds.Top - distanceAboveBody);
			var besideArrow = ReadColor(pixels, width, anchorBounds.Center.X + distanceBesideArrow, bodyBounds.Top - distanceAboveBody);
			var insideBody = ReadColor(pixels, width, bodyBounds.Center.X, bodyBounds.Center.Y);
			await ClosePopoverAsync(popover, showTask);

			// Assert
			Assert.True(didDraw, "The window was not drawn.");
			Assert.True(IsRed(insideBody), $"The body is not red: {insideBody}.");
			Assert.True(IsRed(insideArrow), $"The arrow is not red: {insideArrow}.");
			Assert.False(IsRed(besideArrow), $"The pixel beside the arrow is red: {besideArrow}.");
		});
	}

	[Fact]
	public Task TheArrowFollowsABackgroundColorChangeWhileOpen() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		const double distanceAboveBody = 4;
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 200, HeightRequest = 100, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Red;
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		var presentationController = presenter.PresentationController ?? throw new InvalidOperationException("The native popover is not shown.");
		var bodyBounds = await GetLaidOutPopoverBoundsInWindowAsync(presenter);
		var anchorBounds = GetAnchorBoundsInWindow(anchor);
		var expectedColor = Colors.Blue.ToPlatform();

		// Act
		popover.BackgroundColor = Colors.Blue;

		// Assert
		await AssertionExtensions.AssertEventually(
			() => presentationController.BackgroundColor?.IsEqual(expectedColor) is true && presenter.ViewController?.View?.BackgroundColor?.IsEqual(expectedColor) is true,
			nativeStateTimeout,
			message: "The popover did not take the new background color.");

		if (!OperatingSystem.IsMacCatalyst())
		{
			var window = GetPlatformWindow(anchor);
			await AssertionExtensions.AssertEventually(() =>
			{
				var image = new UIGraphicsImageRenderer(window.Bounds.Size, new UIGraphicsImageRendererFormat { Scale = 1, PreferredRange = UIGraphicsImageRendererFormatRange.Standard })
					.CreateImage(_ => window.DrawViewHierarchy(window.Bounds, true));
				var (pixels, width, _) = AlertsApple.ReadPixels(image);
				return IsBlue(ReadColor(pixels, width, anchorBounds.Center.X, bodyBounds.Top - distanceAboveBody));
			}, nativeStateTimeout, message: "The arrow did not turn blue.");
		}

		await ClosePopoverAsync(popover, showTask);
	});

	[Fact]
	public Task TheContentOfAPopoverWithASolidBackgroundPaintsNoBackgroundOfItsOwn() => RunWithAnchorAsync(async (_, anchor) =>
	{
		// Arrange
		var popover = CreatePopover(out var getPresenter, new BoxView { WidthRequest = 200, HeightRequest = 100, Color = Colors.Transparent });
		popover.BackgroundColor = Colors.Red.WithAlpha(0.5f);

		// Act
		var showTask = await ShowAndWaitUntilOpenedAsync(popover, anchor, new PopoverOptions { Placement = PopoverPlacement.Bottom });
		var presenter = getPresenter();
		var contentView = popover.Handler?.PlatformView as UIView ?? throw new InvalidOperationException("The popover has no native view.");

		// Assert
		Assert.True(HasNoBackground(contentView), "The content paints a background of its own.");
		Assert.True(presenter.ViewController?.View?.BackgroundColor?.IsEqual(Colors.Red.WithAlpha(0.5f).ToPlatform()) is true, "The root view does not paint the background color.");

		// Act
		popover.BackgroundColor = Colors.Blue.WithAlpha(0.5f);

		// Assert
		await AssertionExtensions.AssertEventually(
			() => HasNoBackground(contentView) && presenter.ViewController?.View?.BackgroundColor?.IsEqual(Colors.Blue.WithAlpha(0.5f).ToPlatform()) is true,
			nativeStateTimeout,
			message: "The content painted a background of its own, or the root view did not take the new color.");

		await ClosePopoverAsync(popover, showTask);
	});

	static bool HasNoBackground(UIView view) => view.BackgroundColor is null || view.BackgroundColor.CGColor.Alpha == 0;

	static (byte Red, byte Green, byte Blue) ReadColor(byte[] pixels, int width, double x, double y)
	{
		var index = (((int)y * width) + (int)x) * 4;
		return (pixels[index], pixels[index + 1], pixels[index + 2]);
	}

	static bool IsRed((byte Red, byte Green, byte Blue) color) => color.Red >= 200 && color.Green <= 60 && color.Blue <= 60;

	static bool IsBlue((byte Red, byte Green, byte Blue) color) => color.Blue >= 200 && color.Red <= 60 && color.Green <= 60;
}