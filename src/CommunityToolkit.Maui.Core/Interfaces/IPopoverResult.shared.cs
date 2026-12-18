namespace CommunityToolkit.Maui.Core;

/// <inheritdoc/>
public interface IPopoverResult<out TResult> : IPopoverResult
{
	/// <summary>
	/// Gets the value that the app passed to <c>CloseAsync(T result)</c> or <c>TryCloseAsync(T result)</c>.
	/// </summary>
	/// <remarks>
	/// <para>When the app closed the popover without a value, this is <see langword="default"/>.</para>
	/// <para>When <see cref="IPopoverResult.WasDismissedByTappingOutsideOfPopover"/> is <c>true</c>, this is <see langword="null"/> if <typeparamref name="TResult"/> is a reference type or a <see cref="Nullable{T}"/>. If <typeparamref name="TResult"/> is a non-nullable value type, such as <see langword="bool"/>, reading this property throws an <see cref="InvalidCastException"/>, as <c>IPopupResult&lt;TResult&gt;.Result</c> does.</para>
	/// </remarks>
	TResult? Result { get; }
}

/// <summary>
/// Represents the result of a popover that has closed: why it closed.
/// </summary>
/// <remarks>
/// Check <see cref="CloseReason"/>, or <see cref="WasDismissedByTappingOutsideOfPopover"/>, to learn how the popover closed.
/// </remarks>
public interface IPopoverResult
{
	/// <summary>
	/// Gets why the popover closed.
	/// </summary>
	PopoverCloseReason CloseReason { get; }

	/// <summary>
	/// Gets whether the popover closed without a result: in any way other than the app calling <c>CloseAsync</c> or <c>TryCloseAsync</c>, so <see cref="CloseReason"/> is not <see cref="PopoverCloseReason.ClosedByApp"/>.
	/// </summary>
	bool WasDismissedByTappingOutsideOfPopover { get; }
}
