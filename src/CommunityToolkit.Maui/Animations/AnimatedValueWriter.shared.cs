using System.ComponentModel;

namespace CommunityToolkit.Maui.Animations;

// Writes the runs of one view property at the handler's specificity and records, without deciding anything, the value the view would show without them.
// Every write of another kind removes the handler's entry first, so whatever another writer leaves on view is that value, and the chain's last run ends there.
sealed class AnimatedValueWriter
{
	// A TwoWay source that stores another unit, such as radians or pixels, writes the run's value back one rounding step off
	const double relativeRoundOff = 1e-12;

	readonly VisualElement view;
	readonly BindableProperty property;

	// BindableObject applies a write made while the property is being set, such as one from its own PropertyChanged, only after that set returns,
	// in one queue with the other writers' writes made there
	readonly List<double> valuesWrittenInTheCurrentWrite = [];

	// An equal write raises no PropertyChanged, but BindableObject still stores the new box, which tells another writer's equal write apart from none.
	// A .NET MAUI that boxed on every read would make every read look like another writer's, so it falls back to comparing values
	readonly bool canSeeAnEqualWrite;

	// A run that starts inside another writer's PropertyChanged writes behind that write, and its values land later, each followed by a TwoWay binding's write-back
	readonly List<double> valuesQueuedBehindAnotherWrite = [];

	// A translation's frame already holds the offset of the value it rides on, so an equal answer to it is never another writer's (AnimationWriteContract.md L2)
	readonly bool isATranslation;

	int writeDepth;
	object? lastSeenValue;
	object? storedValueOfTheFirstPropertyChangedInTheCurrentWrite;
	double lastWrittenValue;
	double lastNotifiedValue;
	double valueShownBeforeTheLastChange;
	bool isRecording;

	// .NET MAUI hands a value to a TwoWay binding's source only in a write that changes it, never in a ClearValue or a VisualState left,
	// so the source surely holds the view's value only when the runs' own write made the last change
	bool isTheLastNotifiedChangeTheRunsOwn = true;

	// .NET MAUI leaves a property whose PropertyChanged handler threw being set for good, so every later write waits behind that one and never lands
	bool hasAHandlerThrown;

	// A TwoWay binding whose source raises PropertyChanged writes every changed value back inside the write, which looks exactly like a handler's equal write.
	// A property that did not do so for the first changed value since the last other writer's change has no such binding, so an equal write there is another writer's
	bool? doesABindingWriteEveryValueBack;

	// A binding that starts writing back during the chain looks like another writer's equal write until the next changed value is written back too
	double? underlyingValueBeforeAPossibleFirstWriteBack;

	// A handler that snaps or clamps frames sometimes lands one rounding step from the frame, which a source that converts units never tells apart, so once a write
	// inside the runs' writes answered a frame with a farther value, an answer within round-off is that writer's too (AnimationWriteContract.md L2)
	bool hasAFrameBeenAnsweredWithAnotherValue;

	public AnimatedValueWriter(VisualElement view, BindableProperty property)
	{
		this.view = view;
		this.property = property;
		canSeeAnEqualWrite = ReferenceEquals(view.GetValue(property), view.GetValue(property));
		isATranslation = property == VisualElement.TranslationXProperty || property == VisualElement.TranslationYProperty;
		lastSeenValue = view.GetValue(property);
		lastWrittenValue = ReadValue();
		lastNotifiedValue = lastWrittenValue;
		valueShownBeforeTheLastChange = lastWrittenValue;
		UnderlyingValue = lastWrittenValue;
	}

	public double UnderlyingValue { get; private set; }

	public int OtherWritersWriteCount { get; private set; }

	public double ReadValue() => (double)view.GetValue(property);

