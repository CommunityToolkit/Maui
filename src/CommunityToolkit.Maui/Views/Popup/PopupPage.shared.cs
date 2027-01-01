using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Maui.Converters;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Extensions;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;
using NavigationPage = Microsoft.Maui.Controls.NavigationPage;
using Page = Microsoft.Maui.Controls.Page;

namespace CommunityToolkit.Maui.Views;

sealed partial class PopupPage<T>(Popup<T> popup, IPopupOptions? popupOptions)
	: PopupPage(popup, popupOptions)
{
	public PopupPage(View view, IPopupOptions? popupOptions)
		: this(view as Popup<T> ?? CreatePopupFromView<Popup<T>>(view), popupOptions)
	{
	}

	public Task<IPopupResult> CloseAsync(PopupResult<T> result, CancellationToken token = default) => base.CloseAsync(result, token);
}

partial class PopupPage : ContentPage, IQueryAttributable
{
	/// <summary>
	/// Used by all <c>ShowPopup</c> and <c>ClosePopup</c> flows to ensure navigation operations for <see cref="PopupPage"/>
	/// are queued and never run concurrently, avoiding race conditions with the .NET MAUI navigation stack.
	/// (e.g. <see cref="INavigation.PushModalAsync(Page, bool)"/>, <see cref="INavigation.PopModalAsync(bool)"/>, and <see cref="Shell.GoToAsync(ShellNavigationState, IDictionary{string,object})"/>).
	/// </summary>
	static readonly SemaphoreSlim navigationSemaphoreSlim = new(1, 1);

	// The popups that ShowAsync has not finished showing, in the order in which the app showed them: they may not be on the ModalStack yet
	static readonly List<PopupPage> popupPagesBeingShown = [];
	static readonly Lock popupPagesBeingShownLock = new();

	// One field for every PopupPage, because CloseAsync sets it only while it holds navigationSemaphoreSlim
	static PopupPage? popupPageBeingClosed;

#if !ANDROID
	// .NET MAUI leaves some removed PopupPages connected, and destroying their window disposes the services their handlers use: a later popup re-maps the old Borders through the
	// shared default Shadow, Shape and Stroke, and the same Popup shown again sets up its gestures with its old handler. Android keeps the services for the next activity.
	static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, PopupsShownInWindow> popupsShownByWindow = new();
#endif

	readonly Popup popup;
	readonly IPopupOptions popupOptions;
	readonly Command tapOutsideOfPopupCommand;
	readonly TaskCompletionSource<IPopupResult> closedResultSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

	// Completes once ShowAsync waits for navigationSemaphoreSlim, or has failed before that: the semaphore is handed to its waiters in order, so a CloseAsync that waits for it from then on runs after ShowAsync
	readonly TaskCompletionSource navigationRequestedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

	IReadOnlyList<Page>? modalStackBeingShownOn;
	Window? windowObservedForDismissal;
	bool hasNotifiedPopupIsOpened;

	public PopupPage(View view, IPopupOptions? popupOptions)
		: this(view as Popup ?? CreatePopupFromView<Popup>(view), popupOptions)
	{
		ArgumentNullException.ThrowIfNull(view);
	}

	public PopupPage(Popup popup, IPopupOptions? popupOptions)
	{
		ArgumentNullException.ThrowIfNull(popup);

		Options.DefaultPopupSettings.OnInitializing?.Invoke(popup);

		this.popup = popup;
		this.popupOptions = popupOptions ??= Options.DefaultPopupOptionsSettings;

		tapOutsideOfPopupCommand = new Command(async () =>
		{
			popupOptions.OnTappingOutsideOfPopup?.Invoke();

			try
			{
				await CloseAsync(new PopupResult(true));
			}
			catch (InvalidPopupOperationException)
			{
				// Another page was shown above this popup while the tap waited; the command runs as async void, so an exception here would crash the app
			}
			catch (OperationCanceledException)
			{
				// The tap passes no token, so the pop was canceled: by the app (in Window.ModalPopping, Application.ModalPopping or Shell.Navigating), or by .NET MAUI (its NavigationPage on iOS and Mac Catalyst cancels a PopAsync that waited for a navigation that failed).
				// The popup is still open and a later tap can close it; the command runs as async void, so an exception here would crash the app
			}
		}, () => GetCanBeDismissedByTappingOutsideOfPopup(popup, popupOptions));

		var popupPageLayout = new PopupPageLayout(popup, popupOptions, () => TryExecuteTapOutsideOfPopupCommand());
		base.Content = popupPageLayout;

		popup.PropertyChanged += HandlePopupPropertyChanged;
		if (popupOptions is BindableObject bindablePopupOptions)
		{
			bindablePopupOptions.PropertyChanged += HandlePopupOptionsPropertyChanged;
		}

		this.SetBinding(BindingContextProperty, static (Popup x) => x.BindingContext, source: popup, mode: BindingMode.OneWay);
		this.SetBinding(BackgroundColorProperty, static (IPopupOptions options) => options.PageOverlayColor, source: popupOptions, mode: BindingMode.OneWay);

		Shell.SetPresentationMode(this, PresentationMode.ModalNotAnimated);
		On<iOS>().SetModalPresentationStyle(UIModalPresentationStyle.OverFullScreen);
		NavigationPage.SetHasNavigationBar(this, false);
	}

	public event EventHandler<IPopupResult>? PopupClosed;

	// Prevent Content from being set by external class
	// Casts `PopupPage.Content` to return typeof(PopupPageLayout)
	internal new PopupPageLayout Content => (PopupPageLayout)base.Content;

