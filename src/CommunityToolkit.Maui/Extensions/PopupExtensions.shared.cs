using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.Extensions;

/// <summary>
/// Extension methods that provide support for the display of a popup.
/// </summary>
public static class PopupExtensions
{
	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <param name="page">The current page that provides access to the <see cref="INavigation"/> implementation.</param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <remarks>
	/// <para>This method returns before the popup is displayed and closed. Use <see cref="ShowPopupAsync(Page,View,CommunityToolkit.Maui.IPopupOptions?,CancellationToken)"/> to <see langword="await"/> this method and return <see cref="PopupResult{T}"/> </para>
	/// <para>When <paramref name="page"/> is on a modal page that is being removed from the <see cref="INavigation.ModalStack"/>, for example when this method is called in <see cref="Page.OnDisappearing"/> after <see cref="INavigation.PopModalAsync()"/>, the popup is displayed once the modal page has been removed, on the page below it.</para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void ShowPopup(this Page page, View view, IPopupOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(page);
		ArgumentNullException.ThrowIfNull(view);

		if (TryGetModalPageBeingPopped(page, out var window, out var modalPageBeingPopped))
		{
			ShowPopupWhenModalPageIsPopped(window, modalPageBeingPopped, view, options);
			return;
		}

		ShowPopup(page.Navigation, view, options);
	}

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <param name="navigation">The <see cref="INavigation"/> implementation responsible for displaying the popup. Make sure to use the one associated with the <see cref="Window"/> that you wish the popup to be displayed on.</param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <remarks>
	/// <para>This method returns before the popup is displayed and closed. Use <see cref="ShowPopupAsync(Page,View,CommunityToolkit.Maui.IPopupOptions?,CancellationToken)"/> to <see langword="await"/> this method</para>
	/// <para>.NET MAUI removes a modal page that is pushed while another modal page is being removed from the <see cref="INavigation.ModalStack"/>. To display a popup from <see cref="Page.OnDisappearing"/> of a modal page, use <see cref="ShowPopup(Page,View,CommunityToolkit.Maui.IPopupOptions?)"/>, which waits until the modal page has been removed.</para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="navigation"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void ShowPopup(this INavigation navigation, View view, IPopupOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(navigation);
		ArgumentNullException.ThrowIfNull(view);

		ShowPopupCore(navigation, view, options);
	}

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <param name="shell">Current <see cref="Shell"/></param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="shellParameters">Parameters that will be passed into the <paramref name="view"/> or its associated BindingContext if they implement <see cref="IQueryAttributable"/>.</param>
	/// <remarks>
	/// <para>This method returns before the popup is displayed and closed. Use <see cref="ShowPopupAsync(Page,View,CommunityToolkit.Maui.IPopupOptions?,CancellationToken)"/> to <see langword="await"/> this method</para>
	/// <para>To display a popup from <see cref="Page.OnDisappearing"/> of a modal page, use the <see cref="Page"/> overloads of this method: they wait until the modal page has been removed, and this overload does not.</para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void ShowPopup(this Shell shell, View view, IPopupOptions? options = null, IDictionary<string, object>? shellParameters = null)
	{
		ArgumentNullException.ThrowIfNull(shell);
		ArgumentNullException.ThrowIfNull(view);

		ShowPopupCore(shell, view, options, shellParameters);
	}

	/// <summary>
	/// Shows a popup and returns a <see cref="PopupResultOrException{T}"/> instead of throwing when the popup fails.
	/// </summary>
	/// <typeparam name="TResult">The type of the result that the popup returns.</typeparam>
	/// <param name="page">The current page that provides access to the <see cref="INavigation"/> implementation.</param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>A <see cref="PopupResultOrException{T}"/> that holds the <see cref="IPopupResult{TResult}"/> when the popup is closed, or the <see cref="Exception"/> when the popup fails. Also returns a dismissed result when navigation removes the popup's page without <c>CloseAsync</c>. Failures include an <see cref="OperationCanceledException"/> when the <paramref name="token"/> is canceled (the popup stays open) or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed), and any exception thrown while the popup starts. Use pattern matching to handle each case, and check <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> to determine how the popup was closed. Invalid arguments still throw; see the exceptions below.</returns>
	/// <remarks>
	/// <para>When <paramref name="page"/> is on a modal page that is being removed from the <see cref="INavigation.ModalStack"/>, for example when this method is called in <see cref="Page.OnDisappearing"/> after <see cref="INavigation.PopModalAsync()"/>, the popup is displayed once the modal page has been removed, on the page below it.</para>
	/// <para>When the popup closes with a result type other than exactly <typeparamref name="TResult"/>, even a type that derives from it (for example, a <c>Popup&lt;string&gt;</c> when <typeparamref name="TResult"/> is <c>object</c>), <c>Result</c> is <see langword="default"/>.</para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static Task<PopupResultOrException<TResult>> TryShowPopupAsync<TResult>(this Page page, View view, IPopupOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(page);
		ArgumentNullException.ThrowIfNull(view);

		return TryShowPopupCoreAsync<TResult>(page, view, options, token);
	}

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <param name="page">The current page that provides access to the <see cref="INavigation"/> implementation.</param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult{TResult}"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <remarks>
	/// <para>When <paramref name="page"/> is on a modal page that is being removed from the <see cref="INavigation.ModalStack"/>, for example when this method is called in <see cref="Page.OnDisappearing"/> after <see cref="INavigation.PopModalAsync()"/>, the popup is displayed once the modal page has been removed, on the page below it.</para>
	/// <para>When the popup closes with a result type other than exactly <typeparamref name="TResult"/>, even a type that derives from it (for example, a <c>Popup&lt;string&gt;</c> when <typeparamref name="TResult"/> is <c>object</c>), <c>Result</c> is <see langword="default"/>.</para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="token"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	public static Task<IPopupResult<TResult>> ShowPopupAsync<TResult>(this Page page, View view, IPopupOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(page);
		ArgumentNullException.ThrowIfNull(view);

		if (TryGetModalPageBeingPopped(page, out var window, out var modalPageBeingPopped))
		{
			return ShowPopupWhenModalPageIsPoppedAsync<TResult>(window, modalPageBeingPopped, view, options, token);
		}

		return page.Navigation.ShowPopupAsync<TResult>(view, options, token);
	}

	/// <summary>
	/// Shows a popup and returns a <see cref="PopupResultOrException{T}"/> instead of throwing when the popup fails.
	/// </summary>
	/// <typeparam name="TResult">The type of the result that the popup returns.</typeparam>
	/// <param name="navigation">The <see cref="INavigation"/> implementation responsible for displaying the popup. Make sure to use the one associated with the <see cref="Window"/> that you wish the popup to be displayed on.</param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>A <see cref="PopupResultOrException{T}"/> that holds the <see cref="IPopupResult{TResult}"/> when the popup is closed, or the <see cref="Exception"/> when the popup fails. Also returns a dismissed result when navigation removes the popup's page without <c>CloseAsync</c>. Failures include an <see cref="OperationCanceledException"/> when the <paramref name="token"/> is canceled (the popup stays open) or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed), and any exception thrown while the popup starts. Use pattern matching to handle each case, and check <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> to determine how the popup was closed. Invalid arguments still throw; see the exceptions below.</returns>
	/// <remarks>
	/// <para>.NET MAUI removes a modal page that is pushed while another modal page is being removed from the <see cref="INavigation.ModalStack"/>. To display a popup from <see cref="Page.OnDisappearing"/> of a modal page, use the <see cref="Page"/> overloads of this method, which wait until the modal page has been removed.</para>
	/// <para>When the popup closes with a result type other than exactly <typeparamref name="TResult"/>, even a type that derives from it (for example, a <c>Popup&lt;string&gt;</c> when <typeparamref name="TResult"/> is <c>object</c>), <c>Result</c> is <see langword="default"/>.</para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="navigation"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static Task<PopupResultOrException<TResult>> TryShowPopupAsync<TResult>(this INavigation navigation, View view, IPopupOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(navigation);
		ArgumentNullException.ThrowIfNull(view);

		return TryShowPopupCoreAsync<TResult>(navigation, view, options, token);
	}

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <param name="navigation">The <see cref="INavigation"/> implementation responsible for displaying the popup. Make sure to use the one associated with the <see cref="Window"/> that you wish the popup to be displayed on.</param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult{T}"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <remarks>
	/// <para>.NET MAUI removes a modal page that is pushed while another modal page is being removed from the <see cref="INavigation.ModalStack"/>. To display a popup from <see cref="Page.OnDisappearing"/> of a modal page, use <see cref="ShowPopupAsync{TResult}(Page,View,CommunityToolkit.Maui.IPopupOptions?,CancellationToken)"/>, which waits until the modal page has been removed.</para>
	/// <para>When the popup closes with a result type other than exactly <typeparamref name="TResult"/>, even a type that derives from it (for example, a <c>Popup&lt;string&gt;</c> when <typeparamref name="TResult"/> is <c>object</c>), <c>Result</c> is <see langword="default"/>.</para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="navigation"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="token"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	public static Task<IPopupResult<TResult>> ShowPopupAsync<TResult>(this INavigation navigation, View view, IPopupOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(navigation);
		ArgumentNullException.ThrowIfNull(view);

		return GetPopupResultAsync<TResult>(ShowPopupAsync(navigation, view, options, token));
	}

	/// <summary>
	/// Shows a popup and returns a <see cref="PopupResultOrException{T}"/> instead of throwing when the popup fails.
	/// </summary>
	/// <typeparam name="TResult">The type of the result that the popup returns.</typeparam>
	/// <param name="shell">Current <see cref="Shell"/></param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="shellParameters">Parameters that will be passed into the <paramref name="view"/> or its associated BindingContext if they implement <see cref="IQueryAttributable"/>.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>A <see cref="PopupResultOrException{T}"/> that holds the <see cref="IPopupResult{TResult}"/> when the popup is closed, or the <see cref="Exception"/> when the popup fails. Also returns a dismissed result when navigation removes the popup's page without <c>CloseAsync</c>. Failures include an <see cref="OperationCanceledException"/> when the <paramref name="token"/> is canceled (the popup stays open) or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed), and any exception thrown while the popup starts. Use pattern matching to handle each case, and check <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> to determine how the popup was closed. Invalid arguments still throw; see the exceptions below.</returns>
	/// <remarks>
	/// <para>When the popup closes with a result type other than exactly <typeparamref name="TResult"/>, even a type that derives from it (for example, a <c>Popup&lt;string&gt;</c> when <typeparamref name="TResult"/> is <c>object</c>), <c>Result</c> is <see langword="default"/>.</para>
	/// <para>To display a popup from <see cref="Page.OnDisappearing"/> of a modal page, use the <see cref="Page"/> overloads of this method: they wait until the modal page has been removed, and this overload does not.</para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static Task<PopupResultOrException<TResult>> TryShowPopupAsync<TResult>(this Shell shell, View view, IPopupOptions? options = null, IDictionary<string, object>? shellParameters = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(shell);
		ArgumentNullException.ThrowIfNull(view);

		return TryShowPopupCoreAsync<TResult>(shell, view, options, shellParameters, token);
	}

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <param name="shell">Current <see cref="Shell"/></param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="shellParameters">Parameters that will be passed into the <paramref name="view"/> or its associated BindingContext if they implement <see cref="IQueryAttributable"/>.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult{T}"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <remarks>
	/// <para>When the popup closes with a result type other than exactly <typeparamref name="TResult"/>, even a type that derives from it (for example, a <c>Popup&lt;string&gt;</c> when <typeparamref name="TResult"/> is <c>object</c>), <c>Result</c> is <see langword="default"/>.</para>
	/// <para>To display a popup from <see cref="Page.OnDisappearing"/> of a modal page, use the <see cref="Page"/> overloads of this method: they wait until the modal page has been removed, and this overload does not.</para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="token"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	public static Task<IPopupResult<TResult>> ShowPopupAsync<TResult>(this Shell shell, View view, IPopupOptions? options = null, IDictionary<string, object>? shellParameters = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(shell);
		ArgumentNullException.ThrowIfNull(view);

		return GetPopupResultAsync<TResult>(ShowPopupAsync(shell, view, options, shellParameters, token));
	}

	/// <summary>
	/// Shows a popup and returns a <see cref="PopupResultOrException"/> instead of throwing when the popup fails.
	/// </summary>
	/// <param name="page">The current page that provides access to the <see cref="INavigation"/> implementation.</param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>A <see cref="PopupResultOrException"/> that holds the <see cref="IPopupResult"/> when the popup is closed, or the <see cref="Exception"/> when the popup fails. Also returns a dismissed result when navigation removes the popup's page without <c>CloseAsync</c>. Failures include an <see cref="OperationCanceledException"/> when the <paramref name="token"/> is canceled (the popup stays open) or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed), and any exception thrown while the popup starts. Use pattern matching to handle each case, and check <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> to determine how the popup was closed. Invalid arguments still throw; see the exceptions below.</returns>
	/// <remarks>When <paramref name="page"/> is on a modal page that is being removed from the <see cref="INavigation.ModalStack"/>, for example when this method is called in <see cref="Page.OnDisappearing"/> after <see cref="INavigation.PopModalAsync()"/>, the popup is displayed once the modal page has been removed, on the page below it.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static Task<PopupResultOrException> TryShowPopupAsync(this Page page, View view, IPopupOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(page);
		ArgumentNullException.ThrowIfNull(view);

		return TryShowPopupCoreAsync(page, view, options, token);
	}

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <param name="page">The current page that provides access to the <see cref="INavigation"/> implementation.</param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <remarks>When <paramref name="page"/> is on a modal page that is being removed from the <see cref="INavigation.ModalStack"/>, for example when this method is called in <see cref="Page.OnDisappearing"/> after <see cref="INavigation.PopModalAsync()"/>, the popup is displayed once the modal page has been removed, on the page below it.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="token"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	public static Task<IPopupResult> ShowPopupAsync(this Page page, View view, IPopupOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(page);
		ArgumentNullException.ThrowIfNull(view);

		if (TryGetModalPageBeingPopped(page, out var window, out var modalPageBeingPopped))
		{
			return ShowPopupWhenModalPageIsPoppedAsync(window, modalPageBeingPopped, view, options, token);
		}

		return ShowPopupAsync(page.Navigation, view, options, token);
	}

	/// <summary>
	/// Shows a popup and returns a <see cref="PopupResultOrException"/> instead of throwing when the popup fails.
	/// </summary>
	/// <param name="navigation">The <see cref="INavigation"/> implementation responsible for displaying the popup. Make sure to use the one associated with the <see cref="Window"/> that you wish the popup to be displayed on.</param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>A <see cref="PopupResultOrException"/> that holds the <see cref="IPopupResult"/> when the popup is closed, or the <see cref="Exception"/> when the popup fails. Also returns a dismissed result when navigation removes the popup's page without <c>CloseAsync</c>. Failures include an <see cref="OperationCanceledException"/> when the <paramref name="token"/> is canceled (the popup stays open) or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed), and any exception thrown while the popup starts. Use pattern matching to handle each case, and check <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> to determine how the popup was closed. Invalid arguments still throw; see the exceptions below.</returns>
	/// <remarks>.NET MAUI removes a modal page that is pushed while another modal page is being removed from the <see cref="INavigation.ModalStack"/>. To display a popup from <see cref="Page.OnDisappearing"/> of a modal page, use the <see cref="Page"/> overloads of this method, which wait until the modal page has been removed.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="navigation"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static Task<PopupResultOrException> TryShowPopupAsync(this INavigation navigation, View view, IPopupOptions? options = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(navigation);
		ArgumentNullException.ThrowIfNull(view);

		return TryShowPopupCoreAsync(navigation, view, options, token);
	}

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <param name="navigation">The <see cref="INavigation"/> implementation responsible for displaying the popup. Make sure to use the one associated with the <see cref="Window"/> that you wish the popup to be displayed on.</param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <remarks>.NET MAUI removes a modal page that is pushed while another modal page is being removed from the <see cref="INavigation.ModalStack"/>. To display a popup from <see cref="Page.OnDisappearing"/> of a modal page, use <see cref="ShowPopupAsync(Page,View,CommunityToolkit.Maui.IPopupOptions?,CancellationToken)"/>, which waits until the modal page has been removed.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="navigation"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="token"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	public static Task<IPopupResult> ShowPopupAsync(this INavigation navigation, View view, IPopupOptions? options, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(navigation);
		ArgumentNullException.ThrowIfNull(view);

		return ShowPopupCoreAsync(navigation, view, options, token);
	}

	/// <summary>
	/// Shows a popup and returns a <see cref="PopupResultOrException"/> instead of throwing when the popup fails.
	/// </summary>
	/// <param name="shell">Current <see cref="Shell"/></param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="shellParameters">Parameters that will be passed into the <paramref name="view"/> or its associated BindingContext if they implement <see cref="IQueryAttributable"/>.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>A <see cref="PopupResultOrException"/> that holds the <see cref="IPopupResult"/> when the popup is closed, or the <see cref="Exception"/> when the popup fails. Also returns a dismissed result when navigation removes the popup's page without <c>CloseAsync</c>. Failures include an <see cref="OperationCanceledException"/> when the <paramref name="token"/> is canceled (the popup stays open) or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed), and any exception thrown while the popup starts. Use pattern matching to handle each case, and check <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> to determine how the popup was closed. Invalid arguments still throw; see the exceptions below.</returns>
	/// <remarks>To display a popup from <see cref="Page.OnDisappearing"/> of a modal page, use the <see cref="Page"/> overloads of this method: they wait until the modal page has been removed, and this overload does not.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static Task<PopupResultOrException> TryShowPopupAsync(this Shell shell, View view, IPopupOptions? options = null, IDictionary<string, object>? shellParameters = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(shell);
		ArgumentNullException.ThrowIfNull(view);

		return TryShowPopupCoreAsync(shell, view, options, shellParameters, token);
	}

	/// <summary>
	/// Shows a popup with the specified options.
	/// </summary>
	/// <param name="shell">Current <see cref="Shell"/></param>
	/// <param name="view">The <see cref="View"/> that will be displayed as the content in the popup.</param>
	/// <param name="options">The <see cref="IPopupOptions"/> that enable support for customizing the display and behavior of the presented popup.</param>
	/// <param name="shellParameters">Parameters that will be passed into the <paramref name="view"/> or its associated BindingContext if they implement <see cref="IQueryAttributable"/>.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the wait for a result to be returned. This will <b>not</b> close the popup.</param>
	/// <returns>An <see cref="IPopupResult"/> when the popup is closed. Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed. Also completes when navigation removes the popup's page without <c>CloseAsync</c>.</returns>
	/// <remarks>To display a popup from <see cref="Page.OnDisappearing"/> of a modal page, use the <see cref="Page"/> overloads of this method: they wait until the modal page has been removed, and this overload does not.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="shell"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="token"/> is canceled (the popup stays open), or when the app cancels the navigation that displays the popup, for example in a <see cref="Shell.Navigating"/> handler (the popup is not displayed).</exception>
	public static Task<IPopupResult> ShowPopupAsync(this Shell shell, View view, IPopupOptions? options, IDictionary<string, object>? shellParameters = null, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(shell);
		ArgumentNullException.ThrowIfNull(view);

		return ShowPopupCoreAsync(shell, view, options, shellParameters, token);
	}

	/// <summary>
	/// Closes the most recent popup and returns a <see cref="PopupResultOrException"/> that holds details about the closure, or the exception when the popup cannot be closed.
	/// </summary>
	/// <param name="page">The current page that provides access to the <see cref="INavigation"/> implementation.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the operation.</param>
	/// <returns>A <see cref="PopupResultOrException"/> that holds the <see cref="IPopupResult"/> when the popup is closed, or the <see cref="Exception"/> when the popup cannot be closed: a <see cref="PopupNotFoundException"/> when the navigation shows no modal page, a <see cref="PopupBlockedException"/> when the top modal page is not a popup, or an <see cref="OperationCanceledException"/> when the <paramref name="token"/> is canceled or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler (this call does not close the popup). Invalid arguments still throw; see the exceptions below.</returns>
	/// <remarks>This method looks for the popup only on the <see cref="INavigation"/> of <paramref name="page"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> is <see langword="null"/>.</exception>
	public static Task<PopupResultOrException> TryClosePopupAsync(this Page page, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(page);

		return TryClosePopupCoreAsync(page, token);
	}

	/// <summary>
	/// Closes the most recent popup and returns an <see cref="IPopupResult"/> that provides details about the closure.
	/// </summary>
	/// <param name="page">The current page that provides access to the <see cref="INavigation"/> implementation.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the operation.</param>
	/// <remarks>This method looks for the popup only on the <see cref="INavigation"/> of <paramref name="page"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="token"/> is canceled, or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler. This call does not close the popup, which stays open unless something else closes it.</exception>
	/// <exception cref="PopupNotFoundException">Thrown when the navigation shows no modal page, including a stale <see cref="INavigation"/>, or when the popup that this method waits for never opens.</exception>
	/// <exception cref="PopupBlockedException">Thrown when the top modal page is not a popup, for example when another page is above the popup.</exception>
	public static Task<IPopupResult> ClosePopupAsync(this Page page, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(page);

		return ClosePopupAsync(page.Navigation, token);
	}

	/// <summary>
	/// Closes the most recent popup and returns a <see cref="PopupResultOrException"/> that holds details about the closure, or the exception when the popup cannot be closed.
	/// </summary>
	/// <param name="navigation">The <see cref="INavigation"/> implementation that displays the popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the operation.</param>
	/// <returns>A <see cref="PopupResultOrException"/> that holds the <see cref="IPopupResult"/> when the popup is closed, or the <see cref="Exception"/> when the popup cannot be closed: a <see cref="PopupNotFoundException"/> when the navigation shows no modal page, a <see cref="PopupBlockedException"/> when the top modal page is not a popup, or an <see cref="OperationCanceledException"/> when the <paramref name="token"/> is canceled or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler (this call does not close the popup). Invalid arguments still throw; see the exceptions below.</returns>
	/// <remarks>This method looks for the popup only on <paramref name="navigation"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="navigation"/> is <see langword="null"/>.</exception>
	public static Task<PopupResultOrException> TryClosePopupAsync(this INavigation navigation, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(navigation);

		return TryClosePopupCoreAsync(navigation, token);
	}

	/// <summary>
	/// Closes the most recent popup and returns an <see cref="IPopupResult"/> that provides details about the closure.
	/// </summary>
	/// <param name="navigation">The <see cref="INavigation"/> implementation that displays the popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the operation.</param>
	/// <remarks>This method looks for the popup only on <paramref name="navigation"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="navigation"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="token"/> is canceled, or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler. This call does not close the popup, which stays open unless something else closes it.</exception>
	/// <exception cref="PopupNotFoundException">Thrown when the navigation shows no modal page, including a stale <see cref="INavigation"/>, or when the popup that this method waits for never opens.</exception>
	/// <exception cref="PopupBlockedException">Thrown when the top modal page is not a popup, for example when another page is above the popup.</exception>
	public static Task<IPopupResult> ClosePopupAsync(this INavigation navigation, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(navigation);

		return ClosePopupCoreAsync(navigation, token);
	}

	/// <summary>
	/// Closes the most recent popup with <paramref name="result"/> and returns a <see cref="PopupResultOrException{T}"/> that holds details about the closure, or the exception when the popup cannot be closed.
	/// </summary>
	/// <typeparam name="TResult">The type of the result that the popup returns.</typeparam>
	/// <param name="page">The current page that provides access to the <see cref="INavigation"/> implementation.</param>
	/// <param name="result">The result returned to the code that awaits the popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the operation.</param>
	/// <returns>A <see cref="PopupResultOrException{T}"/> that holds the <see cref="IPopupResult{TResult}"/> when the popup is closed, or the <see cref="Exception"/> when the popup cannot be closed: a <see cref="PopupNotFoundException"/> when the navigation shows no modal page, a <see cref="PopupBlockedException"/> when the top modal page is not a popup, or an <see cref="OperationCanceledException"/> when the <paramref name="token"/> is canceled or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler (this call does not close the popup). Invalid arguments still throw; see the exceptions below.</returns>
	/// <remarks>This method looks for the popup only on the <see cref="INavigation"/> of <paramref name="page"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> is <see langword="null"/>.</exception>
	public static Task<PopupResultOrException<TResult>> TryClosePopupAsync<TResult>(this Page page, TResult result, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(page);

		return TryClosePopupCoreAsync(page, result, token);
	}

	/// <summary>
	/// Closes the most recent popup and returns an <see cref="IPopupResult{TResult}"/> that provides details about the closure.
	/// </summary>
	/// <typeparam name="TResult">The type of the result that the popup returns.</typeparam>
	/// <param name="page">The current page that provides access to the <see cref="INavigation"/> implementation.</param>
	/// <param name="result">The result returned to the code that awaits the popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the operation.</param>
	/// <remarks>This method looks for the popup only on the <see cref="INavigation"/> of <paramref name="page"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="page"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="token"/> is canceled, or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler. This call does not close the popup, which stays open unless something else closes it.</exception>
	/// <exception cref="PopupNotFoundException">Thrown when the navigation shows no modal page, including a stale <see cref="INavigation"/>, or when the popup that this method waits for never opens.</exception>
	/// <exception cref="PopupBlockedException">Thrown when the top modal page is not a popup, for example when another page is above the popup.</exception>
	public static Task<IPopupResult<TResult>> ClosePopupAsync<TResult>(this Page page, TResult result, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(page);

		return ClosePopupAsync(page.Navigation, result, token);
	}

	/// <summary>
	/// Closes the most recent popup with <paramref name="result"/> and returns a <see cref="PopupResultOrException{T}"/> that holds details about the closure, or the exception when the popup cannot be closed.
	/// </summary>
	/// <typeparam name="TResult">The type of the result that the popup returns.</typeparam>
	/// <param name="navigation">The <see cref="INavigation"/> implementation that displays the popup.</param>
	/// <param name="result">The result returned to the code that awaits the popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the operation.</param>
	/// <returns>A <see cref="PopupResultOrException{T}"/> that holds the <see cref="IPopupResult{TResult}"/> when the popup is closed, or the <see cref="Exception"/> when the popup cannot be closed: a <see cref="PopupNotFoundException"/> when the navigation shows no modal page, a <see cref="PopupBlockedException"/> when the top modal page is not a popup, or an <see cref="OperationCanceledException"/> when the <paramref name="token"/> is canceled or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler (this call does not close the popup). Invalid arguments still throw; see the exceptions below.</returns>
	/// <remarks>This method looks for the popup only on <paramref name="navigation"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="navigation"/> is <see langword="null"/>.</exception>
	public static Task<PopupResultOrException<TResult>> TryClosePopupAsync<TResult>(this INavigation navigation, TResult result, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(navigation);

		return TryClosePopupCoreAsync(navigation, result, token);
	}

	/// <summary>
	/// Closes the most recent popup and returns an <see cref="IPopupResult{TResult}"/> that provides details about the closure.
	/// </summary>
	/// <typeparam name="TResult">The type of the result that the popup returns.</typeparam>
	/// <param name="navigation">The <see cref="INavigation"/> implementation that displays the popup.</param>
	/// <param name="result">The result returned to the code that awaits the popup.</param>
	/// <param name="token">A <see cref="CancellationToken"/> providing support for canceling the operation.</param>
	/// <remarks>This method looks for the popup only on <paramref name="navigation"/>, never on <see cref="Shell.Current"/>. When the most recent popup has not opened yet, for example because another popup is still opening, this method waits until it has opened and then closes it. When another call is already closing that popup, for example because the user taps a close button twice, this method waits until it has closed and returns the result it closed with. A popup below it stays open. To close one specific popup, call its <see cref="Popup.CloseAsync(CancellationToken)"/>.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="navigation"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="token"/> is canceled, or when the app cancels the navigation that removes the popup, for example in a <see cref="Window.ModalPopping"/>, <see cref="Microsoft.Maui.Controls.Application.ModalPopping"/> or <see cref="Shell.Navigating"/> handler. This call does not close the popup, which stays open unless something else closes it.</exception>
	/// <exception cref="PopupNotFoundException">Thrown when the navigation shows no modal page, including a stale <see cref="INavigation"/>, or when the popup that this method waits for never opens.</exception>
	/// <exception cref="PopupBlockedException">Thrown when the top modal page is not a popup, for example when another page is above the popup.</exception>
	public static Task<IPopupResult<TResult>> ClosePopupAsync<TResult>(this INavigation navigation, TResult result, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(navigation);

		return ClosePopupCoreAsync(navigation, result, token);
	}

	// The public members validate their arguments before they call these methods: in an async method or an async void method, a null argument would fault the returned Task or reach the synchronization context, away from the call that passed it. The Try cores rely on this too: their try/catch must not turn an invalid argument into a returned exception
	static async void ShowPopupCore(INavigation navigation, View view, IPopupOptions? options)
	{
		var popupPage = new PopupPage(view, options);

		try
		{
			await popupPage.ShowAsync(navigation);
		}
		catch (OperationCanceledException)
		{
			// ShowPopup passes no token, so the app canceled the navigation that displays the popup (e.g. in Shell.Navigating); ShowPopup returns before the popup is displayed, so nothing could catch this
		}
	}

	static async void ShowPopupCore(Shell shell, View view, IPopupOptions? options, IDictionary<string, object>? shellParameters)
	{
		try
		{
			await shell.ShowPopupAsync(view, options, shellParameters);
		}
		catch (OperationCanceledException)
		{
			// ShowPopup passes no token, so the app canceled the navigation that displays the popup (e.g. in Shell.Navigating); ShowPopup returns before the popup is displayed, so nothing could catch this
		}
	}

	static Task<IPopupResult> ShowPopupCoreAsync(INavigation navigation, View view, IPopupOptions? options, CancellationToken token) =>
		ShowPopupCoreAsync(view, options, popupPage => popupPage.ShowAsync(navigation, token), token);

	static async Task<IPopupResult> ShowPopupCoreAsync(View view, IPopupOptions? options, Func<PopupPage, Task> showPopupPage, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		TaskCompletionSource<IPopupResult> taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		var popupPage = new PopupPage(view, options);
		popupPage.PopupClosed += HandlePopupClosed;

		await showPopupPage(popupPage);

		return await taskCompletionSource.Task.WaitAsync(token);

		void HandlePopupClosed(object? sender, IPopupResult e)
		{
			popupPage.PopupClosed -= HandlePopupClosed;
			taskCompletionSource.SetResult(e);
		}
	}

	static async Task<IPopupResult> ShowPopupCoreAsync(Shell shell, View view, IPopupOptions? options, IDictionary<string, object>? shellParameters, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		var popupPageRoute = $"{nameof(PopupPage)}" + Guid.NewGuid(); // Add a GUID to the PopupPage Route to avoid duplicate Routes being added to Shell Routing

		TaskCompletionSource<IPopupResult> taskCompletionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		var popupPage = new PopupPage(view, options);
		popupPage.PopupClosed += HandlePopupClosed;

		Routing.RegisterRoute(popupPageRoute, new PopupPageRouteFactory(popupPage));

		try
		{
			await popupPage.ShowAsync(shell, popupPageRoute, shellParameters, token);
			return await taskCompletionSource.Task.WaitAsync(token);
		}
		finally
		{
			Routing.UnRegisterRoute(popupPageRoute);
		}

		void HandlePopupClosed(object? sender, IPopupResult e)
		{
			popupPage.PopupClosed -= HandlePopupClosed;
			taskCompletionSource.SetResult(e);
		}
	}

	static async Task<IPopupResult> ClosePopupCoreAsync(INavigation navigation, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		return await GetMostRecentPopupPage(navigation).CloseAsync(new PopupResult(false), token);
	}

	static async Task<IPopupResult<TResult>> ClosePopupCoreAsync<TResult>(INavigation navigation, TResult result, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		var popupResult = await GetMostRecentPopupPage(navigation).CloseAsync(new PopupResult<TResult>(result, false), token);
		return GetPopupResult<TResult>(popupResult);
	}

	static async Task<PopupResultOrException<TResult>> TryShowPopupCoreAsync<TResult>(Page page, View view, IPopupOptions? options, CancellationToken token)
	{
		try
		{
			return await page.ShowPopupAsync<TResult>(view, options, token);
		}
		catch (Exception e)
		{
			return e;
		}
	}

	static async Task<PopupResultOrException<TResult>> TryShowPopupCoreAsync<TResult>(INavigation navigation, View view, IPopupOptions? options, CancellationToken token)
	{
		try
		{
			return await navigation.ShowPopupAsync<TResult>(view, options, token);
		}
		catch (Exception e)
		{
			return e;
		}
	}

	static async Task<PopupResultOrException<TResult>> TryShowPopupCoreAsync<TResult>(Shell shell, View view, IPopupOptions? options, IDictionary<string, object>? shellParameters, CancellationToken token)
	{
		try
		{
			return await shell.ShowPopupAsync<TResult>(view, options, shellParameters, token);
		}
		catch (Exception e)
		{
			return e;
		}
	}

	static async Task<PopupResultOrException> TryShowPopupCoreAsync(Page page, View view, IPopupOptions? options, CancellationToken token)
	{
		try
		{
			return await page.ShowPopupAsync(view, options, token);
		}
		catch (Exception e)
		{
			return e;
		}
	}

	static async Task<PopupResultOrException> TryShowPopupCoreAsync(INavigation navigation, View view, IPopupOptions? options, CancellationToken token)
	{
		try
		{
			return await navigation.ShowPopupAsync(view, options, token);
		}
		catch (Exception e)
		{
			return e;
		}
	}

	static async Task<PopupResultOrException> TryShowPopupCoreAsync(Shell shell, View view, IPopupOptions? options, IDictionary<string, object>? shellParameters, CancellationToken token)
	{
		try
		{
			return await shell.ShowPopupAsync(view, options, shellParameters, token);
		}
		catch (Exception e)
		{
			return e;
		}
	}

	static async Task<PopupResultOrException> TryClosePopupCoreAsync(Page page, CancellationToken token)
	{
		try
		{
			return await page.ClosePopupAsync(token);
		}
		catch (Exception e)
		{
			return e;
		}
	}

	static async Task<PopupResultOrException> TryClosePopupCoreAsync(INavigation navigation, CancellationToken token)
	{
		try
		{
			return await navigation.ClosePopupAsync(token);
		}
		catch (Exception e)
		{
			return e;
		}
	}

	static async Task<PopupResultOrException<TResult>> TryClosePopupCoreAsync<TResult>(Page page, TResult result, CancellationToken token)
	{
		try
		{
			return await page.ClosePopupAsync(result, token);
		}
		catch (Exception e)
		{
			return e;
		}
	}

	static async Task<PopupResultOrException<TResult>> TryClosePopupCoreAsync<TResult>(INavigation navigation, TResult result, CancellationToken token)
	{
		try
		{
			return await navigation.ClosePopupAsync(result, token);
		}
		catch (Exception e)
		{
			return e;
		}
	}

	static async Task<IPopupResult<TResult>> GetPopupResultAsync<TResult>(Task<IPopupResult> popupResultTask) => GetPopupResult<TResult>(await popupResultTask);

	// .NET MAUI's PopModalAsync removes a modal page from the ModalStack and raises its Disappearing event (Page.OnDisappearing) before it dismisses the page,
	// removes it from its Window and raises Window.ModalPopped. A modal page pushed in between, like a popup displayed in OnDisappearing, is removed again:
	// Shell pops every modal page above its destination, and other root pages remove it when they sync the modal stack of the platform.
	static bool TryGetModalPageBeingPopped(Page page, [NotNullWhen(true)] out Window? window, [NotNullWhen(true)] out Page? modalPageBeingPopped)
	{
		Element rootElement = page;
		while (rootElement.Parent is Element parent and not Window)
		{
			rootElement = parent;
		}

		// IsLoaded excludes a modal page that .NET MAUI dropped from the ModalStack without popping it, e.g. when the Page of the Window was replaced:
		// it is no longer displayed, and it is never removed from the Window. It reads the platform view, so keep it last
		if (rootElement is Page rootPage
			&& rootPage.Parent is Window parentWindow
			&& rootPage != parentWindow.Page
			&& !parentWindow.Navigation.ModalStack.Contains(rootPage)
			&& rootPage.IsLoaded)
		{
			window = parentWindow;
			modalPageBeingPopped = rootPage;
			return true;
		}

		window = null;
		modalPageBeingPopped = null;
		return false;
	}

	// The INavigation of the popped page no longer displays anything, so the popup goes to the page that is on top of the window once it is removed
	static async Task<INavigation> GetNavigationWhenModalPageIsPoppedAsync(Window window, Page modalPageBeingPopped, CancellationToken token)
	{
		// RunContinuationsAsynchronously: the popup is pushed after the code that removed the modal page from the window has returned, so that .NET MAUI first
		// finishes the navigation that popped the modal page, e.g. the loop of Shell.GoToAsync("..") that pops every modal page above its destination
		var modalPageRemovedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		// ParentChanged rather than Window.ModalPopped: PopModalAsync removes the modal page from the window right before it raises ModalPopped, after the platform
		// has dismissed the page, but the sync of the platform's modal stack removes it without raising ModalPopped
		modalPageBeingPopped.ParentChanged += HandleParentChanged;

		try
		{
			await modalPageRemovedTcs.Task.WaitAsync(token);
		}
		finally
		{
			modalPageBeingPopped.ParentChanged -= HandleParentChanged;
		}

		var currentPage = window.Navigation.ModalStack.Count > 0 ? window.Navigation.ModalStack[^1] : window.Page;
		return currentPage?.Navigation ?? window.Navigation;

		void HandleParentChanged(object? sender, EventArgs e)
		{
			if (modalPageBeingPopped.Parent != window)
			{
				modalPageRemovedTcs.TrySetResult();
			}
		}
	}

	static async void ShowPopupWhenModalPageIsPopped(Window window, Page modalPageBeingPopped, View view, IPopupOptions? options)
	{
		var popupPage = new PopupPage(view, options);

		try
		{
			await popupPage.ShowAsync(window, () => GetNavigationWhenModalPageIsPoppedAsync(window, modalPageBeingPopped, CancellationToken.None));
		}
		catch (OperationCanceledException)
		{
			// ShowPopup passes no token, so the app canceled the navigation that displays the popup; ShowPopup returns before the popup is displayed, so nothing could catch this
		}
	}

	// The PopupPage is created before the wait, so that CloseAsync finds it
	static Task<IPopupResult> ShowPopupWhenModalPageIsPoppedAsync(Window window, Page modalPageBeingPopped, View view, IPopupOptions? options, CancellationToken token) =>
		ShowPopupCoreAsync(view, options, popupPage => popupPage.ShowAsync(window, () => GetNavigationWhenModalPageIsPoppedAsync(window, modalPageBeingPopped, token), token), token);

	static async Task<IPopupResult<TResult>> ShowPopupWhenModalPageIsPoppedAsync<TResult>(Window window, Page modalPageBeingPopped, View view, IPopupOptions? options, CancellationToken token)
	{
		var result = await ShowPopupWhenModalPageIsPoppedAsync(window, modalPageBeingPopped, view, options, token);

		return GetPopupResult<TResult>(result);
	}

	static PopupPage GetMostRecentPopupPage(in INavigation navigation)
	{
		// A popup that still waits to open, for example for another popup, is more recent than every popup on the ModalStack
		if (PopupPage.TryGetMostRecentPopupPageBeingShown(navigation, out var popupPageBeingShown))
		{
			return popupPageBeingShown;
		}

		// The user may tap a close button twice: the second call must not close the popup below, which is already on top of the ModalStack
		if (PopupPage.TryGetPopupPageBeingClosed(navigation, out var popupPageBeingClosed))
		{
			return popupPageBeingClosed;
		}

		var currentVisibleModalPage = navigation.ModalStack.LastOrDefault();

		if (currentVisibleModalPage is null)
		{
			throw new PopupNotFoundException();
		}

		// A popup shown inside a modal NavigationPage is the CurrentPage of that NavigationPage
		currentVisibleModalPage = currentVisibleModalPage is IPageContainer<Page> { CurrentPage: PopupPage popupPageInContainer } ? popupPageInContainer : currentVisibleModalPage;

		if (currentVisibleModalPage is not PopupPage popupPage)
		{
			throw new PopupBlockedException(currentVisibleModalPage);
		}

		return popupPage;
	}

	static PopupResult<T> GetPopupResult<T>(in IPopupResult result)
	{
		return result switch
		{
			PopupResult<T> popupResult => popupResult,
			IPopupResult => new PopupResult<T>(null, result.WasDismissedByTappingOutsideOfPopup),
			_ => throw new NotSupportedException($"PopupResult type {typeof(T)} is not supported")
		};
	}

	sealed class PopupPageRouteFactory(in PopupPage popupPage) : RouteFactory
	{
		readonly PopupPage popupPage = popupPage;

		public override Element GetOrCreate() => popupPage;

		public override Element GetOrCreate(IServiceProvider services) => popupPage;
	}
}