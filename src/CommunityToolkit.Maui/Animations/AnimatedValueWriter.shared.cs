namespace CommunityToolkit.Maui.Animations;

// Writes one run's values of one property at the handler's specificity, so the run leaves a binding's or Style's value source as it found it.
sealed class AnimatedValueWriter
{
	// An equal write raises no PropertyChanged, but BindableObject still stores the new box, which tells another writer's equal write apart from none.
	// A .NET MAUI that boxed on every read would make every read look like another writer's, so it falls back to comparing values
	readonly bool canSeeAnEqualWrite;
	readonly VisualElement view;
	readonly BindableProperty property;
	readonly AnimatedWriteState state;

	bool isWriting;
	bool hasHandlerThrown;

	public AnimatedValueWriter(VisualElement view, BindableProperty property)
	{
		this.view = view;
		this.property = property;
		canSeeAnEqualWrite = ReferenceEquals(view.GetValue(property), view.GetValue(property));
		state = AnimatedPropertyTracker.GetOrCreate(view, property).WriteState;
	}

	public double ReadValue() => (double)view.GetValue(property);

	public void WriteFrame(double value)
	{
		RecordWriteByAnotherWriter();

		var valueBeforeWrite = view.GetValue(property);
		isWriting = true;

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
			isWriting = false;

			// A handler's own write inside this one stores another value, which makes it another writer's write.
			// The queued writes of a property whose handler threw leave the same box, and a TwoWay binding's write-back of an equal value stays this run's own.
			// A handler that rejects the write by writing back the previous value stores a new box with an equal value
			var storedValue = view.GetValue(property);

			if (!Equals(storedValue, value) && !(canSeeAnEqualWrite ? ReferenceEquals(storedValue, valueBeforeWrite) : Equals(storedValue, valueBeforeWrite)))
			{
				state.WasWrittenByAnotherWriter = true;
			}

			state.LastWrittenValue = storedValue;
		}
	}

	public void RestoreValue(double value)
	{
		// MAUI leaves a property whose handler threw unable to change, and ClearValue would bypass that
		if (hasHandlerThrown)
		{
			return;
		}

		RecordWriteByAnotherWriter();

		try
		{
			if (!state.WasWrittenByAnotherWriter)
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
			state.LastWrittenValue = view.GetValue(property);
		}
	}

	void RecordWriteByAnotherWriter()
	{
		// A handler that ends the run inside this writer's own write sees the write in progress, which is not another writer's
		if (isWriting)
		{
			return;
		}

		var currentValue = view.GetValue(property);

		if (canSeeAnEqualWrite ? !ReferenceEquals(currentValue, state.LastWrittenValue) : !Equals(currentValue, state.LastWrittenValue))
		{
			state.WasWrittenByAnotherWriter = true;
		}
	}
}

// Shared by every run of a chain on one view property, so a write another writer made during an earlier run is still seen by the later ones
sealed class AnimatedWriteState(object? lastWrittenValue)
{
	public object? LastWrittenValue { get; set; } = lastWrittenValue;

	public bool WasWrittenByAnotherWriter { get; set; }
}
