using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CommunityToolkit.Maui.Behaviors;

/// <summary>
/// A behavior that selects all the text of an <see cref="Entry"/>, an <see cref="Editor"/> or a <see cref="SearchBar"/> when it gets the focus.
/// </summary>
/// <remarks>
/// A class that derives from this behavior gets the platform view as a <see cref="FrameworkElement"/>, so it overrides <c>OnAttachedTo(InputView, FrameworkElement)</c>
/// and <c>OnDetachedFrom(InputView, FrameworkElement)</c>. For an <see cref="Entry"/> or an <see cref="Editor"/> that view is a <see cref="TextBox"/>. For a
/// <see cref="SearchBar"/> it is an <see cref="AutoSuggestBox"/>: the <see cref="TextBox"/> in its template is the original source of its <c>GotFocus</c> event.
/// </remarks>
public partial class SelectAllTextBehavior : BasePlatformBehavior<InputView>
{
	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="bindable"/> or <paramref name="platformView"/> is <see langword="null"/>.</exception>
	protected override void OnAttachedTo(InputView bindable, FrameworkElement platformView)
	{
		ArgumentNullException.ThrowIfNull(bindable);
		ArgumentNullException.ThrowIfNull(platformView);

		base.OnAttachedTo(bindable, platformView);

		ApplyEffect(true, platformView);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="bindable"/> or <paramref name="platformView"/> is <see langword="null"/>.</exception>
	protected override void OnDetachedFrom(InputView bindable, FrameworkElement platformView)
	{
		ArgumentNullException.ThrowIfNull(bindable);
		ArgumentNullException.ThrowIfNull(platformView);

		base.OnDetachedFrom(bindable, platformView);

		ApplyEffect(false, platformView);
	}

	static void ApplyEffect(bool apply, FrameworkElement platformView)
	{
		platformView.GotFocus -= OnGotFocus;

		if (apply)
		{
			platformView.GotFocus += OnGotFocus;
		}
	}

	// Static, so that the handler removed when the behavior detaches is the one added when it attached. The AutoSuggestBox of a SearchBar
	// raises GotFocus for the TextBox in its template, which is the event's original source.
	static void OnGotFocus(object sender, RoutedEventArgs e) => (sender as TextBox ?? e.OriginalSource as TextBox)?.SelectAll();
}