	// Shows the popup once getNavigation returns the INavigation of the page to show it on, and lets CloseAsync wait for the popup in the meantime
	public async Task ShowAsync(Window window, Func<Task<INavigation>> getNavigation, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(window);
		ArgumentNullException.ThrowIfNull(getNavigation);
		StartShowing(window.Navigation);

		INavigation navigation;
		try
		{
			navigation = await getNavigation();
		}
		catch
		{
			AbandonShowing();
			throw;
		}

		await ShowAsync(navigation, token);
	}

	public async Task ShowAsync(INavigation navigation, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(navigation);
		StartShowing(navigation);
		await WaitForNavigationSemaphoreAsync(token);

		try
		{
			TryInheritHideSoftInputFromPresentingPage(GetVisiblePage(navigation));

			await navigation.PushModalAsync(this, false);
			ThrowIfTheAppCanceledThePush(navigation);
			ObserveDismissalByNavigationIfNotClosed();
		}
		finally
		{
			StopShowing();
			navigationSemaphoreSlim.Release();
		}
	}

	public async Task ShowAsync(Shell shell, string shellRoute, IDictionary<string, object>? shellParameters = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(shell);
		ArgumentException.ThrowIfNullOrEmpty(shellRoute);
		StartShowing(shell.Navigation);
		await WaitForNavigationSemaphoreAsync(token);

		try
		{
			TryInheritHideSoftInputFromPresentingPage(shell.Navigation.ModalStack.Count > 0
														? GetVisiblePage(shell.Navigation)
														: shell.CurrentPage);

			if (shellParameters is null)
			{
				await shell.GoToAsync(shellRoute);
			}
			else
			{
				await shell.GoToAsync(shellRoute, shellParameters);
			}

			ThrowIfTheAppCanceledThePush(shell.Navigation);
			ObserveDismissalByNavigationIfNotClosed();
		}
		finally
		{
			StopShowing();
			navigationSemaphoreSlim.Release();
		}
	}

	public async Task<IPopupResult> CloseAsync(PopupResult result, CancellationToken token = default)
	{
		// Checked first, so that a canceled token throws OperationCanceledException, even if the popup is already closed or one of the checks below would throw
		token.ThrowIfCancellationRequested();

		// Closing a popup again is not an error: users tap a button twice, or tap outside right before the app closes the popup, and an exception would crash an async void caller
		if (IsClosedOrBeingRemovedByNavigation())
		{
			return await closedResultSource.Task.WaitAsync(token);
		}

		IPageContainer<Page>? navigationPageOnModalStackContainingPopupPage = null;
		if (modalStackBeingShownOn is not null)
		{
			// The popup may not be on the ModalStack yet, because it waits for another popup or for a modal page that closes. If it never opens, the check below, after the wait, throws
			await navigationRequestedSource.Task.WaitAsync(token);
		}
		else if (popupPageBeingClosed != this)
		{
			// .NET MAUI takes the PopupPage off the ModalStack before the platform has dismissed it, so while an earlier CloseAsync removes this PopupPage the check would throw
			navigationPageOnModalStackContainingPopupPage = GetContainerAndThrowIfNotOnTopOfModalStack();
		}

		var popupConfirmedPoppedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		await AcquireNavigationSemaphoreAsync(token);

		// An earlier CloseAsync or navigation closed the popup, or started to remove it, while this CloseAsync waited for the semaphore: continuing would throw, because the popup is no longer on the ModalStack.
		// The semaphore is released first, because waiting for the removal must not block the other popups of the app
		if (IsClosedOrBeingRemovedByNavigation())
		{
			navigationSemaphoreSlim.Release();
			return await closedResultSource.Task.WaitAsync(token);
		}

		try
		{
			// Another page (e.g. a popup whose ShowAsync waited for the semaphore before this CloseAsync) may have been pushed above this PopupPage while CloseAsync waited.
			// Popping now would remove that page instead of this popup.
			navigationPageOnModalStackContainingPopupPage = GetContainerAndThrowIfNotOnTopOfModalStack();

			var parentWindow = GetParentWindow();
			parentWindow.ModalPopped += HandleModalPagePopped;
			NavigatedFrom += HandleNavigatedFrom;

			// CloseAsync reports the result itself, so the pop it causes must not be reported again as a dismissal by navigation.
			// Set only after the semaphore is acquired, otherwise a removal that happens while CloseAsync waits would be ignored.
			popupPageBeingClosed = this;

			try
			{
				try
				{
					// With a Shell as the root page, .NET MAUI pushes a popup that is shown on top of a modal NavigationPage onto the navigation stack of that NavigationPage.
					// PopModalAsync would remove the whole NavigationPage, and never report the PopupPage as popped.
					if (navigationPageOnModalStackContainingPopupPage is NavigationPage { Navigation.NavigationStack.Count: > 1 } navigationPageContainingPopupPage)
					{
						await navigationPageContainingPopupPage.Navigation.PopAsync(false);

						// Popping within a NavigationPage raises neither ModalPopped nor a NavigatedFrom that CloseAsync accepts when the page below is another PopupPage
						popupConfirmedPoppedTcs.TrySetResult();
					}
					else
					{
						await Navigation.PopModalAsync(false);
					}
				}
				catch (Exception ex) when (!(ex is OperationCanceledException or InvalidPopupOperationException))
				{
					// MAUI's Shell throws an ArgumentException from its route resolver
					// (ShellUriHandler.GetNavigationRequest) when a PopupPage is popped from a
					// Shell in certain navigation states — a framework bug the Popup can't
					// prevent. Confirm the pop locally so the `await` below doesn't hang, then
					// keep closing; letting this escape would crash an async-void caller of CloseAsync.
					popupConfirmedPoppedTcs.TrySetResult();
				}

				// .NET MAUI returns without popping, and without an exception, when the app cancels the pop in Window.ModalPopping, Application.ModalPopping or Shell.Navigating.
				// ModalPopped and NavigatedFrom never come then: waiting for them would hold the static semaphore forever and block every popup of the app
				if (!popupConfirmedPoppedTcs.Task.IsCompleted && IsOnModalStack(parentWindow))
				{
					throw new OperationCanceledException("The Popup was not closed because the app canceled the navigation that removes it, for example in a Window.ModalPopping, Application.ModalPopping or Shell.Navigating handler. The Popup is still open.");
				}

				ReleasePopupResources();

				// Wait for MAUI to confirm the PopupPage has been popped before invoking the PopupClosed event and notifying the Popup that it may invoke its `Popup.Closed` event.
				// This guarantees the Popup has been removed from MAUI's ModalStack
				await popupConfirmedPoppedTcs.Task;

				// Before the semaphore is released, so that a CloseAsync that waits for it finds the popup closed
				MarkPopupClosed(result);
			}
			finally
			{
				popupPageBeingClosed = null;
				parentWindow.ModalPopped -= HandleModalPagePopped;
				NavigatedFrom -= HandleNavigatedFrom;
			}
		}
		finally
		{
			navigationSemaphoreSlim.Release();
		}

		// Raised after navigationSemaphoreSlim is released because PopupClosed completes ShowPopupAsync, whose caller may show another popup right away
		InvokePopupClosed(result);
		return result;

		void HandleModalPagePopped(object? sender, ModalPoppedEventArgs e)
		{
			// A PopupPage that is the only page of a modal NavigationPage is popped together with it, and ModalPopped reports the NavigationPage
			if (e.Modal == this || (e.Modal is IPageContainer<Page> container && container.CurrentPage == this))
			{
				popupConfirmedPoppedTcs.TrySetResult();
			}
		}

		void HandleNavigatedFrom(object? sender, NavigatedFromEventArgs e)
		{
			if (e.IsDestinationPageACommunityToolkitPopupPage())
			{
				// Ignore transitions where the destination is another PopupPage
				// that means this popup is still active in popup-navigation flows.
				return;
			}

			if (navigationPageOnModalStackContainingPopupPage?.CurrentPage == this)
			{
				// When `navigationPageOnModalStackContainingPopupPage.CurrentPage == this` is true,
				// this PopupPage is still the active page in the custom IPageContainer.
				// In other words, MAUI has not yet popped it off the ModalStack.
				return;
			}

			popupConfirmedPoppedTcs.TrySetResult();
		}
	}

