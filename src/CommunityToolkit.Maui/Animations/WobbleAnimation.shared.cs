using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that sways the supplied view left and right with a matching tilt, each sway smaller than the one before.
/// </summary>
/// <remarks>
/// The view sways and tilts relative to its original horizontal translation and rotation over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 1000 milliseconds), and then returns to them.
/// Starting it stops a running .NET MAUI RotateToAsync or <see cref="RotateAnimation"/>.
/// A <see cref="RotateAnimation"/> or your own RotateToAsync that starts while it runs stops this animation, and the horizontal translation returns to its original value.
/// A .NET MAUI TranslateToAsync that runs at the same time keeps running and reaches its target, with the sways on top, unless an <see cref="Behaviors.AnimationBehavior"/> trigger stops it.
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
public partial class WobbleAnimation() : BaseAnimation(WobbleAnimationDefaults.Length)
{
	static readonly BindableProperty[] animatedProperties = [VisualElement.TranslationXProperty, VisualElement.RotationProperty];

	/// <summary>
	/// Gets or sets the distance of the first sway in device-independent units. The next sways are 0.8, 0.6, 0.4 and 0.2 of it; a negative distance sways to the right first.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The default is 25. A positive distance sways to the left first.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double Distance { get; set; } = WobbleAnimationDefaults.Distance;

	/// <summary>
	/// Gets or sets the angle of the first tilt in degrees. The next tilts are 0.6, 0.6, 0.4 and 0.2 of it; a negative angle tilts the other way first.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The default is 5. A positive angle tilts counterclockwise first, matching the first sway to the left.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double RotationAngle { get; set; } = WobbleAnimationDefaults.RotationAngle;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original values first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return view.AnimateKeyframesAsync(animatedProperties, ReadRunSettings, token);
	}

	static Animation CreateKeyframes(KeyframeTarget target, double distance, double angle)
	{
		var originalTranslationX = target.GetOriginalValue(VisualElement.TranslationXProperty);
		var originalRotation = target.GetOriginalValue(VisualElement.RotationProperty);
		var setTranslationX = target.GetKeyframeSetter(VisualElement.TranslationXProperty);
		var setRotation = target.GetKeyframeSetter(VisualElement.RotationProperty);

		return new Animation
		{
			{ 0.0, 0.15, CreateSwayKeyframe(0, -distance) },
			{ 0.15, 0.3, CreateSwayKeyframe(-distance, 0.8 * distance) },
			{ 0.3, 0.45, CreateSwayKeyframe(0.8 * distance, -0.6 * distance) },
			{ 0.45, 0.6, CreateSwayKeyframe(-0.6 * distance, 0.4 * distance) },
			{ 0.6, 0.75, CreateSwayKeyframe(0.4 * distance, -0.2 * distance) },
			{ 0.75, 1.0, CreateSwayKeyframe(-0.2 * distance, 0) },

			{ 0.0, 0.15, CreateTiltKeyframe(0, -angle) },
			{ 0.15, 0.3, CreateTiltKeyframe(-angle, 0.6 * angle) },
			{ 0.3, 0.45, CreateTiltKeyframe(0.6 * angle, -0.6 * angle) },
			{ 0.45, 0.6, CreateTiltKeyframe(-0.6 * angle, 0.4 * angle) },
			{ 0.6, 0.75, CreateTiltKeyframe(0.4 * angle, -0.2 * angle) },
			{ 0.75, 1.0, CreateTiltKeyframe(-0.2 * angle, 0) },
		};

		Animation CreateSwayKeyframe(double fromOffset, double toOffset) => new(setTranslationX, originalTranslationX + fromOffset, originalTranslationX + toOffset, Easing.SinInOut);
		Animation CreateTiltKeyframe(double fromOffset, double toOffset) => new(setRotation, originalRotation + fromOffset, originalRotation + toOffset, Easing.SinInOut);
	}

	KeyframeRunSettings ReadRunSettings()
	{
		var distance = Distance;
		var angle = RotationAngle;

		return new(Length, Easing, target => CreateKeyframes(target, distance, angle));
	}
}