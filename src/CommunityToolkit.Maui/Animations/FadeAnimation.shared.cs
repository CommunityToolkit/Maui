using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that will fade the supplied view to the specified <see cref="Opacity"/>
/// and then back to its original <see cref="VisualElement.Opacity"/>.
/// </summary>
/// <remarks>
/// The animation plays over <see cref="BaseAnimation{TAnimatable}.Length"/>: half of it to reach <see cref="Opacity"/>, and half to return to the original opacity.
/// The original opacity is the opacity the view had before it started fading. An animation that starts while another
/// animation is still fading the same view, for example when an <see cref="Behaviors.AnimationBehavior"/> is triggered
/// again before its animation ended, takes over from the partially faded opacity and returns the view to the opacity it had before the first of these animations.
/// When the animation is stopped and nothing takes over, for example by <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> or by another
/// <see cref="Behaviors.AnimationBehavior"/> of the same view, the view returns to its original opacity at once and the returned <see cref="Task"/> completes.
/// Setting the opacity yourself as you stop it also takes over, except setting exactly the opacity the animation had reached: that changes nothing, so the view still returns to its original opacity.
/// Cancelling the token while the animation runs returns the view to its original opacity and ends the returned <see cref="Task"/> as canceled.
/// With the system's animations off (for example iOS Reduce Motion or Android's "Remove animations"), also when they are switched off while the animation runs, the view ends at its original opacity.
/// After a run in which nothing else set the animated property, counting the runs it took over from, a OneWay binding, a Style or a value you set earlier on an animated property applies again, because the animation writes the way a platform handler does: its value shows while it runs, and the next write of any other kind replaces it. A VisualState or Trigger setter does not hide the animation while it runs.
/// Limits: a DynamicResource on an animated property is replaced by the animation's writes. When anything else sets an animated property during the run or during a run it took over from, the view ends with a local value, which outranks a OneWay binding, as it does in .NET MAUI's own animations. A TwoWay binding's source ends at that value too. A VisualState or Trigger setter that is active when the run starts, together with another writer's write, replaces an earlier local value with the state's value. A PropertyChanged handler's write, inside an animated write, of a value the animation writes there (the frame's value, or the original value that a run the handler starts or cancels there restores) counts as the animation's own write, as a TwoWay binding's write-back does, so a later change of a OneWay binding's source can leave the platform view showing an earlier value; write a different value or write after the animation ends.
/// An exception thrown by a <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged"/> handler while the animation moves the view stops the animation and faults the returned <see cref="Task"/> with that exception; .NET MAUI leaves the property whose handler threw unable to change, so the view keeps the value of that frame. In .NET MAUI's own animations, such as <see cref="Microsoft.Maui.Controls.ViewExtensions.FadeToAsync(VisualElement,double,uint,Easing,CancellationToken)"/>, it reaches the platform's animation ticker and the app's unhandled-exception handler (by default, the app crashes).
/// </remarks>
public partial class FadeAnimation() : BaseAnimation(FadeAnimationDefaults.Length)
{
	/// <summary>
	/// Gets or sets the opacity to fade to before returning to the element's original <see cref="VisualElement.Opacity"/>.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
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
		StopAnimationsOf(view, VisualElement.OpacityProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync));

		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.OpacityProperty);
		var (fadeId, originalOpacity) = tracker.StartAnimationAndGetOriginalValue(view.Opacity);
		var writer = new AnimatedValueWriter(view, VisualElement.OpacityProperty);

		// Length is the duration of the whole animation, fading out and back: https://github.com/CommunityToolkit/Maui/discussions/1231
		var halfLength = Length / 2;

		try
		{
			if (await TryFadeToOpacityAsync(Opacity) && tracker.IsLatest(fadeId) && await TryFadeToOpacityAsync(originalOpacity) && tracker.IsLatest(fadeId))
			{
				writer.RestoreValue(originalOpacity);
			}
		}
		finally
		{
			tracker.EndAnimation(fadeId, view.Opacity);
		}

		Task<bool> TryFadeToOpacityAsync(double opacity) =>
			TryAnimateAndRestoreIfStoppedAsync(view, VisualElement.OpacityProperty, writer, nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync), fadeId, originalOpacity, () => AnimateToAsync(view, writer, nameof(Microsoft.Maui.Controls.ViewExtensions.FadeToAsync), opacity, halfLength, Easing), token);
	}
}