	void IQueryAttributable.ApplyQueryAttributes(IDictionary<string, object> query)
	{
		if (popup is IQueryAttributable popupIQueryAttributable)
		{
			popupIQueryAttributable.ApplyQueryAttributes(query);
		}

		if (popup.Content is IQueryAttributable popupContentIQueryAttributable)
		{
			popupContentIQueryAttributable.ApplyQueryAttributes(query);
		}
	}

	// The ModalStack does not tell which popup is closing, because .NET MAUI takes the PopupPage off it before the platform has dismissed the popup.
	// Every INavigation of a Window returns the same ModalStack instance, which tells the popups of different windows apart
	internal static bool TryGetPopupPageBeingClosed(INavigation navigation, [NotNullWhen(true)] out PopupPage? popupPage)
	{
		popupPage = popupPageBeingClosed is PopupPage popupPageBeingRemoved && popupPageBeingRemoved.windowObservedForDismissal?.Navigation.ModalStack == navigation.ModalStack
			? popupPageBeingRemoved
			: null;

		return popupPage is not null;
	}

	internal static bool TryGetMostRecentPopupPageBeingShown(INavigation navigation, [NotNullWhen(true)] out PopupPage? popupPage)
	{
		lock (popupPagesBeingShownLock)
		{
			popupPage = popupPagesBeingShown.FindLast(popupPageBeingShown => popupPageBeingShown.modalStackBeingShownOn == navigation.ModalStack);
		}

		return popupPage is not null;
	}

	internal bool TryExecuteTapOutsideOfPopupCommand()
	{
		if (!tapOutsideOfPopupCommand.CanExecute(null))
		{
			return false;
		}

		tapOutsideOfPopupCommand.Execute(null);
		return true;
	}

	protected static T CreatePopupFromView<T>(in View view) where T : Popup, new()
	{
		ArgumentNullException.ThrowIfNull(view);

		var popup = new T
		{
			Content = view,
			IsCreatedFromView = true
		};
		popup.SetBinding(BackgroundProperty, static (View view) => view.Background, source: view, mode: BindingMode.OneWay);
		popup.SetBinding(BindingContextProperty, static (View view) => view.BindingContext, source: view, mode: BindingMode.OneWay);
		popup.SetBinding(BackgroundColorProperty, static (View view) => view.BackgroundColor, source: view, mode: BindingMode.OneWay);
		popup.SetBinding(Popup.MarginProperty, static (View view) => view.Margin, source: view, mode: BindingMode.OneWay, converter: new MarginConverter());
		popup.SetBinding(Popup.VerticalOptionsProperty, static (View view) => view.VerticalOptions, source: view, mode: BindingMode.OneWay);
		popup.SetBinding(Popup.HorizontalOptionsProperty, static (View view) => view.HorizontalOptions, source: view, mode: BindingMode.OneWay);

		if (view is IPaddingElement paddingElement)
		{
			popup.SetBinding(Popup.PaddingProperty, static (IPaddingElement paddingElement) => paddingElement.Padding, source: paddingElement, mode: BindingMode.OneWay, converter: new PaddingConverter());
		}

		return popup;
	}

