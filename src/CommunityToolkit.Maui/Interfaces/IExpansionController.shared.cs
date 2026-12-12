namespace CommunityToolkit.Maui;

/// <summary>
/// Animates the <see cref="Views.Expander.Content"/> of an <see cref="Views.Expander"/> when <see cref="Views.Expander.IsExpanded"/> changes.
/// Set it as <see cref="Views.Expander.ExpansionController"/>, or attach an <see cref="Behaviors.ExpanderAnimationBehavior"/>, which sets itself.
/// </summary>
/// <remarks>
/// <para>
/// The <see cref="Views.Expander"/> calls a method on the UI thread as soon as <see cref="Views.Expander.IsExpanded"/> changes, then runs
/// <see cref="Views.Expander.Command"/> and raises <see cref="Views.Expander.ExpandedChanged"/> without waiting for the returned <see cref="Task"/>.
/// It calls neither method for a change before its first layout, for a change made on a thread other than the UI thread,
/// for a change that a new <see cref="BindableObject.BindingContext"/> makes (as in a recycled list item), or when the <see cref="Views.Expander.Content"/>
/// is not a <see cref="View"/>: those changes show at once.
/// </para>
/// <para>
/// While the returned <see cref="Task"/> runs, the <see cref="Views.Expander.Content"/> is visible, unless the app hides it with an
/// <see cref="VisualElement.IsVisible"/> value of its own.
/// While it runs, the <see cref="Views.Expander"/> also cuts off anything that its header and content draw outside its edges. A controller animates the content's own properties, for example its
/// <see cref="VisualElement.Opacity"/> or <see cref="VisualElement.TranslationY"/>. Apart from <see cref="VisualElement.IsVisible"/>, the
/// <see cref="Views.Expander"/> never sets those properties back, and it can show a state without calling the controller (see above). So when the returned
/// <see cref="Task"/> ends, also after a cancel, set them back to their resting values, for example an <see cref="VisualElement.Opacity"/> of 1
/// and a <see cref="VisualElement.TranslationY"/> of 0. The next change calls the next method without waiting for a cancelled <see cref="Task"/> to end,
/// so after a cancel, set them back as soon as the animation stops, for example right after awaiting a .NET MAUI animation that takes the token,
/// such as <c>FadeToAsync</c>, and before awaiting anything else.
/// </para>
/// <para>
/// When the <see cref="Task"/> ends, also by failing, the <see cref="Views.Expander"/> shows the state of <see cref="Views.Expander.IsExpanded"/>:
/// the whole content when expanded, none of it when collapsed. The next change of <see cref="Views.Expander.IsExpanded"/>, or a new
/// <see cref="BindableObject.BindingContext"/>, first cancels the token of a <see cref="Task"/> that still runs, and only the latest change shows its state. A new
/// <see cref="BindableObject.BindingContext"/> cancels it even when <see cref="Views.Expander.IsExpanded"/> keeps its value, and then no call follows. The <see cref="Views.Expander"/> writes an exception from either method to
/// <see cref="System.Diagnostics.Trace"/>.
/// </para>
/// </remarks>
public interface IExpansionController
{
	/// <summary>
	/// Animates the <see cref="Views.Expander.Content"/> into view. The <see cref="Views.Expander"/> makes its content visible before it calls this method, unless the app hides it with an <see cref="VisualElement.IsVisible"/> value of its own.
	/// </summary>
	/// <param name="expander">The <see cref="Views.Expander"/> whose <see cref="Views.Expander.IsExpanded"/> became <see langword="true"/>.</param>
	/// <param name="token">Cancelled when <see cref="Views.Expander.IsExpanded"/> changes again, or the <see cref="BindableObject.BindingContext"/> changes, before the animation ends.</param>
	/// <returns>A <see cref="Task"/> that ends when the animation ends, or soon after <paramref name="token"/> is cancelled.</returns>
	Task ExpandContentAsync(Views.Expander expander, CancellationToken token = default);

	/// <summary>
	/// Animates the <see cref="Views.Expander.Content"/> out of view. The <see cref="Views.Expander"/> hides its content when the returned <see cref="Task"/> ends, unless the app keeps it shown with an <see cref="VisualElement.IsVisible"/> value of its own.
	/// </summary>
	/// <param name="expander">The <see cref="Views.Expander"/> whose <see cref="Views.Expander.IsExpanded"/> became <see langword="false"/>.</param>
	/// <param name="token">Cancelled when <see cref="Views.Expander.IsExpanded"/> changes again, or the <see cref="BindableObject.BindingContext"/> changes, before the animation ends.</param>
	/// <returns>A <see cref="Task"/> that ends when the animation ends, or soon after <paramref name="token"/> is cancelled.</returns>
	Task CollapseContentAsync(Views.Expander expander, CancellationToken token = default);
}