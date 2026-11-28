using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that sways the supplied view left and right with a matching tilt, each sway smaller than the one before.
/// </summary>
/// <remarks>
/// An attention seeker: the sways and tilts are relative to the translation and rotation the view had before the animation started, and the animation plays over <see cref="BaseAnimation{TAnimatable}.Length"/>.
/// The view returns to its original values when the animation completes and when it is cancelled; in the second case the returned <see cref="Task"/> ends as canceled.
/// A PropertyChanged handler that throws while the animation moves the view ends the run, ends the other animated property as a completed run does and faults the returned <see cref="Task"/>; .NET MAUI leaves the property whose handler threw unable to change, so the view keeps that property at the value of that frame. This includes a handler that throws right after it cancelled the run, started a run that takes it over, or started the app's own .NET MAUI animation of the property. The platform view shows the value of that frame too. An exception thrown by <see cref="BaseAnimation{TAnimatable}.Easing"/> also ends the run and faults the returned <see cref="Task"/> with that exception, and the view returns to its original values; in .NET MAUI's own animations it reaches the platform's animation ticker. An OperationCanceledException that a handler or the Easing throws ends the Task as canceled instead, as in any async method, and awaiting it throws that exception; the view ends as for any other exception.
/// A view runs one attention seeker at a time, so an animation that starts while another one still animates the view ends the running one first.
/// Starting it also stops a running .NET MAUI RotateToAsync, including a running <see cref="RotateAnimation"/> (but not <see cref="FlipHorizontalAnimation"/> or <see cref="FlipVerticalAnimation"/>, which rotate about the y- and x-axis). This includes a <see cref="RotateAnimation"/> that your code starts while this animation starts, for example from a PropertyChanged handler or a Trigger's EnterActions that reacts to the end of the animation it replaces. When your code starts it while a <see cref="RotateAnimation"/> runs, or right after one stopped, it takes that animation over: it is relative to, and returns to, the rotation the view had before that animation started, so its first frame moves the view from where that animation left it. While your own .NET MAUI animation runs, it stays relative to the rotation the view had before this animation started. A running .NET MAUI TranslateToAsync keeps running when it starts, because that animation drives both axes in one handle. It still reaches its target, with this animation's horizontal offset on top of it. A TranslateToAsync that starts while this animation runs gets the offset on top of it too.
/// A .NET MAUI RotateToAsync that starts while this animation runs takes over: this animation ends in its next frame, the returned <see cref="Task"/> completes, the sways stop, and the view keeps the rotation the RotateToAsync reaches.
/// <see cref="BaseAnimation{TAnimatable}.Easing"/> warps the progress of the whole run, so use one within 0..1 that only increases (for example <see cref="Easing.Linear"/> or <see cref="Easing.SinInOut"/>).
/// An easing that overshoots, such as <see cref="Easing.SpringOut"/>, plays every keyframe early and then holds the view still until <see cref="BaseAnimation{TAnimatable}.Length"/> ends; <see cref="Easing.SpringIn"/> holds the view still until late in the run; <see cref="Easing.BounceOut"/> runs through the keyframes in about the first third of the run and then moves the view back and forth within the last keyframe.
/// After a run in which nothing else set the animated property, counting the runs it took over from, a OneWay binding, a Style or a value you set earlier on an animated property applies again, because the animation writes the way a platform handler does: its value shows while it runs, and the next write of any other kind replaces it. A VisualState or Trigger setter does not hide the animation while it runs.
/// Limits: a DynamicResource on an animated property is replaced by the animation's writes. When anything else sets an animated property during the run or during a run it took over from, that property ends at the value the other writer left, and that writer stays in charge: a binding keeps following its source, a value you set stays, and a Style or VisualState setter applies. Clearing the value, or setting the value the view shows at that moment, counts too, and so does a TwoWay binding's source that raises PropertyChanged again without a change, for every property, or later than the change (off the UI thread, or posted to it, as Dispatcher.Dispatch does): .NET MAUI then writes the value the view shows again, as the source converted it, and the source keeps it, also when the animation is cancelled. A TwoWay binding's source ends at that value, except a source that raises no PropertyChanged when the value is cleared or a VisualState is left after the animation's last change: it keeps the value it had before, as it does without the animation, because .NET MAUI never writes a clear to a binding's source and gives no way to see such a binding. The source of a OneWayToSource binding also keeps the value it had before in that case. A source that rounds the horizontal translation to steps coarser than a unit and raises PropertyChanged later than the change makes the sways ride on each frame it writes back a unit or more off; a source that stores whole units or finer, by rounding, truncating, flooring or ceiling, does not, also when a handler snaps or answers the frames. Under an active VisualState or Trigger setter of an animated property, a PropertyChanged handler that answers frames with a value it sets goes under that setter without a PropertyChanged, as any value you set there does: the animation ends at the setter's value and shows it on the platform view, but the last PropertyChanged, and a TwoWay binding's source, keep the last frame the handler answered until the next change. A TwoWay binding whose source converts every value and raises PropertyChanged in its setter, such as an int view model or a converter that rounds, or a handler that snaps every frame, answers each change: once it answers two changes in a row with another value, the animation ends by writing the value from before those answers, and whatever that writer answers is the end, while a value you set or a VisualState entered inside a frame's PropertyChanged stays in charge. When nothing else answers that write (a TwoWay binding's write-back of it does not count), the animation ends at that handler's last answer; so does a handler that also writes the values it leaves unchanged, until it leaves a frame unchanged between two of its answers, because .NET MAUI shows its equal answer exactly like that write-back. Set the value after the animation ends if it must end at the original value. A binding that answers with another value only now and then, such as a view model that clamps and ignores unchanged values, or whose ConvertBack does not give back the original value, keeps its answer above the value under it, so a later Style or other lower write shows that value without a PropertyChanged, as after .NET MAUI's own animations. A run that ends before a source that converts every value answered two changes in a row, counting the runs it took over from: it ends at that answer and keeps it above the value under it the same way when its token cancels it, when CancelAnimations stops it (a Fade, Scale, Rotate or flip), or when another run takes it over or replaces it (an attention seeker). So does a TwoWay binding's source that raises PropertyChanged for only some changes, such as above a threshold, with a write-back that the next change does not repeat after you set the value: raise PropertyChanged for every change while an animation runs. A Fade, Scale, Rotate or flip that another run of its property takes over goes on and ends at the converting source's answer to the original value. A PropertyChanged handler's write, inside an animated write, of exactly the value the animation writes there, or of a value one rounding step from it, counts as the animation's own write: for the horizontal translation, whose frame already holds the wobble, until anything else sets it during the run, and after that as for the rotation; for the rotation when it answers the animation's own first change of the value (a run that takes over continues it), or when the next changed value is written back too, as a TwoWay binding writes every value back, because .NET MAUI gives no way to tell it from a binding's write-back; otherwise it counts as another writer's value, and the animation ends at it. An answer to a later change after anything else set the value counts as the animation's own only when the next changed value is written back too, even under a TwoWay binding that wrote the earlier values back. When it counts as the animation's own, the handler's value stays under the animation's end value as a local value: a later lower write, such as a OneWay source change or a Style, then shows it without a PropertyChanged while the platform view keeps the value before, and a OneWay binding or Style setter on the property does not apply again. A write of another horizontal translation inside an animated write of either property, such as a handler that snaps the view to whole pixels when it sways or tilts, leaves the wobble where it was and only sets where the view ends. Set a binding on an animated property, or apply a Style, VisualState or Trigger (DataTrigger, MultiTrigger) whose setter is a binding, before the animation starts or after its Task ended: during a run .NET MAUI keeps the value the view shows at that moment under such a binding, where a later Style or ClearValue shows it again. A TwoWay binding whose source converts every value and raises PropertyChanged only for a change, set or given its BindingContext inside a frame's PropertyChanged, counts as that source answering the frame, so the animation can write its original value into that source. A OneWay binding that replaces a converting TwoWay binding inside the PropertyChanged of a frame it wrote back exactly is not applied: the animation ends at its original value.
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