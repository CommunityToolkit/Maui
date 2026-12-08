using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CommunityToolkit.Maui.Behaviors;

/// <summary>
/// A behavior that selects all the text of an <see cref="Entry"/>, an <see cref="Editor"/> or a <see cref="SearchBar"/> when it gets the focus.
/// </summary>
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