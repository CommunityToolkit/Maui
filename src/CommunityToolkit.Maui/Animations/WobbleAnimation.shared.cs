using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that sways the supplied view left and right with a matching tilt, each sway smaller than the one before.
/// </summary>
/// <remarks>
/// An attention seeker: the sways and tilts are relative to the translation and rotation the view had before the animation started, and the animation plays over <see cref="BaseAnimation{TAnimatable}.Length"/>.
/// The view returns to its original values when the animation completes and when it is cancelled; in the second case the returned <see cref="Task"/> ends as canceled.
/// A PropertyChanged handler that throws while the animation moves the view ends the run, returns the other animated property to its original value and faults the returned <see cref="Task"/>; .NET MAUI leaves the property whose handler threw unable to change, so the view keeps that property at the value of that frame.
/// A handler that clears the translation while the animation writes it and then ends the animation does not keep that change: the view returns to the translation it had underneath the animation. A handler that sets the translation there keeps the value it set, as any other writer does.
/// A view runs one attention seeker at a time, so an animation that starts while another one still animates the view ends the running one first.
/// Starting it also stops a running .NET MAUI RotateToAsync, including a running <see cref="RotateAnimation"/> (but not <see cref="FlipHorizontalAnimation"/> or <see cref="FlipVerticalAnimation"/>, which rotate about the y- and x-axis). A running .NET MAUI TranslateToAsync keeps running when it starts, because that animation drives both axes in one handle. It still reaches its target, with this animation's horizontal offset on top of it. A TranslateToAsync that starts while this animation runs gets the offset on top of it too.
/// A .NET MAUI RotateToAsync that starts while this animation runs takes over: this animation ends in its next frame, the returned <see cref="Task"/> completes, the sways stop, and the view keeps the rotation the RotateToAsync reaches.
/// <see cref="BaseAnimation{TAnimatable}.Easing"/> warps the progress of the whole run, so use one within 0..1 that only increases (for example <see cref="Easing.Linear"/> or <see cref="Easing.SinInOut"/>).
/// An easing that overshoots, such as <see cref="Easing.SpringOut"/>, plays every keyframe early and then holds the view still until <see cref="BaseAnimation{TAnimatable}.Length"/> ends; <see cref="Easing.SpringIn"/> holds the view still until late in the run; <see cref="Easing.BounceOut"/> runs through the keyframes in about the first third of the run and then moves the view back and forth within the last keyframe.
/// After a run in which nothing else set the animated property, counting the runs it took over from, a OneWay binding, a Style or a value you set earlier on an animated property applies again, because the animation writes the way a platform handler does: its value shows while it runs, and the next write of any other kind replaces it. A VisualState or Trigger setter does not hide the animation while it runs.
/// Limits: a DynamicResource on an animated property is replaced by the animation's writes. When anything else sets the horizontal translation while the animation runs, the translation ends at that writer's value, so a binding that wrote it stays in charge. When anything else sets the rotation during the run or during a run it took over from, the rotation ends with a local value, which outranks a OneWay binding, as it does in .NET MAUI's own animations. A TwoWay binding's source ends at that value too. A VisualState or Trigger setter on the rotation that is active when the run starts, together with another writer's write, replaces an earlier local value with the state's value. A PropertyChanged handler's write, inside an animated write, of a value the animation writes there (the frame's value, or the original value that a run the handler starts or cancels there restores) counts as the animation's own write, as a TwoWay binding's write-back does, so a later change of a OneWay binding's source can leave the platform view showing an earlier value; write a different value or write after the animation ends.
/// </remarks>
public partial class WobbleAnimation() : BaseAnimation(WobbleAnimationDefaults.Length)
{
	static readonly BindableProperty[] animatedProperties = [VisualElement.TranslationXProperty, VisualElement.RotationProperty];

	/// <summary>
	/// Gets or sets the distance of the first sway in device-independent units. The next sways are 0.8, 0.6, 0.4 and 0.2 of it; a negative distance sways to the right first.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double Distance { get; set; } = WobbleAnimationDefaults.Distance;

	/// <summary>
	/// Gets or sets the angle of the first tilt in degrees. The next tilts are 0.6, 0.6, 0.4 and 0.2 of it; a negative angle tilts the other way first.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double RotationAngle { get; set; } = WobbleAnimationDefaults.RotationAngle;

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
		var originalTranslationX = target.GetOriginalValue(VisualElement.TranslationXProperty);
		var originalRotation = target.GetOriginalValue(VisualElement.RotationProperty);
		var setTranslationX = target.GetKeyframeSetter(VisualElement.TranslationXProperty);
		var setRotation = target.GetKeyframeSetter(VisualElement.RotationProperty);
		var distance = Distance;
		var angle = RotationAngle;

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
}
