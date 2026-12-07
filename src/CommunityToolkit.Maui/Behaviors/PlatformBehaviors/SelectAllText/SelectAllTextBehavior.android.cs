using Android.Views;
using Android.Widget;
using Google.Android.Material.TextField;
using Microsoft.Maui.Platform;
using AView = Android.Views.View;

namespace CommunityToolkit.Maui.Behaviors;

/// <summary>
/// A behavior that selects all the text of an <see cref="Entry"/>, an <see cref="Editor"/> or a <see cref="SearchBar"/> when it gets the focus.
/// </summary>
public class SelectAllTextBehavior : BasePlatformBehavior<InputView>
{
	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="bindable"/> or <paramref name="platformView"/> is <see langword="null"/>.</exception>
	protected override void OnAttachedTo(InputView bindable, AView platformView)
	{
		ArgumentNullException.ThrowIfNull(bindable);
		ArgumentNullException.ThrowIfNull(platformView);

		base.OnAttachedTo(bindable, platformView);

		FindEditText(platformView)?.SetSelectAllOnFocus(true);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="bindable"/> or <paramref name="platformView"/> is <see langword="null"/>.</exception>
	protected override void OnDetachedFrom(InputView bindable, AView platformView)
	{
		ArgumentNullException.ThrowIfNull(bindable);
		ArgumentNullException.ThrowIfNull(platformView);

		base.OnDetachedFrom(bindable, platformView);

		FindEditText(platformView)?.SetSelectAllOnFocus(false);
	}

	// Material 3 hosts the EditText of an Entry or a SearchBar in a TextInputLayout, and the SearchView of the default SearchBar keeps its
	// query editor among its children.
	static EditText? FindEditText(AView platformView) => platformView switch
	{
		EditText editText => editText,
		TextInputLayout textInputLayout => textInputLayout.EditText,
		ViewGroup viewGroup => viewGroup.GetFirstChildOfType<EditText>(),
		_ => null
	};
}