using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Maui.Core;

namespace CommunityToolkit.Maui.Views;

/// <summary>
/// A horizontal row of mutually exclusive text segments, of which at most one is selected: a UISegmentedControl on iOS and Mac Catalyst,
/// Material segmented buttons on Android, and toggle buttons on Windows.
/// </summary>
public partial class SegmentedControl : View, ISegmentedControl
{
	readonly WeakEventManager weakEventManager = new();
	readonly SegmentsCollectionChangedListener segmentsCollectionChangedListener;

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
	/// once it has segments, is converted to -1. A value set before <see cref="Segments"/>, as XAML may do, selects its segment once the segments are set.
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
		}

		segmentedControl.ClearSelectedIndexIfItIsNotASegment();
	}

	static void OnSelectedIndexPropertyChanged(BindableObject bindable, object oldValue, object newValue)
	{
		var segmentedControl = (SegmentedControl)bindable;
		segmentedControl.weakEventManager.HandleEvent(segmentedControl, new SegmentedControlSelectionChangedEventArgs((int)oldValue, (int)newValue), nameof(SelectionChanged));
	}

	void ClearSelectedIndexIfItIsNotASegment()
	{
		if (SelectedIndex >= Segments.Count)
		{
			SelectedIndex = -1;
		}
	}

	void OnSegmentsCollectionChanged()
	{
		ClearSelectedIndexIfItIsNotASegment();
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
				target.OnSegmentsCollectionChanged();
			}
			else if (sender is INotifyCollectionChanged segments)
			{
				segments.CollectionChanged -= OnCollectionChanged;
			}
		}
	}
}
