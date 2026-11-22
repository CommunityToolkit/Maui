using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that will scale the supplied view to the specified <see cref="Scale"/> and then back down to its original scale.
/// </summary>
/// <remarks>
/// The animation plays over <see cref="BaseAnimation{TAnimatable}.Length"/>: half of it to reach <see cref="Scale"/>, and half to return to the original scale.
/// The original scale is the scale the view had before it started scaling. An animation that starts while another animation
/// still scales the same view takes over from the partially scaled view and returns it to the scale it had before the first of these animations.
/// Starting it also stops a running attention seeker that animates the scale, such as <see cref="HeartbeatAnimation"/> or <see cref="TadaAnimation"/>, which returns the view to its original values first.
/// When the animation is stopped and nothing takes over, for example by <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> or by another
/// <see cref="Behaviors.AnimationBehavior"/> of the same view, the view returns to its original scale at once and the returned <see cref="Task"/> completes.
/// Setting the scale yourself as you stop it also takes over, except setting exactly the scale the animation had reached: that changes nothing, so the view still returns to its original scale.
/// Cancelling the token while the animation runs returns the view to its original scale and ends the returned <see cref="Task"/> as canceled.
/// With the system's animations off (for example iOS Reduce Motion or Android's "Remove animations"), also when they are switched off while the animation runs, the view ends at its original scale.
/// After a run in which nothing else set the animated property, counting the runs it took over from, a OneWay binding, a Style or a value you set earlier on an animated property applies again, because the animation writes the way a platform handler does: its value shows while it runs, and the next write of any other kind replaces it. A VisualState or Trigger setter does not hide the animation while it runs.
/// Limits: a DynamicResource on an animated property is replaced by the animation's writes. When anything else sets an animated property during the run or during a run it took over from, the view ends with a local value, which outranks a OneWay binding, as it does in .NET MAUI's own animations. A TwoWay binding's source ends at that value too. A VisualState or Trigger setter that is active when the run starts, together with another writer's write, replaces an earlier local value with the state's value. A PropertyChanged handler's write, inside an animated write, of a value the animation writes there (the frame's value, or the original value that a run the handler starts or cancels there restores) counts as the animation's own write, as a TwoWay binding's write-back does, so a later change of a OneWay binding's source can leave the platform view showing an earlier value; write a different value or write after the animation ends.
/// An exception thrown by a <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged"/> handler while the animation moves the view stops the animation and faults the returned <see cref="Task"/> with that exception; .NET MAUI leaves the property whose handler threw unable to change, so the view keeps the value of that frame. In .NET MAUI's own animations, such as <see cref="Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync(VisualElement,double,uint,Easing,CancellationToken)"/>, it reaches the platform's animation ticker and the app's unhandled-exception handler (by default, the app crashes).
/// </remarks>
public partial class ScaleAnimation() : BaseAnimation(ScaleAnimationDefaults.Length)
{
	/// <summary>
	/// Gets or sets the scale to animate to before returning to the element's original scale.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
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
		StopAnimationsOf(view, VisualElement.ScaleProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync));

		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.ScaleProperty);
		var (scaleId, originalScale) = tracker.StartAnimationAndGetOriginalValue(view.Scale);
		var writer = new AnimatedValueWriter(view, VisualElement.ScaleProperty);

		var halfLength = Length / 2;

		try
		{
			if (await TryScaleToValueAsync(Scale) && tracker.IsLatest(scaleId) && await TryScaleToValueAsync(originalScale) && tracker.IsLatest(scaleId))
			{
				writer.RestoreValue(originalScale);
			}
		}
		finally
		{
			tracker.EndAnimation(scaleId, view.Scale);
		}

		Task<bool> TryScaleToValueAsync(double scale) =>
			TryAnimateAndRestoreIfStoppedAsync(view, VisualElement.ScaleProperty, writer, nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync), scaleId, originalScale, () => AnimateToAsync(view, writer, nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync), scale, halfLength, Easing), token);
	}
}
