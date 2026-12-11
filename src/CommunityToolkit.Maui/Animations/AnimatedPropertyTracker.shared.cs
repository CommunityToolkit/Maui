using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace CommunityToolkit.Maui.Animations;

/// <summary>
/// Tracks the overlapping animations of one property of a view, so the animations return the view to the value it would show without them.
/// </summary>
/// <remarks>
/// An animation that starts while another animation of the same property still runs, for example when an <see cref="Behaviors.AnimationBehavior"/>
/// is triggered again, starts from a partially animated value. Returning the view to that value would leave it partially animated, so the
/// original value is the value the property had before the first of these animations started. An animation that a later animation of the
/// same property interrupts leaves returning the view to that later animation, and returns the view itself when no later animation of the property runs.
/// </remarks>
sealed class AnimatedPropertyTracker
{
	// A new animation of a view's property replaces the one running on it, whichever animation started them, so animations are tracked per view and property
	static readonly ConditionalWeakTable<VisualElement, ConcurrentDictionary<BindableProperty, AnimatedPropertyTracker>> viewTrackers = new();

	readonly HashSet<int> runningAnimationIds = [];

	int latestAnimationId;
	double originalValue;
	double? valueLeftByLastAnimation;
	bool hasChainEnded;

	// The animation handle that a ScaleAnimation or RotateAnimation shares with the app's ScaleToAsync or RotateToAsync does not tell their animations apart
	object? runningFadeScaleOrRotateAnimation;

	AnimatedPropertyTracker(VisualElement view, BindableProperty property) => Writer = new AnimatedValueWriter(view, property);

	public AnimatedValueWriter Writer { get; }

	public bool IsTheToolkitsFadeScaleOrRotateAnimationRunning => runningFadeScaleOrRotateAnimation is not null;

	public static AnimatedPropertyTracker GetOrCreate(VisualElement view, BindableProperty property) =>
		viewTrackers.GetValue(view, static _ => new()).GetOrAdd(property, (property, view) => new AnimatedPropertyTracker(view, property), view);

	public (int AnimationId, double OriginalValue) StartAnimationAndGetOriginalValue(double currentValue)
	{
		// The current value starts a new chain unless an interrupted run left it partially animated for the run that replaced it, or a run of the chain is still writing:
		// a Fade, Scale or Rotate run that CancelAnimations stopped ends its run a turn before its end write, but its Task, and so the chain, goes on until that write returned
		if (runningAnimationIds.Count is 0 && !Writer.IsWriting && (hasChainEnded || currentValue != valueLeftByLastAnimation))
		{
			originalValue = currentValue;
			Writer.StartRecording(currentValue);
		}

		hasChainEnded = false;
		runningAnimationIds.Add(++latestAnimationId);

		return (latestAnimationId, originalValue);
	}

	public bool IsLatest(int animationId) => animationId == latestAnimationId;

	// A run that started and ended inside this run's own start, such as one a PropertyChanged handler of Swing's anchor write started, replaced nothing
	public bool HasALaterRunReplacedIt(int animationId) => animationId != latestAnimationId && runningAnimationIds.Contains(latestAnimationId);

	// Returns false when BindableObject queued the write behind an external write that is still being set
	public bool TryReturnToUnderlyingValue()
	{
		// Before the write, so that a run a PropertyChanged handler of the write starts continues the chain
		hasChainEnded = true;

		try
		{
			return Writer.TryWriteUnderlyingValue();
		}
		finally
		{
			StopRecordingIfTheChainIsOver();
		}
	}

	public void EndAnimation(int animationId, double currentValue)
	{
		if (runningAnimationIds.Remove(animationId) && runningAnimationIds.Count is 0)
		{
			valueLeftByLastAnimation = currentValue;
			StopRecordingIfTheChainIsOver();
		}
	}

	public void RecordThatAFadeScaleOrRotateAnimationStarted(object fadeScaleOrRotateAnimation) => runningFadeScaleOrRotateAnimation = fadeScaleOrRotateAnimation;

	// A Fade, Scale or Rotate run that starts under the same handle aborts the one before it only after it recorded itself
	public void RecordThatAFadeScaleOrRotateAnimationEnded(object fadeScaleOrRotateAnimation)
	{
		if (ReferenceEquals(runningFadeScaleOrRotateAnimation, fadeScaleOrRotateAnimation))
		{
			runningFadeScaleOrRotateAnimation = null;
		}
	}

	// An app animation started, or an app write made, at the interrupted value leaves that value at rest, so the next animation must start from it, not from the original value before the interrupted one
	public void RecordHandOverToApp(int animationId)
	{
		if (animationId == latestAnimationId && runningAnimationIds.Count is 0)
		{
			valueLeftByLastAnimation = null;
			Writer.StopRecording();
		}
	}

	void StopRecordingIfTheChainIsOver()
	{
		if (hasChainEnded && runningAnimationIds.Count is 0)
		{
			Writer.StopRecording();
		}
	}
}