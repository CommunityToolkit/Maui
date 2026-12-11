using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that will rotate the supplied view by the specified <see cref="Rotation"/> and then return it to its original rotation.
/// </summary>
/// <remarks>
/// The view turns by <see cref="Rotation"/> degrees (clockwise for a positive value) from its original rotation over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 400 milliseconds), and then returns to it at once.
/// The default, 360 degrees, is one full turn, so the return is invisible.
/// Starting it again while it runs finishes the same turn, so repeated starts never leave the view turned.
/// Starting it stops a running <see cref="SwingAnimation"/>, <see cref="TadaAnimation"/> or <see cref="WobbleAnimation"/>, which returns the view to its original values first.
/// When <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> or another <see cref="Behaviors.AnimationBehavior"/> of the view stops it, the view returns to its original value on the next turn of the UI thread, and then the returned <see cref="Task"/> completes.
/// If the code that stopped it starts another animation of the property or sets the property before then, even to the value the animation had reached, the view does not return.
/// Cancelling the token returns the view to its original value and ends the returned <see cref="Task"/> as canceled.
/// If anything else sets or clears an animated property during this animation, or during a Toolkit animation it replaced, the property ends at that value, and a binding that set it keeps following its source.
/// Otherwise, a OneWay binding, a Style or an earlier value on the property applies again afterwards.
/// The animation shows over an active VisualState or Trigger setter of the property.
/// A <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler or <see cref="BaseAnimation{TAnimatable}.Easing"/> that throws during the run faults the returned <see cref="Task"/>.
/// Rare setups, such as a <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler that sets the animated property whenever the animation changes it, can end differently: see <see href="https://learn.microsoft.com/dotnet/communitytoolkit/maui/animations/#rare-setups">Rare setups</see>.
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
	/// <param name="defaultLength">The default <see cref="BaseAnimation{TAnimatable}.Length"/>, in milliseconds.</param>
	protected RotateAnimation(uint defaultLength) : base(defaultLength)
	{
	}

	/// <summary>
	/// Gets or sets the rotation, in degrees, used by the animation.
	/// </summary>
	/// <remarks>
	/// <see cref="RotateAnimation"/> turns the view by this angle from its original rotation; <see cref="FlipHorizontalAnimation"/> and <see cref="FlipVerticalAnimation"/> turn the view to this angle about the y- or x-axis.
	/// The default is 360 for <see cref="RotateAnimation"/> (a full turn) and 90 for the two flip animations.
	/// A negative angle turns <see cref="RotateAnimation"/> counterclockwise.
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite), DefaultValueCreatorMethodName = nameof(CreateRotationDefaultValue))]
	public partial double Rotation { get; set; }

	/// <summary>
	/// Gets the default <see cref="Rotation"/>, in degrees.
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

	static object CreateRotationDefaultValue(BindableObject bindable) => ((RotateAnimation)bindable).DefaultRotation;

	// Animate validates its arguments before it calls this method: in an async method, a null argument would only fault the returned Task instead of throwing at the call that passed it
	async Task RotateAsync(VisualElement view, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		// Read before the stop below, which can run the app's code after an aborted await, so the whole run plays with the settings it started with
		var turn = Rotation;
		var length = Length;
		var easing = Easing;

		StopAnimationsOf(view, VisualElement.RotationProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.RotateToAsync));

		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.RotationProperty);
		var (rotationId, originalRotation) = tracker.StartAnimationAndGetOriginalValue(view.Rotation);

		try
		{
			// Turning by Rotation from the tracked original, not from the current rotation, ends a run that interrupted another one where the first run would have ended
			var hasTurned = await TryAnimateAndRestoreIfStoppedAsync(view, VisualElement.RotationProperty, tracker, nameof(Microsoft.Maui.Controls.ViewExtensions.RotateToAsync), rotationId, originalRotation + turn, length, easing, token);

			if (hasTurned && tracker.IsLatest(rotationId))
			{
				await ReturnToUnderlyingValueAtTheNaturalEndAsync(tracker, rotationId, token);
			}
		}
		finally
		{
			tracker.EndAnimation(rotationId, view.Rotation);
		}
	}
}