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

	// A run's write of the value shown lands in the drain without a PropertyChanged, so the box a PropertyChanging finds can be that write's, at the handler's specificity
	readonly List<object> boxesWrittenInTheCurrentWrite = [];

	// A plain TwoWay binding writes each value it is given back over the view, behind the drain's later writes, so it can show again a value that this write already showed
	readonly List<double> valuesShownInTheCurrentWrite = [];

	// A run that an earlier PropertyChanged handler starts inside the write writes the value that PropertyChanged shows, but BindableObject queues it behind that write,
	// where it lands without a PropertyChanged: until another value shows, a PropertyChanged that shows it is another writer's
	readonly List<int> indicesOfTheRunsWritesQueuedAtTheValueShown = [];

	// An equal write raises no PropertyChanged, but BindableObject still stores the new box, which tells another writer's equal write apart from none.
	// A .NET MAUI that boxed on every read would make every read look like another writer's, so it falls back to comparing values
	readonly bool canSeeAnEqualWrite;

	// A run that starts inside another writer's PropertyChanged writes behind that write, and its values land later, each followed by a TwoWay binding's write-back
	readonly List<double> valuesQueuedBehindAnotherWrite = [];

	// A translation's frame already holds the offset of the value it rides on, so an equal answer to it is another writer's only once another writer wrote in the chain (AnimationWriteContract.md L2)
	readonly bool isATranslation;

	// .NET MAUI clamps Opacity to 0..1, so a frame outside that range would come back in its own PropertyChanged as another writer's value
	readonly bool isOpacity;

	int writeDepth;
	object? lastSeenValue;
	object? storedValueOfTheFirstPropertyChangedInTheCurrentWrite;

	// ClearValue, a VisualState left and a Trigger left are never queued: made by a PropertyChanged handler that runs before this writer's, such a write replaces the frame
	// before this writer sees it, and when it reveals the frame's value no PropertyChanged tells of it. Only the stored box tells the revealed value from the frame
	object? boxOfTheOutermostWrite;

	// A .NET MAUI whose coerce or conversion stored a new box would make every frame look revealed, so the box check waits until a frame's own box came back
	bool hasSeenTheBoxOfAFrameInItsPropertyChanged;

	double lastWrittenValue;
	double lastNotifiedValue;
	double valueShownBeforeTheLastChange;
	bool isRecording;

	// .NET MAUI hands a value to a TwoWay binding's source only in a write that changes it, never in a ClearValue or a VisualState left,
	// so the source surely holds the view's value only when the runs' own write made the last change
	bool isTheLastNotifiedChangeTheRunsOwn = true;

	// .NET MAUI leaves a property whose PropertyChanged handler threw being set for good, so every later write waits behind that one and never lands
	bool hasAHandlerThrown;

	// A TwoWay binding whose source raises PropertyChanged writes every changed value back inside the write, exactly or one rounding step off, which looks
	// exactly like a handler's equal write. A property that did not do so for a changed value has no such binding, so an equal write there is another writer's
	bool? doesABindingWriteEveryValueBack;

	// A binding that starts writing back during the chain looks like another writer's equal write until the next changed value is written back too
	double? underlyingValueBeforeAPossibleFirstWriteBack;

	// An equal write counted as the runs' own was a handler's one-time write if the next changed value, the end write included, is not written back,
	// unless a binding already wrote two changed values back exactly in a row (AnimationWriteContract.md L2)
	double? valueLeftByAnEqualWriteThatMayBeAnotherWriters;
	int changedValuesWrittenBackExactlyInARow;
	bool hasABindingWrittenTwoChangedValuesBackExactly;

	// L2 decides at the chain's first changed value: an equal write there stays the runs' own
	bool isTheNextChangeTheChainsFirst;

	bool hasAnotherWriterWrittenInTheChain;

	// A binding that wrote two changed values back can stop writing back at another writer's write (a BindingContext switched to an item that raises
	// no PropertyChanged, for one), so the first equal write after that write is a handler's one-time write if the next changed value is not written back
	double? valueLeftByTheFirstEqualWriteAfterAnotherWritersWrite;
	bool hasAnotherWriterWrittenSinceTheLastEqualWrite;

	// A TwoWay binding whose source converts each value, or a handler that answers each frame, answers two changed values in a row with another value: it rewrites every value,
	// so its answers inside the runs' writes leave the underlying value alone, and the run ends with an end write of the value from before them (AnimationWriteContract.md, Other writer)
	bool doesAWriterAnswerEveryValue;
	int changedValuesAnsweredWithAnotherValueInARow;
	double valueLeftOutsideTheRunsWrites;

	// .NET MAUI removes the handler's entry before it stores a lower write and raises PropertyChanging (M2), so a PropertyChanging inside the run's write that finds another box
	// than the last PropertyChanged showed comes from a local or VisualState value, which stays under the runs' writes (AnimationWriteContract.md, Other writer)
	bool doesTheNextChangeRankBelowTheRunsWrites;
	bool doesTheNextChangeFindTheBoxLastShown;

	// A TwoWay binding stores its own answers at the handler's specificity, over the frame (M1), so they leave nothing under the runs' writes
	bool doTheAnswersRankBelowTheRunsWrites;
	bool didTheAnswersInARowRankBelowTheRunsWrites;
	double valueLeftOutsideTheBindingsOwnAnswers;

	// The answering writer answers each of the runs' writes once, in the order BindableObject queued them, so a write of a rank whose answers already came is another writer's.
	// A reveal by a write that is never queued lands before the drain, so it never takes the place of a binding's queued answer
	int answersAwaitedAtTheHandlersSpecificity;
	int answersAwaitedBelowTheRunsWrites;
	bool hasTheRunsLastWriteBeenAnsweredAtTheHandlersSpecificity;
	bool hasTheRunsLastWriteBeenAnsweredBelowIt;
	double answerToTheRunsLastWriteAtTheHandlersSpecificity;

	// A handler's answer one rounding step from the frame, a snap of 20.999999999999996 to 21 for one, counts as the run's own value but stays under the runs' writes too
	bool wasTheRunsLastWriteAnsweredWithinRoundOffBelowIt;

	// A handler that writes every value, also one it leaves unchanged, makes an unchanged frame its local value, which the next answer's change finds under the run's write
	// instead of its previous answer; its equal write then answers a value already its own
	double? lastAnswerThatRanksBelowTheRunsWrites;
	double valueFoundUnderTheRunsWritesByTheNextChange;
	bool doesTheAnsweringWriterWriteItsValuesAgain;

	// A handler's own local answer stays under an end write that it leaves unanswered, where the next lower write would show it (M3), so the run returns to that answer
	double? valueLeftByTheLastAnswer;
	bool wasTheLastWriteAnswered;
	bool wasTheLastWriteWrittenBack;

	// A run started inside the end write writes its first frame there too, which hides the answer to the end write, so that run's own end write decides the end
	bool hasARunStartedInsideTheLastWriteWrittenThere;

	// Between the runs' writes, a write below the handler's specificity first removes the frame (M2), so its PropertyChanging shows the value under it
	bool doesTheNextWriteOutsideTheRunsWritesRankBelowTheHandlersSpecificity;

	public AnimatedValueWriter(VisualElement view, BindableProperty property)
	{
		this.view = view;
		this.property = property;
		canSeeAnEqualWrite = ReferenceEquals(view.GetValue(property), view.GetValue(property));
		isATranslation = property == VisualElement.TranslationXProperty || property == VisualElement.TranslationYProperty;
		isOpacity = property == VisualElement.OpacityProperty;
		lastSeenValue = view.GetValue(property);
		lastWrittenValue = ReadValue();
		lastNotifiedValue = lastWrittenValue;
		valueShownBeforeTheLastChange = lastWrittenValue;
		UnderlyingValue = lastWrittenValue;
		valueLeftOutsideTheRunsWrites = lastWrittenValue;
		valueLeftOutsideTheBindingsOwnAnswers = lastWrittenValue;
	}

	public double UnderlyingValue { get; private set; }

	public int OtherWritersWriteCount { get; private set; }

	// A TwoWay binding writes at the handler's specificity (M1), so a translation can tell its answer to a frame, written between frames by a source that posts
	// its PropertyChanged, from the app's write (AnimationWriteContract.md, Translation frames)
	public int WritesOutsideTheRunsWritesBelowTheHandlersSpecificityCount { get; private set; }

	// At the handler's specificity only a TwoWay binding answers, as one whose source raises PropertyChanged in its setter does, while a handler's local answer ranks
	// below the runs' writes (M2). An equal write shows no specificity, so it counts as a binding's (AnimationWriteContract.md, Translation frames)
	public bool WasTheRunsLastWriteAnsweredInsideItAtTheHandlersSpecificity => hasTheRunsLastWriteBeenAnsweredAtTheHandlersSpecificity || (wasTheLastWriteWrittenBack && !wasTheRunsLastWriteAnsweredWithinRoundOffBelowIt);

	public bool IsWriting => writeDepth > 0;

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
		valueLeftByAnEqualWriteThatMayBeAnotherWriters = null;
		changedValuesWrittenBackExactlyInARow = 0;
		hasABindingWrittenTwoChangedValuesBackExactly = false;
		isTheNextChangeTheChainsFirst = true;
		hasAnotherWriterWrittenInTheChain = false;
		valueLeftByTheFirstEqualWriteAfterAnotherWritersWrite = null;
		hasAnotherWriterWrittenSinceTheLastEqualWrite = false;
		doesAWriterAnswerEveryValue = false;
		changedValuesAnsweredWithAnotherValueInARow = 0;
		valueLeftOutsideTheRunsWrites = originalValue;
		doTheAnswersRankBelowTheRunsWrites = false;
		didTheAnswersInARowRankBelowTheRunsWrites = false;
		valueLeftOutsideTheBindingsOwnAnswers = originalValue;
		lastAnswerThatRanksBelowTheRunsWrites = null;
		doesTheAnsweringWriterWriteItsValuesAgain = false;
		valueLeftByTheLastAnswer = null;

		if (!isRecording)
		{
			isRecording = true;
			view.PropertyChanging += RecordPropertyChanging;
			view.PropertyChanged += RecordPropertyChanged;
		}
	}

	public void StopRecording()
	{
		if (isRecording)
		{
			isRecording = false;
			view.PropertyChanging -= RecordPropertyChanging;
			view.PropertyChanged -= RecordPropertyChanged;
		}
	}

	// .NET MAUI reports a NaN progress for the frame of a 0 ms animation that Android's ticker fires inside Start with no time passed, and an Easing can return NaN or
	// an infinity: such a frame would reach the platform view, which Android rejects for a scale, and never count as the run's own value (AnimationWriteContract.md P0-e)
	public void WriteFrame(double value)
	{
		if (!hasAHandlerThrown && double.IsFinite(value))
		{
			TryWrite(value);
		}
	}

	// Returns false when BindableObject queued the write behind another writer's write that is still being set
	public bool TryWriteUnderlyingValue()
	{
		// A run started inside the end write can end inside it too, and its own end write must come after this one decided, or this one reads that write's answer as its own
		using var scope = AnimatedWriteScope.Enter();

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

		var endValue = UnderlyingValue;

		// An end write that changes nothing decides nothing, so it writes the value from before an equal write still undecided: a binding that started writing back
		// with that write writes it back too, and a one-time write leaves it unanswered, so the second end write below returns to that write (AnimationWriteContract.md L2)
		if (underlyingValueBeforeAPossibleFirstWriteBack is double underlyingValueBefore && ReadValue() == endValue && underlyingValueBefore != endValue)
		{
			endValue = underlyingValueBefore;
		}

		if (!TryWrite(endValue))
		{
			return false;
		}

		if (hasARunStartedInsideTheLastWriteWrittenThere)
		{
			return true;
		}

		// An end write that changed nothing confirms nothing, and a handler value left over such an equal write would show it at the next lower write (M3)
		if (valueLeftByAnEqualWriteThatMayBeAnotherWriters is double valueLeftByTheEqualWrite)
		{
			RecordAnEqualWriteAsAnotherWritersValue(valueLeftByTheEqualWrite);
		}

		// Over a handler's answers, a TwoWay binding's write-back of the end write is its write-back of the run's own value, not an answer
		var isTheEndWriteAnswered = wasTheLastWriteAnswered || (wasTheLastWriteWrittenBack && doesTheAnsweringWriterWriteItsValuesAgain);

		if (doesAWriterAnswerEveryValue && doTheAnswersRankBelowTheRunsWrites && !isTheEndWriteAnswered && valueLeftByTheLastAnswer is double lastAnswer)
		{
			UnderlyingValue = lastAnswer;
		}

		// The end write showed that the last equal write counted as the runs' own was a one-time write, or that the writer that answered the frames left its own answer
		// under it, so the run ends at that value (AnimationWriteContract.md L2, Other writer)
		if (UnderlyingValue != endValue && !TryWrite(UnderlyingValue))
		{
			return false;
		}

		HandTheViewsValueToThePlatformViewIfItChangedSilently();

		return true;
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

	internal static bool AreEqualUpToRoundOff(double value, double otherValue) => Math.Abs(value - otherValue) <= relativeRoundOff * Math.Max(1, Math.Max(Math.Abs(value), Math.Abs(otherValue)));

	// Under an active VisualState, a handler's local answer to the end write removes it and goes under the state without a PropertyChanged (M2, M3), so .NET MAUI
	// never hands the state's value to the platform view. No public write can raise that PropertyChanged (AnimationWriteContract.md L12)
	void HandTheViewsValueToThePlatformViewIfItChangedSilently()
	{
		if (ReadValue() != lastNotifiedValue)
		{
			view.Handler?.UpdateValue(property.PropertyName);
		}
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
		if (isOpacity)
		{
			value = Math.Clamp(value, 0, 1);
		}

		using var scope = AnimatedWriteScope.Enter();

		RecordWriteWithoutPropertyChanged();
		var valueBeforeWrite = view.GetValue(property);
		var isOutermostWrite = writeDepth is 0;
		var wasWrittenAgainByTheRuns = false;
		object box = value;
		writeDepth++;
		valuesWrittenInTheCurrentWrite.Add(value);
		boxesWrittenInTheCurrentWrite.Add(box);

		if (isOutermostWrite)
		{
			boxOfTheOutermostWrite = box;
			wasTheLastWriteAnswered = false;
			wasTheLastWriteWrittenBack = false;
			answersAwaitedAtTheHandlersSpecificity = 1;
			answersAwaitedBelowTheRunsWrites = 1;
			hasTheRunsLastWriteBeenAnsweredAtTheHandlersSpecificity = false;
			hasTheRunsLastWriteBeenAnsweredBelowIt = false;
			wasTheRunsLastWriteAnsweredWithinRoundOffBelowIt = false;
			doesTheNextChangeRankBelowTheRunsWrites = false;
		}
		else if (valueBeforeWrite is double shownValue && shownValue == value)
		{
			indicesOfTheRunsWritesQueuedAtTheValueShown.Add(valuesWrittenInTheCurrentWrite.Count - 1);
		}

		try
		{
			view.SetValueFromRenderer(property, box);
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
				boxOfTheOutermostWrite = null;

				// A run started inside this write writes there too, so the value it lands on is no answer either, even one rounding step from the frame
				wasWrittenAgainByTheRuns = valuesWrittenInTheCurrentWrite.LastIndexOf(value) > 0 || valuesWrittenInTheCurrentWrite.LastIndexOf(ReadValue()) > 0;
				valuesWrittenInTheCurrentWrite.Clear();
				boxesWrittenInTheCurrentWrite.Clear();
				valuesShownInTheCurrentWrite.Clear();
				indicesOfTheRunsWritesQueuedAtTheValueShown.Clear();
			}
		}

		return isOutermostWrite && TryRecordLandedWrite(value, valueBeforeWrite, wasWrittenAgainByTheRuns);
	}

	// Returns false when BindableObject queued the write behind another writer's write that is still being set
	bool TryRecordLandedWrite(double value, object? valueBeforeWrite, bool wasWrittenAgainByTheRuns)
	{
		var storedValue = view.GetValue(property);

		// A write that raised its PropertyChanged landed, even when a lower answer then went under an active VisualState and left the state's box on view again
		var wasQueued = storedValueOfTheFirstPropertyChangedInTheCurrentWrite is null && IsSameStoredValue(storedValue, valueBeforeWrite);
		hasARunStartedInsideTheLastWriteWrittenThere = wasWrittenAgainByTheRuns;

		// Judged only when the write's own PropertyChanged came first: a handler's ClearValue inside it, for one, already showed another value
		if (storedValueOfTheFirstPropertyChangedInTheCurrentWrite is double valueOfTheFirstPropertyChanged && valueOfTheFirstPropertyChanged == value && !wasWrittenAgainByTheRuns)
		{
			if (IsTheAnswerASourcesValueThatABindingWroteBack(storedValue))
			{
				RecordAWriteOutsideTheRunsWrites(lastNotifiedValue);
			}
			else
			{
				RecordWhetherAnEqualWriteFollowed(storedValue, value);
				RecordWhetherAWriterAnsweredTheWrite(storedValue, value);
			}

			isTheNextChangeTheChainsFirst = false;
		}
		else if (storedValueOfTheFirstPropertyChangedInTheCurrentWrite is not null && !wasWrittenAgainByTheRuns && hasTheRunsLastWriteBeenAnsweredAtTheHandlersSpecificity
			&& !AreEqualUpToRoundOff(answerToTheRunsLastWriteAtTheHandlersSpecificity, value))
		{
			// A binding queued its answer before a reveal removed the frame, so the answer is still its answer to the frame
			RecordAnAnswerWithAnotherValue(answerToTheRunsLastWriteAtTheHandlersSpecificity);
		}
		else if (wasWrittenAgainByTheRuns && doesTheAnsweringWriterWriteItsValuesAgain)
		{
			// The run started inside the write hides which write a handler answered there, but not the local value it left under the runs' writes:
			// a handler that writes every value wrote the last value it was shown, also an equal one, which raises no PropertyChanged
			valueLeftByTheLastAnswer = lastNotifiedValue;
		}
		else if (wasWrittenAgainByTheRuns && (hasTheRunsLastWriteBeenAnsweredBelowIt || wasTheRunsLastWriteAnsweredWithinRoundOffBelowIt))
		{
			valueLeftByTheLastAnswer = lastAnswerThatRanksBelowTheRunsWrites;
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

		// A handler that runs before this writer's and reveals a value with a write that is never queued raises that PropertyChanged first,
		// and the write's own PropertyChanged then reaches this writer showing the same box
		var isALaterCallOfAPropertyChangedAlreadySeen = IsSameStoredValue(storedValue, lastSeenValue);
		lastSeenValue = storedValue;

		if (notifiedValue != lastNotifiedValue)
		{
			valueShownBeforeTheLastChange = lastNotifiedValue;
		}

		lastNotifiedValue = notifiedValue;
		var hasAHandlerRevealedTheFramesValue = false;

		// BindableObject queues a binding's answer before any other writer's write inside the run's write, so the first write of each rank that lands after the write's
		// first PropertyChanged answers the run's write
		var doesTheChangeRankBelowTheRunsWrites = doesTheNextChangeRankBelowTheRunsWrites;
		var isAnAnswerToTheRunsWrite = writeDepth > 0 && storedValueOfTheFirstPropertyChangedInTheCurrentWrite is not null && !isALaterCallOfAPropertyChangedAlreadySeen
			&& (doesTheChangeRankBelowTheRunsWrites ? answersAwaitedBelowTheRunsWrites : answersAwaitedAtTheHandlersSpecificity) > 0;
		var isTheWritesFirstPropertyChanged = writeDepth > 0 && storedValueOfTheFirstPropertyChangedInTheCurrentWrite is null;
		// Under a writer that answers below the runs' writes, a value this write already showed and that lands over the view is a binding's write-back of a value counted then
		var isAWriteBackOfAValueAlreadyCounted = writeDepth > 0 && !isALaterCallOfAPropertyChangedAlreadySeen && doesTheNextChangeFindTheBoxLastShown
			&& doesAWriterAnswerEveryValue && doTheAnswersRankBelowTheRunsWrites && valuesShownInTheCurrentWrite.Contains(notifiedValue);

		if (writeDepth > 0)
		{
			valuesShownInTheCurrentWrite.Add(notifiedValue);
		}

		if (writeDepth > 0 && storedValueOfTheFirstPropertyChangedInTheCurrentWrite is null)
		{
			storedValueOfTheFirstPropertyChangedInTheCurrentWrite = storedValue;
			hasSeenTheBoxOfAFrameInItsPropertyChanged |= ReferenceEquals(storedValue, boxOfTheOutermostWrite);
			hasAHandlerRevealedTheFramesValue = hasSeenTheBoxOfAFrameInItsPropertyChanged && boxOfTheOutermostWrite is double framesValue && framesValue == notifiedValue
				&& !ReferenceEquals(storedValue, boxOfTheOutermostWrite);
		}

		indicesOfTheRunsWritesQueuedAtTheValueShown.RemoveAll(index => valuesWrittenInTheCurrentWrite[index] != notifiedValue);
		isTheLastNotifiedChangeTheRunsOwn = !hasAHandlerRevealedTheFramesValue && IsTheRunsOwnChange(notifiedValue);

		if (!isTheLastNotifiedChangeTheRunsOwn && !isAWriteBackOfAValueAlreadyCounted)
		{
			if (writeDepth is 0 && doesTheNextWriteOutsideTheRunsWritesRankBelowTheHandlersSpecificity)
			{
				WritesOutsideTheRunsWritesBelowTheHandlersSpecificityCount++;
			}

			if (isAnAnswerToTheRunsWrite && doesTheChangeRankBelowTheRunsWrites)
			{
				answersAwaitedBelowTheRunsWrites--;
				hasTheRunsLastWriteBeenAnsweredBelowIt = true;
			}
			else if (isAnAnswerToTheRunsWrite)
			{
				answersAwaitedAtTheHandlersSpecificity--;
				hasTheRunsLastWriteBeenAnsweredAtTheHandlersSpecificity = true;
				answerToTheRunsLastWriteAtTheHandlersSpecificity = notifiedValue;
			}

			// The writer that answers every value answers at one rank, so under it a write of the other rank is another writer's, also as a frame's only answer
			if (isAnAnswerToTheRunsWrite && !(doesAWriterAnswerEveryValue && doesTheChangeRankBelowTheRunsWrites != doTheAnswersRankBelowTheRunsWrites))
			{
				RecordAnAnswer(notifiedValue);
			}
			else
			{
				RecordAWriteOutsideTheRunsWrites(notifiedValue);
			}

			DecideAgainWhetherABindingWritesBack();
		}
		else if (writeDepth > 0 && isTheLastNotifiedChangeTheRunsOwn)
		{
			// A run that wrote again inside the write gets its own answer
			if (!isTheWritesFirstPropertyChanged)
			{
				answersAwaitedAtTheHandlersSpecificity++;
				answersAwaitedBelowTheRunsWrites++;
			}

			// A run's own frame can find a TwoWay binding's equal write-back under it, a new box of the value shown that looks like a lower write's;
			// only a lower write removes the frame and shows another value (M2)
			if (doesTheNextChangeRankBelowTheRunsWrites && valueFoundUnderTheRunsWritesByTheNextChange != valueShownBeforeTheLastChange)
			{
				wasTheRunsLastWriteAnsweredWithinRoundOffBelowIt = true;
				lastAnswerThatRanksBelowTheRunsWrites = notifiedValue;
			}
		}

		doesTheNextWriteOutsideTheRunsWritesRankBelowTheHandlersSpecificity = false;
	}

	void RecordPropertyChanging(object? sender, Microsoft.Maui.Controls.PropertyChangingEventArgs e)
	{
		if (e.PropertyName != property.PropertyName)
		{
			return;
		}

		var storedValue = view.GetValue(property);

		if (writeDepth is 0)
		{
			doesTheNextWriteOutsideTheRunsWritesRankBelowTheHandlersSpecificity = (double)storedValue != lastNotifiedValue;
			return;
		}

		// A write that finds the box last shown lands over that value or in its place: under a writer that answers below the runs' writes, its second answer
		// in one drain replaces its first, while a binding's queued answer still lands over a value that a ClearValue revealed
		var isTheBoxOfTheRuns = boxesWrittenInTheCurrentWrite.Exists(box => ReferenceEquals(box, storedValue));
		var doesTheChangeReplaceALowerValue = doesTheNextChangeRankBelowTheRunsWrites && doesAWriterAnswerEveryValue && doTheAnswersRankBelowTheRunsWrites;
		doesTheNextChangeFindTheBoxLastShown = IsSameStoredValue(storedValue, lastSeenValue);
		doesTheNextChangeRankBelowTheRunsWrites = !isTheBoxOfTheRuns && (!doesTheNextChangeFindTheBoxLastShown || doesTheChangeReplaceALowerValue);

		valueFoundUnderTheRunsWritesByTheNextChange = (double)storedValue;
	}

	void RecordAnAnswer(double answer)
	{
		if (doesTheNextChangeRankBelowTheRunsWrites)
		{
			doesTheAnsweringWriterWriteItsValuesAgain |= lastAnswerThatRanksBelowTheRunsWrites is double previousAnswer && valueFoundUnderTheRunsWritesByTheNextChange != previousAnswer;
			lastAnswerThatRanksBelowTheRunsWrites = answer;
			valueLeftOutsideTheBindingsOwnAnswers = answer;
		}

		if (doesAWriterAnswerEveryValue)
		{
			OtherWritersWriteCount++;
			hasAnotherWriterWrittenInTheChain = true;
			ForgetTheEqualWritesThatMayBeAnotherWriters();
		}
		else
		{
			RecordAnotherWritersValue(answer);
		}
	}

	void RecordAWriteOutsideTheRunsWrites(double value)
	{
		RecordAnotherWritersValue(value);
		valueLeftOutsideTheRunsWrites = value;
		valueLeftOutsideTheBindingsOwnAnswers = value;
		valueLeftByTheLastAnswer = null;
		lastAnswerThatRanksBelowTheRunsWrites = null;
	}

	// A source that ignores equal values never writes back the value the runs' previous write already gave it
	void RecordWhetherAWriterAnsweredTheWrite(object? storedValue, double value)
	{
		if (storedValue is not double landedValue)
		{
			return;
		}

		if (landedValue == value && IsSameStoredValue(storedValue, storedValueOfTheFirstPropertyChangedInTheCurrentWrite))
		{
			if (value != lastWrittenValue)
			{
				changedValuesAnsweredWithAnotherValueInARow = 0;
			}

			return;
		}

		if (AreEqualUpToRoundOff(landedValue, value))
		{
			RecordAWriteBackOfTheRunsValue(landedValue);
			return;
		}

		RecordAnAnswerWithAnotherValue(landedValue);
	}

	void RecordAnAnswerWithAnotherValue(double answer)
	{
		wasTheLastWriteAnswered = true;
		valueLeftByTheLastAnswer = answer;

		// A binding's own answers and values that rank below the runs' writes come from two writers, so a streak of one does not go on with the other.
		// A binding answers first when it answers at all, so a write it answered is its answer
		var doesTheAnswerRankBelowTheWrite = !hasTheRunsLastWriteBeenAnsweredAtTheHandlersSpecificity && hasTheRunsLastWriteBeenAnsweredBelowIt;

		if (didTheAnswersInARowRankBelowTheRunsWrites != doesTheAnswerRankBelowTheWrite)
		{
			changedValuesAnsweredWithAnotherValueInARow = 0;
			didTheAnswersInARowRankBelowTheRunsWrites = doesTheAnswerRankBelowTheWrite;
		}

		changedValuesAnsweredWithAnotherValueInARow++;

		if (!doesAWriterAnswerEveryValue && changedValuesAnsweredWithAnotherValueInARow >= 2)
		{
			doesAWriterAnswerEveryValue = true;
			doTheAnswersRankBelowTheRunsWrites = doesTheAnswerRankBelowTheWrite;
			UnderlyingValue = doTheAnswersRankBelowTheRunsWrites ? valueLeftOutsideTheRunsWrites : valueLeftOutsideTheBindingsOwnAnswers;
		}
	}

	// Equal or one rounding step off: a TwoWay binding's write-back of the run's own value, or an answering writer's answer to a value already its own
	void RecordAWriteBackOfTheRunsValue(double landedValue)
	{
		wasTheLastWriteWrittenBack = true;
		changedValuesAnsweredWithAnotherValueInARow = 0;

		// Over a handler's answers, a TwoWay binding's write-back leaves the handler's last answer under the frames, unless the handler writes every value itself
		if (!doesAWriterAnswerEveryValue || !doTheAnswersRankBelowTheRunsWrites || doesTheAnsweringWriterWriteItsValuesAgain || wasTheRunsLastWriteAnsweredWithinRoundOffBelowIt)
		{
			valueLeftByTheLastAnswer = landedValue;
		}
	}

	// A binding set, or given a BindingContext, during the chain starts writing back only then
	void DecideAgainWhetherABindingWritesBack()
	{
		changedValuesWrittenBackExactlyInARow = 0;
		hasAnotherWriterWrittenSinceTheLastEqualWrite = true;

		if (doesABindingWriteEveryValueBack is false)
		{
			doesABindingWriteEveryValueBack = null;
		}
	}

	// A binding set, or given its BindingContext, inside the write applies its source's value there, and .NET MAUI then hands that value to the source, which writes it
	// back (M6): an answer to the frame is applied while the frame is handed over and never gets that write-back (AnimationWriteContract.md, Other writer)
	bool IsTheAnswerASourcesValueThatABindingWroteBack(object? storedValue) =>
		hasTheRunsLastWriteBeenAnsweredAtTheHandlersSpecificity && storedValue is double landedValue && landedValue == answerToTheRunsLastWriteAtTheHandlersSpecificity
		&& landedValue == lastNotifiedValue && !IsSameStoredValue(storedValue, lastSeenValue);

	// A write within round-off of one the runs made inside the same write can be a TwoWay binding's write-back, which the write's end classifies (AnimationWriteContract.md L2)
	bool IsTheRunsOwnChange(double notifiedValue) =>
		(writeDepth > 0 && valuesWrittenInTheCurrentWrite.Where((_, index) => !indicesOfTheRunsWritesQueuedAtTheValueShown.Contains(index)).Any(writtenValue => AreEqualUpToRoundOff(writtenValue, notifiedValue)))
		|| IsQueuedBehindAnotherWrite(notifiedValue);

	bool IsQueuedBehindAnotherWrite(double value) => valuesQueuedBehindAnotherWrite.Exists(queuedValue => AreEqualUpToRoundOff(queuedValue, value));

	// An equal write stores a new box without a PropertyChanged; one a rounding step off raises one with a value within round-off of the frame
	void RecordWhetherAnEqualWriteFollowed(object? storedValue, double value)
	{
		if (storedValue is not double landedValue)
		{
			return;
		}

		if (landedValue == value && IsSameStoredValue(storedValue, storedValueOfTheFirstPropertyChangedInTheCurrentWrite))
		{
			// A source that ignores equal values never writes back the value the runs' previous write already gave it
			if (value != lastWrittenValue)
			{
				RecordAChangedValueThatNothingWroteBack();
			}
		}
		else if (landedValue == value || (isTheLastNotifiedChangeTheRunsOwn && AreEqualUpToRoundOff(landedValue, value)))
		{
			RecordAnEqualWrite(landedValue, isExact: landedValue == value);
		}
	}

	void RecordAnEqualWrite(double landedValue, bool isExact)
	{
		changedValuesWrittenBackExactlyInARow = isExact ? changedValuesWrittenBackExactlyInARow + 1 : 0;
		hasABindingWrittenTwoChangedValuesBackExactly |= changedValuesWrittenBackExactlyInARow >= 2;

		if (doesABindingWriteEveryValueBack is false)
		{
			var underlyingValueBeforeTheEqualWrite = UnderlyingValue;
			RecordAnEqualWriteAsAnotherWritersValue(landedValue);
			underlyingValueBeforeAPossibleFirstWriteBack = underlyingValueBeforeTheEqualWrite;
			doesABindingWriteEveryValueBack = null;
			return;
		}

		// Write-backs that go on past the next changed value come from a binding, which wrote the earlier equal write too
		if (doesABindingWriteEveryValueBack is null && underlyingValueBeforeAPossibleFirstWriteBack is double underlyingValueBefore)
		{
			UnderlyingValue = underlyingValueBefore;
		}

		underlyingValueBeforeAPossibleFirstWriteBack = null;
		doesABindingWriteEveryValueBack = true;
		valueLeftByAnEqualWriteThatMayBeAnotherWriters = isTheNextChangeTheChainsFirst || hasABindingWrittenTwoChangedValuesBackExactly ? null : landedValue;
		valueLeftByTheFirstEqualWriteAfterAnotherWritersWrite = hasABindingWrittenTwoChangedValuesBackExactly && hasAnotherWriterWrittenSinceTheLastEqualWrite ? landedValue : null;
		hasAnotherWriterWrittenSinceTheLastEqualWrite = false;
	}

	// A binding that writes every value back would have written this one back too
	void RecordAChangedValueThatNothingWroteBack()
	{
		if (valueLeftByAnEqualWriteThatMayBeAnotherWriters is double valueLeftByTheEqualWrite)
		{
			RecordAnEqualWriteAsAnotherWritersValue(valueLeftByTheEqualWrite);
		}
		else if (valueLeftByTheFirstEqualWriteAfterAnotherWritersWrite is double valueLeftAfterAnotherWritersWrite)
		{
			RecordAnEqualWriteAsAnotherWritersValue(valueLeftAfterAnotherWritersWrite);
		}

		valueLeftByTheFirstEqualWriteAfterAnotherWritersWrite = null;
		hasAnotherWriterWrittenSinceTheLastEqualWrite = false;
		changedValuesWrittenBackExactlyInARow = 0;
		hasABindingWrittenTwoChangedValuesBackExactly = false;
		valueLeftByAnEqualWriteThatMayBeAnotherWriters = null;
		underlyingValueBeforeAPossibleFirstWriteBack = null;
		doesABindingWriteEveryValueBack = false;
	}

	// An equal write of a writer that answers every value is one of its answers
	void RecordAnEqualWriteAsAnotherWritersValue(double value)
	{
		if (!doesAWriterAnswerEveryValue && (!isATranslation || hasAnotherWriterWrittenInTheChain))
		{
			RecordAnotherWritersValue(value);
		}
	}

	void RecordStoredValue(double storedValue)
	{
		// A write that changes the value without a PropertyChanged was stored under another entry, below the handler's specificity (M2)
		if (storedValue != lastNotifiedValue)
		{
			WritesOutsideTheRunsWritesBelowTheHandlersSpecificityCount++;
		}

		if (!IsQueuedBehindAnotherWrite(storedValue))
		{
			RecordAWriteOutsideTheRunsWrites(storedValue);
			DecideAgainWhetherABindingWritesBack();
		}
	}

	void RecordAnotherWritersValue(double value)
	{
		UnderlyingValue = value;
		OtherWritersWriteCount++;
		hasAnotherWriterWrittenInTheChain = true;
		ForgetTheEqualWritesThatMayBeAnotherWriters();
	}

	// Returning later to the value from before an earlier equal write would undo a later write
	void ForgetTheEqualWritesThatMayBeAnotherWriters()
	{
		underlyingValueBeforeAPossibleFirstWriteBack = null;
		valueLeftByAnEqualWriteThatMayBeAnotherWriters = null;
		valueLeftByTheFirstEqualWriteAfterAnotherWritersWrite = null;
	}

	bool IsSameStoredValue(object? storedValue, object? otherStoredValue) =>
		canSeeAnEqualWrite ? ReferenceEquals(storedValue, otherStoredValue) : Equals(storedValue, otherStoredValue);
}