	public void StartRecording(double originalValue)
	{
		UnderlyingValue = originalValue;
		lastSeenValue = view.GetValue(property);
		lastWrittenValue = ReadValue();
		lastNotifiedValue = lastWrittenValue;
		valueShownBeforeTheLastChange = lastWrittenValue;
		isTheLastNotifiedChangeTheRunsOwn = true;
		valuesQueuedBehindAnotherWrite.Clear();
		doesABindingWriteEveryValueBack = null;
		underlyingValueBeforeAPossibleFirstWriteBack = null;
		hasAFrameBeenAnsweredWithAnotherValue = false;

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
		if (!hasAHandlerThrown)
		{
			TryWrite(value);
		}
	}

	// Returns false when BindableObject queued the write behind another writer's write that is still being set
	public bool TryWriteUnderlyingValue()
	{
		RecordWriteWithoutPropertyChanged();

		if (hasAHandlerThrown)
		{
			return true;
		}

		// Another writer already moved the view there without a PropertyChanged (a lower-ranked write BindableObject stored silently under another entry),
		// or after the runs' last change, a ClearValue for one, maybe without a TwoWay binding's source getting it
		if (ReadValue() == UnderlyingValue && (lastNotifiedValue != UnderlyingValue || (!isTheLastNotifiedChangeTheRunsOwn && doesABindingWriteEveryValueBack is true)))
		{
			WriteAValueThatLeavesTheUnderlyingValue();
		}

		return TryWrite(UnderlyingValue);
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

	// Only a write that changes the value reaches the platform view and a TwoWay binding's source, so the end write comes right after one of a value the view showed or the runs wrote
	void WriteAValueThatLeavesTheUnderlyingValue()
	{
		var valueThatLeavesIt = lastNotifiedValue != UnderlyingValue ? lastNotifiedValue
			: lastWrittenValue != UnderlyingValue ? lastWrittenValue
			: valueShownBeforeTheLastChange;

		if (valueThatLeavesIt != UnderlyingValue)
		{
			TryWrite(valueThatLeavesIt);
		}
	}

	// Returns false when the write is queued, behind another writer's write or inside one of the runs' own writes
	bool TryWrite(double value)
	{
		using var scope = AnimatedWriteScope.Enter();

		RecordWriteWithoutPropertyChanged();
		var valueBeforeWrite = view.GetValue(property);
		var isOutermostWrite = writeDepth is 0;
		var wasWrittenAgainByTheRuns = false;
		writeDepth++;
		valuesWrittenInTheCurrentWrite.Add(value);

		try
		{
			view.SetValueFromRenderer(property, value);
		}
		catch
		{
			hasAHandlerThrown = true;

			// .NET MAUI hands a changed value to the platform view only after every PropertyChanged handler returned
			view.Handler?.UpdateValue(property.PropertyName);
			throw;
		}
		finally
		{
			writeDepth--;

			if (isOutermostWrite)
			{
				wasWrittenAgainByTheRuns = valuesWrittenInTheCurrentWrite.LastIndexOf(value) > 0;
				valuesWrittenInTheCurrentWrite.Clear();
			}
		}

		return isOutermostWrite && TryRecordLandedWrite(value, valueBeforeWrite, wasWrittenAgainByTheRuns);
	}

	// Returns false when BindableObject queued the write behind another writer's write that is still being set
	bool TryRecordLandedWrite(double value, object? valueBeforeWrite, bool wasWrittenAgainByTheRuns)
	{
		var storedValue = view.GetValue(property);
		var wasQueued = IsSameStoredValue(storedValue, valueBeforeWrite);

		// Judged only when the write's own PropertyChanged came first: a handler's ClearValue inside it, for one, already showed another value
		if (storedValueOfTheFirstPropertyChangedInTheCurrentWrite is double valueOfTheFirstPropertyChanged && valueOfTheFirstPropertyChanged == value && !wasWrittenAgainByTheRuns && (double)storedValue == value)
		{
			RecordWhetherAnEqualWriteFollowed(!IsSameStoredValue(storedValue, storedValueOfTheFirstPropertyChangedInTheCurrentWrite), value);
		}

		storedValueOfTheFirstPropertyChangedInTheCurrentWrite = null;

		if (wasQueued)
		{
			valuesQueuedBehindAnotherWrite.Add(value);
		}
		else
		{
			valuesQueuedBehindAnotherWrite.Clear();
		}

		lastSeenValue = storedValue;
		lastWrittenValue = value;

		return !wasQueued;
	}

	void RecordPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName != property.PropertyName)
		{
			return;
		}