	protected override bool OnBackButtonPressed()
	{
		TryExecuteTapOutsideOfPopupCommand();

		// Always return true to let the Android Operating System know that we are manually handling the Navigation request from the Android Back Button
		return true;
	}

	protected override void OnNavigatedTo(NavigatedToEventArgs args)
	{
		base.OnNavigatedTo(args);

		// .NET MAUI raises NavigatedTo again when a page above this PopupPage on the ModalStack (e.g. another Popup) is popped
		// A new PopupPage is created every time a Popup is shown, so notify the Popup only the first time this PopupPage is navigated to
		// .NET MAUI also raised NavigatedFrom on this PopupPage when that page was pushed, which tore down the platform setup of the Popup (e.g. the iOS keyboard observers)
		// Set it up again, without raising Opened again
		if (hasNotifiedPopupIsOpened)
		{
			popup.SetupPlatform();
			return;
		}

		hasNotifiedPopupIsOpened = true;
		ObserveDismissalByNavigation();
		popup.NotifyPopupIsOpened();
	}

	protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
	{
		base.OnNavigatedFrom(args);
		popup.TeardownPlatform();
	}

	// Only dismiss when a user taps outside Popup when **both** Popup.CanBeDismissedByTappingOutsideOfPopup and PopupOptions.CanBeDismissedByTappingOutsideOfPopup are true
	// If either value is false, do not dismiss Popup
	static bool GetCanBeDismissedByTappingOutsideOfPopup(in Popup popup, in IPopupOptions popupOptions) => popup.CanBeDismissedByTappingOutsideOfPopup & popupOptions.CanBeDismissedByTappingOutsideOfPopup;

	static async Task AcquireNavigationSemaphoreAsync(CancellationToken token)
	{
		await navigationSemaphoreSlim.WaitAsync(token);

		// SemaphoreSlim cancels a wait on the thread pool, so the semaphore can still be handed to this wait after the token is canceled
		if (token.IsCancellationRequested)
		{
			navigationSemaphoreSlim.Release();
			token.ThrowIfCancellationRequested();
		}
	}

	void StartShowing(INavigation navigation)
	{
		lock (popupPagesBeingShownLock)
		{
			modalStackBeingShownOn = navigation.ModalStack;
			if (!popupPagesBeingShown.Contains(this))
			{
				popupPagesBeingShown.Add(this);
			}
		}
	}

	void StopShowing()
	{
		lock (popupPagesBeingShownLock)
		{
			modalStackBeingShownOn = null;
			popupPagesBeingShown.Remove(this);
		}
	}

	// The popup never opens, for example because the app canceled the token
	void AbandonShowing()
	{
		StopShowing();
		navigationRequestedSource.TrySetResult();
		ReleasePopupResources();
	}

	async Task WaitForNavigationSemaphoreAsync(CancellationToken token)
	{
		try
		{
			var semaphoreTask = AcquireNavigationSemaphoreAsync(token);
			navigationRequestedSource.TrySetResult();
			await semaphoreTask;
		}
		catch
		{
			AbandonShowing();
			throw;
		}
	}

	// Called again once CloseAsync holds the semaphore, because the ModalStack can change while CloseAsync waits.
	IPageContainer<Page>? GetContainerAndThrowIfNotOnTopOfModalStack()
	{
		// Handle edge case where a Popup was pushed inside a custom IPageContainer (e.g. a NavigationPage) on the Modal Stack
		var navigationPageOnModalStackContainingPopupPage = Navigation.ModalStack.OfType<IPageContainer<Page>>().LastOrDefault();
		if (navigationPageOnModalStackContainingPopupPage is not null && navigationPageOnModalStackContainingPopupPage.CurrentPage is not PopupPage)
		{
			navigationPageOnModalStackContainingPopupPage = null;
		}

		var popupPageToClose = navigationPageOnModalStackContainingPopupPage?.CurrentPage as PopupPage
							   ?? Navigation.ModalStack.OfType<PopupPage>().LastOrDefault()
							   ?? throw new PopupNotFoundException();

		// PopModalAsync will pop the last (top) page from the ModalStack
		// Ensure that the PopupPage the user is attempting to close is the last (top) page on the Modal stack before calling Navigation.PopModalAsync
		switch (Navigation.ModalStack[^1])
		{
			// Handle the edge case where the visible modal page is a navigation page containing a Popup that is not the Popup to be closed
			case IPageContainer<Page> { CurrentPage: PopupPage visiblePopupPageInCustomPageContainer } when visiblePopupPageInCustomPageContainer.Content != Content:
				throw new PopupBlockedException(visiblePopupPageInCustomPageContainer);

			// Handle edge case where the top of the modal stack is an IPageContainer whose CurrentPage is NOT a PopupPage
			// (e.g. a modal NavigationPage pushed after showing a popup).
			case IPageContainer<Page> { CurrentPage: not PopupPage }:
				throw new PopupBlockedException(Navigation.ModalStack[^1]);

			// Handle edge case where the visible modal page is not the Popup to be closed
			case ContentPage currentVisibleModalPage when currentVisibleModalPage.Content != Content:
				throw new PopupBlockedException(currentVisibleModalPage);
		}

		if (popupPageToClose.Content != Content)
		{
			throw new PopupBlockedException(popupPageToClose);
		}

		return navigationPageOnModalStackContainingPopupPage;
	}

	// Shell.GoToAsync or PopModalAsync called by the app also takes the PopupPage off the ModalStack before the platform has dismissed it
	bool IsClosedOrBeingRemovedByNavigation() => closedResultSource.Task.IsCompleted
		|| (popupPageBeingClosed != this && windowObservedForDismissal is Window window && !IsOnModalStack(window));

