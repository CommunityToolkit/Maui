namespace CommunityToolkit.Maui.Animations;

// Writes one run's values of one property at the handler's specificity, so the run leaves a binding's or Style's value source as it found it.
sealed class AnimatedValueWriter(VisualElement view, BindableProperty property)
{
	// An equal write raises no PropertyChanged, but BindableObject still stores the new box, which tells another writer's equal write apart from none.
	// A .NET MAUI that boxed on every read would make every read look like another writer's, so it falls back to comparing values
	readonly bool canSeeAnEqualWrite = ReferenceEquals(view.GetValue(property), view.GetValue(property));

	object? lastWrittenValue = view.GetValue(property);
	bool wasWrittenByAnotherWriter;
	bool isWriting;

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
		finally
		{
			isWriting = false;

			// A handler's own write inside this one stores another value, which makes it another writer's write.
			// MAUI queues the writes of a property whose handler threw and leaves it unchanged, and a TwoWay binding's write-back of an equal value stays this run's own
			var storedValue = view.GetValue(property);

			if (!Equals(storedValue, value) && !Equals(storedValue, valueBeforeWrite))
			{
				wasWrittenByAnotherWriter = true;
			}

			lastWrittenValue = storedValue;
		}
	}

	public void RestoreValue(double value)
	{
		RecordWriteByAnotherWriter();

		if (!wasWrittenByAnotherWriter)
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

	void RecordWriteByAnotherWriter()
	{
		// A handler that ends the run inside this writer's own write sees the write in progress, which is not another writer's
		if (isWriting)
		{
			return;
		}

		var currentValue = view.GetValue(property);

		if (canSeeAnEqualWrite ? !ReferenceEquals(currentValue, lastWrittenValue) : !Equals(currentValue, lastWrittenValue))
		{
			wasWrittenByAnotherWriter = true;
		}
	}
}
