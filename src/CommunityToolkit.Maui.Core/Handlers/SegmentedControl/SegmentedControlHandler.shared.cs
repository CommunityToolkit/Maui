using System.Collections.Specialized;
using CommunityToolkit.Maui.Core.Views;
using Microsoft.Maui.Handlers;
#if IOS || MACCATALYST
using PlatformView = UIKit.UISegmentedControl;
#elif ANDROID
using PlatformView = Google.Android.Material.Button.MaterialButtonToggleGroup;
#elif WINDOWS
using PlatformView = CommunityToolkit.Maui.Core.Views.MauiSegmentedControl;
#else
using PlatformView = System.Object;
#endif

namespace CommunityToolkit.Maui.Core.Handlers;

/// <summary>
/// Handler of the toolkit's SegmentedControl: a UISegmentedControl on iOS and Mac Catalyst, a Material MaterialButtonToggleGroup on Android,
/// and a group of RadioButtons styled as toggle buttons on Windows.
/// </summary>
public partial class SegmentedControlHandler : ViewHandler<ISegmentedControl, PlatformView>
{
	/// <summary>
	/// <see cref="PropertyMapper"/> for the SegmentedControl.
	/// </summary>
	public static readonly IPropertyMapper<ISegmentedControl, SegmentedControlHandler> SegmentedControlMapper = new PropertyMapper<ISegmentedControl, SegmentedControlHandler>(ViewMapper)
	{
		// Segments is mapped first because rebuilding the platform segments resets their selection and their colors
		[nameof(ISegmentedControl.Segments)] = MapSegments,
		[nameof(ISegmentedControl.SelectedIndex)] = MapSelectedIndex,
		[nameof(ISegmentedControl.TextColor)] = MapTextColor,
		[nameof(ISegmentedControl.SelectedTextColor)] = MapSelectedTextColor,
		[nameof(ISegmentedControl.SelectedSegmentColor)] = MapSelectedSegmentColor,
		[nameof(IView.IsEnabled)] = MapIsEnabled,
	};

	/// <summary>
	/// <see cref="CommandMapper"/> for the SegmentedControl.
	/// </summary>
	public static readonly CommandMapper<ISegmentedControl, SegmentedControlHandler> SegmentedControlCommandMapper = new(ViewCommandMapper);

#if ANDROID || WINDOWS
	// The collection changes since the platform segments were last rebuilt, through which the focus follows the focused segment
	readonly List<SegmentsChange> segmentsChanges = [];

	// The platform segments still show a replaced collection, to which the changes of the new collection don't apply
	bool wereSegmentsReplaced;
#endif

	/// <summary>
	/// Initializes a new instance of <see cref="SegmentedControlHandler"/>.
	/// </summary>
	/// <param name="mapper">Custom instance of <see cref="PropertyMapper"/>; when it is <see langword="null"/>, <see cref="SegmentedControlMapper"/> is used.</param>
	/// <param name="commandMapper">Custom instance of <see cref="CommandMapper"/>; when it is <see langword="null"/>, <see cref="SegmentedControlCommandMapper"/> is used.</param>
	public SegmentedControlHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
		: base(mapper ?? SegmentedControlMapper, commandMapper ?? SegmentedControlCommandMapper)
	{
	}

	/// <summary>
	/// Initializes a new instance of <see cref="SegmentedControlHandler"/>.
	/// </summary>
	public SegmentedControlHandler() : this(SegmentedControlMapper, SegmentedControlCommandMapper)
	{
	}

	/// <summary>
	/// Rebuilds the platform segments from <see cref="ISegmentedControl.Segments"/>.
	/// </summary>
	/// <param name="handler">An instance of <see cref="SegmentedControlHandler"/>.</param>
	/// <param name="view">An instance of <see cref="ISegmentedControl"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapSegments(SegmentedControlHandler handler, ISegmentedControl view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateSegments(view);

		// The platform measures the control from its segments, so new segments change its size
		view.InvalidateMeasure();
	}

	/// <summary>
	/// Selects the platform segment at <see cref="ISegmentedControl.SelectedIndex"/>, or no segment when it is out of range.
	/// </summary>
	/// <param name="handler">An instance of <see cref="SegmentedControlHandler"/>.</param>
	/// <param name="view">An instance of <see cref="ISegmentedControl"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapSelectedIndex(SegmentedControlHandler handler, ISegmentedControl view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateSelectedIndex(view);
	}

	/// <summary>
	/// Applies <see cref="ISegmentedControl.TextColor"/> to the platform segments.
	/// </summary>
	/// <param name="handler">An instance of <see cref="SegmentedControlHandler"/>.</param>
	/// <param name="view">An instance of <see cref="ISegmentedControl"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapTextColor(SegmentedControlHandler handler, ISegmentedControl view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateColors(view);
	}

	/// <summary>
	/// Applies <see cref="ISegmentedControl.SelectedTextColor"/> to the platform segments.
	/// </summary>
	/// <param name="handler">An instance of <see cref="SegmentedControlHandler"/>.</param>
	/// <param name="view">An instance of <see cref="ISegmentedControl"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapSelectedTextColor(SegmentedControlHandler handler, ISegmentedControl view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateColors(view);
	}

	/// <summary>
	/// Applies <see cref="ISegmentedControl.SelectedSegmentColor"/> to the platform segments.
	/// </summary>
	/// <param name="handler">An instance of <see cref="SegmentedControlHandler"/>.</param>
	/// <param name="view">An instance of <see cref="ISegmentedControl"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapSelectedSegmentColor(SegmentedControlHandler handler, ISegmentedControl view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateColors(view);
	}

	/// <summary>
	/// Enables or disables the platform view and each of its segments, following <see cref="IView.IsEnabled"/>.
	/// </summary>
	/// <param name="handler">An instance of <see cref="SegmentedControlHandler"/>.</param>
	/// <param name="view">An instance of <see cref="ISegmentedControl"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapIsEnabled(SegmentedControlHandler handler, ISegmentedControl view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		ViewHandler.MapIsEnabled(handler, view);

		// The Android and Windows segments are child views, which the platform view's enabled state doesn't reach
		handler.UpdateIsEnabled(view);
	}

	static bool IsInRange(int index, int count) => index >= 0 && index < count;

	internal void RecordSegmentsChange(NotifyCollectionChangedEventArgs e, IReadOnlyList<string> segmentsAfterChange)
	{
#if ANDROID || WINDOWS
		if (!wereSegmentsReplaced)
		{
			segmentsChanges.Add(new(e, segmentsAfterChange));
		}
#endif
	}

	internal void OnAppThemeChanged() => RebuildSegmentsForAppTheme();

	// A new Segments collection replaces the segments without collection changes, so the changes of the previous collection no longer apply
	internal void RecordSegmentsReplacement()
	{
#if ANDROID || WINDOWS
		segmentsChanges.Clear();
		wereSegmentsReplaced = true;
#endif
	}

#if ANDROID || WINDOWS
	SegmentsChange[] TakeSegmentsChanges()
	{
		SegmentsChange[] changes = [.. segmentsChanges];
		segmentsChanges.Clear();
		wereSegmentsReplaced = false;

		return changes;
	}
#endif

	partial void UpdateSegments(ISegmentedControl view);

	partial void UpdateSelectedIndex(ISegmentedControl view);

	partial void UpdateColors(ISegmentedControl view);

	partial void RebuildSegmentsForAppTheme();

	partial void UpdateIsEnabled(ISegmentedControl view);
}