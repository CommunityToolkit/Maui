using System.ComponentModel;

namespace CommunityToolkit.Maui.Animations;

// Writes one run's values of one property at the handler's specificity, so the run leaves a binding's or Style's value source as it found it.
sealed class AnimatedValueWriter
{
	readonly VisualElement view;
	readonly BindableProperty property;
	readonly AnimatedWriteState state;

	bool hasHandlerThrown;

	public AnimatedValueWriter(VisualElement view, BindableProperty property)
	{
		this.view = view;
		this.property = property;
		state = AnimatedPropertyTracker.GetOrCreate(view, property).WriteState;
	}

	public double ReadValue() => state.ReadValue();

	public void WriteFrame(double value)
	{
		RecordWriteByAnotherWriter();

		var valueBeforeWrite = view.GetValue(property);
		var isNestedInAnotherWriteOfTheChain = state.IsWriting;
		state.IsWriting = true;

		try
		{
			view.SetValueFromRenderer(property, value);
		}
		catch
		{
			hasHandlerThrown = true;
			throw;
		}
		finally
		{
			state.IsWriting = isNestedInAnotherWriteOfTheChain;

			// Not another writer's: a handler's own write inside this one, a handler that threw or wrote the previous value back, or a landed deferred write
			var storedValue = view.GetValue(property);

			if (!Equals(storedValue, value) && !state.IsSameStoredValue(storedValue, valueBeforeWrite) && !state.IsLandedDeferredWrite(storedValue))
			{
				state.WasWrittenByAnotherWriter = true;
			}

			state.RecordHandlerWrite(valueBeforeWrite, value);

			if (isNestedInAnotherWriteOfTheChain)
			{
				state.TrackQueuedNestedWrite(value);
			}
			else
			{
				state.StopTrackingQueuedNestedWrites();

				// A restore queued behind another writer's local value lands over it as a handler value, which a later binding write drops without a PropertyChanged.
				// A run that still restores the view clears that value itself. Not after a throw: MAUI leaves that property unable to change
				if (state.TryTakeWriteByAnotherWriterHiddenByARestore(out _) && !AnimatedPropertyTracker.GetOrCreate(view, property).WillARunRestoreTheView() && !hasHandlerThrown)
				{
					view.SetValue(property, view.GetValue(property));
				}
			}
		}
	}

	public void RestoreValue(double value)
	{
		// Before the write, so that a run a PropertyChanged handler of the write starts continues the chain
		state.EndChain();

		// MAUI leaves a property whose handler threw unable to change, and ClearValue would bypass that
		if (hasHandlerThrown)
		{
			return;
		}

		RecordWriteByAnotherWriter();

		var isHandlerWrite = !state.WasWrittenByAnotherWriter;
		var valueBeforeWrite = view.GetValue(property);
		var isNestedInAnotherWriteOfTheProperty = state.IsWriting;

		try
		{
			if (isHandlerWrite)
			{
				// A local value would outrank a OneWay binding and every Style setter for good
				view.SetValueFromRenderer(property, value);
				return;
			}

			// MAUI drops a handler value without a PropertyChanged when a lower-ranked write lands under another entry, so the platform view would keep the old value.
			// Clearing notifies it, and the local value is what the view had after another writer wrote
			view.ClearValue(property);
			view.SetValue(property, value);
		}
		finally
		{
			// A stale state would send a later restore down the ClearValue path of a property whose handler threw
			state.WasWrittenByAnotherWriter = false;

			if (isHandlerWrite)
			{
				state.RecordHandlerWrite(valueBeforeWrite, value);
			}
			else
			{
				state.RecordStoredValue();
			}

			if (isNestedInAnotherWriteOfTheProperty)
			{
				state.TrackQueuedNestedWrite(value);
			}
		}
	}

	void RecordWriteByAnotherWriter()
	{
		// A run that a PropertyChanged handler starts or ends inside a write of this chain sees that write in progress, which is not another writer's
		if (state.IsWriting)
		{
			return;
		}

		var currentValue = view.GetValue(property);

		if (!state.IsLastWrittenValue(currentValue) && !state.IsLandedDeferredWrite(currentValue))
		{
			state.WasWrittenByAnotherWriter = true;
		}
	}
}

// Shared by every run of a chain on one view property, so a write another writer made during an earlier run is still seen by the later ones
sealed class AnimatedWriteState
{
	// An equal write raises no PropertyChanged, but BindableObject still stores the new box, which tells another writer's equal write apart from none.
	// A .NET MAUI that boxed on every read would make every read look like another writer's, so it falls back to comparing values
	readonly bool canSeeAnEqualWrite;
	readonly VisualElement view;
	readonly BindableProperty property;
	readonly AnimatedWriteGuard guard;

	// BindableObject applies a write made while the property is being set, such as one from the property's own PropertyChanged, only after that set ends
	double? deferredWriteValue;

	public AnimatedWriteState(VisualElement view, BindableProperty property, AnimatedWriteGuard guard)
	{
		this.view = view;
		this.property = property;
		this.guard = guard;
		canSeeAnEqualWrite = ReferenceEquals(view.GetValue(property), view.GetValue(property));
		LastWrittenValue = view.GetValue(property);
	}

	public object? LastWrittenValue { get; private set; }

	public bool WasWrittenByAnotherWriter { get; set; }

	public bool IsWriting
	{
		get => guard.IsWriting;
		set => guard.IsWriting = value;
	}

	public bool HasChainEnded { get; private set; }

