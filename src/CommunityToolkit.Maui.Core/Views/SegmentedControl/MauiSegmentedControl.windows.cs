using System.Collections.Specialized;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WApplication = Microsoft.UI.Xaml.Application;
using WCornerRadius = Microsoft.UI.Xaml.CornerRadius;
using WOrientation = Microsoft.UI.Xaml.Controls.Orientation;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The Windows platform view of the SegmentedControl: a row of RadioButtons styled as toggle buttons.
/// </summary>
/// <remarks>
/// WinUI 3 has no segmented control. RadioButtons give each segment the selection semantics that screen readers announce (selected, position in
/// set), and the toggle button style gives them the look of segments.
/// </remarks>
public partial class MauiSegmentedControl : StackPanel
{
	const string toggleButtonStyleKey = "DefaultToggleButtonStyle";
	const double segmentCornerRadius = 4;

	// The toggle button template animates the colors of the selected segment, and of a segment under the pointer, to these theme resources,
	// which override the segment's Background and Foreground: https://learn.microsoft.com/windows/apps/develop/platform/xaml/xaml-styles#per-control-styling
	static readonly string[] unselectedForegroundResourceKeys = ["ToggleButtonForegroundPointerOver", "ToggleButtonForegroundPressed"];
	static readonly string[] selectedForegroundResourceKeys = ["ToggleButtonForegroundChecked", "ToggleButtonForegroundCheckedPointerOver", "ToggleButtonForegroundCheckedPressed"];
	static readonly string[] selectedBackgroundResourceKeys = ["ToggleButtonBackgroundChecked", "ToggleButtonBackgroundCheckedPointerOver", "ToggleButtonBackgroundCheckedPressed"];

	readonly List<RadioButton> segmentButtons = [];

	IReadOnlyList<string> segments = [];
	Color? textColor;
	Color? selectedTextColor;
	Color? selectedSegmentColor;
	bool isUpdatingSegments;
	bool areSegmentsEnabled = true;

	// The segment that takes the focus back once its replacement is loaded; it survives a rebuild that happens before then
	int segmentIndexToFocus = -1;
	FocusState focusStateToRestore;

	/// <summary>
	/// Initializes a new instance of <see cref="MauiSegmentedControl"/>.
	/// </summary>
	public MauiSegmentedControl()
	{
		Orientation = WOrientation.Horizontal;
		Unloaded += OnUnloaded;
	}

	/// <summary>
	/// Occurs when the user selects a segment.
	/// </summary>
	public event EventHandler? SelectedIndexChanged;

	/// <summary>
	/// Gets the index of the selected segment, or -1 when no segment is selected.
	/// </summary>
	public int SelectedIndex { get; private set; } = -1;

	/// <summary>
	/// Gets or sets whether the user can select the segments, including the segments that <see cref="SetSegments(IReadOnlyList{string}, int)"/> creates later. The default is <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// A <see cref="StackPanel"/> is not a <see cref="Control"/>, so it has no enabled state of its own to pass on to its segments.
	/// </remarks>
	public bool AreSegmentsEnabled
	{
		get => areSegmentsEnabled;
		set
		{
			areSegmentsEnabled = value;

			foreach (var segmentButton in segmentButtons)
			{
				segmentButton.IsEnabled = value;
			}
		}
	}

	/// <summary>
	/// Replaces the segments and selects the segment at <paramref name="selectedIndex"/>, or no segment when it is out of range.
	/// </summary>
	/// <param name="segments">The text of each segment, in display order.</param>
	/// <param name="selectedIndex">The index of the selected segment.</param>
	public void SetSegments(IReadOnlyList<string> segments, int selectedIndex)
	{
		SetSegments(segments, selectedIndex, []);
	}

	/// <summary>
	/// Selects the segment at <paramref name="selectedIndex"/>, or no segment when it is out of range.
	/// </summary>
	/// <param name="selectedIndex">The index of the selected segment.</param>
	public void SetSelectedIndex(int selectedIndex)
	{
		isUpdatingSegments = true;

		try
		{
			SelectSegment(selectedIndex);
		}
		finally
		{
			isUpdatingSegments = false;
		}
	}

	/// <summary>
	/// Sets the colors of the segments; a <see langword="null"/> color restores the default color of the toggle button style.
	/// </summary>
	/// <param name="textColor">The color of the text of the segments that are not selected.</param>
	/// <param name="selectedTextColor">The color of the text of the selected segment.</param>
	/// <param name="selectedSegmentColor">The color of the background of the selected segment.</param>
	public void SetColors(Color? textColor, Color? selectedTextColor, Color? selectedSegmentColor)
	{
		if (Equals(this.textColor, textColor) && Equals(this.selectedTextColor, selectedTextColor) && Equals(this.selectedSegmentColor, selectedSegmentColor))
		{
			return;
		}

		this.textColor = textColor;
		this.selectedTextColor = selectedTextColor;
		this.selectedSegmentColor = selectedSegmentColor;

		// A template reads its theme resources only when it is applied, so segments that already have a template need to be created again
		CreateSegmentButtons(SelectedIndex, segments, []);
	}

