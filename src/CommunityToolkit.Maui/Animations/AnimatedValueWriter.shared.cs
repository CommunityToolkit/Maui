using System.ComponentModel;

namespace CommunityToolkit.Maui.Animations;

// Writes the runs of one view property at the handler's specificity and records, without deciding anything, the value the view would show without them.
// Every write of another kind removes the handler's entry first, so whatever another writer leaves on view is that value, and the chain's last run ends there.
sealed class AnimatedValueWriter
{
	readonly VisualElement view;
	readonly BindableProperty property;

	// BindableObject applies a write made while the property is being set, such as one from its own PropertyChanged, only after that set returns,
	// in one queue with the other writers' writes made there
	readonly List<double> valuesWrittenInTheCurrentWrite = [];

	// An equal write raises no PropertyChanged, but BindableObject still stores the new box, which tells another writer's equal write apart from none.
	// A .NET MAUI that boxed on every read would make every read look like another writer's, so it falls back to comparing values
	readonly bool canSeeAnEqualWrite;

	int writeDepth;
	object? lastSeenValue;
	double lastNotifiedValue;
	double? valueQueuedBehindAnotherWrite;
	bool isRecording;

	public AnimatedValueWriter(VisualElement view, BindableProperty property)
	{
		this.view = view;
		this.property = property;
		canSeeAnEqualWrite = ReferenceEquals(view.GetValue(property), view.GetValue(property));
		lastSeenValue = view.GetValue(property);
		lastNotifiedValue = ReadValue();
		UnderlyingValue = lastNotifiedValue;
	}

	public double UnderlyingValue { get; private set; }

	// .NET MAUI leaves a property whose PropertyChanged handler threw being set for good, so every later write waits behind that one and never lands
	public bool HasAHandlerThrown { get; private set; }

	public double ReadValue() => (double)view.GetValue(property);

	public void StartRecording(double originalValue)
	{
		UnderlyingValue = originalValue;
		lastSeenValue = view.GetValue(property);
		lastNotifiedValue = ReadValue();

		if (!isRecording)
		{
			isRecording = true;
			view.PropertyChanged += RecordPropertyChanged;
		}
	}

	public void StopRecording()
	{
		if (isRecording)
		{
			isRecording = false;
			view.PropertyChanged -= RecordPropertyChanged;
		}
	}

	public void WriteFrame(double value)
	{
		if (!HasAHandlerThrown)
		{
			Write(value);
		}
	}

	// Returns false when BindableObject queued the write behind another writer's write that is still being set
	public bool WriteUnderlyingValue()
	{
		RecordWriteWithoutPropertyChanged();

		if (HasAHandlerThrown)
		{
			return true;
		}

		// A lower-ranked write that BindableObject stored silently under another entry already moved the view, but neither the platform view nor the app saw it
		if (ReadValue() == UnderlyingValue && lastNotifiedValue != UnderlyingValue)
		{
			Write(lastNotifiedValue);
		}

		return Write(UnderlyingValue);
	}

	// Called before a value is computed from UnderlyingValue, since an equal write between two writes raises no PropertyChanged
	public void RecordWriteWithoutPropertyChanged()
	{
		if (writeDepth > 0)
		{
			return;
		}

		var storedValue = view.GetValue(property);

		if (IsSameStoredValue(storedValue, lastSeenValue))
		{
			return;
		}

		lastSeenValue = storedValue;
		RecordStoredValue((double)storedValue);
	}

	bool Write(double value)
	{
		using var scope = AnimatedWriteScope.Enter();

		RecordWriteWithoutPropertyChanged();
		var valueBeforeWrite = view.GetValue(property);
		var isOutermostWrite = writeDepth is 0;
		writeDepth++;
		valuesWrittenInTheCurrentWrite.Add(value);

		try
		{
			view.SetValueFromRenderer(property, value);
		}
		catch
		{
			HasAHandlerThrown = true;

			// .NET MAUI hands a changed value to the platform view only after every PropertyChanged handler returned
			view.Handler?.UpdateValue(property.PropertyName);
			throw;
		}
		finally
		{
			writeDepth--;

			if (isOutermostWrite)
			{
				valuesWrittenInTheCurrentWrite.Clear();
			}
		}

		if (!isOutermostWrite)
		{
			return false;
		}

		var storedValue = view.GetValue(property);
		var wasQueued = IsSameStoredValue(storedValue, valueBeforeWrite);

		if (wasQueued)
		{
			valueQueuedBehindAnotherWrite = value;
		}

		lastSeenValue = storedValue;

		return !wasQueued;
	}

	void RecordPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName != property.PropertyName)
		{
			return;
		}

		var storedValue = view.GetValue(property);
		lastSeenValue = storedValue;
		lastNotifiedValue = (double)storedValue;

		if (writeDepth is 0 || !valuesWrittenInTheCurrentWrite.Contains(lastNotifiedValue))
		{
			RecordStoredValue(lastNotifiedValue);
		}
	}

	// A write equal to one the runs made inside the same write can be a TwoWay binding's write-back, which counts as the runs' own
	void RecordStoredValue(double storedValue)
	{
		if (valueQueuedBehindAnotherWrite == storedValue)
		{
			valueQueuedBehindAnotherWrite = null;
			return;
		}

		UnderlyingValue = storedValue;
	}

	bool IsSameStoredValue(object? storedValue, object? otherStoredValue) =>
		canSeeAnEqualWrite ? ReferenceEquals(storedValue, otherStoredValue) : Equals(storedValue, otherStoredValue);
}
