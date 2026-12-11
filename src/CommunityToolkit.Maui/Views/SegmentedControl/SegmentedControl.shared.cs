using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// A horizontal row of mutually exclusive text segments, of which at most one is selected: a UISegmentedControl on iOS and Mac Catalyst,
/// Material segmented buttons on Android, and toggle buttons on Windows.
/// </summary>
/// <remarks>
/// Use it to switch between a few views or modes, such as Day, Week and Month. <see cref="VisualElement.IsEnabled"/> applies to every segment,
/// including segments that are added while the control is disabled. Each platform's screen reader announces the segments with the semantics of
/// its native control: VoiceOver reads the segments of the UISegmentedControl, TalkBack reads the Material toggle buttons and their checked state,
/// and Narrator reads each segment as a radio button with its selected state and its position in the group.
/// </remarks>
public partial class SegmentedControl : View, ISegmentedControl
{
	readonly WeakEventManager weakEventManager = new();

	// SelectedIndex values that the control has set but .NET MAUI hasn't applied yet: a value set while SelectedIndex is being set, for example by
	// a SelectionChanged handler that edits Segments, waits in a queue
	readonly List<int> queuedSelectedIndexes = [];

	// The segments as they were after the last notification the control processed (a SelectionChanged handler can queue more notifications, which
	// the collection's items already include), and the selection as an index of these segments, which includes the queued values
	string[] knownSegments = [];
	int trackedSelectedIndex = -1;
	int processedNotificationNumber;

	// A CollectionChanged handler of the app that runs before the notifier can give this control the collection after a change that the notifier
	// then delivers to it: its items already include that change
	bool hasRegisteredSinceLastNotification;

	// The selection moved by the notifications of a batch, published after the last one so that the index is valid for the live collection
	bool hasSelectionToPublish;

	// Another control that shares the collection and a TwoWay source, or a CollectionChanged handler of the app, can set SelectedIndex for
	// notifications that this control hasn't processed yet; that index already refers to the changed collection, so this control doesn't move
	// it again when it processes the notifications up to that number
	int? notificationNumberReflectedBySelectedIndex;

#if ANDROID
	AppThemeChangedSubscription? appThemeChangedSubscription;
#endif