	internal void SetSegments(IReadOnlyList<string> segments, int selectedIndex, IReadOnlyList<NotifyCollectionChangedEventArgs> changes)
	{
		ArgumentNullException.ThrowIfNull(segments);

		var previousSegments = this.segments;
		this.segments = [.. segments];
		CreateSegmentButtons(selectedIndex, previousSegments, changes);
	}

	static WCornerRadius GetSegmentCornerRadius(int index, int count)
	{
		var leftRadius = index is 0 ? segmentCornerRadius : 0;
		var rightRadius = index == count - 1 ? segmentCornerRadius : 0;

		return new WCornerRadius(leftRadius, rightRadius, rightRadius, leftRadius);
	}

	static void SetResources(FrameworkElement element, IEnumerable<string> resourceKeys, Color color)
	{
		var brush = new SolidColorBrush(color.ToWindowsColor());

		foreach (var resourceKey in resourceKeys)
		{
			element.Resources[resourceKey] = brush;
		}
	}

	void CreateSegmentButtons(int selectedIndex, IReadOnlyList<string> previousSegments, IReadOnlyList<NotifyCollectionChangedEventArgs> changes)
	{
		isUpdatingSegments = true;

		try
		{
			// Rebuilding the segments, also when only the colors change, removes the focused segment: its replacement takes the focus back so that
			// keyboard navigation isn't interrupted
			var focusedSegmentIndex = segmentButtons.FindIndex(static segmentButton => segmentButton.FocusState is not FocusState.Unfocused);
			if (focusedSegmentIndex >= 0)
			{
				segmentIndexToFocus = focusedSegmentIndex;
				focusStateToRestore = segmentButtons[focusedSegmentIndex].FocusState;
			}

			segmentIndexToFocus = SegmentedControlSegments.GetFocusedIndexAfterChanges(previousSegments, segmentIndexToFocus, segments, changes);

			foreach (var segmentButton in segmentButtons)
			{
				segmentButton.Checked -= OnSegmentButtonChecked;
			}

			Children.Clear();
			segmentButtons.Clear();

			var toggleButtonStyle = WApplication.Current?.Resources.TryGetValue(toggleButtonStyleKey, out var resource) is true ? resource as Style : null;

			for (var index = 0; index < segments.Count; index++)
			{
				var segmentButton = new RadioButton
				{
					Content = segments[index],
					CornerRadius = GetSegmentCornerRadius(index, segments.Count),
					IsEnabled = areSegmentsEnabled,
				};

				if (toggleButtonStyle is not null)
				{
					segmentButton.Style = toggleButtonStyle;
				}

				SetSegmentColors(segmentButton);

				AutomationProperties.SetPositionInSet(segmentButton, index + 1);
				AutomationProperties.SetSizeOfSet(segmentButton, segments.Count);

				segmentButton.Checked += OnSegmentButtonChecked;
				segmentButtons.Add(segmentButton);
				Children.Add(segmentButton);
			}

			SelectSegment(selectedIndex);

			if (segmentIndexToFocus >= 0)
			{
				FocusSegmentWhenLoaded();
			}
		}
		finally
		{
			isUpdatingSegments = false;
		}
	}

	void FocusSegmentWhenLoaded()
	{
		var segmentButton = segmentButtons[segmentIndexToFocus];
		if (segmentButton.IsLoaded)
		{
			FocusSegment(segmentButton);
			return;
		}

		segmentButton.Loaded += OnSegmentButtonLoaded;

		void OnSegmentButtonLoaded(object sender, RoutedEventArgs e)
		{
			segmentButton.Loaded -= OnSegmentButtonLoaded;

			// A later rebuild replaced this segment before it was loaded and focuses its own replacement, or the control left the window
			if (segmentIndexToFocus >= 0 && segmentButtons.Contains(segmentButton))
			{
				FocusSegment(segmentButton);
			}
		}
	}

	// A control that leaves the window doesn't give the focus back to a segment when it returns later
	void OnUnloaded(object sender, RoutedEventArgs e) => segmentIndexToFocus = -1;

	void FocusSegment(RadioButton segmentButton)
	{
		segmentButton.Focus(focusStateToRestore);
		segmentIndexToFocus = -1;
	}

	void SelectSegment(int selectedIndex)
	{
		SelectedIndex = selectedIndex >= 0 && selectedIndex < segmentButtons.Count ? selectedIndex : -1;

		for (var index = 0; index < segmentButtons.Count; index++)
		{
			segmentButtons[index].IsChecked = index == SelectedIndex;
		}
	}

	void SetSegmentColors(RadioButton segmentButton)
	{
		if (textColor is not null)
		{
			segmentButton.Foreground = new SolidColorBrush(textColor.ToWindowsColor());
			SetResources(segmentButton, unselectedForegroundResourceKeys, textColor);
		}

		if ((selectedTextColor ?? textColor) is Color selectedSegmentTextColor)
		{
			SetResources(segmentButton, selectedForegroundResourceKeys, selectedSegmentTextColor);
		}

		if (selectedSegmentColor is not null)
		{
			SetResources(segmentButton, selectedBackgroundResourceKeys, selectedSegmentColor);
		}
	}

	void OnSegmentButtonChecked(object sender, RoutedEventArgs e)
	{
		if (isUpdatingSegments || sender is not RadioButton segmentButton)
		{
			return;
		}

		SelectedIndex = segmentButtons.IndexOf(segmentButton);
		SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
	}
}