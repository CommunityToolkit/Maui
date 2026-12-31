using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui;

/// <summary>
/// Provides a mechanism for displaying Popups based on the underlying view model.
/// </summary>
public interface IPopupService
{
	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <typeparam name="T">Supports both Popup Type or Popup ViewModel Type</typeparam>
	/// <param name="page">The current visible page</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <exception cref="InvalidOperationException">Thrown when no popup is registered for <typeparamref name="T"/>. Register it with a <see cref="ServiceCollectionExtensions"/> method, such as <c>AddTransientPopup</c>.</exception>
	void ShowPopup<T>(Page page, IPopupOptions? options = null)
		where T : notnull;

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <typeparam name="T">Supports both Popup Type or Popup ViewModel Type</typeparam>
	/// <param name="navigation">The <see cref="INavigation"/> implementation responsible for displaying the popup. Make sure to use the one associated with the <see cref="Window"/> that you wish the popup to be displayed on.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <exception cref="InvalidOperationException">Thrown when no popup is registered for <typeparamref name="T"/>. Register it with a <see cref="ServiceCollectionExtensions"/> method, such as <c>AddTransientPopup</c>.</exception>
	void ShowPopup<T>(INavigation navigation, IPopupOptions? options = null)
		where T : notnull;

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <typeparam name="T">Supports both Popup Type or Popup ViewModel Type</typeparam>
	/// <param name="shell">Current <see cref="Shell"/></param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="shellParameters">Parameters that will be passed into the view or its associated BindingContext if they implement <see cref="IQueryAttributable"/>.</param>
	/// <exception cref="InvalidOperationException">Thrown when no popup is registered for <typeparamref name="T"/>. Register it with a <see cref="ServiceCollectionExtensions"/> method, such as <c>AddTransientPopup</c>.</exception>
	void ShowPopup<T>(Shell shell, IPopupOptions? options = null, IDictionary<string, object>? shellParameters = null)
		where T : notnull;

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <typeparam name="T">Supports both Popup Type or Popup ViewModel Type</typeparam>
	/// <param name="page">The current visible page</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	/// <exception cref="InvalidOperationException">Thrown when no popup is registered for <typeparamref name="T"/>. Register it with a <see cref="ServiceCollectionExtensions"/> method, such as <c>AddTransientPopup</c>.</exception>
	Task<IPopupResult> ShowPopupAsync<T>(Page page, IPopupOptions? options = null, CancellationToken cancellationToken = default)
		where T : notnull;

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <typeparam name="T">Supports both Popup Type or Popup ViewModel Type</typeparam>
	/// <param name="navigation">The <see cref="INavigation"/> implementation responsible for displaying the popup. Make sure to use the one associated with the <see cref="Window"/> that you wish the popup to be displayed on.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	/// <exception cref="InvalidOperationException">Thrown when no popup is registered for <typeparamref name="T"/>. Register it with a <see cref="ServiceCollectionExtensions"/> method, such as <c>AddTransientPopup</c>.</exception>
	Task<IPopupResult> ShowPopupAsync<T>(INavigation navigation, IPopupOptions? options = null, CancellationToken cancellationToken = default)
		where T : notnull;

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <typeparam name="T">Supports both Popup Type or Popup ViewModel Type</typeparam>
	/// <param name="shell">Current <see cref="Shell"/></param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="shellParameters">Parameters that will be passed into the view or its associated BindingContext if they implement <see cref="IQueryAttributable"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	/// <exception cref="InvalidOperationException">Thrown when no popup is registered for <typeparamref name="T"/>. Register it with a <see cref="ServiceCollectionExtensions"/> method, such as <c>AddTransientPopup</c>.</exception>
	Task<IPopupResult> ShowPopupAsync<T>(Shell shell, IPopupOptions? options, IDictionary<string, object>? shellParameters = null, CancellationToken cancellationToken = default)
		where T : notnull;

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <typeparam name="T">Supports both Popup Type or Popup ViewModel Type</typeparam>
	/// <typeparam name="TResult">Popup Result Type</typeparam>
	/// <param name="page">The current visible page</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult{TResult}"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <remarks>When the popup closes with a result type other than exactly <typeparamref name="TResult"/>, even a type that derives from it (for example, a <c>Popup&lt;string&gt;</c> when <typeparamref name="TResult"/> is <c>object</c>), <c>Result</c> is <see langword="default"/>.</remarks>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	/// <exception cref="InvalidOperationException">Thrown when no popup is registered for <typeparamref name="T"/>. Register it with a <see cref="ServiceCollectionExtensions"/> method, such as <c>AddTransientPopup</c>.</exception>
	Task<IPopupResult<TResult>> ShowPopupAsync<T, TResult>(Page page, IPopupOptions? options = null, CancellationToken cancellationToken = default)
		where T : notnull;

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <typeparam name="T">Supports both Popup Type or Popup ViewModel Type</typeparam>
	/// <typeparam name="TResult">Popup Result Type</typeparam>
	/// <param name="navigation">The active <see cref="INavigation"/>, a property commonly found in <see cref="Microsoft.Maui.Controls.VisualElement"/></param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult{TResult}"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <remarks>When the popup closes with a result type other than exactly <typeparamref name="TResult"/>, even a type that derives from it (for example, a <c>Popup&lt;string&gt;</c> when <typeparamref name="TResult"/> is <c>object</c>), <c>Result</c> is <see langword="default"/>.</remarks>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	/// <exception cref="InvalidOperationException">Thrown when no popup is registered for <typeparamref name="T"/>. Register it with a <see cref="ServiceCollectionExtensions"/> method, such as <c>AddTransientPopup</c>.</exception>
	Task<IPopupResult<TResult>> ShowPopupAsync<T, TResult>(INavigation navigation, IPopupOptions? options = null, CancellationToken cancellationToken = default)
		where T : notnull;

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <typeparam name="T">Supports both Popup Type or Popup ViewModel Type</typeparam>
	/// <typeparam name="TResult">Popup Result Type</typeparam>
	/// <param name="shell">Current <see cref="Shell"/></param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="shellParameters">Parameters that will be passed into the view or its associated BindingContext if they implement <see cref="IQueryAttributable"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult{TResult}"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <remarks>When the popup closes with a result type other than exactly <typeparamref name="TResult"/>, even a type that derives from it (for example, a <c>Popup&lt;string&gt;</c> when <typeparamref name="TResult"/> is <c>object</c>), <c>Result</c> is <see langword="default"/>.</remarks>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	/// <exception cref="InvalidOperationException">Thrown when no popup is registered for <typeparamref name="T"/>. Register it with a <see cref="ServiceCollectionExtensions"/> method, such as <c>AddTransientPopup</c>.</exception>
	Task<IPopupResult<TResult>> ShowPopupAsync<T, TResult>(Shell shell, IPopupOptions? options = null, IDictionary<string, object>? shellParameters = null, CancellationToken cancellationToken = default)
		where T : notnull;