	/// <summary>
	/// Occurs when <see cref="SelectedIndex"/> changes, whether the user selected a segment, the app set it, or a change of <see cref="Segments"/>
	/// moved or removed the selected segment.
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
	/// A <see cref="INotifyCollectionChanged.CollectionChanged"/> handler that subscribed before any SegmentedControl, and gives the collection or
	/// a new <see cref="SelectedIndex"/> to a SegmentedControl, runs before the control learns about the change. The control then tells that the
	/// change is already included from the text of the segments, which a move between segments with the same text doesn't change: dispatch such
	/// an assignment.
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
	/// arrive, selects its segment once the segments are set or added. When segments are inserted, removed, moved or replaced, the index follows the
	/// selected segment, and it becomes -1 when the selected segment is removed.
	/// <para>
	/// Like the native controls, the control keeps a segment selected when the user taps it again. Set <see cref="SelectedIndex"/> to -1 to clear
	/// the selection.
	/// </para>
	/// <para>
	/// A segment that the user selects, or a change the control makes to follow the selected segment, doesn't replace a <see cref="BindingMode.OneWay"/>
	/// binding or a <see cref="Microsoft.Maui.Controls.Style"/> that sets <see cref="SelectedIndex"/>: their later values still apply.
	/// </para>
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
			SegmentsNotifier.Unregister(oldSegments, segmentedControl);
		}

		if (newValue is INotifyCollectionChanged newSegments)
		{
			segmentedControl.processedNotificationNumber = SegmentsNotifier.Register(newSegments, segmentedControl);
			segmentedControl.hasRegisteredSinceLastNotification = true;
		}

		if (segmentedControl.Handler is SegmentedControlHandler segmentedControlHandler)
		{
			segmentedControlHandler.RecordSegmentsReplacement();
		}

		var wasSelectedIndexPending = segmentedControl.IsSelectedIndexPending();
		segmentedControl.knownSegments = [.. segmentedControl.Segments];
		segmentedControl.notificationNumberReflectedBySelectedIndex = null;
		segmentedControl.hasSelectionToPublish = false;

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

	// Reset, and a change without indexes, keep the index if it is still a segment, as replacing Segments does
	// A change that leaves the same labels, such as a move between equal labels, can't tell whether a snapshot already includes it
	static bool DoesCollectionChangeChangeTheSegments(string[] segments, NotifyCollectionChangedEventArgs e)
	{
		switch (e)
		{
			case { Action: NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove }:
				return true;

			case { Action: NotifyCollectionChangedAction.Replace, OldItems: not null, NewItems: not null }:
				return e.OldItems.Count != e.NewItems.Count || !e.OldItems.Cast<object?>().SequenceEqual(e.NewItems.Cast<object?>());

			case { Action: NotifyCollectionChangedAction.Move, OldStartingIndex: >= 0, NewStartingIndex: >= 0, OldItems: not null }:
				List<string> segmentsAfterMove = [.. segments];
				var movedCount = Math.Min(e.OldItems.Count, segmentsAfterMove.Count - e.OldStartingIndex);
				if (movedCount <= 0 || e.NewStartingIndex > segmentsAfterMove.Count - movedCount)
				{
					return false;
				}

				var movedSegments = segmentsAfterMove.GetRange(e.OldStartingIndex, movedCount);
				segmentsAfterMove.RemoveRange(e.OldStartingIndex, movedCount);
				segmentsAfterMove.InsertRange(e.NewStartingIndex, movedSegments);
				return !segmentsAfterMove.SequenceEqual(segments);

			default:
				return false;
		}
	}

	static int GetSelectedIndexAfterCollectionChange(int selectedIndex, int segmentCount, NotifyCollectionChangedEventArgs e)
	{
		var selectedIndexAfterChange = SegmentedControlSegments.GetIndexAfterCollectionChange(selectedIndex, e) ?? selectedIndex;

		return selectedIndexAfterChange < segmentCount ? selectedIndexAfterChange : -1;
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

		// A SelectedIndex set by the app, or by another control that shares a TwoWay source, refers to the live items, which include the
		// notifications that this control hasn't processed yet: the ones the notifier has numbered, and one that it hasn't received yet because a
		// CollectionChanged handler of the app runs before it. This control doesn't move the index again for them.
		if (Segments is INotifyCollectionChanged segments
			&& SegmentsNotifier.TryGetLatestNotificationNumber(segments, out var latestNotificationNumber)
			&& latestNotificationNumber > processedNotificationNumber)
		{
			notificationNumberReflectedBySelectedIndex = latestNotificationNumber;
		}
		else if (!Segments.SequenceEqual(knownSegments))
		{
			notificationNumberReflectedBySelectedIndex = processedNotificationNumber + 1;
		}
		else
		{
			notificationNumberReflectedBySelectedIndex = null;
		}
	}

	// SetValueFromRenderer instead of a local value, so that a OneWay binding or a Style that sets SelectedIndex keeps applying its later values
	void SetSelectedIndexFromControl(int selectedIndex)
	{
		trackedSelectedIndex = selectedIndex;
		notificationNumberReflectedBySelectedIndex = null;
		hasSelectionToPublish = false;

		// Compared with the last queued value, which .NET MAUI applies after the current value: an edit that brings the index back still needs its write
		var lastSelectedIndex = queuedSelectedIndexes.Count > 0 ? queuedSelectedIndexes[^1] : SelectedIndex;
		if (lastSelectedIndex != selectedIndex)
		{
			queuedSelectedIndexes.Add(selectedIndex);
			SetValueFromRenderer(SelectedIndexProperty, selectedIndex);
		}
	}

	void OnSegmentsCollectionChanged(INotifyCollectionChanged segments, NotifyCollectionChangedEventArgs e, int notificationNumber, string[] segmentsAfterChange, SegmentsNotifier notifier)
	{
		// A SelectionChanged handler that ran earlier in this notification replaced the segments, or the control registered after the notifier
		// had queued this notification, which its items already include
		if (!ReferenceEquals(Segments, segments) || notificationNumber <= processedNotificationNumber)
		{
			return;
		}

		var isChangeAlreadyIncluded = hasRegisteredSinceLastNotification
			&& notificationNumber == processedNotificationNumber + 1
			&& segmentsAfterChange.SequenceEqual(knownSegments)
			&& DoesCollectionChangeChangeTheSegments(knownSegments, e);
		hasRegisteredSinceLastNotification = false;
		processedNotificationNumber = notificationNumber;

		// Recorded first: a SelectionChanged handler that runs during this notification can change the collection again, after this change
		if (!isChangeAlreadyIncluded && Handler is SegmentedControlHandler segmentedControlHandler)
		{
			segmentedControlHandler.RecordSegmentsChange(e, segmentsAfterChange);
		}

		var doesSelectedIndexReflectThisNotification = notificationNumberReflectedBySelectedIndex >= notificationNumber;
		if (notificationNumberReflectedBySelectedIndex <= notificationNumber)
		{
			notificationNumberReflectedBySelectedIndex = null;
		}

		var wasSelectedIndexPending = IsSelectedIndexPending();
		knownSegments = segmentsAfterChange;

		if (!isChangeAlreadyIncluded && !doesSelectedIndexReflectThisNotification && !wasSelectedIndexPending && trackedSelectedIndex >= 0)
		{
			var selectedIndexAfterChange = GetSelectedIndexAfterCollectionChange(trackedSelectedIndex, knownSegments.Length, e);
			hasSelectionToPublish |= selectedIndexAfterChange != trackedSelectedIndex;
			trackedSelectedIndex = selectedIndexAfterChange;
		}

		if (hasSelectionToPublish && !notifier.HasQueuedNotifications)
		{
			SetSelectedIndexFromControl(trackedSelectedIndex);
		}

		// The live items already include the queued notifications: the platform view is rebuilt once, after the last one, so that the focus follows
		// all of their changes. Checked after publishing, because a SelectionChanged handler can queue another notification.
		if (!notifier.HasQueuedNotifications)
		{
			Handler?.UpdateValue(nameof(ISegmentedControl.Segments));
		}
	}

