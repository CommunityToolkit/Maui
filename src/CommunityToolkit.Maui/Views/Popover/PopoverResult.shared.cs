using System.Text;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Views;

record PopoverResult(PopoverCloseReason CloseReason) : IPopoverResult
{
	public bool WasDismissedByTappingOutsideOfPopover => CloseReason is not PopoverCloseReason.ClosedByApp;
}

sealed record PopoverResult<T> : PopoverResult, IPopoverResult<T>
{
	readonly T? result;

	public PopoverResult(PopoverCloseReason closeReason, T? result) : base(closeReason) => this.result = result;

	// Mirrors PopupResult<T>.Result: a dismissed popover has no value, and a non-nullable value type can't hold null
	public T? Result => WasDismissedByTappingOutsideOfPopover && default(T) is not null
		? throw new PopoverResultException($"{nameof(Result)} has no value because the popover closed with {nameof(CloseReason)} {CloseReason}, and {typeof(T)} cannot be null. Check {nameof(WasDismissedByTappingOutsideOfPopover)} before reading {nameof(Result)}.")
		: result;

	// The generated ToString would read Result, which throws for a dismissed popover whose T can't be null
	protected override bool PrintMembers(StringBuilder builder)
	{
		base.PrintMembers(builder);
		builder.Append(", Result = ");

		if (WasDismissedByTappingOutsideOfPopover && default(T) is not null)
		{
			builder.Append("(none)");
		}
		else
		{
			builder.Append(result);
		}

		return true;
	}
}

sealed class PopoverResultException(string message) : InvalidCastException(message);
