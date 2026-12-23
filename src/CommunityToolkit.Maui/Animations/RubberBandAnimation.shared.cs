using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that squashes the supplied view wide and flat, snaps it tall and thin, and then wobbles it back to its original size.
/// </summary>
/// <remarks>
/// The view stretches relative to its original horizontal and vertical scale over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 1000 milliseconds), and then returns to them.
/// Starting it stops a running .NET MAUI ScaleXToAsync or ScaleYToAsync.
/// Your own ScaleXToAsync or ScaleYToAsync that starts while it runs stops this animation, and the other axis returns to its original scale.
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
public partial class RubberBandAnimation() : BaseAnimation(RubberBandAnimationDefaults.Length)
{
	static readonly BindableProperty[] animatedProperties = [VisualElement.ScaleXProperty, VisualElement.ScaleYProperty];

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original values first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return view.AnimateKeyframesAsync(animatedProperties, ReadRunSettings, token);
	}

	static Animation CreateKeyframes(KeyframeTarget target)
	{
		var setScaleX = target.GetKeyframeSetter(VisualElement.ScaleXProperty);
		var setScaleY = target.GetKeyframeSetter(VisualElement.ScaleYProperty);
		var originalScaleX = target.GetOriginalValue(VisualElement.ScaleXProperty);
		var originalScaleY = target.GetOriginalValue(VisualElement.ScaleYProperty);

		return new Animation
		{
			{ 0.0, 0.3, CreateStretchXKeyframe(1, 1.25) },
			{ 0.3, 0.4, CreateStretchXKeyframe(1.25, 0.75) },
			{ 0.4, 0.5, CreateStretchXKeyframe(0.75, 1.15) },
			{ 0.5, 0.65, CreateStretchXKeyframe(1.15, 0.95) },
			{ 0.65, 0.75, CreateStretchXKeyframe(0.95, 1.05) },
			{ 0.75, 1.0, CreateStretchXKeyframe(1.05, 1) },

			{ 0.0, 0.3, CreateStretchYKeyframe(1, 0.75) },
			{ 0.3, 0.4, CreateStretchYKeyframe(0.75, 1.25) },
			{ 0.4, 0.5, CreateStretchYKeyframe(1.25, 0.85) },
			{ 0.5, 0.65, CreateStretchYKeyframe(0.85, 1.05) },
			{ 0.65, 0.75, CreateStretchYKeyframe(1.05, 0.95) },
			{ 0.75, 1.0, CreateStretchYKeyframe(0.95, 1) },
		};

		Animation CreateStretchXKeyframe(double fromFactor, double toFactor) => new(setScaleX, originalScaleX * fromFactor, originalScaleX * toFactor, Easing.SinInOut);
		Animation CreateStretchYKeyframe(double fromFactor, double toFactor) => new(setScaleY, originalScaleY * fromFactor, originalScaleY * toFactor, Easing.SinInOut);
	}

	KeyframeRunSettings ReadRunSettings() => new(Length, Easing, CreateKeyframes);
}