#if ANDROID
	/// <inheritdoc/>
	protected override void OnHandlerChanged()
	{
		base.OnHandlerChanged();

		appThemeChangedSubscription?.Dispose();
		appThemeChangedSubscription = Handler is SegmentedControlHandler ? new AppThemeChangedSubscription(this) : null;
	}

	// Android segments take the colors of the theme when they are created, and the Core handler can't see the app's theme, which only
	// Application knows. Application's RequestedThemeChanged holds its handlers weakly, so appThemeChangedSubscription keeps this alive;
	// the subscription holds the control weakly, so the app-wide event can never keep the control alive.
	sealed class AppThemeChangedSubscription : IDisposable
	{
		readonly WeakReference<SegmentedControl> segmentedControlReference;
		readonly Application? application = Application.Current;

		public AppThemeChangedSubscription(SegmentedControl segmentedControl)
		{
			segmentedControlReference = new WeakReference<SegmentedControl>(segmentedControl);

			if (application is not null)
			{
				application.RequestedThemeChanged += OnRequestedThemeChanged;
			}
		}

		public void Dispose()
		{
			if (application is not null)
			{
				application.RequestedThemeChanged -= OnRequestedThemeChanged;
			}
		}

		void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e)
		{
			if (segmentedControlReference.TryGetTarget(out var segmentedControl))
			{
				(segmentedControl.Handler as SegmentedControlHandler)?.OnAppThemeChanged();
			}
			else
			{
				Dispose();
			}
		}
	}