	// Static PopupOptions (e.g. PopupOptions.Empty) outlive the PopupPage, so every path that closes the popup must unsubscribe from them; the -= calls are idempotent
	void ReleasePopupResources()
	{
		Content.TapGestureGestureOverlay.GestureRecognizers.Clear();
		popup.PropertyChanged -= HandlePopupPropertyChanged;
		if (popupOptions is BindableObject bindablePopupOptions)
		{
			bindablePopupOptions.PropertyChanged -= HandlePopupOptionsPropertyChanged;
		}
	}

	void MarkPopupClosed(IPopupResult result)
	{
		closedResultSource.TrySetResult(result);
		StopObservingDismissalByNavigation();
	}

	void InvokePopupClosed(IPopupResult result)
	{
		PopupClosed?.Invoke(this, result);
		popup.NotifyPopupIsClosed();
	}

	// Navigation removed the PopupPage without CloseAsync. Outside a Shell, .NET MAUI raises the NavigatedFrom and NavigatedTo of the removal after Window.ModalPopped, for the page on top by then,
	// so the result is raised through the Dispatcher: a Closed handler that shows another popup must not run before .NET MAUI has finished the removal
	void RaisePopupClosedForDismissalByNavigation()
	{
		// PopupClosed and Popup.Closed are raised once, whichever path closes the popup first
		if (closedResultSource.Task.IsCompleted)
		{
			return;
		}

		var result = new PopupResult(true);
		MarkPopupClosed(result);
		ReleasePopupResources();

		Dispatcher.Dispatch(() => InvokePopupClosed(result));
	}

	// A Window without a handler makes a Shell raise no NavigatedTo on the pages it pushes, so OnNavigatedTo alone would never observe a removal that follows the push.
	// ObserveDismissalByNavigation unsubscribes first, so observing here and in OnNavigatedTo, in either order, subscribes once
	void ObserveDismissalByNavigationIfNotClosed()
	{
		if (!closedResultSource.Task.IsCompleted)
		{
			ObserveDismissalByNavigation();
		}
	}

	// A PopupPage that navigation removes without CloseAsync (e.g. Shell popping the whole modal stack, or PopModalAsync called by other code) never reaches the end of CloseAsync,
	// leaving the task of ShowPopupAsync pending forever and Popup.Closed never raised
	void ObserveDismissalByNavigation()
	{
		StopObservingDismissalByNavigation();

		// A PopupPage that is not hosted by a Window (e.g. raised NavigatedTo directly) cannot be removed by navigation
		if (Window is null)
		{
			return;
		}

		windowObservedForDismissal = Window;
		windowObservedForDismissal.ModalPopped += HandleModalPoppedWithoutCloseAsync;
		windowObservedForDismissal.PropertyChanged += HandleWindowPropertyChangedWithoutCloseAsync;
#if !ANDROID
		DisconnectHandlersWhenWindowIsDestroyed(windowObservedForDismissal);
#endif

		// Two removals raise neither ModalPopped nor PropertyChanged of the Window: a NavigationPage that loses the page (PopAsync, PopToRootAsync, RemovePage, or Shell popping it),
		// and .NET MAUI dropping a popup that the app showed in OnAppearing while a modal page above that page was closing
		ParentChanged += HandleParentChangedWithoutCloseAsync;
	}

	void StopObservingDismissalByNavigation()
	{
		ParentChanged -= HandleParentChangedWithoutCloseAsync;

		if (windowObservedForDismissal is not null)
		{
			windowObservedForDismissal.ModalPopped -= HandleModalPoppedWithoutCloseAsync;
			windowObservedForDismissal.PropertyChanged -= HandleWindowPropertyChangedWithoutCloseAsync;
			windowObservedForDismissal = null;
		}
	}

	void HandleModalPoppedWithoutCloseAsync(object? sender, ModalPoppedEventArgs e)
	{
		if (popupPageBeingClosed == this)
		{
			return;
		}

		// A popup in a custom IPageContainer (e.g. a NavigationPage) is popped together with its container
		var wasThisPopupPagePopped = e.Modal == this
			|| (e.Modal is IPageContainer<Page> container && container.CurrentPage == this)
			|| (e.Modal is NavigationPage navigationPage && navigationPage.Navigation.NavigationStack.Contains(this));

		if (wasThisPopupPagePopped)
		{
			RaisePopupClosedForDismissalByNavigation();
		}
	}

	void HandleParentChangedWithoutCloseAsync(object? sender, EventArgs e)
	{
		if (popupPageBeingClosed != this && Parent is null)
		{
			RaisePopupClosedForDismissalByNavigation();
		}
	}

	// Replacing Window.Page drops the whole modal stack without raising ModalPopped
	void HandleWindowPropertyChangedWithoutCloseAsync(object? sender, PropertyChangedEventArgs e)
	{
		if (popupPageBeingClosed == this
			|| e.PropertyName != nameof(Window.Page)
			|| sender is not Window window)
		{
			return;
		}

		if (!IsOnModalStack(window))
		{
			RaisePopupClosedForDismissalByNavigation();
		}
	}

#if !ANDROID
	void DisconnectHandlersWhenWindowIsDestroyed(Window window)
	{
		var popupsShownInWindow = popupsShownByWindow.GetValue(window, static windowToObserve =>
		{
			windowToObserve.Destroying += HandleWindowDestroying;
			return new PopupsShownInWindow();
		});

		popupsShownInWindow.Add(this, popup);
	}

