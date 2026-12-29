using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that shrinks the supplied view with a tilt, then grows it while wiggling it four times, and settles it back.
/// </summary>
/// <remarks>
/// The view shrinks with a tilt and wiggles, relative to its original scale and rotation, over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 1000 milliseconds), and then returns to them.
/// Starting it stops a running .NET MAUI ScaleToAsync, RotateToAsync, <see cref="ScaleAnimation"/> or <see cref="RotateAnimation"/>.
/// Any of these that starts while it runs stops this animation, and whichever of the scale and rotation the new animation does not animate returns to its original value.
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
public partial class TadaAnimation() : BaseAnimation(TadaAnimationDefaults.Length)
{
	static readonly BindableProperty[] animatedProperties = [VisualElement.ScaleProperty, VisualElement.RotationProperty];

	/// <summary>
	/// Gets or sets the factor of the view's original scale that the view shrinks to at the start.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The default is 0.9, which shrinks the view to 90% of its original scale.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double MinimumScale { get; set; } = TadaAnimationDefaults.MinimumScale;

	/// <summary>
	/// Gets or sets the factor of the view's original scale that the view grows to while it wiggles.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The default is 1.1, which grows the view to 110% of its original scale.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double MaximumScale { get; set; } = TadaAnimationDefaults.MaximumScale;

	/// <summary>
	/// Gets or sets the angle, in degrees, that each wiggle tilts the view to either side of its original rotation.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The default is 3.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double RotationAngle { get; set; } = TadaAnimationDefaults.RotationAngle;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original values first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return view.AnimateKeyframesAsync(animatedProperties, ReadRunSettings, token);
	}

	static Animation CreateKeyframes(KeyframeTarget target, double minimumScale, double maximumScale, double angle)
	{
		var setScale = target.GetKeyframeSetter(VisualElement.ScaleProperty);
		var setRotation = target.GetKeyframeSetter(VisualElement.RotationProperty);
		var originalScale = target.GetOriginalValue(VisualElement.ScaleProperty);
		var originalRotation = target.GetOriginalValue(VisualElement.RotationProperty);
		var shrunkScale = originalScale * minimumScale;
		var grownScale = originalScale * maximumScale;

		return new Animation
		{
			{ 0.0, 0.1, CreateScaleKeyframe(originalScale, shrunkScale) },
			{ 0.2, 0.3, CreateScaleKeyframe(shrunkScale, grownScale) },
			{ 0.9, 1.0, CreateScaleKeyframe(grownScale, originalScale) },

			{ 0.0, 0.1, CreateTiltKeyframe(0, -angle) },
			{ 0.2, 0.3, CreateTiltKeyframe(-angle, angle) },
			{ 0.3, 0.4, CreateTiltKeyframe(angle, -angle) },
			{ 0.4, 0.5, CreateTiltKeyframe(-angle, angle) },
			{ 0.5, 0.6, CreateTiltKeyframe(angle, -angle) },
			{ 0.6, 0.7, CreateTiltKeyframe(-angle, angle) },
			{ 0.7, 0.8, CreateTiltKeyframe(angle, -angle) },
			{ 0.8, 0.9, CreateTiltKeyframe(-angle, angle) },
			{ 0.9, 1.0, CreateTiltKeyframe(angle, 0) },
		};

		Animation CreateScaleKeyframe(double fromScale, double toScale) => new(setScale, fromScale, toScale, Easing.SinInOut);
		Animation CreateTiltKeyframe(double fromOffset, double toOffset) => new(setRotation, originalRotation + fromOffset, originalRotation + toOffset, Easing.SinInOut);
	}

	KeyframeRunSettings ReadRunSettings()
	{
		var minimumScale = MinimumScale;
		var maximumScale = MaximumScale;
		var angle = RotationAngle;

		return new(Length, Easing, target => CreateKeyframes(target, minimumScale, maximumScale, angle));
	}
}