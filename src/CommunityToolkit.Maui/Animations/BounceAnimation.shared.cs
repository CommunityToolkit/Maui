using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that makes the supplied view hop up by <see cref="Distance"/>, fall back, and then make two smaller hops, slowing down on the way up and speeding up on the way down.
/// </summary>
/// <remarks>
/// The view hops relative to its original vertical translation over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 800 milliseconds), and then returns to it.
/// A .NET MAUI TranslateToAsync that runs at the same time keeps running and reaches its target, with the hops on top, unless an <see cref="Behaviors.AnimationBehavior"/> trigger stops it.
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
public partial class BounceAnimation() : BaseAnimation(BounceAnimationDefaults.Length)
{
	static readonly BindableProperty[] animatedProperties = [VisualElement.TranslationYProperty];

	/// <summary>
	/// Gets or sets the height of the first hop in device-independent units. A negative value bounces the view downward.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// The default is 30. The second hop is half of this height, and the third is two-fifteenths of it.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double Distance { get; set; } = BounceAnimationDefaults.Distance;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original values first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return view.AnimateKeyframesAsync(animatedProperties, ReadRunSettings, token);
	}

	static Animation CreateKeyframes(KeyframeTarget target, double distance)
	{
		var originalTranslationY = target.GetOriginalValue(VisualElement.TranslationYProperty);
		var setTranslationY = target.GetKeyframeSetter(VisualElement.TranslationYProperty);
		var firstHop = distance;
		var secondHop = firstHop / 2;
		var thirdHop = firstHop * 2 / 15;

		return new Animation
		{
			{ 0.0, 0.25, CreateRiseKeyframe(0, firstHop) },
			{ 0.25, 0.2875, CreateHoldKeyframe(firstHop) },
			{ 0.2875, 0.4125, CreateFallKeyframe(firstHop, 0) },
			{ 0.4125, 0.625, CreateRiseKeyframe(0, secondHop) },
			{ 0.625, 0.75, CreateFallKeyframe(secondHop, 0) },
			{ 0.75, 0.875, CreateRiseKeyframe(0, thirdHop) },
			{ 0.875, 1.0, CreateFallKeyframe(thirdHop, 0) },
		};

		Animation CreateRiseKeyframe(double fromHeight, double toHeight) => new(setTranslationY, originalTranslationY - fromHeight, originalTranslationY - toHeight, Easing.CubicOut);
		Animation CreateFallKeyframe(double fromHeight, double toHeight) => new(setTranslationY, originalTranslationY - fromHeight, originalTranslationY - toHeight, Easing.CubicIn);

		// A running TranslateToAsync writes TranslationY every frame, so the pause at the peak must keep writing the height
		// or the view drops back to rest
		Animation CreateHoldKeyframe(double height) => new(setTranslationY, originalTranslationY - height, originalTranslationY - height);
	}

	KeyframeRunSettings ReadRunSettings()
	{
		var distance = Distance;

		return new(Length, Easing, target => CreateKeyframes(target, distance));
	}
}