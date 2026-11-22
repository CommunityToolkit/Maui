using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Tracks the value a property of a view had before the animations of that property started, so the animations return the view to it.
/// </summary>
/// <remarks>
/// An animation that starts while another animation of the same property still runs, for example when an <see cref="Behaviors.AnimationBehavior"/>
/// is triggered again, starts from a partially animated value. Returning the view to that value would leave it partially animated, so the
/// original value is the value the property had before the first of these animations started. An interrupted animation leaves returning the view
/// to the animation that took over, and returns the view itself when nothing took over.
/// </remarks>
// Callers already run on the view's dispatcher; the lock is defensive only.
sealed class AnimatedPropertyTracker(VisualElement view, BindableProperty property)
{
	// A new animation of a view's property replaces the one running on it, whichever animation started them, so animations are tracked per view and property
	static readonly ConditionalWeakTable<VisualElement, ConcurrentDictionary<BindableProperty, AnimatedPropertyTracker>> viewTrackers = new();

	readonly Lock trackerLock = new();

	readonly HashSet<int> runningAnimationIds = [];

	int latestAnimationId;
	double originalValue;
	double? valueLeftByLastAnimation;

	public AnimatedWriteState WriteState { get; private set; } = new(view, property, new AnimatedWriteGuard(view, property));

	public static AnimatedPropertyTracker GetOrCreate(VisualElement view, BindableProperty property) =>
		viewTrackers.GetValue(view, static _ => new()).GetOrAdd(property, (property, view) => new AnimatedPropertyTracker(view, property), view);

	public (int AnimationId, double OriginalValue) StartAnimationAndGetOriginalValue(double currentValue)
	{
		lock (trackerLock)
		{
			// A run that ended inside a write of the property, such as one replaced from its PropertyChanged, has its restore deferred, so the view still shows the run's last frame
			var valueAtRest = WriteState.TryGetWaitingDeferredWriteValue(out var waitingValue) ? waitingValue : currentValue;

			// The current value is the original value only while the view is at rest: no animation of the property is running, and the value is not the
			// partially animated one an interrupted animation left (the value the last animation left is the original one when that animation completed)
			var hasValueChangedAtRest = runningAnimationIds.Count is 0 && valueAtRest != valueLeftByLastAnimation;

			if (hasValueChangedAtRest)
			{
				originalValue = valueAtRest;
			}

			// A write at rest after a run returned the view, such as a binding that refreshes an equal value, is where the next run starts, not another writer's write during the chain
			if (hasValueChangedAtRest || (runningAnimationIds.Count is 0 && WriteState.HasChainEnded))
			{
				WriteState = WriteState.CreateStateForNextChain();
			}
			else
			{
				WriteState.ContinueChain();
			}

			runningAnimationIds.Add(++latestAnimationId);

			return (latestAnimationId, originalValue);
		}
	}

	// A cancelled To animation ends its run only after its restore, and a seeker's translation restore does not end the chain
	public bool WillARunRestoreTheView()
	{
		lock (trackerLock)
		{
			return runningAnimationIds.Count > 0 && !WriteState.HasChainEnded;
		}
	}

	public bool IsLatest(int animationId)
	{
		lock (trackerLock)
		{
			return animationId == latestAnimationId;
		}
	}

	// An interrupted run ends before it returns the view, so the value it left is the original value, not the one it was interrupted at
	public void RecordReturnToOriginalValue(int animationId, double restoredValue)
	{
		lock (trackerLock)
		{
			if (animationId == latestAnimationId && runningAnimationIds.Count is 0)
			{
				valueLeftByLastAnimation = restoredValue;
			}
		}
	}

	// An app animation or write that took over at the interrupted value leaves that value at rest, so the next animation must start from it, not from the original value before the interrupted one
	public void RecordHandOverToApp(int animationId)
	{
		lock (trackerLock)
		{
			if (animationId == latestAnimationId && runningAnimationIds.Count is 0)
			{
				valueLeftByLastAnimation = null;
			}
		}
	}

	public void EndAnimation(int animationId, double currentValue)
	{
		lock (trackerLock)
		{
			if (runningAnimationIds.Remove(animationId) && runningAnimationIds.Count is 0)
			{
				valueLeftByLastAnimation = currentValue;
			}
		}
	}
}