	public void EndChain() => HasChainEnded = true;

	public void ContinueChain() => HasChainEnded = false;

	public void TrackQueuedNestedWrite(double value) => guard.TrackQueuedNestedWrite(value);

	public void StopTrackingQueuedNestedWrites() => guard.StopTrackingQueuedNestedWrites();

	public bool TryTakeWriteByAnotherWriterHiddenByARestore(out double valueWrittenByAnotherWriter) => guard.TryTakeWriteByAnotherWriterHiddenByARestore(out valueWrittenByAnotherWriter);

	// A deferred write that lands after the next chain started is still the animations' own write
	public AnimatedWriteState CreateStateForNextChain() => new(view, property, guard)
	{
		deferredWriteValue = TryGetWaitingDeferredWriteValue(out var waitingValue) ? waitingValue : null
	};

	// Until a deferred write lands the view still shows the value before it, which an animation starting now must not take as its starting value
	public double ReadValue() => TryGetWaitingDeferredWriteValue(out var waitingValue) ? waitingValue : (double)view.GetValue(property);

	public bool TryGetWaitingDeferredWriteValue(out double waitingValue)
	{
		if (deferredWriteValue is double deferredValue && IsLastWrittenValue(view.GetValue(property)))
		{
			waitingValue = deferredValue;
			return true;
		}

		waitingValue = default;
		return false;
	}

	public bool IsSameStoredValue(object? storedValue, object? otherStoredValue) =>
		canSeeAnEqualWrite ? ReferenceEquals(storedValue, otherStoredValue) : Equals(storedValue, otherStoredValue);

	public bool IsLastWrittenValue(object? storedValue) => IsSameStoredValue(storedValue, LastWrittenValue);

	// Once the set it waited for ends, BindableObject stores the deferred write as a new box
	public bool IsLandedDeferredWrite(object? storedValue) => deferredWriteValue is double value && Equals(storedValue, value);

	// A handler's write outranks every other value source, so a box it did not replace means BindableObject deferred it.
	// Comparing values could not tell that from a handler that wrote the previous value back
	public void RecordHandlerWrite(object? valueBeforeWrite, double writtenValue)
	{
		var storedValue = view.GetValue(property);

		deferredWriteValue = canSeeAnEqualWrite && ReferenceEquals(storedValue, valueBeforeWrite) ? writtenValue : null;
		LastWrittenValue = storedValue;
	}

	// A write below a VisualState's or Trigger's value leaves the stored value unchanged too, so only a handler's write can tell that it was deferred
	public void RecordStoredValue()
	{
		deferredWriteValue = null;
		LastWrittenValue = view.GetValue(property);
	}
}

// Shared by every chain of one view property: a run that starts inside a write of an earlier chain is nested in that write, and BindableObject drains both chains' queued writes in one queue
sealed class AnimatedWriteGuard(VisualElement view, BindableProperty property)
{
	readonly Queue<double> queuedNestedWriteValues = new();

	object? storedValueOfTheLandedWriteByAnotherWriter;

	// Not the queue's count: another writer's write can land after the last queued write, and the re-apply must not bring back an older one over it
	bool isTrackingQueuedNestedWrites;

	public bool IsWriting { get; set; }

	public void TrackQueuedNestedWrite(double value)
	{
		if (!isTrackingQueuedNestedWrites)
		{
			isTrackingQueuedNestedWrites = true;
			view.PropertyChanged += OnViewPropertyChanged;
		}

		queuedNestedWriteValues.Enqueue(value);
	}

	public void StopTrackingQueuedNestedWrites()
	{
		if (!isTrackingQueuedNestedWrites)
		{
			return;
		}

		isTrackingQueuedNestedWrites = false;
		queuedNestedWriteValues.Clear();
		view.PropertyChanged -= OnViewPropertyChanged;
	}

	public bool TryTakeWriteByAnotherWriterHiddenByARestore(out double valueWrittenByAnotherWriter)
	{
		var storedValue = storedValueOfTheLandedWriteByAnotherWriter;
		storedValueOfTheLandedWriteByAnotherWriter = null;

		if (storedValue is double landedValue && !AnimatedPropertyTracker.GetOrCreate(view, property).WriteState.IsSameStoredValue(view.GetValue(property), storedValue))
		{
			valueWrittenByAnotherWriter = landedValue;
			return true;
		}

		valueWrittenByAnotherWriter = default;
		return false;
	}

	void OnViewPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName != property.PropertyName)
		{
			return;
		}

		var storedValue = view.GetValue(property);

		if (TryDequeueQueuedWritesUpTo((double)storedValue))
		{
			return;
		}

		// The last other writer's write in the drain is the one a restore that lands after it hides
		storedValueOfTheLandedWriteByAnotherWriter = storedValue;

		// The current chain restores the view: a run started inside the write may not have written yet, so it queued nothing
		AnimatedPropertyTracker.GetOrCreate(view, property).WriteState.WasWrittenByAnotherWriter = true;
	}

	// A queued write of the value the view already shows lands without a PropertyChanged
	bool TryDequeueQueuedWritesUpTo(double landedValue)
	{
		if (!queuedNestedWriteValues.Contains(landedValue))
		{
			return false;
		}

		var dequeuedValue = queuedNestedWriteValues.Dequeue();

		while (!Equals(dequeuedValue, landedValue))
		{
			dequeuedValue = queuedNestedWriteValues.Dequeue();
		}

		return true;
	}
}