		var storedValue = view.GetValue(property);
		var notifiedValue = (double)storedValue;
		lastSeenValue = storedValue;

		if (notifiedValue != lastNotifiedValue)
		{
			valueShownBeforeTheLastChange = lastNotifiedValue;
		}

		lastNotifiedValue = notifiedValue;

		if (writeDepth > 0)
		{
			storedValueOfTheFirstPropertyChangedInTheCurrentWrite ??= storedValue;
		}

		isTheLastNotifiedChangeTheRunsOwn = IsTheRunsOwnChange(notifiedValue);

		if (!isTheLastNotifiedChangeTheRunsOwn)
		{
			RecordAnotherWritersValue(notifiedValue);
			ForgetThatNoBindingWritesBack();
			hasAFrameBeenAnsweredWithAnotherValue |= writeDepth > 0;
		}
	}

	// A binding set, or given a BindingContext, during the chain starts writing back only then
	void ForgetThatNoBindingWritesBack()
	{
		if (doesABindingWriteEveryValueBack is false)
		{
			doesABindingWriteEveryValueBack = null;
		}
	}

	// A write equal to one the runs made inside the same write can be a TwoWay binding's write-back, which counts as the runs' own
	bool IsTheRunsOwnChange(double notifiedValue) =>
		(writeDepth > 0 && valuesWrittenInTheCurrentWrite.Exists(writtenValue => writtenValue == notifiedValue || (!hasAFrameBeenAnsweredWithAnotherValue && AreEqualUpToRoundOff(writtenValue, notifiedValue))))
		|| IsQueuedBehindAnotherWrite(notifiedValue);

	bool IsQueuedBehindAnotherWrite(double value) => valuesQueuedBehindAnotherWrite.Exists(queuedValue => AreEqualUpToRoundOff(queuedValue, value));

	void RecordWhetherAnEqualWriteFollowed(bool didAnEqualWriteFollow, double value)
	{
		if (doesABindingWriteEveryValueBack is null)
		{
			doesABindingWriteEveryValueBack = didAnEqualWriteFollow;

			// Write-backs that go on past the next changed value come from a binding, which wrote the earlier equal write too
			if (didAnEqualWriteFollow && underlyingValueBeforeAPossibleFirstWriteBack is double underlyingValueBefore)
			{
				UnderlyingValue = underlyingValueBefore;
			}

			underlyingValueBeforeAPossibleFirstWriteBack = null;
		}
		else if (didAnEqualWriteFollow && doesABindingWriteEveryValueBack is false)
		{
			var underlyingValueBefore = UnderlyingValue;

			if (!isATranslation)
			{
				RecordAnotherWritersValue(value);
			}

			underlyingValueBeforeAPossibleFirstWriteBack = underlyingValueBefore;
			doesABindingWriteEveryValueBack = null;
		}
	}

	void RecordStoredValue(double storedValue)
	{
		if (!IsQueuedBehindAnotherWrite(storedValue))
		{
			RecordAnotherWritersValue(storedValue);
			ForgetThatNoBindingWritesBack();
		}
	}

	// Returning later to the value from before an earlier equal write would undo this write
	void RecordAnotherWritersValue(double value)
	{
		UnderlyingValue = value;
		OtherWritersWriteCount++;
		underlyingValueBeforeAPossibleFirstWriteBack = null;
	}

	static bool AreEqualUpToRoundOff(double value, double otherValue) => Math.Abs(value - otherValue) <= relativeRoundOff * Math.Max(1, Math.Max(Math.Abs(value), Math.Abs(otherValue)));

	bool IsSameStoredValue(object? storedValue, object? otherStoredValue) =>
		canSeeAnEqualWrite ? ReferenceEquals(storedValue, otherStoredValue) : Equals(storedValue, otherStoredValue);
}