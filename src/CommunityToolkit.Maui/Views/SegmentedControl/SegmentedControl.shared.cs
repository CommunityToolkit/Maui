using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// A horizontal row of mutually exclusive text segments, of which at most one is selected: a UISegmentedControl on iOS and Mac Catalyst,
/// Material segmented buttons on Android, and toggle buttons on Windows.
/// </summary>
public partial class SegmentedControl : View, ISegmentedControl
{
	// The number of CollectionChanged notifications of each collection that SegmentedControls have processed: a control that has processed
	// fewer than another one knows that a notification is still on its way to it, even when the change doesn't change the labels (a move
	// between equal labels)
	static readonly ConditionalWeakTable<INotifyCollectionChanged, StrongBox<int>> processedNotificationCounts = new();

	// The collection for which a control is publishing the selection it moved, through a TwoWay source, while the other controls may not have
	// processed that collection's notification yet. A control that missed a notification, because it subscribed while it was raised, only
	// lags behind the count; outside a publication its count doesn't matter.
	[ThreadStatic]
	static INotifyCollectionChanged? collectionWithPublishedSelection;

	readonly WeakEventManager weakEventManager = new();
	readonly SegmentsCollectionChangedListener segmentsCollectionChangedListener;

	// SelectedIndex values that the control has set but .NET MAUI hasn't applied yet: a value set while SelectedIndex is being set, for example by
	// a SelectionChanged handler that edits Segments, waits in a queue
	readonly List<int> queuedSelectedIndexes = [];

	// The segments as the control last processed them, and the selection as an index of these segments, which includes the queued values
	string[] knownSegments = [];
	int trackedSelectedIndex = -1;
	int processedNotificationCount;

	// Another control that shares the collection and a TwoWay source, or a CollectionChanged handler of the app, can set SelectedIndex for a
	// collection change that this control hasn't processed yet; that index already refers to the changed collection
	bool isSelectedIndexForUnprocessedSegments;

	/// <summary>
	/// Initializes a new instance of <see cref="SegmentedControl"/>.
	/// </summary>
	public SegmentedControl()
	{
		segmentsCollectionChangedListener = new(this);
	}

	/// <summary>
	/// Occurs when <see cref="SelectedIndex"/> changes, whether the user selected a segment or the app set it.
	/// </summary>
	/// <remarks>
	/// When a change of the <see cref="Segments"/> collection moves or clears the selection, the event occurs while the collection raises its
	/// <see cref="INotifyCollectionChanged.CollectionChanged"/> event. An <see cref="System.Collections.ObjectModel.ObservableCollection{T}"/> with
	/// several subscribers doesn't allow changes then, so a handler that changes the same collection should dispatch that change.
	/// .NET MAUI applies a value that a handler sets to <see cref="SelectedIndex"/> only after the handler returns, so a handler that sets
	/// <see cref="SelectedIndex"/> and then changes <see cref="Segments"/> should dispatch the change of the segments too.
	/// </remarks>
	public event EventHandler<SegmentedControlSelectionChangedEventArgs> SelectionChanged
	{
		add => weakEventManager.AddEventHandler(value);
		remove => weakEventManager.RemoveEventHandler(value);
	}

	/// <summary>
	/// Gets or sets the text of each segment, in display order.
	/// </summary>
	/// <remarks>
	/// When the collection implements <see cref="INotifyCollectionChanged"/>, such as an <see cref="System.Collections.ObjectModel.ObservableCollection{T}"/>,
	/// the control updates its segments when the collection changes. A <see langword="null"/> value is converted to an empty list.
	/// </remarks>
	[AllowNull]
	[BindableProperty(PropertyChangedMethodName = nameof(OnSegmentsPropertyChanged), CoerceValueMethodName = nameof(CoerceSegments), DefaultValueCreatorMethodName = nameof(CreateDefaultSegments))]
	public partial IReadOnlyList<string> Segments { get; set; }

