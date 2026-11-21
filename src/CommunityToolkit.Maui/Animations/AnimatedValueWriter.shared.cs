namespace CommunityToolkit.Maui.Animations;

// Writes one run's values of one property at the handler's specificity, so the run leaves a binding's or Style's value source as it found it.
sealed class AnimatedValueWriter(VisualElement view, BindableProperty property)
{
	// An equal write raises no PropertyChanged, but BindableObject still stores the new box, which tells another writer's equal write apart from none.
	// A .NET MAUI that boxed on every read would make every read look like another writer's, so it falls back to comparing values
	readonly bool canSeeAnEqualWrite = ReferenceEquals(view.GetValue(property), view.GetValue(property));

	object? lastWrittenValue;
	bool wasWrittenByAnotherWriter;

	public double ReadValue() => (double)view.GetValue(property);

	public void WriteFrame(double value)
	{
		RecordWriteByAnotherWriter();

		try
		{
			view.SetValueFromRenderer(property, value);
		}
		finally
		{
			// Read back even when a PropertyChanged handler throws or answers this write, so neither looks like another writer's write next time.
			// It also counts a TwoWay binding's write-back as this run's own write
			lastWrittenValue = view.GetValue(property);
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
		if (lastWrittenValue is null)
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
