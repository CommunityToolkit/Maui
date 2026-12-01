using System.Collections.Specialized;

namespace CommunityToolkit.Maui.Core.Views;

static class SegmentedControlSegments
{
	/// <summary>
	/// Gets the index of a segment after a change of the segments collection: -1 when the change removed the segment, or <see langword="null"/>
	/// when the change doesn't say which items changed (a Reset, or a notification without indexes).
	/// </summary>
	public static int? GetIndexAfterCollectionChange(int index, NotifyCollectionChangedEventArgs e) => e switch
	{
		{ Action: NotifyCollectionChangedAction.Add, NewStartingIndex: >= 0, NewItems: not null }
			=> e.NewStartingIndex <= index ? index + e.NewItems.Count : index,
		{ Action: NotifyCollectionChangedAction.Remove, OldStartingIndex: >= 0, OldItems: not null }
			=> GetIndexAfterRemove(index, e.OldStartingIndex, e.OldItems.Count),
		{ Action: NotifyCollectionChangedAction.Move, OldStartingIndex: >= 0, NewStartingIndex: >= 0, OldItems: not null }
			=> GetIndexAfterMove(index, e.OldStartingIndex, e.NewStartingIndex, e.OldItems.Count),
		{ Action: NotifyCollectionChangedAction.Replace, OldStartingIndex: >= 0, OldItems: not null, NewItems: not null }
			=> GetIndexAfterReplace(index, e.OldStartingIndex, e.OldItems.Count, e.NewItems.Count),
		_ => null,
	};

	// The platform views rebuild their segments when the segments change, and the focus follows the focused segment through the changes of the
	// collection. Without such changes (a new collection), or for a change without indexes, it goes to the same occurrence of its text
	// (the second "Day" stays the second "Day"). When the segment was removed, the segment that took its place takes the focus.
	public static int GetFocusedIndexAfterChanges(IReadOnlyList<string> previousSegments, int previousIndex, IReadOnlyList<string> segments, IReadOnlyList<NotifyCollectionChangedEventArgs> changes)
	{
		if (previousIndex < 0 || previousIndex >= previousSegments.Count || segments.Count is 0)
		{
			return -1;
		}

		var index = previousIndex;
		foreach (var change in changes)
		{
			if (GetIndexAfterCollectionChange(index, change) is not int indexAfterChange)
			{
				return GetIndexOfSameOccurrence(previousSegments, previousIndex, segments);
			}

			// The segment that took the place of the removed one takes the focus, and follows the next changes
			index = indexAfterChange < 0 ? GetPositionOfRemovedSegments(change) : indexAfterChange;
		}

		return changes.Count is 0
			? GetIndexOfSameOccurrence(previousSegments, previousIndex, segments)
			: Math.Min(index, segments.Count - 1);
	}

	static int GetPositionOfRemovedSegments(NotifyCollectionChangedEventArgs change) =>
		change.Action is NotifyCollectionChangedAction.Replace && change.NewItems is not null && change.NewItems.Count > 0
			? change.OldStartingIndex + change.NewItems.Count - 1
			: change.OldStartingIndex;

	static int GetIndexOfSameOccurrence(IReadOnlyList<string> previousSegments, int previousIndex, IReadOnlyList<string> segments)
	{
		var segment = previousSegments[previousIndex];
		var occurrence = 0;
		for (var index = 0; index < previousIndex; index++)
		{
			if (previousSegments[index] == segment)
			{
				occurrence++;
			}
		}

		var lastIndexOfSegment = -1;
		for (var index = 0; index < segments.Count; index++)
		{
			if (segments[index] != segment)
			{
				continue;
			}

			if (occurrence is 0)
			{
				return index;
			}

			occurrence--;
			lastIndexOfSegment = index;
		}

		return lastIndexOfSegment >= 0 ? lastIndexOfSegment : Math.Min(previousIndex, segments.Count - 1);
	}

	static int GetIndexAfterRemove(int index, int removedStartingIndex, int removedCount)
	{
		if (index < removedStartingIndex)
		{
			return index;
		}

		return index < removedStartingIndex + removedCount ? -1 : index - removedCount;
	}

	// A replaced segment keeps its index when the new range has a segment at its position; the segments after the range follow its new length
	static int GetIndexAfterReplace(int index, int replacedStartingIndex, int oldCount, int newCount)
	{
		if (index < replacedStartingIndex)
		{
			return index;
		}

		if (index >= replacedStartingIndex + oldCount)
		{
			return index + newCount - oldCount;
		}

		return index - replacedStartingIndex < newCount ? index : -1;
	}

	static int GetIndexAfterMove(int index, int oldStartingIndex, int newStartingIndex, int movedCount)
	{
		if (index >= oldStartingIndex && index < oldStartingIndex + movedCount)
		{
			return newStartingIndex + (index - oldStartingIndex);
		}

		var indexAfterRemove = index < oldStartingIndex ? index : index - movedCount;

		return indexAfterRemove < newStartingIndex ? indexAfterRemove : indexAfterRemove + movedCount;
	}
}