	/// <summary>
	/// Gets or sets the index of the selected segment in <see cref="Segments"/>, or -1 when no segment is selected. The default is -1.
	/// </summary>
	/// <remarks>
	/// The default binding mode is <see cref="BindingMode.TwoWay"/>. A value below -1, or a value that is not an index of <see cref="Segments"/>
	/// once it has segments, is converted to -1. A value set while <see cref="Segments"/> is empty, as XAML or a binding may do before the segments
	/// arrive, selects its segment once the segments are set or added. When segments are inserted, removed or moved, the index follows the
	/// selected segment, and it becomes -1 when the selected segment is removed.
	/// </remarks>
	[BindableProperty(DefaultBindingMode = BindingMode.TwoWay, PropertyChangedMethodName = nameof(OnSelectedIndexPropertyChanged), CoerceValueMethodName = nameof(CoerceSelectedIndex))]
	public partial int SelectedIndex { get; set; } = -1;

	/// <summary>
	/// Gets or sets the color of the text of the segments that are not selected, or <see langword="null"/> for the platform's default color.
	/// </summary>
	[BindableProperty]
	public partial Color? TextColor { get; set; }

	/// <summary>
	/// Gets or sets the color of the text of the selected segment, or <see langword="null"/> for <see cref="TextColor"/> or the platform's default color.
	/// </summary>
	[BindableProperty]
	public partial Color? SelectedTextColor { get; set; }

	/// <summary>
	/// Gets or sets the color of the background of the selected segment, or <see langword="null"/> for the platform's default color.
	/// </summary>
	[BindableProperty]
	public partial Color? SelectedSegmentColor { get; set; }

	// SetValueFromRenderer instead of a local value: a local value would take precedence over the Binding or Style that set SelectedIndex, so later
	// updates of the source or the Style would no longer reach the control, while a value from the handler only stays until another value replaces it
	int ISegmentedControl.SelectedIndex
	{
		get => SelectedIndex;
		set => SetValueFromRenderer(SelectedIndexProperty, value);
	}

	static object CreateDefaultSegments(BindableObject bindable) => Array.Empty<string>();

	static object CoerceSegments(BindableObject bindable, object? value) => value ?? Array.Empty<string>();

	static object CoerceSelectedIndex(BindableObject bindable, object value)
	{
		var segmentedControl = (SegmentedControl)bindable;
		var selectedIndex = (int)value;

		return IsValidSelectedIndex(selectedIndex, segmentedControl.Segments.Count) ? selectedIndex : -1;
	}

	// Segments is empty until it is set, and XAML may set SelectedIndex first
	static bool IsValidSelectedIndex(int selectedIndex, int segmentCount) =>
		selectedIndex >= -1 && (segmentCount is 0 || selectedIndex < segmentCount);

	static void OnSegmentsPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var segmentedControl = (SegmentedControl)bindable;

		if (oldValue is INotifyCollectionChanged oldSegments)
		{
			oldSegments.CollectionChanged -= segmentedControl.segmentsCollectionChangedListener.OnCollectionChanged;
		}

		if (newValue is INotifyCollectionChanged newSegments)
		{
			newSegments.CollectionChanged += segmentedControl.segmentsCollectionChangedListener.OnCollectionChanged;
			segmentedControl.processedNotificationCount = processedNotificationCounts.GetOrCreateValue(newSegments).Value;
		}

		var wasSelectedIndexPending = segmentedControl.IsSelectedIndexPending();
		segmentedControl.knownSegments = [.. segmentedControl.Segments];
		segmentedControl.isSelectedIndexForUnprocessedSegments = false;

