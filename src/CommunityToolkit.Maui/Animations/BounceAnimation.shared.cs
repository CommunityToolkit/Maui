using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that makes the supplied view hop up by <see cref="Distance"/>, fall back, and then make two smaller hops, slowing down on the way up and speeding up on the way down.
/// </summary>
/// <remarks>
/// An attention seeker: the hops are relative to the vertical translation the view had before the animation started, and the animation plays over <see cref="BaseAnimation{TAnimatable}.Length"/>.
/// The view returns to its original values when the animation completes and when it is cancelled; in the second case the returned <see cref="Task"/> ends as canceled.
/// A PropertyChanged handler that throws while the animation moves the view ends the run and faults the returned <see cref="Task"/>; .NET MAUI leaves the vertical translation unable to change, so the view keeps the value of that frame.
/// A handler that clears the translation while the animation writes it and then ends the animation does not keep that change: the view returns to the translation it had underneath the animation. A handler that sets the translation there keeps the value it set, as any other writer does.
/// A view runs one attention seeker at a time, so an animation that starts while another one still animates the view ends the running one first.
/// A running .NET MAUI TranslateToAsync keeps running when it starts, because that animation drives both axes in one handle. It still reaches its target, with this animation's vertical offset on top of it. A TranslateToAsync that starts while this animation runs gets the offset on top of it too.
/// <see cref="BaseAnimation{TAnimatable}.Easing"/> warps the progress of the whole run, so use one within 0..1 that only increases (for example <see cref="Easing.Linear"/> or <see cref="Easing.SinInOut"/>).
/// An easing that overshoots, such as <see cref="Easing.SpringOut"/>, plays every keyframe early and then holds the view still until <see cref="BaseAnimation{TAnimatable}.Length"/> ends; <see cref="Easing.SpringIn"/> holds the view still until late in the run; <see cref="Easing.BounceOut"/> runs through the keyframes in about the first third of the run and then moves the view back and forth within the last keyframe.
/// After a run in which nothing else set the animated property, counting the runs it took over from, a OneWay binding, a Style or a value you set earlier on an animated property applies again, because the animation writes the way a platform handler does: its value shows while it runs, and the next write of any other kind replaces it. A VisualState or Trigger setter does not hide the animation while it runs.
/// Limits: a DynamicResource on the vertical translation is replaced by the animation's writes. When anything else sets the vertical translation while the animation runs, the translation ends at that writer's value, so a binding that wrote it stays in charge. A PropertyChanged handler's write, inside an animated write, of a value the animation writes there (the frame's value, or the original value that a run the handler starts or cancels there restores) counts as the animation's own write, as a TwoWay binding's write-back does, so a later change of a OneWay binding's source can leave the platform view showing an earlier value; write a different value or write after the animation ends.
/// </remarks>
public partial class BounceAnimation() : BaseAnimation(BounceAnimationDefaults.Length)
{
	static readonly BindableProperty[] animatedProperties = [VisualElement.TranslationYProperty];

	/// <summary>
	/// Gets or sets the height of the first hop in device-independent units. A negative value bounces the view downward.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double Distance { get; set; } = BounceAnimationDefaults.Distance;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original values first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return view.AnimateKeyframesAsync(animatedProperties, CreateKeyframes, Length, Easing, token);
	}

	Animation CreateKeyframes(KeyframeTarget target)
	{
		var originalTranslationY = target.GetOriginalValue(VisualElement.TranslationYProperty);
		var setTranslationY = target.GetKeyframeSetter(VisualElement.TranslationYProperty);
		var firstHop = Distance;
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
}
