using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that will rotate the supplied view by the specified <see cref="Rotation"/> and then return it to its original rotation.
/// </summary>
/// <remarks>
/// The view turns by <see cref="Rotation"/> degrees from its original rotation over <see cref="BaseAnimation{TAnimatable}.Length"/> (clockwise for a positive value),
/// and then returns to its original rotation at once. The default, 360 degrees, is one full turn, so the return is invisible from any rotation the view starts at.
/// The original rotation is the rotation the view had before it started rotating. An animation that starts while another animation
/// still rotates the same view, for example when an <see cref="Behaviors.AnimationBehavior"/> is triggered again, takes over and turns the view on to the same end,
/// <see cref="Rotation"/> degrees from the rotation it had before the first of these animations, so repeated triggers never leave it turned.
/// Starting it also stops a running attention seeker that animates the rotation, such as <see cref="SwingAnimation"/>, <see cref="TadaAnimation"/> or <see cref="WobbleAnimation"/>, which returns the view to its original values first.
/// When the animation is stopped and nothing takes over, for example by <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> or by another
/// <see cref="Behaviors.AnimationBehavior"/> of the same view, the view returns to its original rotation at once and the returned <see cref="Task"/> completes.
/// Setting the rotation yourself as you stop it also takes over, except setting exactly the rotation the animation had reached: that changes nothing, so the view still returns to its original rotation.
/// Cancelling the token while the animation runs returns the view to its original rotation and ends the returned <see cref="Task"/> as canceled.
/// With the system's animations off (for example iOS Reduce Motion or Android's "Remove animations"), also when they are switched off while the animation runs, the view ends at its original rotation.
/// After a run in which nothing else set the animated property, counting the runs it took over from, a OneWay binding, a Style or a value you set earlier on an animated property applies again, because the animation writes the way a platform handler does: its value shows while it runs, and the next write of any other kind replaces it. A VisualState or Trigger setter does not hide the animation while it runs.
/// Limits: a DynamicResource on an animated property is replaced by the animation's writes. When anything else sets an animated property during the run or during a run it took over from, the view ends with a local value, which outranks a OneWay binding, as it does in .NET MAUI's own animations. A TwoWay binding's source ends at that value too. A VisualState or Trigger setter that is active when the run starts, together with another writer's write, replaces an earlier local value with the state's value. A PropertyChanged handler's write, inside an animated write, of a value the animation writes there (the frame's value, or the original value that a run the handler starts or cancels there restores) counts as the animation's own write, as a TwoWay binding's write-back does, so a later change of a OneWay binding's source can leave the platform view showing an earlier value; write a different value or write after the animation ends.
/// An exception thrown by a <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged"/> handler while the animation moves the view stops the animation and faults the returned <see cref="Task"/> with that exception; .NET MAUI leaves the property whose handler threw unable to change, so the view keeps the value of that frame. In .NET MAUI's own animations, such as <see cref="Microsoft.Maui.Controls.ViewExtensions.RotateToAsync(VisualElement,double,uint,Easing,CancellationToken)"/>, it reaches the platform's animation ticker and the app's unhandled-exception handler (by default, the app crashes).
/// </remarks>
public partial class RotateAnimation : BaseAnimation
{
	/// <summary>
	/// Initializes a new instance of <see cref="RotateAnimation"/>.
	/// </summary>
	public RotateAnimation() : this(RotateAnimationDefaults.Length)
	{
	}

	/// <summary>
	/// Initializes a new instance of <see cref="RotateAnimation"/>.
	/// </summary>
	/// <param name="defaultLength">The default length of the animation.</param>
	protected RotateAnimation(uint defaultLength) : base(defaultLength)
	{
	}

	/// <summary>
	/// Gets or sets the rotation, in degrees, used by the animation.
	/// </summary>
	/// <remarks>
	/// <see cref="RotateAnimation"/> turns the view by this angle from its original rotation; <see cref="FlipHorizontalAnimation"/> and <see cref="FlipVerticalAnimation"/> turn the view to this angle about the y- or x-axis.
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite), DefaultValueCreatorMethodName = nameof(CreateRotationDefaultValue))]
	public partial double Rotation { get; set; }

	/// <summary>
	/// Gets the default rotation used by the animation.
	/// </summary>
	protected virtual double DefaultRotation => RotateAnimationDefaults.Rotation;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original rotation first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return AnimateOnDispatcherAsync(view, () => RotateAsync(view, token));
	}

	// Animate validates its arguments before it calls this method: in an async method, a null argument would only fault the returned Task instead of throwing at the call that passed it
	async Task RotateAsync(VisualElement view, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		StopAnimationsOf(view, VisualElement.RotationProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.RotateToAsync));

		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.RotationProperty);
		var (rotationId, originalRotation) = tracker.StartAnimationAndGetOriginalValue(view.Rotation);
		var writer = new AnimatedValueWriter(view, VisualElement.RotationProperty);

		try
		{
			// Turning by Rotation from the tracked original, not from the current rotation, ends a run that interrupted another one where the first run would have ended
			var hasTurned = await TryAnimateAndRestoreIfStoppedAsync(view, VisualElement.RotationProperty, writer, nameof(Microsoft.Maui.Controls.ViewExtensions.RotateToAsync), rotationId, originalRotation,
				() => AnimateToAsync(view, writer, nameof(Microsoft.Maui.Controls.ViewExtensions.RotateToAsync), originalRotation + Rotation, Length, Easing), token);

			if (hasTurned && tracker.IsLatest(rotationId))
			{
				writer.RestoreValue(originalRotation);
			}
		}
		finally
		{
			tracker.EndAnimation(rotationId, view.Rotation);
		}
	}

	static object CreateRotationDefaultValue(BindableObject bindable) => ((RotateAnimation)bindable).DefaultRotation;
}
