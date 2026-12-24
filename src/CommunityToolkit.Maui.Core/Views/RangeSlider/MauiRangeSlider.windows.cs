using System.Numerics;
using Microsoft.Maui.Platform;
using Microsoft.UI.Composition;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;
using WAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WCornerRadius = Microsoft.UI.Xaml.CornerRadius;
using WFlowDirection = Microsoft.UI.Xaml.FlowDirection;
using WGrid = Microsoft.UI.Xaml.Controls.Grid;
using WPoint = Windows.Foundation.Point;
using WRect = Windows.Foundation.Rect;
using WRectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using WSize = Windows.Foundation.Size;
using WSlider = Microsoft.UI.Xaml.Controls.Slider;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
using WThumb = Microsoft.UI.Xaml.Controls.Primitives.Thumb;
using WVisualStateManager = Microsoft.UI.Xaml.VisualStateManager;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The Windows platform view of the RangeSlider: a Grid that hosts two native sliders.
/// </summary>
public partial class MauiRangeSlider : WGrid
{
	const VirtualKey plusKey = (VirtualKey)187;
	const VirtualKey minusKey = (VirtualKey)189;

	// The sizes of WinUI's Slider template, for the time before it is applied
	const double templateThumbWidth = 18;
	const double templateTrackHeight = 4;

	// WinUI rounds a slider's value to multiples of its StepFrequency, counted from zero instead of from the minimum
	const double nativeStepsPerRange = 1_000_000;

	static readonly string[] trackColorKeys = ["SliderTrackFill", "SliderTrackFillPointerOver", "SliderTrackFillPressed"];
	static readonly string[] selectedRangeColorKeys = ["SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed"];
	static readonly string[] thumbColorKeys = ["SliderThumbBackground", "SliderThumbBackgroundPointerOver", "SliderThumbBackgroundPressed"];
	static readonly string[] trackThicknessKeys = ["SliderTrackThemeHeight"];

	readonly ThumbSlider lowerSlider = new();
	readonly ThumbSlider upperSlider = new();

	RangeSliderValues values = new(RangeSliderDefaults.Minimum, RangeSliderDefaults.Maximum, null, RangeSliderDefaults.Minimum, RangeSliderDefaults.Maximum);
	RangeSliderDrag? drag;
	RectangleClip? selectedRangeClip;
	uint draggingPointerId;
	bool isUpdatingSliders;

	double? trackThickness;
	double? selectedRangeThickness;
	double? trackCornerRadius;
	double? selectedRangeCornerRadius;

	/// <summary>
	/// Initializes a new instance of <see cref="MauiRangeSlider"/>.
	/// </summary>
	public MauiRangeSlider()
	{
		// The order is the Tab order, and the upper slider's track must not be drawn over the lower thumb
		Canvas.SetZIndex(lowerSlider, 1);
		Children.Add(lowerSlider);
		Children.Add(upperSlider);

		// Touch drags the thumb instead of scrolling the page
		ManipulationMode = ManipulationModes.None;

		// .NET MAUI clears the background of a view that has none, and a Grid without one gets no pointer
		KeepTakingThePointer();
		RegisterPropertyChangedCallback(BackgroundProperty, static (sender, _) => ((MauiRangeSlider)sender).KeepTakingThePointer());

		SetUpSlider(lowerSlider, true);
		SetUpSlider(upperSlider, false);

		lowerSlider.HandleTemplateApplied = () =>
		{
			lowerSlider.TrackRect?.Opacity = 0;
			lowerSlider.DecreaseRect?.Opacity = 0;
			MoveFocusRingToThumb(lowerSlider);
			lowerSlider.HorizontalThumb?.SizeChanged += (_, _) => UpdateSelectedRangeStart();
		};
		upperSlider.HandleTemplateApplied = () =>
		{
			MoveFocusRingToThumb(upperSlider);
			ApplyTrackShapes();

			// The track's native height is known only after a layout, and it changes with high contrast
			upperSlider.TrackRect?.SizeChanged += (_, e) =>
			{
				if (e.NewSize.Height != e.PreviousSize.Height)
				{
					ApplyTrackShapes();
				}
			};
		};

		SizeChanged += (_, _) => UpdateSelectedRangeStart();
		PointerPressed += OnPointerPressed;
		PointerMoved += OnPointerMoved;
		PointerReleased += OnPointerReleased;
		PointerCanceled += (_, e) => CancelDragOfPointer(e);
		PointerCaptureLost += (_, e) => CancelDragOfPointer(e);
		PointerExited += (_, _) =>
		{
			if (drag is null)
			{
				ShowNormalThumbs();
			}
		};
	}