		// An empty collection keeps a pending selection, because a bound collection is often assigned before its items are added
		var shouldKeepPendingSelectedIndex = wasSelectedIndexPending && segmentedControl.knownSegments.Length is 0;
		if (!shouldKeepPendingSelectedIndex && segmentedControl.trackedSelectedIndex >= segmentedControl.knownSegments.Length)
		{
			segmentedControl.SetSelectedIndexFromControl(-1);
		}
	}

	static void OnSelectedIndexPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var segmentedControl = (SegmentedControl)bindable;
		segmentedControl.TrackSelectedIndex((int)newValue);
		segmentedControl.weakEventManager.HandleEvent(segmentedControl, new SegmentedControlSelectionChangedEventArgs((int)oldValue, (int)newValue), nameof(SelectionChanged));
	}

	static int GetSelectedIndexAfterCollectionChange(int selectedIndex, int segmentCount, NotifyCollectionChangedEventArgs e)
	{
		var selectedIndexAfterChange = e switch
		{
			{ Action: NotifyCollectionChangedAction.Add, NewStartingIndex: >= 0, NewItems: not null } when e.NewStartingIndex <= selectedIndex
				=> selectedIndex + e.NewItems.Count,
			{ Action: NotifyCollectionChangedAction.Add, NewStartingIndex: >= 0 }
				=> selectedIndex,
			{ Action: NotifyCollectionChangedAction.Remove, OldStartingIndex: >= 0, OldItems: not null }
				=> GetSelectedIndexAfterRemove(selectedIndex, e.OldStartingIndex, e.OldItems.Count),
			{ Action: NotifyCollectionChangedAction.Move, OldStartingIndex: >= 0, NewStartingIndex: >= 0, OldItems: not null }
				=> GetSelectedIndexAfterMove(selectedIndex, e.OldStartingIndex, e.NewStartingIndex, e.OldItems.Count),
			{ Action: NotifyCollectionChangedAction.Replace, OldStartingIndex: >= 0, OldItems: not null, NewItems: not null }
				=> GetSelectedIndexAfterReplace(selectedIndex, e.OldStartingIndex, e.OldItems.Count, e.NewItems.Count),

			// Reset, and a change without indexes, keep the index if it is still a segment, as replacing Segments does
			_ => selectedIndex,
		};

		return selectedIndexAfterChange < segmentCount ? selectedIndexAfterChange : -1;
	}

	static int GetSelectedIndexAfterRemove(int selectedIndex, int removedStartingIndex, int removedCount)
	{
		if (selectedIndex < removedStartingIndex)
		{
			return selectedIndex;
		}

		return selectedIndex < removedStartingIndex + removedCount ? -1 : selectedIndex - removedCount;
	}

	// A replaced segment stays selected when the new range has a segment at its position; the segments after the range follow its new length
	static int GetSelectedIndexAfterReplace(int selectedIndex, int replacedStartingIndex, int oldCount, int newCount)
	{
		if (selectedIndex < replacedStartingIndex)
		{
			return selectedIndex;
		}

		if (selectedIndex >= replacedStartingIndex + oldCount)
		{
			return selectedIndex + newCount - oldCount;
		}

		return selectedIndex - replacedStartingIndex < newCount ? selectedIndex : -1;
	}

	static int GetSelectedIndexAfterMove(int selectedIndex, int oldStartingIndex, int newStartingIndex, int movedCount)
	{
		if (selectedIndex >= oldStartingIndex && selectedIndex < oldStartingIndex + movedCount)
		{
			return newStartingIndex + (selectedIndex - oldStartingIndex);
		}

		var selectedIndexAfterRemove = selectedIndex < oldStartingIndex ? selectedIndex : selectedIndex - movedCount;

		return selectedIndexAfterRemove < newStartingIndex ? selectedIndexAfterRemove : selectedIndexAfterRemove + movedCount;
	}

	// A selected index that is not yet a segment can only have been set while Segments was empty: it waits for its segment to be added
	bool IsSelectedIndexPending() => trackedSelectedIndex >= knownSegments.Length;

	void TrackSelectedIndex(int selectedIndex)
	{
		var queuedIndex = queuedSelectedIndexes.IndexOf(selectedIndex);
		if (queuedIndex >= 0)
		{
			// trackedSelectedIndex already includes this value, and the values queued after it
			queuedSelectedIndexes.RemoveRange(0, queuedIndex + 1);
			if (queuedSelectedIndexes.Count is 0)
			{
				trackedSelectedIndex = selectedIndex;
			}

			return;
		}

		trackedSelectedIndex = selectedIndex;
		isSelectedIndexForUnprocessedSegments = HasUnprocessedNotification() || !Segments.SequenceEqual(knownSegments);
	}

	bool HasUnprocessedNotification() =>
		Segments is INotifyCollectionChanged segments
		&& ReferenceEquals(segments, collectionWithPublishedSelection)
		&& processedNotificationCounts.TryGetValue(segments, out var notificationCount)
		&& notificationCount.Value != processedNotificationCount;

	void PublishSelectedIndexAfterCollectionChange(int selectedIndex)
	{
		var previousCollectionWithPublishedSelection = collectionWithPublishedSelection;
		collectionWithPublishedSelection = Segments as INotifyCollectionChanged;

		try
		{
			SetSelectedIndexFromControl(selectedIndex);
		}
		finally
		{
			collectionWithPublishedSelection = previousCollectionWithPublishedSelection;
		}
	}

	void CountProcessedNotification(INotifyCollectionChanged segments)
	{
		var notificationCount = processedNotificationCounts.GetOrCreateValue(segments);

		// The first control that processes a notification counts it; the others catch up with that count
		if (notificationCount.Value == processedNotificationCount)
		{
			notificationCount.Value++;
		}

		processedNotificationCount = notificationCount.Value;
	}

	// SetValueFromRenderer instead of a local value, so that a OneWay binding or a Style that sets SelectedIndex keeps applying its later values
	void SetSelectedIndexFromControl(int selectedIndex)
	{
		trackedSelectedIndex = selectedIndex;
		isSelectedIndexForUnprocessedSegments = false;

		// Compared with the last queued value, which .NET MAUI applies after the current value: an edit that brings the index back still needs its write
		var lastSelectedIndex = queuedSelectedIndexes.Count > 0 ? queuedSelectedIndexes[^1] : SelectedIndex;
		if (lastSelectedIndex != selectedIndex)
		{
			queuedSelectedIndexes.Add(selectedIndex);
			SetValueFromRenderer(SelectedIndexProperty, selectedIndex);
		}
	}

	// The notification is counted under the collection that the control subscribed to, not under its sender: a collection may raise the event
	// with a null sender, or forward the event of an inner collection with that collection as the sender
	void OnSegmentsCollectionChanged(NotifyCollectionChangedEventArgs e)
	{
		if (Segments is INotifyCollectionChanged segments)
		{
			CountProcessedNotification(segments);
		}

		var wasSelectedIndexPending = IsSelectedIndexPending();
		var wasSelectedIndexForUnprocessedSegments = isSelectedIndexForUnprocessedSegments;
		knownSegments = [.. Segments];
		isSelectedIndexForUnprocessedSegments = false;

		if (!wasSelectedIndexForUnprocessedSegments && !wasSelectedIndexPending && trackedSelectedIndex >= 0)
		{
			var selectedIndexAfterChange = GetSelectedIndexAfterCollectionChange(trackedSelectedIndex, knownSegments.Length, e);
			if (selectedIndexAfterChange != trackedSelectedIndex)
			{
				PublishSelectedIndexAfterCollectionChange(selectedIndexAfterChange);
			}
		}

		Handler?.UpdateValue(nameof(ISegmentedControl.Segments));
	}

	// The app may keep the collection longer than the control, so the collection's event only holds a weak reference to the control
	sealed class SegmentsCollectionChangedListener(SegmentedControl segmentedControl)
	{
		readonly WeakReference<SegmentedControl> segmentedControlReference = new(segmentedControl);

		public void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			if (segmentedControlReference.TryGetTarget(out var target))
			{
				target.OnSegmentsCollectionChanged(e);
			}
			else if (sender is INotifyCollectionChanged segments)
			{
				segments.CollectionChanged -= OnCollectionChanged;
			}
		}
	}
}