	/// <summary>
	/// Closes the current popup.
	/// </summary>
	/// <param name="page">The current visible page</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> providing support for canceling the close of the current popup.</param>
	/// <remarks>This method looks for the popup only on the <see cref="INavigation"/> of <paramref name="page"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Views.Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled, or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler. This call does not close the popup, which stays open unless something else closes it.</exception>
	/// <exception cref="Views.PopupNotFoundException">Thrown when the navigation shows no modal page, including a stale <see cref="INavigation"/>.</exception>
	/// <exception cref="Views.PopupBlockedException">Thrown when the top modal page is not a popup, for example when another page is above the popup.</exception>
	Task<IPopupResult> ClosePopupAsync(Page page, CancellationToken cancellationToken = default);

	/// <summary>
	/// Closes the current popup with a result.
	/// </summary>
	/// <param name="page">The current visible page</param>
	/// <param name="result">The result that will be returned to the caller of <c>ShowPopupAsync</c>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> providing support for canceling the close of the current popup.</param>
	/// <remarks>This method looks for the popup only on the <see cref="INavigation"/> of <paramref name="page"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Views.Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled, or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler. This call does not close the popup, which stays open unless something else closes it.</exception>
	/// <exception cref="Views.PopupNotFoundException">Thrown when the navigation shows no modal page, including a stale <see cref="INavigation"/>.</exception>
	/// <exception cref="Views.PopupBlockedException">Thrown when the top modal page is not a popup, for example when another page is above the popup.</exception>
	Task<IPopupResult<T>> ClosePopupAsync<T>(Page page, T result, CancellationToken cancellationToken = default);

	/// <summary>
	/// Closes the current popup.
	/// </summary>
	/// <param name="navigation">The active <see cref="INavigation"/>, a property commonly found in <see cref="Microsoft.Maui.Controls.VisualElement"/></param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> providing support for canceling the close of the current popup.</param>
	/// <remarks>This method looks for the popup only on <paramref name="navigation"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Views.Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled, or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler. This call does not close the popup, which stays open unless something else closes it.</exception>
	/// <exception cref="Views.PopupNotFoundException">Thrown when the navigation shows no modal page, including a stale <see cref="INavigation"/>.</exception>
	/// <exception cref="Views.PopupBlockedException">Thrown when the top modal page is not a popup, for example when another page is above the popup.</exception>
	Task<IPopupResult> ClosePopupAsync(INavigation navigation, CancellationToken cancellationToken = default);

	/// <summary>
	/// Closes the current popup with a result.
	/// </summary>
	/// <param name="navigation">The active <see cref="INavigation"/>, a property commonly found in <see cref="Microsoft.Maui.Controls.VisualElement"/></param>
	/// <param name="result">The result that will be returned to the caller of <c>ShowPopupAsync</c>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> providing support for canceling the close of the current popup.</param>
	/// <remarks>This method looks for the popup only on <paramref name="navigation"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Views.Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled, or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler. This call does not close the popup, which stays open unless something else closes it.</exception>
	/// <exception cref="Views.PopupNotFoundException">Thrown when the navigation shows no modal page, including a stale <see cref="INavigation"/>.</exception>
	/// <exception cref="Views.PopupBlockedException">Thrown when the top modal page is not a popup, for example when another page is above the popup.</exception>
	Task<IPopupResult<T>> ClosePopupAsync<T>(INavigation navigation, T result, CancellationToken cancellationToken = default);
}