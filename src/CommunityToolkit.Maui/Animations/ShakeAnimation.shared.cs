using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that will shake the supplied view on the x-axis, starting with the <see cref="StartFactor"/>
/// and then reducing each time by the <see cref="ReducingAmount"/>.
/// </summary>
/// <remarks>
/// The view shakes around its original horizontal translation over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 300 milliseconds), and then returns to it.
/// <see cref="BaseAnimation{TAnimatable}.Easing"/> shapes each movement.
/// The shake makes at most 100 swings.
/// A .NET MAUI TranslateToAsync that runs at the same time keeps running and reaches its target, with the shake on top, unless an <see cref="Behaviors.AnimationBehavior"/> trigger stops it.
/// A view plays only one of <see cref="BounceAnimation"/>, <see cref="HeartbeatAnimation"/>, <see cref="RubberBandAnimation"/>, <see cref="ShakeAnimation"/>, <see cref="SwingAnimation"/>, <see cref="TadaAnimation"/> and <see cref="WobbleAnimation"/> at a time.
/// Starting one of them, cancelling the token or triggering an <see cref="Behaviors.AnimationBehavior"/> of the view stops this animation and returns the view to its original values at once.
/// The returned <see cref="Task"/> then completes, or ends as canceled when the token was cancelled.
/// <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> does not stop this animation.
/// If anything else sets or clears an animated property during this animation, or during a Toolkit animation it replaced, the property ends at that value, and a binding that set it keeps following its source.
/// Otherwise, a OneWay binding, a Style or an earlier value on the property applies again afterwards.
/// The animation shows over an active VisualState or Trigger setter of the property.
/// A <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler or <see cref="BaseAnimation{TAnimatable}.Easing"/> that throws during the run faults the returned <see cref="Task"/>.
/// Rare setups, such as a <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler that sets the animated property whenever the animation changes it, can end differently: see <see href="https://learn.microsoft.com/dotnet/communitytoolkit/maui/animations/#rare-setups">Rare setups</see>.
/// </remarks>
public partial class ShakeAnimation() : BaseAnimation(ShakeAnimationDefaults.Length)
{
	// A ReducingAmount far smaller than StartFactor would otherwise build millions of keyframes
	const int maximumSwingCount = 100;

	static readonly BindableProperty[] animatedProperties = [VisualElement.TranslationXProperty];

	/// <summary>
	/// Gets or sets the start factor, this is the biggest movement during the shake.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The distance is in device-independent units, and the default is 15. A value of 0 or less does not move the view.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double StartFactor { get; set; } = ShakeAnimationDefaults.StartFactor;

	/// <summary>
	/// Gets or sets the amount to reduce the <see cref="StartFactor"/> by on each return to the original translation on the x-axis.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The amount is in device-independent units, and the default is 5.
	/// Must be greater than 0, or <see cref="Animate(VisualElement, CancellationToken)"/> throws an <see cref="ArgumentOutOfRangeException"/>; called off the UI thread, it faults the returned <see cref="Task"/> with it instead.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double ReducingAmount { get; set; } = ShakeAnimationDefaults.ReducingAmount;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <see cref="ReducingAmount"/> is less than or equal to 0. When this is called off the UI thread, the returned <see cref="Task"/> faults with it instead.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original translation first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return view.AnimateKeyframesAsync(animatedProperties, ReadRunSettings, token);
	}

	static Animation CreateKeyframes(KeyframeTarget target, double startFactor, double reducingAmount, Easing easing)
	{
		var originalTranslationX = target.GetOriginalValue(VisualElement.TranslationXProperty);
		var setTranslationX = target.GetKeyframeSetter(VisualElement.TranslationXProperty);
		var swingCount = startFactor > 0 ? (int)Math.Min(Math.Ceiling(startFactor / reducingAmount), maximumSwingCount) : 0;

		var offsets = new List<double>((2 * swingCount) + 1);
		for (var swing = 0; swing < swingCount; swing++)
		{
			var amplitude = startFactor - (swing * reducingAmount);
			offsets.Add(-amplitude);
			offsets.Add(amplitude);
		}

		offsets.Add(0);

		var keyframes = new Animation();
		var previousOffset = 0.0;
		for (var i = 0; i < offsets.Count; i++)
		{
			// Dividing, rather than adding up a step, ends the last movement at exactly 1: Animation.Add rejects a fraction above 1
			keyframes.Add(i / (double)offsets.Count, (i + 1) / (double)offsets.Count,
				new Animation(setTranslationX, originalTranslationX + previousOffset, originalTranslationX + offsets[i], easing));
			previousOffset = offsets[i];
		}

		return keyframes;
	}

	KeyframeRunSettings ReadRunSettings()
	{
		var startFactor = StartFactor;
		var reducingAmount = ReducingAmount;
		var easing = Easing;

		// A ReducingAmount of 0 or less never reduces the shake to 0
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(reducingAmount, 0.0, nameof(ReducingAmount));

		// Easing shapes each movement, so the timeline itself stays linear
		return new(Length, Easing.Linear, target => CreateKeyframes(target, startFactor, reducingAmount, easing));
	}
}