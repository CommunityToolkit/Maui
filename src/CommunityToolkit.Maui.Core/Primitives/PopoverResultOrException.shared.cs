namespace CommunityToolkit.Maui.Core;

/// <summary>
/// The result or exception of showing or closing a popover with <c>TryShowAsync</c> or <c>TryCloseAsync</c>:
/// either the <see cref="IPopoverResult"/> of the closed popover, or the <see cref="System.Exception"/> that the operation failed with.
/// </summary>
/// <remarks>
/// <para>Use pattern matching to handle each case. The <see langword="switch"/> is exhaustive without a discard:</para>
/// <code>
/// var message = await popover.TryShowAsync(anchor) switch
/// {
///     IPopoverResult { WasDismissedByTappingOutsideOfPopover: true } popoverResult => $"Closed: {popoverResult.CloseReason}",
///     IPopoverResult => "Closed by the app",
///     OperationCanceledException => "Canceled",
///     Exception exception => $"Failed: {exception.Message}"
/// };
/// </code>
/// <para>The Try methods never return a default value. A default <see cref="PopoverResultOrException"/> holds a <see langword="null"/> <c>Value</c>, so add a <see langword="null"/> arm when a value can be default, such as an unassigned field.</para>
/// <para>Pattern matching on the union needs C# 15, the default for net11.0. On an older <c>LangVersion</c>, switch on <c>Value</c> and add a discard (<c>_</c>) arm.</para>
/// </remarks>
public union PopoverResultOrException(IPopoverResult, Exception);

/// <summary>
/// The result or exception of showing or closing a popover that returns a value of type <typeparamref name="T"/> with <c>TryShowAsync</c> or <c>TryCloseAsync</c>:
/// either the <see cref="IPopoverResult{T}"/> of the closed popover, or the <see cref="System.Exception"/> that the operation failed with.
/// </summary>
/// <typeparam name="T">The type of the value that the popover returns.</typeparam>
/// <remarks>
/// <para>Use pattern matching to handle each case. The <see langword="switch"/> is exhaustive without a discard:</para>
/// <code>
/// var message = await popover.TryShowAsync(anchor) switch
/// {
///     IPopoverResult&lt;string&gt; { WasDismissedByTappingOutsideOfPopover: true } popoverResult => $"Closed: {popoverResult.CloseReason}",
///     IPopoverResult&lt;string&gt; popoverResult => $"Closed with {popoverResult.Result}",
///     OperationCanceledException => "Canceled",
///     Exception exception => $"Failed: {exception.Message}"
/// };
/// </code>
/// <para>The Try methods never return a default value. A default <see cref="PopoverResultOrException{T}"/> holds a <see langword="null"/> <c>Value</c>, so add a <see langword="null"/> arm when a value can be default, such as an unassigned field.</para>
/// <para>Pattern matching on the union needs C# 15, the default for net11.0. On an older <c>LangVersion</c>, switch on <c>Value</c> and add a discard (<c>_</c>) arm.</para>
/// </remarks>
public union PopoverResultOrException<T>(IPopoverResult<T>, Exception)
{
	/// <summary>
	/// Converts a <see cref="PopoverResultOrException{T}"/> to a <see cref="PopoverResultOrException"/>, so a method that returns the non-generic union can return the generic one.
	/// </summary>
	/// <param name="resultOrException">The generic union to convert.</param>
	public static implicit operator PopoverResultOrException(PopoverResultOrException<T> resultOrException)
	{
		return resultOrException.Value switch
		{
			IPopoverResult popoverResult => popoverResult,
			Exception exception => exception,
			_ => default
		};
	}
}
