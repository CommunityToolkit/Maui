using CommunityToolkit.Maui.Core.Views;
using Microsoft.Maui.Handlers;
#if ANDROID || IOS || MACCATALYST || WINDOWS
using PlatformView = CommunityToolkit.Maui.Core.Views.MauiRangeSlider;
#else
using PlatformView = System.Object;
#endif

namespace CommunityToolkit.Maui.Core.Handlers;

/// <summary>
/// Handler of the toolkit's RangeSlider: Material's RangeSlider on Android, and a view with two native sliders on iOS, Mac Catalyst and Windows.
/// </summary>
public partial class RangeSliderHandler : ViewHandler<IRangeSlider, PlatformView>
{
	/// <summary>
	/// <see cref="PropertyMapper"/> for the RangeSlider.
	/// </summary>
	public static readonly IPropertyMapper<IRangeSlider, RangeSliderHandler> RangeSliderMapper = new PropertyMapper<IRangeSlider, RangeSliderHandler>(ViewMapper)
	{
		[nameof(IRangeSlider.Minimum)] = MapRange,
		[nameof(IRangeSlider.Maximum)] = MapRange,
		[nameof(IRangeSlider.StepSize)] = MapRange,
		[nameof(IRangeSlider.LowerValue)] = MapRange,
		[nameof(IRangeSlider.UpperValue)] = MapRange,
		[nameof(IRangeSlider.TrackColor)] = MapTrackColor,
		[nameof(IRangeSlider.SelectedRangeColor)] = MapSelectedRangeColor,
		[nameof(IRangeSlider.LowerThumbColor)] = MapThumbColors,
		[nameof(IRangeSlider.UpperThumbColor)] = MapThumbColors,
		[nameof(IRangeSlider.TrackThickness)] = MapTrackShapes,
		[nameof(IRangeSlider.SelectedRangeThickness)] = MapTrackShapes,
		[nameof(IRangeSlider.TrackCornerRadius)] = MapTrackShapes,
		[nameof(IRangeSlider.SelectedRangeCornerRadius)] = MapTrackShapes,
		[nameof(IRangeSlider.LowerThumbDescription)] = MapThumbDescriptions,
		[nameof(IRangeSlider.UpperThumbDescription)] = MapThumbDescriptions,
		[nameof(IView.Semantics)] = MapSemantics,
		[nameof(IView.IsEnabled)] = MapIsEnabled,
	};

	/// <summary>
	/// <see cref="CommandMapper"/> for the RangeSlider.
	/// </summary>
	public static readonly CommandMapper<IRangeSlider, RangeSliderHandler> RangeSliderCommandMapper = new(ViewCommandMapper)
	{
#if WINDOWS
		[nameof(IView.Focus)] = MapFocus,
		[nameof(IView.Unfocus)] = MapUnfocus,
#endif
	};

	/// <summary>
	/// Initializes a new instance of <see cref="RangeSliderHandler"/>.
	/// </summary>
	/// <param name="mapper">Custom instance of <see cref="PropertyMapper"/>; when it is <see langword="null"/>, <see cref="RangeSliderMapper"/> is used.</param>
	/// <param name="commandMapper">Custom instance of <see cref="CommandMapper"/>; when it is <see langword="null"/>, <see cref="RangeSliderCommandMapper"/> is used.</param>
	public RangeSliderHandler(IPropertyMapper? mapper, CommandMapper? commandMapper)
		: base(mapper ?? RangeSliderMapper, commandMapper ?? RangeSliderCommandMapper)
	{
	}

	/// <summary>
	/// Initializes a new instance of <see cref="RangeSliderHandler"/>.
	/// </summary>
	public RangeSliderHandler() : this(RangeSliderMapper, RangeSliderCommandMapper)
	{
	}

	internal RangeSliderUserInput UserInput { get; } = new();