	static void HandleWindowDestroying(object? sender, EventArgs e)
	{
		if (sender is not Window window || !popupsShownByWindow.TryGetValue(window, out var popupsShownInWindow))
		{
			return;
		}

		window.Destroying -= HandleWindowDestroying;
		popupsShownByWindow.Remove(window);
		popupsShownInWindow.DisconnectHandlers(window);
	}

	// Not this.DisconnectHandlers(): the Border keeps the Popup as a logical child after the app shows that Popup again with a new PopupPage
	void DisconnectHandlersExceptThePopup()
	{
		Handler?.DisconnectHandler();
		Content.Handler?.DisconnectHandler();
		Content.TapGestureGestureOverlay.Handler?.DisconnectHandler();
		Content.PopupBorder.Handler?.DisconnectHandler();
	}

	// Weak references, so a window keeps neither a closed PopupPage nor the app's Popup alive.
	// The Popups are tracked on their own because an Element holds its Parent weakly, so a Popup that the app keeps can outlive its PopupPage
	sealed class PopupsShownInWindow
	{
		readonly List<WeakReference<PopupPage>> popupPages = [];
		readonly List<WeakReference<Popup>> popups = [];

		public void Add(PopupPage popupPage, Popup popup)
		{
			RemoveCollectedAndAddIfMissing(popupPages, popupPage);
			RemoveCollectedAndAddIfMissing(popups, popup);
		}

		public void DisconnectHandlers(Window destroyedWindow)
		{
			foreach (var popupPageReference in popupPages)
			{
				if (popupPageReference.TryGetTarget(out var popupPage))
				{
					popupPage.DisconnectHandlersExceptThePopup();
				}
			}

			foreach (var popupReference in popups)
			{
				// The app may show this Popup in another window by now, where its handler is live
				if (popupReference.TryGetTarget(out var popup) && (popup.Window is null || popup.Window == destroyedWindow))
				{
					popup.DisconnectHandlers();
				}
			}
		}

		static void RemoveCollectedAndAddIfMissing<T>(List<WeakReference<T>> references, T target) where T : class
		{
			references.RemoveAll(static reference => !reference.TryGetTarget(out _));

			if (!references.Exists(reference => reference.TryGetTarget(out var existingTarget) && existingTarget == target))
			{
				references.Add(new WeakReference<T>(target));
			}
		}
	}
#endif

	// A PopupPage that is the only page of a modal NavigationPage is on the ModalStack through that NavigationPage
	bool IsOnModalStack(Window window) => window.Navigation.ModalStack.Any(modalPage => modalPage == this
		|| (modalPage is IPageContainer<Page> container && container.CurrentPage == this)
		|| (modalPage is NavigationPage navigationPage && navigationPage.Navigation.NavigationStack.Contains(this)));

	// .NET MAUI's Shell returns without pushing, and without an exception, when a Shell.Navigating handler cancels the navigation.
	// Nothing could close a PopupPage that was never pushed, so ShowPopupAsync would wait forever, and a static IPopupOptions (e.g. PopupOptions.Empty) would keep this PopupPage alive.
	// A page that is not in a Window yet also leaves the PopupPage without a Parent, but keeps it on its ModalStack and pushes it once the page is attached: that push was not canceled
	void ThrowIfTheAppCanceledThePush(INavigation navigation)
	{
		if (Parent is null && !closedResultSource.Task.IsCompleted && !navigation.ModalStack.Contains(this))
		{
			ReleasePopupResources();
			throw new OperationCanceledException("The Popup was not shown because the app canceled the navigation that displays it, for example in a Shell.Navigating handler.");
		}
	}

	bool TryInheritHideSoftInputFromPresentingPage(in Page? presentingPage)
	{
		// HideSoftInputOnTapped is only declared on ContentPage, so guard for that type before reading the value.
		if (presentingPage is not ContentPage contentPage)
		{
			return false;
		}

		HideSoftInputOnTapped = contentPage.HideSoftInputOnTapped;
		return true;
	}

