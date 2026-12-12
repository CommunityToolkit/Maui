using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Animation that will flip the supplied view vertically.
/// </summary>
/// <remarks>
/// The view rotates around its x-axis over <see cref="BaseAnimation{TAnimatable}.Length"/> (default: 600 milliseconds): half of it to turn to <see cref="RotateAnimation.Rotation"/>, and half to turn back to the original x-axis rotation, with <see cref="BaseAnimation{TAnimatable}.Easing"/> applied to each half.
/// Starting it again while it runs continues from where the view is, and the view still returns to the value it had before the first run.
/// When <see cref="Microsoft.Maui.Controls.ViewExtensions.CancelAnimations(VisualElement)"/> or another <see cref="Behaviors.AnimationBehavior"/> of the view stops it, the view returns to its original value on the next turn of the UI thread, and then the returned <see cref="Task"/> completes.
/// If the code that stopped it starts another animation of the property or sets the property before then, even to the value the animation had reached, the view does not return.
/// Cancelling the token returns the view to its original value and ends the returned <see cref="Task"/> as canceled.
/// If anything else sets or clears an animated property during this animation, or during a Toolkit animation it replaced, the property ends at that value, and a binding that set it keeps following its source.
/// Otherwise, a OneWay binding, a Style or an earlier value on the property applies again afterwards.
/// The animation shows over an active VisualState or Trigger setter of the property.
/// A <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler or <see cref="BaseAnimation{TAnimatable}.Easing"/> that throws during the run faults the returned <see cref="Task"/>.
/// Rare setups, such as a <see cref="System.ComponentModel.INotifyPropertyChanged.PropertyChanged">PropertyChanged</see> handler that sets the animated property whenever the animation changes it, can end differently: see <see href="https://learn.microsoft.com/dotnet/communitytoolkit/maui/animations/#rare-setups">Rare setups</see>.
/// </remarks>
public partial class FlipVerticalAnimation() : RotateAnimation(FlipVerticalAnimationDefaults.Length)
{
	/// <inheritdoc />
	protected override double DefaultRotation => FlipVerticalAnimationDefaults.Rotation;

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The returned <see cref="Task"/> ends canceled when <paramref name="token"/> is cancelled; when that happens while the animation runs, the view returns to its original x-axis rotation first.</exception>
	public override Task Animate(VisualElement view, CancellationToken token = default)
	{
		ArgumentNullException.ThrowIfNull(view);

		return AnimateOnDispatcherAsync(view, () => FlipAsync(view, token));
	}

	// Animate validates its arguments before it calls this method: in an async method, a null argument would only fault the returned Task instead of throwing at the call that passed it
	async Task FlipAsync(VisualElement view, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();

		// Read before the stop below, which can run the app's code after an aborted await, so the whole run plays with the settings it started with
		var targetRotation = Rotation;
		var easing = Easing;
		var halfLength = Length / 2;

		var projectionTracker = FlipProjection.StartTracking(view);
		try
		{
			StopAnimationsOf(view, VisualElement.RotationXProperty, nameof(Microsoft.Maui.Controls.ViewExtensions.RotateXToAsync));

			var tracker = AnimatedPropertyTracker.GetOrCreate(view, VisualElement.RotationXProperty);
			var (flipId, originalRotationX) = tracker.StartAnimationAndGetOriginalValue(view.RotationX);

			Task<bool> TryFlipToRotationAsync(double rotationX) =>
				TryAnimateAndRestoreIfStoppedAsync(view, VisualElement.RotationXProperty, tracker, nameof(Microsoft.Maui.Controls.ViewExtensions.RotateXToAsync), flipId, rotationX, halfLength, easing, token);

			try
			{
				if (await TryFlipToRotationAsync(targetRotation) && tracker.IsLatest(flipId) && await TryFlipToRotationAsync(originalRotationX) && tracker.IsLatest(flipId))
				{
					await ReturnToUnderlyingValueAtTheNaturalEndAsync(tracker, flipId, token);
				}
			}
			finally
			{
				tracker.EndAnimation(flipId, view.RotationX);
			}
		}
		finally
		{
			projectionTracker.StopTrackingAndRemoveIfStale(view);
		}
	}
}