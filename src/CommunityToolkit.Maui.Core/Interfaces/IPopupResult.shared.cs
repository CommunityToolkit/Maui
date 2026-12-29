namespace CommunityToolkit.Maui.Core;

/// <inheritdoc/>
public interface IPopupResult<out TResult> : IPopupResult
{
	/// <summary>
	/// The result returned when the popup is closed programmatically.
	/// </summary>
	/// <remarks>
	/// <para>Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed.</para>
	/// <para>When <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> is <c>true</c>, this is <see langword="null"/> if <typeparamref name="TResult"/> is a reference type or a <see cref="Nullable{T}"/>. If <typeparamref name="TResult"/> is a non-nullable value type, such as <see langword="bool"/>, reading this property throws an <see cref="InvalidCastException"/>.</para>
	/// <para>When the popup closes with a result type other than exactly <typeparamref name="TResult"/>, even a type that derives from it (for example, a <c>Popup&lt;string&gt;</c> when <typeparamref name="TResult"/> is <c>object</c>), this is <see langword="default"/>.</para>
	/// </remarks>
	TResult? Result { get; }
}

/// <summary>
/// Represents a result that can be returned when a popup is closed.
/// </summary>
/// <remarks>
/// Make sure to check the <see cref="IPopupResult.WasDismissedByTappingOutsideOfPopup"/> value to determine how the popup was closed.
/// </remarks>
public interface IPopupResult
{
	/// <summary>
	/// Gets whether the popup was closed without a result: by tapping outside the popup, or because navigation removed it without <c>CloseAsync</c>.
	/// </summary>
	bool WasDismissedByTappingOutsideOfPopup { get; }
}