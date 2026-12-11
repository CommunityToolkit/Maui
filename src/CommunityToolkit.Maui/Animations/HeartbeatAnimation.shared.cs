using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that scales the supplied view up and back twice in a row, like a double heartbeat.
/// </summary>
/// <remarks>
/// The view beats relative to its original scale over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 900 milliseconds), and then returns to it.
/// Starting it stops a running .NET MAUI ScaleToAsync or <see cref="ScaleAnimation"/>.
/// A <see cref="ScaleAnimation"/> or your own ScaleToAsync that starts while it runs stops this animation.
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
public partial class HeartbeatAnimation() : BaseAnimation(HeartbeatAnimationDefaults.Length)
{
	static readonly BindableProperty[] animatedProperties = [VisualElement.ScaleProperty];

	/// <summary>
	/// Gets or sets the factor of the view's original scale that the view grows to at the peak of each beat.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The default is 1.3, which grows the view to 130% of its original scale.
	/// Unlike <see cref="ScaleAnimation.Scale"/>, which is an absolute scale, this is a factor of the view's original scale.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double MaximumScale { get; set; } = HeartbeatAnimationDefaults.MaximumScale;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original values first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return view.AnimateKeyframesAsync(animatedProperties, ReadRunSettings, token);
	}

	static Animation CreateKeyframes(KeyframeTarget target, double maximumScale)
	{
		var setScale = target.GetKeyframeSetter(VisualElement.ScaleProperty);
		var originalScale = target.GetOriginalValue(VisualElement.ScaleProperty);
		var beatScale = originalScale * maximumScale;

		return new Animation
		{
			{ 0.0, 0.2, CreateBeatKeyframe(originalScale, beatScale) },
			{ 0.2, 0.4, CreateBeatKeyframe(beatScale, originalScale) },
			{ 0.4, 0.6, CreateBeatKeyframe(originalScale, beatScale) },
			{ 0.6, 1.0, CreateBeatKeyframe(beatScale, originalScale) },
		};

		Animation CreateBeatKeyframe(double fromScale, double toScale) => new(setScale, fromScale, toScale, Easing.SinInOut);
	}

	KeyframeRunSettings ReadRunSettings()
	{
		var maximumScale = MaximumScale;

		return new(Length, Easing, target => CreateKeyframes(target, maximumScale));
	}
}