	internal event EventHandler? DragStarted;

	internal event EventHandler? DragCompleted;

	internal event EventHandler? DragCanceled;

	internal event EventHandler<RangeSliderThumbMovedEventArgs>? ThumbMoved;

	// A Grid can't be disabled itself
	internal bool AreSlidersEnabled
	{
		get => lowerSlider.IsEnabled;
		set
		{
			if (!value)
			{
				CompleteDrag();
				ShowNormalThumbs();
			}

			lowerSlider.IsEnabled = value;
			upperSlider.IsEnabled = value;

			// Touch on a disabled native slider scrolls the page
			ManipulationMode = value ? ManipulationModes.None : ManipulationModes.System;
		}
	}

	double ThumbWidth => lowerSlider.HorizontalThumb is WThumb { ActualWidth: > 0 } thumb ? thumb.ActualWidth : templateThumbWidth;

	internal void SetRange(RangeSliderValues newValues)
	{
		values = newValues;

		// A native slider throws for a range that isn't finite, so an empty one shows its thumbs at the ends of 0 to 1
		var (minimum, maximum, lowerValue, upperValue) = values.IsRangeEmpty
			? (0, 1, 0, 1)
			: (values.Minimum, values.Maximum, values.LowerValue, values.UpperValue);

		// A step's size doesn't depend on the values, so measure it from the start of the range
		var valuesAtTheEnds = new RangeSliderValues(values.Minimum, values.Maximum, values.StepSize, values.Minimum, values.Maximum);
		var smallChange = values.IsRangeEmpty ? 0 : valuesAtTheEnds.GetNextValue(RangeSliderThumb.Lower, RangeSliderMove.Increase) - values.Minimum;
		var largeChange = values.IsRangeEmpty ? 0 : valuesAtTheEnds.GetNextValue(RangeSliderThumb.Lower, RangeSliderMove.IncreaseByLargeStep) - values.Minimum;

		isUpdatingSliders = true;
		ShowRange(lowerSlider, lowerValue);
		ShowRange(upperSlider, upperValue);
		isUpdatingSliders = false;

		UpdateSelectedRangeStart();

		void ShowRange(ThumbSlider slider, double value)
		{
			slider.Minimum = minimum;
			slider.Maximum = maximum;
			slider.StepFrequency = (maximum - minimum) / nativeStepsPerRange;
			slider.SmallChange = smallChange;
			slider.LargeChange = largeChange;
			slider.Value = value;
		}
	}

	internal void SetTrackColors(Color? trackColor, Color? selectedRangeColor)
	{
		SetResources(upperSlider, trackColorKeys, trackColor?.ToPlatform());
		SetResources(upperSlider, selectedRangeColorKeys, selectedRangeColor?.ToPlatform());
	}

	internal void SetThumbColors(Color? lowerThumbColor, Color? upperThumbColor)
	{
		SetResources(lowerSlider, thumbColorKeys, lowerThumbColor?.ToPlatform());
		SetResources(upperSlider, thumbColorKeys, upperThumbColor?.ToPlatform());
	}

	internal void SetTrackShapes(IRangeSlider rangeSlider)
	{
		trackThickness = rangeSlider.TrackThickness;
		selectedRangeThickness = rangeSlider.SelectedRangeThickness;
		trackCornerRadius = rangeSlider.TrackCornerRadius;
		selectedRangeCornerRadius = rangeSlider.SelectedRangeCornerRadius;

		SetResources(upperSlider, trackThicknessKeys, trackThickness);
		ApplyTrackShapes();
	}

	internal void SetThumbSemantics(string lowerThumbName, string upperThumbName, string? hint)
	{
		SetSemantics(lowerSlider, lowerThumbName);
		SetSemantics(upperSlider, upperThumbName);

		void SetSemantics(ThumbSlider slider, string name)
		{
			WAutomationProperties.SetName(slider, name);
			WAutomationProperties.SetHelpText(slider, hint ?? string.Empty);
		}
	}

