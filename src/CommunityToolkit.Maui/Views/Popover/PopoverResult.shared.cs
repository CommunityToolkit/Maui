namespace CommunityToolkit.Maui.Views;

/// <summary>
/// The result of a <see cref="Popover"/> that has closed.
/// </summary>
/// <param name="CloseReason">Why the <see cref="Popover"/> closed.</param>
public record PopoverResult(PopoverCloseReason CloseReason);

/// <summary>
/// The result of a <see cref="Popover{T}"/> that has closed.
/// </summary>
/// <typeparam name="T">The type of the result.</typeparam>
/// <param name="CloseReason">Why the <see cref="Popover{T}"/> closed.</param>
/// <param name="Result">The value passed to <see cref="Popover{T}.CloseAsync(T, CancellationToken)"/>, or <see langword="default"/> when the <see cref="Popover{T}"/> closed in any other way.</param>
public sealed record PopoverResult<T>(PopoverCloseReason CloseReason, T? Result) : PopoverResult(CloseReason);
