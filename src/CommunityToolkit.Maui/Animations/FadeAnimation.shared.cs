using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that will fade the supplied view to the specified <see cref="Opacity"/>
/// and then back to its original <see cref="VisualElement.Opacity"/>.
/// </summary>
/// <remarks>
/// The animation plays over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 300 milliseconds): half of it to fade to <see cref="Opacity"/>, and half to fade back to the original opacity, with <see cref="BaseAnimation{TAnimatable}.Easing"/> applied to each half.
/// An <see cref="Opacity"/> outside 0 to 1, or an easing that overshoots, holds the opacity at 0 or 1 for those frames.
/// Starting it again while it runs continues from where the view is, and the view still returns to the value it had before the first run.
/// When <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> or another <see cref="Behaviors.AnimationBehavior"/> of the view stops it, the view returns to its original value on the next turn of the UI thread, and then the returned <see cref="Task"/> completes.
/// If the code that stopped it starts another animation of the property or sets the property before then, even to the value the animation had reached, the view does not return.
/// Cancelling the token returns the view to its original value and ends the returned <see cref="Task"/> as canceled.
/// If anything else sets or clears an animated property during this animation, or during a Toolkit animation it replaced, the property ends at that value, and a binding that set it keeps following its source.
/// Otherwise, a OneWay binding, a Style or an earlier value on the property applies again afterwards.
/// The animation shows over an active VisualState or Trigger setter of the property.
/// A <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler or <see cref="BaseAnimation{TAnimatable}.Easing"/> that throws during the run faults the returned <see cref="Task"/>.
/// Rare setups, such as a <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler that sets the animated property whenever the animation changes it, can end differently: see <see href="https://learn.microsoft.com/dotnet/communitytoolkit/maui/animations/#rare-setups">Rare setups</see>.
/// </remarks>
public partial class FadeAnimation() : BaseAnimation(FadeAnimationDefaults.Length)
{
	/// <summary>
	/// Gets or sets the opacity to fade to before returning to the element's original <see cref="VisualElement.Opacity"/>.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The default is 0.3.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double Opacity { get; set; } = FadeAnimationDefaults.Opacity;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original opacity first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return AnimateOnDispatcherAsync(view, () => FadeAsync(view, token));
	}

	// Animate validates its arguments before it calls this method: in an async method, a null argument would only fault the returned Task instead of throwing at the call that passed it
	async Task FadeAsync(VisualElement view, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		// Read before the stop below, which can run the app's code after an aborted await, so the whole run plays with the settings it started with
		var targetOpacity = Opacity;
		var easing = Easing;
		// Length is the duration of the whole animation, fading out and back: https://github.com/CommunityToolkit/Maui/discussions/1231
		var halfLength = Length / 2;

		StopAnimationsOf(view, VisualElement.OpacityProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync));

		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.OpacityProperty);
		var (fadeId, originalOpacity) = tracker.StartAnimationAndGetOriginalValue(view.Opacity);

		try
		{
			if (await TryFadeToOpacityAsync(targetOpacity) && tracker.IsLatest(fadeId) && await TryFadeToOpacityAsync(originalOpacity) && tracker.IsLatest(fadeId))
			{
				await ReturnToUnderlyingValueAtTheNaturalEndAsync(tracker, fadeId, token);
			}
		}
		finally
		{
			tracker.EndAnimation(fadeId, view.Opacity);
		}

		Task<bool> TryFadeToOpacityAsync(double opacity) =>
			TryAnimateAndRestoreIfStoppedAsync(view, VisualElement.OpacityProperty, tracker, nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync), fadeId, opacity, halfLength, easing, token);
	}
}