	void HandlePopupOptionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == nameof(IPopupOptions.CanBeDismissedByTappingOutsideOfPopup))
		{
			tapOutsideOfPopupCommand.ChangeCanExecute();
		}
	}

	void HandlePopupPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == Popup.CanBeDismissedByTappingOutsideOfPopupProperty.PropertyName)
		{
			tapOutsideOfPopupCommand.ChangeCanExecute();
		}
	}

	static Page? GetVisiblePage(INavigation navigation)
	{
		var page = navigation.ModalStack?.LastOrDefault()
			?? navigation.NavigationStack?.LastOrDefault();

		if (page is null && Microsoft.Maui.Controls.Application.Current?.Windows is { Count: > 0 } windows)
		{
			page = windows
				.FirstOrDefault(window =>
					ReferenceEquals(window.Navigation, navigation)
					|| (window.Page is Page rootPage && ReferenceEquals(rootPage.Navigation, navigation)))
				?.Page
				?? windows.LastOrDefault()?.Page;
		}

		while (page is not null)
		{
			switch (page)
			{
				case Shell shell:
					page = shell.CurrentPage;
					break;
				case Microsoft.Maui.Controls.FlyoutPage flyout:
					page = flyout.Detail;
					break;
				case IPageContainer<Page> container:
					page = container.CurrentPage;
					break;
				default:
					return page;
			}
		}

		return null;
	}

	internal sealed partial class PopupGestureOverlay : BoxView
	{
		public PopupGestureOverlay()
		{
			BackgroundColor = Colors.Transparent;
			Background = Brush.Transparent;

#if ANDROID
			// .NET MAUI configures the native view for its gestures again, and makes it focusable again, whenever the gesture recognizers
			// change while the view has a handler. MAUI's own subscription (made in the constructor of View) runs first.
			if (GestureRecognizers is System.Collections.Specialized.INotifyCollectionChanged gestureRecognizers)
			{
				gestureRecognizers.CollectionChanged += (_, _) => HideNativeViewsFromAccessibility();
			}
#endif
		}

#if ANDROID
		// .NET MAUI makes the view hosting a TapGestureRecognizer Focusable on Android, causing TalkBack to announce this
		// transparent overlay as an "unlabeled" element. AutomationProperties only affect Handler.PlatformView, but the
		// gesture is attached to the ContainerView (WrapperView) when present, so both native views must be hidden.
		// OnHandlerChanged runs after the HandlerChanged event, i.e. after the GestureManager has configured the native view.
		protected override void OnHandlerChanged()
		{
			base.OnHandlerChanged();

			HideNativeViewsFromAccessibility();
		}

		static void HideFromAccessibility(Android.Views.View? view)
		{
			if (view is null)
			{
				return;
			}

			view.ImportantForAccessibility = Android.Views.ImportantForAccessibility.NoHideDescendants;
			view.Focusable = false;
		}

		void HideNativeViewsFromAccessibility()
		{
			HideFromAccessibility(Handler?.ContainerView as Android.Views.View);
			HideFromAccessibility(Handler?.PlatformView as Android.Views.View);
		}
#endif
	}

	internal sealed partial class PopupPageLayout : Grid
	{
		readonly Popup popup;
		readonly Action tryExecuteTapOutsideOfPopupCommand;

		public PopupPageLayout(in Popup popupContent, in IPopupOptions options, in Action tryExecuteTapOutsideOfPopupCommand)
		{
			popup = popupContent;
			this.tryExecuteTapOutsideOfPopupCommand = tryExecuteTapOutsideOfPopupCommand;
			Background = BackgroundColor = null;

#if ANDROID
			KeepClearOfKeyboard();
#endif

			PopupBorder = new Border
			{
				Content = popupContent
			};

			// Bind `Popup` values through to Border using OneWay Bindings
			// Never set values on the Popup here: a local value or a binding takes precedence over a Style, including an implicit Style applied once the PopupPage is displayed
			// While Popup.BackgroundColor is null, BackgroundColorConverter displays DefaultPopupSettings.BackgroundColor, or DefaultPopupSettings.BackgroundColorDark while the app uses the dark theme
			PopupBorder.SetBinding(Border.MarginProperty, static (Popup popup) => popup.Margin, source: popupContent, mode: BindingMode.OneWay, converter: new MarginConverter());
			PopupBorder.SetBinding(Border.BackgroundProperty, static (Popup popup) => popup.Background, source: popupContent, mode: BindingMode.OneWay);
			PopupBorder.SetBinding(Border.BackgroundColorProperty, new MultiBinding
			{
				Bindings =
				{
					BindingBase.Create(static (Popup popup) => popup.BackgroundColor, mode: BindingMode.OneWay, source: popupContent),
					new AppThemeColor
					{
						Light = Options.DefaultPopupSettings.BackgroundColor,
						Dark = Options.DefaultPopupSettings.BackgroundColorDark
					}.GetBinding()
				},
				Converter = new BackgroundColorConverter(),
				Mode = BindingMode.OneWay
			});
			PopupBorder.SetBinding(Border.VerticalOptionsProperty, static (Popup popup) => popup.VerticalOptions, source: popupContent, mode: BindingMode.OneWay, converter: new VerticalOptionsConverter());
			PopupBorder.SetBinding(Border.HorizontalOptionsProperty, static (Popup popup) => popup.HorizontalOptions, source: popupContent, mode: BindingMode.OneWay, converter: new HorizontalOptionsConverter());

			// Bind `PopupOptions` values through to Border using OneWay Bindings
			PopupBorder.SetBinding(Border.ShadowProperty, static (IPopupOptions options) => options.Shadow, source: options, mode: BindingMode.OneWay, converter: new ShadowConverter());
			PopupBorder.SetBinding(Border.StrokeProperty, static (IPopupOptions options) => options.Shape, source: options, mode: BindingMode.OneWay, converter: new BorderStrokeConverter());
			PopupBorder.SetBinding(Border.StrokeShapeProperty, static (IPopupOptions options) => options.Shape, source: options, mode: BindingMode.OneWay, converter: new StrokeShapeConverter());
			PopupBorder.SetBinding(Border.StrokeThicknessProperty, static (IPopupOptions options) => options.Shape, source: options, mode: BindingMode.OneWay, converter: new BorderStrokeThicknessConverter());

			var overlayTapGestureRecognizer = new TapGestureRecognizer();
			overlayTapGestureRecognizer.Tapped += HandleOverlayTapped;
			TapGestureGestureOverlay = new PopupGestureOverlay();
			TapGestureGestureOverlay.GestureRecognizers.Add(overlayTapGestureRecognizer);

			Children.Add(TapGestureGestureOverlay);
			Children.Add(PopupBorder);

			AutomationProperties.SetIsInAccessibleTree(this, false);
			AutomationProperties.SetIsInAccessibleTree(PopupBorder, false);
		}

		public Border PopupBorder { get; }
		public PopupGestureOverlay TapGestureGestureOverlay { get; }

#if ANDROID
		// The keyboard covers an edge-to-edge window instead of resizing it: on Android 15 and later, or with SetShouldUseStatusBarBehaviorOnAndroidModalPage
		public void KeepClearOfKeyboard() => SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container, SafeAreaRegions.Container, SafeAreaRegions.Container, SafeAreaRegions.Container | SafeAreaRegions.SoftInput);

		public void IgnoreKeyboard() => SafeAreaEdges = SafeAreaEdges.Container;
