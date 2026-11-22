using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that squashes the supplied view wide and flat, snaps it tall and thin, and then wobbles it back to its original size.
/// </summary>
/// <remarks>
/// An attention seeker: the stretching is relative to the horizontal and vertical scale the view had before the animation started, and the animation plays over <see cref="BaseAnimation{TAnimatable}.Length"/>.
/// The view returns to its original values when the animation completes and when it is cancelled; in the second case the returned <see cref="Task"/> ends as canceled.
/// A PropertyChanged handler that throws while the animation moves the view ends the run, returns the other animated property to its original value and faults the returned <see cref="Task"/>; .NET MAUI leaves the property whose handler threw unable to change, so the view keeps that property at the value of that frame.
/// A view runs one attention seeker at a time, so an animation that starts while another one still animates the view ends the running one first.
/// Starting it also stops a running .NET MAUI ScaleXToAsync or ScaleYToAsync.
/// A .NET MAUI ScaleXToAsync or ScaleYToAsync that starts while this animation runs takes over: this animation ends in its next frame, the returned <see cref="Task"/> completes, the other axis returns to its original scale, and the view keeps the scale the app's animation reaches.
/// <see cref="BaseAnimation{TAnimatable}.Easing"/> warps the progress of the whole run, so use one within 0..1 that only increases (for example <see cref="Easing.Linear"/> or <see cref="Easing.SinInOut"/>).
/// An easing that overshoots, such as <see cref="Easing.SpringOut"/>, plays every keyframe early and then holds the view still until <see cref="BaseAnimation{TAnimatable}.Length"/> ends; <see cref="Easing.SpringIn"/> holds the view still until late in the run; <see cref="Easing.BounceOut"/> runs through the keyframes in about the first third of the run and then moves the view back and forth within the last keyframe.
/// After a run in which nothing else set the animated property, counting the runs it took over from, a OneWay binding, a Style or a value you set earlier on an animated property applies again, because the animation writes the way a platform handler does: its value shows while it runs, and the next write of any other kind replaces it. A VisualState or Trigger setter does not hide the animation while it runs.
/// Limits: a DynamicResource on an animated property is replaced by the animation's writes. When anything else sets an animated property during the run or during a run it took over from, the view ends with a local value, which outranks a OneWay binding, as it does in .NET MAUI's own animations. A TwoWay binding's source ends at that value too. A VisualState or Trigger setter that is active when the run starts, together with another writer's write, replaces an earlier local value with the state's value. A PropertyChanged handler's write, inside an animated write, of a value the animation writes there (the frame's value, or the original value that a run the handler starts or cancels there restores) counts as the animation's own write, as a TwoWay binding's write-back does, so a later change of a OneWay binding's source can leave the platform view showing an earlier value; write a different value or write after the animation ends.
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

		return view.AnimateKeyframesAsync(animatedProperties, CreateKeyframes, Length, Easing, token);
	}

	Animation CreateKeyframes(KeyframeTarget target)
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
}
