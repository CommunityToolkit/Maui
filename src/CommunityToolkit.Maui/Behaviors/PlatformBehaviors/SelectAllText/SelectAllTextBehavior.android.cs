using Android.Views;
using Android.Widget;
using Google.Android.Material.TextField;
using Microsoft.Maui.Platform;
using AView = Android.Views.View;

namespace CommunityToolkit.Maui.Behaviors;

/// <summary>
/// A behavior that selects all the text of an <see cref="Entry"/>, an <see cref="Editor"/> or a <see cref="SearchBar"/> when it gets the focus.
/// </summary>
/// <remarks>
/// <para>It works with and without Material 3 (the <c>UseMaterial3</c> project property).</para>
/// <para>
/// A class that derives from this behavior gets the platform view as an <c>Android.Views.View</c>, so it overrides <c>OnAttachedTo(InputView, Android.Views.View)</c>
/// and <c>OnDetachedFrom(InputView, Android.Views.View)</c>. That view is the <see cref="EditText"/> itself, the <see cref="TextInputLayout"/> that holds it with
/// Material 3, or a view group that contains it, such as the search view of a <see cref="SearchBar"/>.
/// </para>
/// </remarks>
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