using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that swings the supplied view like a pendulum hanging from its top edge: it swings by <see cref="RotationAngle"/>, then back and forth by smaller angles, and comes to rest.
/// </summary>
/// <remarks>
/// The view swings relative to its original rotation over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 1000 milliseconds), and then returns to it.
/// While it runs, the view's anchor moves to its top edge, so a view that starts with a Scale or ScaleY other than 1, or a Rotation, RotationX or RotationY other than 0, looks shifted.
/// Starting it stops a running .NET MAUI RotateToAsync or <see cref="RotateAnimation"/>.
/// A <see cref="RotateAnimation"/> or your own RotateToAsync that starts while it runs stops this animation, and the anchor moves back.
/// A view plays only one of <see cref="BounceAnimation"/>, <see cref="HeartbeatAnimation"/>, <see cref="RubberBandAnimation"/>, <see cref="ShakeAnimation"/>, <see cref="SwingAnimation"/>, <see cref="TadaAnimation"/> and <see cref="WobbleAnimation"/> at a time.
/// Starting one of them, cancelling the token or triggering an <see cref="Behaviors.AnimationBehavior"/> of the view stops this animation and returns the view to its original values at once.
/// The returned <see cref="Task"/> then completes, or ends as canceled when the token was cancelled.
/// <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> does not stop this animation.
/// <see cref="BaseAnimation{TAnimatable}.Easing"/> shapes the whole series of movements, so use one that stays within 0 to 1 and only increases, such as <see cref="Easing.Linear"/> or <see cref="Easing.SinInOut"/>.
/// If anything else sets or clears an animated property during this animation, or during a Toolkit animation it replaced, the property ends at that value, and a binding that set it keeps following its source.
/// Otherwise, a OneWay binding, a Style or an earlier value on the property applies again afterwards.
/// The animation shows over an active VisualState or Trigger setter of the property.
/// A <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler or <see cref="BaseAnimation{TAnimatable}.Easing"/> that throws during the run faults the returned <see cref="Task"/>.
/// Rare setups, such as a <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler that sets the animated property whenever the animation changes it, can end differently: see <see href="https://learn.microsoft.com/dotnet/communitytoolkit/maui/animations/#rare-setups">Rare setups</see>.
/// </remarks>
public partial class SwingAnimation() : BaseAnimation(SwingAnimationDefaults.Length)
{
	static readonly BindableProperty[] animatedProperties = [VisualElement.RotationProperty, VisualElement.AnchorYProperty];

	/// <summary>
	/// Gets or sets the angle of the first swing in degrees. The next swings are -2/3, +1/3 and -1/3 of it; a negative angle swings the other way first.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The default is 15. A positive angle swings clockwise first.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double RotationAngle { get; set; } = SwingAnimationDefaults.RotationAngle;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original values first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return view.AnimateKeyframesAsync(animatedProperties, ReadRunSettings, token);
	}

	static Animation CreateKeyframes(KeyframeTarget target, double angle)
	{
		var originalRotation = target.GetOriginalValue(VisualElement.RotationProperty);
		var setRotation = target.GetKeyframeSetter(VisualElement.RotationProperty);

		// A pendulum pivots on its top edge
		target.GetKeyframeSetter(VisualElement.AnchorYProperty)(0);

		return new Animation
		{
			{ 0.0, 0.2, CreateSwingKeyframe(0, angle) },
			{ 0.2, 0.4, CreateSwingKeyframe(angle, -2 * angle / 3) },
			{ 0.4, 0.6, CreateSwingKeyframe(-2 * angle / 3, angle / 3) },
			{ 0.6, 0.8, CreateSwingKeyframe(angle / 3, -angle / 3) },
			{ 0.8, 1.0, CreateSwingKeyframe(-angle / 3, 0) },
		};

		Animation CreateSwingKeyframe(double fromOffset, double toOffset) => new(setRotation, originalRotation + fromOffset, originalRotation + toOffset, Easing.SinInOut);
	}

	KeyframeRunSettings ReadRunSettings()
	{
		var angle = RotationAngle;

		return new(Length, Easing, target => CreateKeyframes(target, angle));
	}
}