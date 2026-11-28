using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that will scale the supplied view to the specified <see cref="Scale"/> and then back down to its original scale.
/// </summary>
/// <remarks>
/// The animation plays over <see cref="BaseAnimation{TAnimatable}.Length"/>: half of it to reach <see cref="Scale"/>, and half to return to the original scale.
/// The original scale is the scale the view had before it started scaling. An animation that starts while another animation
/// still scales the same view takes over from the partially scaled view and returns it to the scale it had before the first of these animations.
/// Starting it also stops a running attention seeker that animates the scale, such as <see cref="HeartbeatAnimation"/> or <see cref="TadaAnimation"/>, which returns the view to its original values first; started from a PropertyChanged handler inside that seeker's write, it takes the scale over from the value of that frame instead, because returning it first would undo this animation's start.
/// When the animation is stopped and nothing takes over, for example by <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> or by another
/// <see cref="Behaviors.AnimationBehavior"/> of the same view, the view returns to its original scale right after the code that stopped it returns, on the next turn of the UI thread, and then the returned <see cref="Task"/> completes. Code in that same turn still reads the scale the animation reached, and can take over by setting it or by starting its own .NET MAUI animation.
/// Setting the scale yourself as you stop it also takes over, so the view keeps the value you set, even when it is exactly the scale the animation had reached.
/// Cancelling the token while the animation runs returns the view to its original scale and ends the returned <see cref="Task"/> as canceled.
/// With the system's animations off (for example iOS Reduce Motion or Android's "Remove animations"), also when they are switched off while the animation runs, the view ends at its original scale.
/// After a run in which nothing else set the animated property, counting the runs it took over from, a OneWay binding, a Style or a value you set earlier on an animated property applies again, because the animation writes the way a platform handler does: its value shows while it runs, and the next write of any other kind replaces it. A VisualState or Trigger setter does not hide the animation while it runs.
/// Limits: a DynamicResource on an animated property is replaced by the animation's writes. When anything else sets an animated property during the run or during a run it took over from, that property ends at the value the other writer left, and that writer stays in charge: a binding keeps following its source, a value you set stays, and a Style or VisualState setter applies. Clearing the value, or setting the value the view shows at that moment, counts too, and so does a TwoWay binding's source that raises PropertyChanged again without a change, for every property, or later than the change (off the UI thread, or posted to it, as Dispatcher.Dispatch does): .NET MAUI then writes the value the view shows again, as the source converted it, and the source keeps it, also when the animation is cancelled. A TwoWay binding's source ends at that value, except a source that raises no PropertyChanged when the value is cleared or a VisualState is left after the animation's last change: it keeps the value it had before, as it does without the animation, because .NET MAUI never writes a clear to a binding's source and gives no way to see such a binding. The source of a OneWayToSource binding also keeps the value it had before in that case. Under an active VisualState or Trigger setter of an animated property, a PropertyChanged handler that answers frames with a value it sets goes under that setter without a PropertyChanged, as any value you set there does: the animation ends at the setter's value and shows it on the platform view, but the last PropertyChanged, and a TwoWay binding's source, keep the last frame the handler answered until the next change. A TwoWay binding whose source converts every value and raises PropertyChanged in its setter, such as an int view model or a converter that rounds, or a handler that snaps every frame, answers each change: once it answers two changes in a row with another value, the animation ends by writing the value from before those answers, and whatever that writer answers is the end, while a value you set or a VisualState entered inside a frame's PropertyChanged stays in charge. When nothing else answers that write (a TwoWay binding's write-back of it does not count), the animation ends at that handler's last answer; so does a handler that also writes the values it leaves unchanged, until it leaves a frame unchanged between two of its answers, because .NET MAUI shows its equal answer exactly like that write-back. Set the value after the animation ends if it must end at the original value. A binding that answers with another value only now and then, such as a view model that clamps and ignores unchanged values, or whose ConvertBack does not give back the original value, keeps its answer above the value under it, so a later Style or other lower write shows that value without a PropertyChanged, as after .NET MAUI's own animations. A run that ends before a source that converts every value answered two changes in a row, counting the runs it took over from: it ends at that answer and keeps it above the value under it the same way when its token cancels it, when CancelAnimations stops it (a Fade, Scale, Rotate or flip), or when another run takes it over or replaces it (an attention seeker). So does a TwoWay binding's source that raises PropertyChanged for only some changes, such as above a threshold, with a write-back that the next change does not repeat after you set the value: raise PropertyChanged for every change while an animation runs. A Fade, Scale, Rotate or flip that another run of its property takes over goes on and ends at the converting source's answer to the original value. A PropertyChanged handler's write, inside an animated write, of exactly the value the animation writes there, or of a value one rounding step from it, counts as the animation's own write when it answers the animation's own first change of the value (a run that takes over continues it), or when the next changed value is written back too, as a TwoWay binding writes every value back, because .NET MAUI gives no way to tell it from a binding's write-back; otherwise it counts as another writer's value, and the animation ends at it. An answer to a later change after anything else set the value counts as the animation's own only when the next changed value is written back too, even under a TwoWay binding that wrote the earlier values back. When it counts as the animation's own, the handler's value stays under the animation's end value as a local value: a later lower write, such as a OneWay source change or a Style, then shows it without a PropertyChanged while the platform view keeps the value before, and a OneWay binding or Style setter on the property does not apply again. Write a different value, or write after the animation ends. Set a binding on an animated property, or apply a Style, VisualState or Trigger (DataTrigger, MultiTrigger) whose setter is a binding, before the animation starts or after its Task ended: during a run .NET MAUI keeps the value the view shows at that moment under such a binding, where a later Style or ClearValue shows it again. A TwoWay binding whose source converts every value and raises PropertyChanged only for a change, set or given its BindingContext inside a frame's PropertyChanged, counts as that source answering the frame, so the animation can write its original value into that source. A OneWay binding that replaces a converting TwoWay binding inside the PropertyChanged of a frame it wrote back exactly is not applied: the animation ends at its original value.
/// An exception thrown by a <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged"/> handler while the animation moves the view stops the animation and faults the returned <see cref="Task"/> with that exception; .NET MAUI leaves the property whose handler threw unable to change, so the view keeps the value of that frame. In .NET MAUI's own animations, such as <see cref="Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync(VisualElement,double,uint,Easing,CancellationToken)"/>, it reaches the platform's animation ticker and the app's unhandled-exception handler (by default, the app crashes). This includes a handler that throws right after it cancelled the run, started a run that takes it over, or started the app's own .NET MAUI animation of the property. The platform view shows the value of that frame too. An exception thrown by <see cref="BaseAnimation{TAnimatable}.Easing"/> also stops the animation and faults the returned <see cref="Task"/> with that exception, and the view returns to its original values; in .NET MAUI's own animations it reaches the platform's animation ticker too. An OperationCanceledException that a handler or the Easing throws ends the Task as canceled instead, as in any async method, and awaiting it throws that exception; the view ends as for any other exception.
/// </remarks>
public partial class ScaleAnimation() : BaseAnimation(ScaleAnimationDefaults.Length)
{
	/// <summary>
	/// Gets or sets the scale to animate to before returning to the element's original scale.
	/// </summary>
	/// <remarks>
	/// Must be a finite number; assigning NaN or an infinity is ignored.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.OneWay, ValidateValueMethodName = nameof(IsFinite))]
	public partial double Scale { get; set; } = ScaleAnimationDefaults.Scale;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original scale first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return AnimateOnDispatcherAsync(view, () => ScaleAsync(view, token));
	}

	// Animate validates its arguments before it calls this method: in an async method, a null argument would only fault the returned Task instead of throwing at the call that passed it
	async Task ScaleAsync(VisualElement view, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		StopAnimationsOf(view, VisualElement.ScaleProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync));

		var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.ScaleProperty);
		var (scaleId, originalScale) = tracker.StartAnimationAndGetOriginalValue(view.Scale);

		var halfLength = Length / 2;

		try
		{
			if (await TryScaleToValueAsync(Scale) && tracker.IsLatest(scaleId) && await TryScaleToValueAsync(originalScale) && tracker.IsLatest(scaleId))
			{
				await ReturnToUnderlyingValueAtTheNaturalEndAsync(tracker, scaleId, token);
			}
		}
		finally
		{
			tracker.EndAnimation(scaleId, view.Scale);
		}

		Task<bool> TryScaleToValueAsync(double scale) =>
			TryAnimateAndRestoreIfStoppedAsync(view, VisualElement.ScaleProperty, tracker, nameof(Microsoft.Maui.Controls.ViewExtensions.ScaleToAsync), scaleId, scale, halfLength, Easing, token);
	}
}