#endif

	// One subscription for each collection, shared by the controls that show it. It numbers the notifications, so that a control can tell
	// whether it has processed the one for which another control publishes its moved selection, even when the change doesn't change the labels
	// (a move between equal labels). A second subscriber would keep ObservableCollection from allowing a SelectionChanged handler of a lone
	// control to change the collection during the notification. The app may keep the collection longer than the controls, so the notifier only
	// holds weak references to them, and it unsubscribes when the last one leaves.
	sealed class SegmentsNotifier
	{
		static readonly ConditionalWeakTable<INotifyCollectionChanged, SegmentsNotifier> notifiers = new();

		readonly WeakReference<INotifyCollectionChanged> segmentsReference;
		readonly List<WeakReference<SegmentedControl>> segmentedControlReferences = [];

		// A SelectionChanged handler can change the collection while the notifier delivers a notification: the controls get that change after the
		// current one, in the order the collection raised them
		readonly Queue<(NotifyCollectionChangedEventArgs Change, int NotificationNumber, string[] SegmentsAfterChange)> pendingNotifications = new();

		int notificationNumber;
		bool isDeliveringNotifications;

		SegmentsNotifier(INotifyCollectionChanged segments)
		{
			segmentsReference = new(segments);
			segments.CollectionChanged += OnCollectionChanged;
		}

		// A SelectionChanged handler of a control that got the current notification can queue another one, which the collection's items include
		public bool HasQueuedNotifications => pendingNotifications.Count > 0;

		// Returns the number of the last notification, which the collection's items already include
		public static int Register(INotifyCollectionChanged segments, SegmentedControl segmentedControl)
		{
			var notifier = notifiers.GetValue(segments, static segments => new SegmentsNotifier(segments));
			notifier.segmentedControlReferences.Add(new(segmentedControl));

			return notifier.notificationNumber;
		}

		public static bool TryGetLatestNotificationNumber(INotifyCollectionChanged segments, out int latestNotificationNumber)
		{
			latestNotificationNumber = notifiers.TryGetValue(segments, out var notifier) ? notifier.notificationNumber : 0;
			return notifier is not null;
		}

		public static void Unregister(INotifyCollectionChanged segments, SegmentedControl segmentedControl)
		{
			if (!notifiers.TryGetValue(segments, out var notifier))
			{
				return;
			}

			notifier.segmentedControlReferences.RemoveAll(reference => !reference.TryGetTarget(out var target) || ReferenceEquals(target, segmentedControl));
			if (notifier.segmentedControlReferences.Count is 0)
			{
				notifier.Unsubscribe(segments);
			}
		}

		bool IsCurrentNotifier(INotifyCollectionChanged segments) => notifiers.TryGetValue(segments, out var notifier) && ReferenceEquals(notifier, this);

		void Unsubscribe(INotifyCollectionChanged segments)
		{
			segments.CollectionChanged -= OnCollectionChanged;

			// A control that left during a delivery and came back has a new notifier, which stays
			if (IsCurrentNotifier(segments))
			{
				notifiers.Remove(segments);
			}
		}

		void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			if (!segmentsReference.TryGetTarget(out var segments))
			{
				return;
			}

			// The items now include this change and none of the changes that a SelectionChanged handler may queue after it
			string[] segmentsAfterChange = segments is IEnumerable<string> items ? [.. items] : [];
			pendingNotifications.Enqueue((e, ++notificationNumber, segmentsAfterChange));
			if (isDeliveringNotifications)
			{
				return;
			}

			isDeliveringNotifications = true;

			try
			{
				while (pendingNotifications.TryDequeue(out var pendingNotification))
				{
					if (!TryDeliverNotification(segments, pendingNotification.Change, pendingNotification.NotificationNumber, pendingNotification.SegmentsAfterChange))
					{
						pendingNotifications.Clear();
						Unsubscribe(segments);
					}
				}
			}
			finally
			{
				isDeliveringNotifications = false;
			}
		}

		bool TryDeliverNotification(INotifyCollectionChanged segments, NotifyCollectionChangedEventArgs e, int deliveredNotificationNumber, string[] segmentsAfterChange)
		{
			List<SegmentedControl> segmentedControls = [];
			segmentedControlReferences.RemoveAll(reference =>
			{
				if (!reference.TryGetTarget(out var segmentedControl))
				{
					return true;
				}

				segmentedControls.Add(segmentedControl);
				return false;
			});

			if (segmentedControls.Count is 0)
			{
				return false;
			}

			foreach (var segmentedControl in segmentedControls)
			{
				// A SelectionChanged handler can make the controls leave the collection and come back, to a new notifier, which numbers its own
				// notifications: this one stops delivering
				if (!IsCurrentNotifier(segments))
				{
					return false;
				}

				segmentedControl.OnSegmentsCollectionChanged(segments, e, deliveredNotificationNumber, segmentsAfterChange, this);
			}

			return true;
		}
	}
}