	internal bool FocusLowerThumb() => lowerSlider.Focus(FocusState.Programmatic);

	internal void RemoveFocus()
	{
		if (!AreSlidersEnabled)
		{
			return;
		}

		// WinUI has no method for it, but it moves the focus on from a disabled control. With one of them enabled, the other thumb would get it.
		// When nothing else can take the focus, WinUI gives it back to the first tab stop that gets enabled.
		lowerSlider.IsTabStop = upperSlider.IsTabStop = false;
		lowerSlider.IsEnabled = upperSlider.IsEnabled = false;
		lowerSlider.IsEnabled = upperSlider.IsEnabled = true;
		lowerSlider.IsTabStop = upperSlider.IsTabStop = true;
	}

	internal bool IsAnyThumbFocused(object? ignoredSlider = null)
	{
		return IsFocused(lowerSlider) || IsFocused(upperSlider);

		bool IsFocused(ThumbSlider slider) => !ReferenceEquals(slider, ignoredSlider) && slider.FocusState is not FocusState.Unfocused;
	}

	// The pointer and keyboard handlers go through Press, MoveTo, CompleteDrag and TryPressKey, and so do the device tests
	internal void Press(double x)
	{
		if (!AreSlidersEnabled || values.IsRangeEmpty || !TryGetPosition(x, out var position))
		{
			return;
		}

		var thumbRadius = ThumbWidth / 2 / (ActualWidth - ThumbWidth);
		drag = new(position, values.LowerPosition, values.UpperPosition, thumbRadius);

		if (drag.Thumb is not null)
		{
			DragStarted?.Invoke(this, EventArgs.Empty);
		}

		MoveDraggedThumb(position);
	}

	internal void MoveTo(double x)
	{
		if (!TryGetPosition(x, out var position))
		{
			return;
		}

		if (drag is null)
		{
			ShowHoveredThumb(position);
		}
		else
		{
			MoveDraggedThumb(position);
		}
	}

	internal void CompleteDrag()
	{
		if (TryEndDrag())
		{
			DragCompleted?.Invoke(this, EventArgs.Empty);
		}
	}

	internal bool TryPressKey(bool isLowerThumb, VirtualKey key)
	{
		var isRightToLeft = FlowDirection is WFlowDirection.RightToLeft;

		RangeSliderMove? move = key switch
		{
			VirtualKey.Left => isRightToLeft ? RangeSliderMove.Increase : RangeSliderMove.Decrease,
			VirtualKey.Right => isRightToLeft ? RangeSliderMove.Decrease : RangeSliderMove.Increase,
			VirtualKey.Up or VirtualKey.Add or plusKey => RangeSliderMove.Increase,
			VirtualKey.Down or VirtualKey.Subtract or minusKey => RangeSliderMove.Decrease,
			VirtualKey.PageUp => RangeSliderMove.IncreaseByLargeStep,
			VirtualKey.PageDown => RangeSliderMove.DecreaseByLargeStep,
			VirtualKey.Home => RangeSliderMove.ToMinimum,
			VirtualKey.End => RangeSliderMove.ToMaximum,
			_ => null
		};

		if (move is not RangeSliderMove requestedMove || !AreSlidersEnabled)
		{
			return false;
		}

		var thumb = isLowerThumb ? RangeSliderThumb.Lower : RangeSliderThumb.Upper;
		ThumbMoved?.Invoke(this, new(thumb, values.GetNextValue(thumb, requestedMove)));
		return true;
	}