#endif

		protected override ILayoutManager CreateLayoutManager() => new PopupPageLayoutManager(this);

		void SetPopupMaximumDisplaySize(double widthConstraint, double heightConstraint)
		{
			var inset = Padding + PopupBorder.Margin + PopupBorder.Padding + PopupBorder.StrokeThickness;

			popup.SetMaximumDisplaySize(new Size(
				Math.Max(0, widthConstraint - inset.HorizontalThickness),
				Math.Max(0, heightConstraint - inset.VerticalThickness)));
		}

		void HandleOverlayTapped(object? sender, TappedEventArgs e)
		{
			ArgumentNullException.ThrowIfNull(sender);

			var position = e.GetPosition(this);

			if (position is null)
			{
				return;
			}

			// Execute tapOutsideOfPopupCommand only if tap occurred outside the PopupBorder
			if (PopupBorder.Bounds.Contains(position.Value) is false)
			{
				tryExecuteTapOutsideOfPopupCommand();
			}
		}

		sealed class PopupPageLayoutManager(PopupPageLayout popupPageLayout) : GridLayoutManager(popupPageLayout)
		{
			public override Size Measure(double widthConstraint, double heightConstraint)
			{
				// The constraints are the space the layout arranges its children in (without the safe area it keeps free),
				// so a Popup larger than the window keeps Popup.Margin to its edges
				popupPageLayout.SetPopupMaximumDisplaySize(widthConstraint, heightConstraint);
				return base.Measure(widthConstraint, heightConstraint);
			}
		}

		sealed partial class BorderStrokeThicknessConverter : BaseConverterOneWay<Shape?, double>
		{
			public override double DefaultConvertReturnValue { get; set; } = Options.DefaultPopupOptionsSettings.Shape?.StrokeThickness ?? 0;

			public override double ConvertFrom(Shape? value, CultureInfo? culture) => value?.StrokeThickness ?? 0;
		}

		sealed partial class BorderStrokeConverter : BaseConverterOneWay<Shape?, Brush?>
		{
			public override Brush? DefaultConvertReturnValue { get; set; } = Options.DefaultPopupOptionsSettings.Shape?.Stroke;

			public override Brush? ConvertFrom(Shape? value, CultureInfo? culture) => value?.Stroke;
		}

		sealed partial class StrokeShapeConverter : BaseConverterOneWay<Shape?, IShape?>
		{
			public override IShape? DefaultConvertReturnValue { get; set; } = null;

			public override IShape? ConvertFrom(Shape? value, CultureInfo? culture) => value is RoundRectangle shape && ReferenceEquals(shape, DefaultPopupOptionsSettings.PopupOptionsDefaults.Shape)
				? new RoundRectangle
				{
					CornerRadius = shape.CornerRadius,
					StrokeThickness = shape.StrokeThickness,
					Stroke = shape.Stroke
				}
				: value;
		}

		sealed partial class ShadowConverter : BaseConverterOneWay<Shadow?, Shadow?>
		{
			public override Shadow? DefaultConvertReturnValue { get; set; } = null;

			public override Shadow? ConvertFrom(Shadow? value, CultureInfo? culture) => value is not null && ReferenceEquals(value, DefaultPopupOptionsSettings.PopupOptionsDefaults.Shadow)
				? new Shadow
				{
					Brush = value.Brush,
					Offset = value.Offset,
					Radius = value.Radius,
					Opacity = value.Opacity
				}
				: value;
		}

		sealed partial class HorizontalOptionsConverter : BaseConverterOneWay<LayoutOptions, LayoutOptions>
		{
			public override LayoutOptions DefaultConvertReturnValue { get; set; } = Options.DefaultPopupSettings.HorizontalOptions;

			public override LayoutOptions ConvertFrom(LayoutOptions value, CultureInfo? culture) => value == LayoutOptions.Fill ? DefaultConvertReturnValue : value;
		}

		sealed partial class VerticalOptionsConverter : BaseConverterOneWay<LayoutOptions, LayoutOptions>
		{
			public override LayoutOptions DefaultConvertReturnValue { get; set; } = Options.DefaultPopupSettings.VerticalOptions;

			public override LayoutOptions ConvertFrom(LayoutOptions value, CultureInfo? culture) => value == LayoutOptions.Fill ? DefaultConvertReturnValue : value;
		}

		sealed class BackgroundColorConverter : IMultiValueConverter
		{
			public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) => values switch
			{
				[Color popupBackgroundColor, ..] => popupBackgroundColor,
				[_, Color defaultBackgroundColor, ..] => defaultBackgroundColor,
				_ => Options.DefaultPopupSettings.BackgroundColor
			};

			public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
				throw new NotSupportedException($"{nameof(BackgroundColorConverter)} only supports one-way bindings.");
		}
	}

	sealed partial class PaddingConverter : BaseConverterOneWay<Thickness, Thickness>
	{
		public override Thickness DefaultConvertReturnValue { get; set; } = Options.DefaultPopupSettings.Padding;

		// The View keeps its own padding inside the Popup, so the Popup adds none
		public override Thickness ConvertFrom(Thickness value, CultureInfo? culture) => value.IsEmpty || value.IsNaN ? DefaultConvertReturnValue : Thickness.Zero;
	}

	sealed partial class MarginConverter : BaseConverterOneWay<Thickness, Thickness>
	{
		public override Thickness DefaultConvertReturnValue { get; set; } = Options.DefaultPopupSettings.Margin;

		public override Thickness ConvertFrom(Thickness value, CultureInfo? culture) => value.IsEmpty || value.IsNaN ? DefaultConvertReturnValue : value;
	}
}