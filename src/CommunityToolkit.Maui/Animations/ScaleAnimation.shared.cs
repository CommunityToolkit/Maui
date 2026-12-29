using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that will scale the supplied view to the specified <see cref="Scale"/> and then back down to its original scale.
/// </summary>
/// <remarks>
/// The animation plays over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 340 milliseconds): half of it to scale the view to <see cref="Scale"/>, and half to scale it back to the original scale, with <see cref="BaseAnimation{TAnimatable}.Easing"/> applied to each half.
/// Starting it again while it runs continues from where the view is, and the view still returns to the value it had before the first run.
/// Starting it stops a running <see cref="HeartbeatAnimation"/> or <see cref="TadaAnimation"/>, which returns the view to its original values first.
/// When <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> or another <see cref="Behaviors.AnimationBehavior"/> of the view stops it, the view returns to its original value on the next turn of the UI thread, and then the returned <see cref="Task"/> completes.
/// If the code that stopped it starts another animation of the property or sets the property before then, even to the value the animation had reached, the view does not return.
/// Cancelling the token returns the view to its original value and ends the returned <see cref="Task"/> as canceled.
/// If anything else sets or clears an animated property during this animation, or during a Toolkit animation it replaced, the property ends at that value, and a binding that set it keeps following its source.
/// Otherwise, a OneWay binding, a Style or an earlier value on the property applies again afterwards.
/// The animation shows over an active VisualState or Trigger setter of the property.
/// A <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler or <see cref="BaseAnimation{TAnimatable}.Easing"/> that throws during the run faults the returned <see cref="Task"/>.
/// Rare setups, such as a <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler that sets the animated property whenever the animation changes it, can end differently: see <see href="https://learn.microsoft.com/dotnet/communitytoolkit/maui/animations/#rare-setups">Rare setups</see>.
/// </remarks>
public partial class ScaleAnimation() : BaseAnimation(ScaleAnimationDefaults.Length)
{
	/// <summary>
	/// Gets or sets the scale to animate to before returning to the element's original scale.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The default is 1.2.
	/// This is an absolute scale, not a factor of the original scale: with the default, a view whose scale is 2 shrinks to 1.2 and grows back. <see cref="HeartbeatAnimation.MaximumScale"/> is a factor instead.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double Scale { get; set; } = ScaleAnimationDefaults.Scale;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original scale first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return AnimateOnDispatcherAsync(view, () => ScaleAsync(view, token));
	}

	// Animate validates its arguments before it calls this method: in an async method, a null argument would only fault the returned Task instead of throwing at the call that passed it
	async Task ScaleAsync(VisualElement view, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		// Read before the stop below, which can run the app's code after an aborted await, so the whole run plays with the settings it started with
		var targetScale = Scale;
		var easing = Easing;
		var halfLength = Length / 2;

		StopAnimationsOf(view, VisualElement.ScaleProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync));

		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.ScaleProperty);
		var (scaleId, originalScale) = tracker.StartAnimationAndGetOriginalValue(view.Scale);

		try
		{
			if (await TryScaleToValueAsync(targetScale) && tracker.IsLatest(scaleId) && await TryScaleToValueAsync(originalScale) && tracker.IsLatest(scaleId))
			{
				await ReturnToUnderlyingValueAtTheNaturalEndAsync(tracker, scaleId, token);
			}
		}
		finally
		{
			tracker.EndAnimation(scaleId, view.Scale);
		}

		Task<bool> TryScaleToValueAsync(double scale) =>
			TryAnimateAndRestoreIfStoppedAsync(view, VisualElement.ScaleProperty, tracker, nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync), scaleId, scale, halfLength, easing, token);
	}
}