	/// <summary>
	/// Shows <see cref="IRangeSlider.Minimum"/>, <see cref="IRangeSlider.Maximum"/>, <see cref="IRangeSlider.StepSize"/> and both values together: any one of them alone can be an invalid state for the platform view.
	/// </summary>
	/// <param name="handler">An instance of <see cref="RangeSliderHandler"/>.</param>
	/// <param name="view">An instance of <see cref="IRangeSlider"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapRange(RangeSliderHandler handler, IRangeSlider view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		// The handler shows the range once, after it has written both of the user's values
		if (!handler.UserInput.IsWritingValues)
		{
			handler.UpdateRange(view);
		}
	}

	/// <summary>
	/// Applies <see cref="IRangeSlider.TrackColor"/> to the platform view.
	/// </summary>
	/// <param name="handler">An instance of <see cref="RangeSliderHandler"/>.</param>
	/// <param name="view">An instance of <see cref="IRangeSlider"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapTrackColor(RangeSliderHandler handler, IRangeSlider view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateTracks(view);
	}

	/// <summary>
	/// Applies <see cref="IRangeSlider.SelectedRangeColor"/> to the platform view.
	/// </summary>
	/// <param name="handler">An instance of <see cref="RangeSliderHandler"/>.</param>
	/// <param name="view">An instance of <see cref="IRangeSlider"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapSelectedRangeColor(RangeSliderHandler handler, IRangeSlider view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateTracks(view);
	}

	/// <summary>
	/// Applies both thumb colors together: on Android only the pair decides whether Material can draw them.
	/// </summary>
	/// <param name="handler">An instance of <see cref="RangeSliderHandler"/>.</param>
	/// <param name="view">An instance of <see cref="IRangeSlider"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapThumbColors(RangeSliderHandler handler, IRangeSlider view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateThumbColors(view);
	}

	/// <summary>
	/// Applies the track's thicknesses and corner radii together, because each one's fallback depends on the others.
	/// </summary>
	/// <param name="handler">An instance of <see cref="RangeSliderHandler"/>.</param>
	/// <param name="view">An instance of <see cref="IRangeSlider"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapTrackShapes(RangeSliderHandler handler, IRangeSlider view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateTracks(view);

		// A thicker track makes the control higher
		view.InvalidateMeasure();
	}

	/// <summary>
	/// Names both thumbs for screen readers, from <see cref="IRangeSlider.LowerThumbDescription"/>, <see cref="IRangeSlider.UpperThumbDescription"/> and the semantic description.
	/// </summary>
	/// <param name="handler">An instance of <see cref="RangeSliderHandler"/>.</param>
	/// <param name="view">An instance of <see cref="IRangeSlider"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapThumbDescriptions(RangeSliderHandler handler, IRangeSlider view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateSemantics(view);
	}

	/// <summary>
	/// Gives screen readers <see cref="IView.Semantics"/> on both thumbs.
	/// </summary>
	/// <param name="handler">An instance of <see cref="RangeSliderHandler"/>.</param>
	/// <param name="view">An instance of <see cref="IRangeSlider"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapSemantics(RangeSliderHandler handler, IRangeSlider view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		handler.UpdateSemantics(view);
	}

	/// <summary>
	/// Enables or disables the platform view, following <see cref="IView.IsEnabled"/>.
	/// </summary>
	/// <param name="handler">An instance of <see cref="RangeSliderHandler"/>.</param>
	/// <param name="view">An instance of <see cref="IRangeSlider"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="handler"/> or <paramref name="view"/> is <see langword="null"/>.</exception>
	public static void MapIsEnabled(RangeSliderHandler handler, IRangeSlider view)
	{
		ArgumentNullException.ThrowIfNull(handler);
		ArgumentNullException.ThrowIfNull(view);

		// First, because a disabled platform view can ignore what ends a drag
		handler.UpdateIsEnabled(view);
		ViewHandler.MapIsEnabled(handler, view);
	}

	partial void UpdateRange(IRangeSlider view);

	partial void UpdateTracks(IRangeSlider view);

	partial void UpdateThumbColors(IRangeSlider view);

	partial void UpdateSemantics(IRangeSlider view);

	partial void UpdateIsEnabled(IRangeSlider view);
}