	/// <inheritdoc/>
	protected override WSize MeasureOverride(WSize availableSize)
	{
		// A native slider would shrink to nothing when the control is centered
		var width = double.IsPositiveInfinity(availableSize.Width) ? RangeSliderDefaults.WidthWithoutLimit : availableSize.Width;
		var size = base.MeasureOverride(new WSize(width, availableSize.Height));

		return new WSize(width, size.Height);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new RangeSliderAutomationPeer(this);

	// Without this, the focus ring surrounds both thumbs
	static void MoveFocusRingToThumb(ThumbSlider slider)
	{
		if (slider.FocusBorder is FrameworkElement focusBorder && slider.HorizontalThumb is WThumb thumb)
		{
			Control.SetIsTemplateFocusTarget(focusBorder, false);
			Control.SetIsTemplateFocusTarget(thumb, true);
		}
	}

	static void SetResources(ThumbSlider slider, string[] keys, object? value)
	{
		if (value is null && !slider.Resources.ContainsKey(keys[0]))
		{
			return;
		}

		foreach (var key in keys)
		{
			if (value is null)
			{
				slider.Resources.Remove(key);
			}
			else
			{
				slider.Resources[key] = value;
			}
		}

		// The template looks its resources up again only when the theme changes (dotnet/maui#7820)
		var requestedTheme = slider.RequestedTheme;
		slider.RequestedTheme = slider.ActualTheme is ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
		slider.RequestedTheme = requestedTheme;
	}

	// A slider that isn't hit testable gets no pointer events, so its states are set here
	static void ShowState(ThumbSlider slider, string state)
	{
		if (!slider.IsEnabled)
		{
			return;
		}

		WVisualStateManager.GoToState(slider, state, true);

		// The dot changes its size in the Thumb's own state
		if (slider.HorizontalThumb is WThumb thumb)
		{
			WVisualStateManager.GoToState(thumb, state, true);
		}
	}

	// A screen reader steps by setting the value plus or minus the slider's change. From a value between two stops, or from a maximum
	// after a shorter last step, the stop nearest to that can be one too far
	static RangeSliderMove? GetRequestedMove(ThumbSlider slider, double difference)
	{
		return (IsDifference(slider.SmallChange), IsDifference(slider.LargeChange), difference > 0) switch
		{
			(true, _, true) => RangeSliderMove.Increase,
			(true, _, false) => RangeSliderMove.Decrease,
			(_, true, true) => RangeSliderMove.IncreaseByLargeStep,
			(_, true, false) => RangeSliderMove.DecreaseByLargeStep,
			_ => null
		};

		// The native slider rounds what it is set to
		bool IsDifference(double change) => Math.Abs(Math.Abs(difference) - change) <= slider.StepFrequency;
	}

	void KeepTakingThePointer()
	{
		if (Background is null)
		{
			Background = new WSolidColorBrush(Microsoft.UI.Colors.Transparent);
		}
	}

	void SetUpSlider(ThumbSlider slider, bool isLowerThumb)
	{
		// The template puts the track 14 from the top, so a thicker track would move only the upper thumb down
		slider.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;

		// A native slider that takes the pointer draws its thumb away from its value, and the thumbs would cross
		slider.IsHitTestVisible = false;
		slider.IsThumbToolTipEnabled = false;

		slider.TryHandleKey = key => TryPressKey(isLowerThumb, key);
		slider.HandleValueChange = newValue =>
		{
			// Screen readers set the value of the native slider
			if (!isUpdatingSliders)
			{
				var thumb = isLowerThumb ? RangeSliderThumb.Lower : RangeSliderThumb.Upper;
				var value = GetRequestedMove(slider, newValue - values.GetValue(thumb)) is RangeSliderMove move ? values.GetNextValue(thumb, move) : newValue;
				ThumbMoved?.Invoke(this, new(thumb, value));
			}
		};
	}

	bool TryGetPosition(double x, out double position)
	{
		var thumbTravel = ActualWidth - ThumbWidth;
		position = thumbTravel > 0 ? (x - (ThumbWidth / 2)) / thumbTravel : 0;

		return thumbTravel > 0;
	}

	void MoveDraggedThumb(double position)
	{
		// An app can end the drag from its DragStarted handler
		if (drag is not RangeSliderDrag currentDrag)
		{
			return;
		}

		var wasThumbPicked = currentDrag.Thumb is not null;
		var shouldMove = currentDrag.TryGetThumbPosition(position, out var thumbPosition);

		if (!wasThumbPicked && currentDrag.Thumb is not null)
		{
			DragStarted?.Invoke(this, EventArgs.Empty);
		}

		if (shouldMove)
		{
			ThumbMoved?.Invoke(this, new(thumbPosition.Thumb, values.GetValueAtPosition(thumbPosition.Position)));
		}

		if (drag == currentDrag && currentDrag.Thumb is RangeSliderThumb pickedThumb)
		{
			ShowPickedThumb(pickedThumb);
		}
	}

	void ShowPickedThumb(RangeSliderThumb pickedThumb)
	{
		var (slider, otherSlider) = pickedThumb is RangeSliderThumb.Lower ? (lowerSlider, upperSlider) : (upperSlider, lowerSlider);

		ShowState(slider, "Pressed");

		// With both thumbs at one place, the pointer may have hovered over the one that this drag didn't pick
		ShowState(otherSlider, "Normal");

		// Like the native slider: also hides the focus ring that a key showed
		if (slider.FocusState is not FocusState.Pointer)
		{
			slider.Focus(FocusState.Pointer);
		}
	}

	void ShowHoveredThumb(double position)
	{
		var isLowerNearest = Math.Abs(position - values.LowerPosition) <= Math.Abs(position - values.UpperPosition);

		ShowState(isLowerNearest ? lowerSlider : upperSlider, "PointerOver");
		ShowState(isLowerNearest ? upperSlider : lowerSlider, "Normal");
	}

	void ShowNormalThumbs()
	{
		ShowState(lowerSlider, "Normal");
		ShowState(upperSlider, "Normal");
	}

	bool TryEndDrag()
	{
		if (drag is null)
		{
			return false;
		}

		// First, so that the lost capture doesn't cancel the drag that is ending
		drag = null;
		ReleasePointerCaptures();
		ShowNormalThumbs();

		return true;
	}

	void CancelDragOfPointer(PointerRoutedEventArgs e)
	{
		if (e.Pointer.PointerId == draggingPointerId && TryEndDrag())
		{
			DragCanceled?.Invoke(this, EventArgs.Empty);
		}
	}

	void OnPointerPressed(object sender, PointerRoutedEventArgs e)
	{
		var point = e.GetCurrentPoint(this);

		// A second finger doesn't take over a drag
		if (drag is not null || !AreSlidersEnabled || !point.Properties.IsLeftButtonPressed)
		{
			return;
		}

		draggingPointerId = e.Pointer.PointerId;
		CapturePointer(e.Pointer);
		Press(point.Position.X);
		e.Handled = true;
	}

	void OnPointerMoved(object sender, PointerRoutedEventArgs e)
	{
		if (drag is not null && e.Pointer.PointerId != draggingPointerId)
		{
			return;
		}

		MoveTo(e.GetCurrentPoint(this).Position.X);
		e.Handled = drag is not null;
	}

	void OnPointerReleased(object sender, PointerRoutedEventArgs e)
	{
		if (drag is null || e.Pointer.PointerId != draggingPointerId)
		{
			return;
		}

		MoveTo(e.GetCurrentPoint(this).Position.X);
		CompleteDrag();
		e.Handled = true;
	}

	void ApplyTrackShapes()
	{
		// Read from the template: high contrast has a thinner track
		var shapes = new RangeSliderTrackShapes(trackThickness, selectedRangeThickness, trackCornerRadius, selectedRangeCornerRadius, upperSlider.TrackRect?.Height ?? templateTrackHeight);

		if (trackThickness is null && trackCornerRadius is null)
		{
			upperSlider.ClearValue(Control.CornerRadiusProperty);
		}
		else
		{
			upperSlider.CornerRadius = new WCornerRadius(shapes.TrackCornerRadius);
		}

		if (upperSlider.DecreaseRect is not WRectangle selectedRange || upperSlider.HorizontalThumb is not WThumb thumb)
		{
			return;
		}

		selectedRange.Height = selectedRangeThickness ?? double.NaN;
		selectedRange.RadiusX = selectedRange.RadiusY = shapes.SelectedRangeCornerRadius;

		// The template ends the fill at the thumb's edge, where a thick track would show a gap
		selectedRange.RenderTransform = new TranslateTransform { X = thumb.Width / 2 };

		var visual = ElementCompositionPreview.GetElementVisual(selectedRange);
		selectedRangeClip ??= visual.Compositor.CreateRectangleClip();
		selectedRangeClip.Bottom = (float)shapes.SelectedRangeThickness;
		selectedRangeClip.TopLeftRadius = selectedRangeClip.BottomLeftRadius = new Vector2((float)shapes.SelectedRangeCornerRadius);
		visual.Clip = selectedRangeClip;

		UpdateSelectedRangeStart();
	}

	void UpdateSelectedRangeStart()
	{
		if (selectedRangeClip is null || ActualWidth <= 0)
		{
			return;
		}

		// The fill is moved right by half a thumb, so the lower thumb's left edge in its coordinates is that thumb's center on the screen
		selectedRangeClip.Left = (float)(values.LowerPosition * (ActualWidth - ThumbWidth));
		selectedRangeClip.Right = (float)ActualWidth;
	}

	// The sliders aren't hit testable, so touch exploration would find no thumb without this peer
	sealed partial class RangeSliderAutomationPeer(MauiRangeSlider owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationPeer GetPeerFromPointCore(WPoint point)
		{
			var rangeSlider = (MauiRangeSlider)Owner;
			var lowerPeer = CreatePeerForElement(rangeSlider.lowerSlider);
			var upperPeer = CreatePeerForElement(rangeSlider.upperSlider);

			return GetDistance(lowerPeer) <= GetDistance(upperPeer) ? lowerPeer : upperPeer;

			double GetDistance(AutomationPeer peer)
			{
				var rectangle = peer.GetBoundingRectangle();
				return Math.Abs(point.X - (rectangle.X + (rectangle.Width / 2)));
			}
		}

		// UI tests need it to find an AutomationId. Otherwise Narrator has only the two thumbs to stop at.
		protected override bool IsControlElementCore() => !string.IsNullOrEmpty(WAutomationProperties.GetAutomationId(Owner));

		protected override bool IsContentElementCore() => false;
	}

	sealed partial class ThumbSlider : WSlider
	{
		public WRectangle? TrackRect { get; private set; }

		public WRectangle? DecreaseRect { get; private set; }

		public WThumb? HorizontalThumb { get; private set; }

		public FrameworkElement? FocusBorder { get; private set; }

		public Action? HandleTemplateApplied { get; set; }

		public Func<VirtualKey, bool>? TryHandleKey { get; set; }

		public Action<double>? HandleValueChange { get; set; }

		protected override void OnApplyTemplate()
		{
			base.OnApplyTemplate();

			TrackRect = GetTemplateChild("HorizontalTrackRect") as WRectangle;
			DecreaseRect = GetTemplateChild("HorizontalDecreaseRect") as WRectangle;
			HorizontalThumb = GetTemplateChild("HorizontalThumb") as WThumb;
			FocusBorder = GetTemplateChild("FocusBorder") as FrameworkElement;

			HandleTemplateApplied?.Invoke();
		}

		protected override void OnKeyDown(KeyRoutedEventArgs e)
		{
			// Alt+Left, for example, goes back a page
			var isShortcut = IsDown(VirtualKey.Control) || IsDown(VirtualKey.Menu) || IsDown(VirtualKey.LeftWindows) || IsDown(VirtualKey.RightWindows);

			// The native slider moves its thumb without looking at these keys
			if (isShortcut)
			{
				return;
			}

			if (TryHandleKey?.Invoke(e.Key) is true)
			{
				e.Handled = true;

				// Like the native slider: shows the focus ring after a click
				if (FocusState is not FocusState.Keyboard)
				{
					Focus(FocusState.Keyboard);
				}

				return;
			}

			base.OnKeyDown(e);
		}

		protected override void OnValueChanged(double oldValue, double newValue)
		{
			// First: the native slider draws its thumb at newValue in here, also when a change handler has set another value
			base.OnValueChanged(oldValue, newValue);
			HandleValueChange?.Invoke(newValue);
		}

		protected override AutomationPeer OnCreateAutomationPeer() => new ThumbSliderAutomationPeer(this);

		static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

		// Both sliders cover the whole control, so their own rectangles would be the same
		sealed partial class ThumbSliderAutomationPeer(ThumbSlider owner) : SliderAutomationPeer(owner)
		{
			protected override WRect GetBoundingRectangleCore() => Owner is ThumbSlider { HorizontalThumb: WThumb thumb }
				? FrameworkElementAutomationPeer.CreatePeerForElement(thumb).GetBoundingRectangle()
				: base.GetBoundingRectangleCore();
		}
	}
}