using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that scales the supplied view up and back twice in a row, like a double heartbeat.
/// </summary>
/// <remarks>
/// An attention seeker: the scale is relative to the value the view had before the animation started, and the animation plays over <see cref="BaseAnimation{TAnimatable}.Length"/>.
/// The view returns to its original values when the animation completes and when it is cancelled; in the second case the returned <see cref="Task"/> ends as canceled.
/// A PropertyChanged handler that throws while the animation moves the view ends the run and faults the returned <see cref="Task"/>; .NET MAUI leaves the scale unable to change, so the view keeps the value of that frame.
/// A view runs one attention seeker at a time, so an animation that starts while another one still animates the view ends the running one first.
/// Starting it also stops a running .NET MAUI ScaleToAsync, including a running <see cref="ScaleAnimation"/>.
/// A .NET MAUI ScaleToAsync that starts while this animation runs takes over: this animation ends in its next frame, the returned <see cref="Task"/> completes, and the view keeps the scale the ScaleToAsync reaches.
/// <see cref="BaseAnimation{TAnimatable}.Easing"/> warps the progress of the whole run, so use one within 0..1 that only increases (for example <see cref="Easing.Linear"/> or <see cref="Easing.SinInOut"/>).
/// An easing that overshoots, such as <see cref="Easing.SpringOut"/>, plays every keyframe early and then holds the view still until <see cref="BaseAnimation{TAnimatable}.Length"/> ends; <see cref="Easing.SpringIn"/> holds the view still until late in the run; <see cref="Easing.BounceOut"/> runs through the keyframes in about the first third of the run and then moves the view back and forth within the last keyframe.
/// After a run in which nothing else set the animated property, counting the runs it took over from, a OneWay binding, a Style or a value you set earlier on an animated property applies again, because the animation writes the way a platform handler does: its value shows while it runs, and the next write of any other kind replaces it. A VisualState or Trigger setter does not hide the animation while it runs.
/// Limits: a DynamicResource on an animated property is replaced by the animation's writes. When anything else sets an animated property during the run or during a run it took over from, the view ends with a local value, which outranks a OneWay binding, as it does in .NET MAUI's own animations. A TwoWay binding's source ends at that value too. A VisualState or Trigger setter that is active when the run starts, together with another writer's write, replaces an earlier local value with the state's value. A PropertyChanged handler's write, inside an animated write, of a value the animation writes there (the frame's value, or the original value that a run the handler starts or cancels there restores) counts as the animation's own write, as a TwoWay binding's write-back does, so a later change of a OneWay binding's source can leave the platform view showing an earlier value; write a different value or write after the animation ends.
/// </remarks>
public partial class HeartbeatAnimation() : BaseAnimation(HeartbeatAnimationDefaults.Length)
{
	static readonly BindableProperty[] animatedProperties = [VisualElement.ScaleProperty];

	/// <summary>
	/// Gets or sets the factor of the view's original scale that the view grows to at the peak of each beat.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double MaximumScale { get; set; } = HeartbeatAnimationDefaults.MaximumScale;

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
		var setScale = target.GetKeyframeSetter(VisualElement.ScaleProperty);
		var originalScale = target.GetOriginalValue(VisualElement.ScaleProperty);
		var beatScale = originalScale * MaximumScale;

		return new Animation
		{
			{ 0.0, 0.2, CreateBeatKeyframe(originalScale, beatScale) },
			{ 0.2, 0.4, CreateBeatKeyframe(beatScale, originalScale) },
			{ 0.4, 0.6, CreateBeatKeyframe(originalScale, beatScale) },
			{ 0.6, 1.0, CreateBeatKeyframe(beatScale, originalScale) },
		};

		Animation CreateBeatKeyframe(double fromScale, double toScale) => new(setScale, fromScale, toScale, Easing.SinInOut);
	}
}
