using System.Globalization;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Views.Accessibility;
using AndroidX.Core.Content.Resources;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using AndroidX.CustomView.Widget;
using Google.Android.Material.Slider;
using Microsoft.Maui.Platform;
using AAction = Android.Views.Accessibility.Action;
using AColor = Android.Graphics.Color;
using ALayoutDirection = Android.Views.LayoutDirection;
using APath = Android.Graphics.Path;
using ATheme = Android.Content.Res.Resources.Theme;
using Color = Microsoft.Maui.Graphics.Color;
using MaterialRangeSlider = Google.Android.Material.Slider.RangeSlider;
using Paint = Android.Graphics.Paint;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The Android platform view of the RangeSlider: Material's RangeSlider.
/// </summary>
public partial class MauiRangeSlider : MaterialRangeSlider
{
	readonly AccessibilityDelegateCompat? nativeAccessibilityDelegate;
	readonly ColorStateList transparentColors = ColorStateList.ValueOf(AColor.Transparent);
	readonly Paint trackPaint = new(PaintFlags.AntiAlias);
	readonly Paint thumbPaint = new(PaintFlags.AntiAlias);
	readonly APath trackPath = new();
	readonly float[] trackCornerRadii = new float[8];
	readonly int nativeTrackHeight, nativeTrackStopIndicatorSize;

	RangeSliderValues values = new(RangeSliderDefaults.Minimum, RangeSliderDefaults.Maximum, null, RangeSliderDefaults.Minimum, RangeSliderDefaults.Maximum);
	NativeColors nativeColors;

	bool shouldDrawOwnTracks, shouldDrawOwnThumbs, isTracking, isIgnoringNativeEvents;
	int trackThickness, selectedRangeThickness;
	float trackCornerRadius, selectedRangeCornerRadius;
	AColor lowerThumbColor, upperThumbColor;
	ColorStateList? trackColors, selectedRangeColors, lowerHaloColors, upperHaloColors;

	string? description, lowerThumbDescription, upperThumbDescription, hint;
	(RangeSliderThumb Thumb, double Value)? screenReaderValue;
	ThumbNodeProvider? nodeProvider;
	AccessibilityNodeProvider? wrappedNodeProvider;

	/// <summary>
	/// Initializes a new instance of <see cref="MauiRangeSlider"/>.
	/// </summary>
	/// <param name="context">The Android context of the view.</param>
	public MauiRangeSlider(Context context) : base(CreateThemedContext(context))
	{
		LabelBehavior = LabelFormatter.LabelGone;
		DuplicateParentStateEnabled = false;

		// Material reads the first value when it gets a size, and throws without one
		SetValues(Java.Lang.Float.ValueOf(0), Java.Lang.Float.ValueOf(1));

		nativeAccessibilityDelegate = ViewCompat.GetAccessibilityDelegate(this);

		// Our own drawing makes the view's lists transparent, so they are never read back later
		nativeColors = new(TrackInactiveTintList, TrackActiveTintList, TickInactiveTintList, ThumbTintList, HaloTintList);
		(nativeTrackHeight, nativeTrackStopIndicatorSize) = (TrackHeight, TrackStopIndicatorSize);

		Change += OnNativeChange;
		StartTrackingTouch += OnNativeStartTrackingTouch;
		StopTrackingTouch += OnNativeStopTrackingTouch;
	}

	internal event EventHandler<RangeSliderThumbMovedEventArgs>? ThumbMoved;

	internal event EventHandler? DragStarted;

	internal event EventHandler? DragCompleted;

	internal event EventHandler? DragCanceled;

	/// <inheritdoc/>
	public override AccessibilityNodeProvider? AccessibilityNodeProvider
	{
		get
		{
			var nativeProvider = base.AccessibilityNodeProvider;
			if (nativeProvider is null)
			{
				return null;
			}

			if (nodeProvider is null || !ReferenceEquals(wrappedNodeProvider, nativeProvider))
			{
				wrappedNodeProvider = nativeProvider;
				nodeProvider = new ThumbNodeProvider(this, nativeProvider);
			}

			return nodeProvider;
		}
	}

	bool IsRightToLeft => LayoutDirection is ALayoutDirection.Rtl;

	// Material halves the thickness as a whole number, so with an odd one an exact half would make our ends longer than its own
	int HalfTrackThickness => trackThickness / 2;

	// Material's own ratio (BaseSlider.THUMB_WIDTH_PRESSED_RATIO is private)
	int PressedThumbWidth => (ThumbWidth + 1) / 2;

	/// <inheritdoc/>
	public override bool OnTouchEvent(MotionEvent e)
	{
		// Material would start a drag, although an empty range gives the thumbs nowhere to go
		if (values.IsRangeEmpty && !isTracking)
		{
			return false;
		}

		if (e.ActionMasked is not MotionEventActions.Cancel)
		{
			return base.OnTouchEvent(e);
		}

		var isHandled = CancelNativeTouch(e);
		DragCanceled?.Invoke(this, EventArgs.Empty);

		return isHandled;
	}

	/// <inheritdoc/>
	public override bool OnKeyDown(Keycode keyCode, KeyEvent e)
	{
		RangeSliderMove? move = keyCode switch
		{
			Keycode.DpadLeft => IsRightToLeft ? RangeSliderMove.Increase : RangeSliderMove.Decrease,
			Keycode.DpadRight => IsRightToLeft ? RangeSliderMove.Decrease : RangeSliderMove.Increase,
			Keycode.Minus => RangeSliderMove.Decrease,
			// A US keyboard sends Equals for the plus key
			Keycode.Plus or Keycode.Equals => RangeSliderMove.Increase,
			Keycode.PageUp => RangeSliderMove.IncreaseByLargeStep,
			Keycode.PageDown => RangeSliderMove.DecreaseByLargeStep,
			Keycode.MoveHome => RangeSliderMove.ToMinimum,
			Keycode.MoveEnd => RangeSliderMove.ToMaximum,
			_ => null
		};

		if (Enabled && move is RangeSliderMove requestedMove)
		{
			MoveFocusedThumb(requestedMove);
			return true;
		}

		var previousThumbIndex = FocusedThumbIndex;
		var isHandled = base.OnKeyDown(keyCode, e);

		// Material's Tab doesn't tell its accessibility helper which thumb has the focus, its setter does
		if (FocusedThumbIndex != previousThumbIndex)
		{
			FocusedThumbIndex = FocusedThumbIndex;
		}

		// Tab moves between the thumbs without changing any view state
		ShowHaloOfFocusedThumb();
		return isHandled;
	}

	internal void ShowRange(RangeSliderValues newValues)
	{
		values = newValues;
		var focusedThumbIndex = FocusedThumbIndex;

		// The native range is always 0 to 1, so none of Material's exceptions about values can happen. The setter puts the focus on the lower thumb
		SetValues(Java.Lang.Float.ValueOf((float)values.LowerPosition), Java.Lang.Float.ValueOf((float)values.UpperPosition));

		// The setter of the focus asks for keyboard focus, so only while the view has it or the user drags
		if ((IsFocused || isTracking) && FocusedThumbIndex != focusedThumbIndex)
		{
			FocusedThumbIndex = focusedThumbIndex;

			// That setter leaves the halo at the lower thumb. With an unchanged size, this call only moves the halo
			OnSizeChanged(Width, Height, Width, Height);
		}

		ShowHaloOfFocusedThumb();
		Invalidate();
	}

	internal void UpdateTracks(IRangeSlider rangeSlider)
	{
		var context = Context ?? throw new InvalidOperationException("The RangeSlider has no Android Context.");
		var appTrackColors = CreateColorStateList(nativeColors.TrackInactive, rangeSlider.TrackColor?.ToPlatform());
		var appSelectedRangeColors = CreateColorStateList(nativeColors.TrackActive, rangeSlider.SelectedRangeColor?.ToPlatform());

		// Material 3's dots at the ends of the track
		TickInactiveTintList = CreateColorStateList(nativeColors.TickInactive, rangeSlider.SelectedRangeColor?.ToPlatform());

		var shapes = RangeSliderTrackShapes.Create(rangeSlider, context.FromPixels(nativeTrackHeight), context.FromPixels(TrackInsideCornerSize));

		trackColors = appTrackColors;
		selectedRangeColors = appSelectedRangeColors;

		// Converting the native thickness to units and back can round up by a pixel
		trackThickness = rangeSlider.TrackThickness is null ? nativeTrackHeight : (int)context.ToPixels(shapes.TrackThickness);
		selectedRangeThickness = rangeSlider.SelectedRangeThickness is null ? trackThickness : (int)context.ToPixels(shapes.SelectedRangeThickness);
		trackCornerRadius = Math.Min(context.ToPixels(shapes.TrackCornerRadius), HalfTrackThickness);
		selectedRangeCornerRadius = Math.Min(context.ToPixels(shapes.SelectedRangeCornerRadius), selectedRangeThickness / 2f);

		// The view's height and the space beside the track follow this number
		TrackHeight = Math.Max(trackThickness, selectedRangeThickness);
		TrackStopIndicatorSize = Math.Min(nativeTrackStopIndicatorSize, trackThickness);

		// Material has one thickness and one corner size. Its TrackCornerSize also moves the track's end, so a radius is drawn by us too
		shouldDrawOwnTracks = trackThickness != selectedRangeThickness || rangeSlider.TrackCornerRadius is not null || rangeSlider.SelectedRangeCornerRadius is not null;
		TrackInactiveTintList = shouldDrawOwnTracks ? transparentColors : appTrackColors;
		TrackActiveTintList = shouldDrawOwnTracks ? transparentColors : appSelectedRangeColors;

		// Material's setter leaves its end dots in the old color until the next state change
		RefreshDrawableState();
		Invalidate();
	}

	internal void UpdateThumbColors(Color? lowerColor, Color? upperColor)
	{
		AColor? lower = lowerColor?.ToPlatform();
		AColor? upper = upperColor?.ToPlatform();

		shouldDrawOwnThumbs = lower != upper;
		lowerThumbColor = lower ?? GetEnabledColor(nativeColors.Thumb);
		upperThumbColor = upper ?? GetEnabledColor(nativeColors.Thumb);

		// Material has one color for both thumbs. With two, it still draws their shadows, their gaps and the disabled look
		ThumbTintList = CreateColorStateList(nativeColors.Thumb, shouldDrawOwnThumbs ? AColor.Transparent : lower);

		lowerHaloColors = CreateHaloColorStateList(lower);
		upperHaloColors = CreateHaloColorStateList(upper);
		ShowHaloOfFocusedThumb();

		Invalidate();
	}

	// The view keeps the colors of the theme it was created in. The map methods apply these afterwards
	internal void UseNativeColorsOfCurrentTheme(Context context) => nativeColors = new MauiRangeSlider(context).nativeColors;

	internal void ShowThumbNames(string? rangeDescription, string? lowerDescription, string? upperDescription, string? rangeHint)
	{
		(description, lowerThumbDescription, upperThumbDescription, hint) = (rangeDescription, lowerDescription, upperDescription, rangeHint);

		// A screen reader keeps the thumb nodes it has read until it is told that they changed
		nativeAccessibilityDelegate?.JavaCast<ExploreByTouchHelper>()?.InvalidateRoot();
	}

	// .NET MAUI removes the delegate of a view without semantics, and both thumb nodes go with it
	internal void RestoreAccessibilityDelegate()
	{
		if (AccessibilityNodeProvider is null)
		{
			ViewCompat.SetAccessibilityDelegate(this, nativeAccessibilityDelegate);
		}
	}

	// A disabled slider never sees the release and keeps its pressed thumb, which the next press would then move
	internal void CancelTouch()
	{
		var now = SystemClock.UptimeMillis();
		using var cancel = MotionEvent.Obtain(now, now, MotionEventActions.Cancel, 0, 0, 0) ?? throw new InvalidOperationException("Android could not create a MotionEvent.");
		CancelNativeTouch(cancel);
	}

	/// <inheritdoc/>
	protected override void DrawableStateChanged()
	{
		base.DrawableStateChanged();
		ShowHaloOfFocusedThumb();
	}

	/// <inheritdoc/>
	protected override void OnDraw(Canvas canvas)
	{
		if (shouldDrawOwnTracks)
		{
			DrawTracks(canvas);
		}

		base.OnDraw(canvas);

		// A disabled thumb is translucent, and Material clears the track behind it, so ours would be drawn over that
		if (shouldDrawOwnThumbs && Enabled)
		{
			// The lower thumb is on top, as on Windows, where it has to be
			DrawThumb(canvas, RangeSliderThumb.Upper, (float)values.UpperPosition, upperThumbColor);
			DrawThumb(canvas, RangeSliderThumb.Lower, (float)values.LowerPosition, lowerThumbColor);
		}
	}

	static Context CreateThemedContext(Context context)
	{
		var themedContext = MauiMaterialContextThemeWrapper.Create(context);

		// AndroidX keeps color lists per theme until a garbage collection, so a new view can get the colors of the theme before a switch
		if (themedContext.Theme is ATheme theme)
		{
			ResourcesCompat.ClearCachesForTheme(theme);
		}

		return themedContext;
	}

	// The native position and set-progress arguments are floats: a cast would turn 0.3 into 0.30000001192092896
	static double ToShortestDouble(float value) => double.Parse(value.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

	static AColor GetEnabledColor(ColorStateList colors) =>
		new(colors.GetColorForState([Android.Resource.Attribute.StateEnabled], new AColor(colors.DefaultColor)));

	static ColorStateList CreateColorStateList(ColorStateList themeColors, AColor? appColor)
	{
		if (appColor is not AColor color)
		{
			return themeColors;
		}

		int[] disabledState = [-Android.Resource.Attribute.StateEnabled];
		var disabledColor = themeColors.GetColorForState(disabledState, new AColor(themeColors.DefaultColor));

		return new ColorStateList([disabledState, []], [disabledColor, color.ToArgb()]);
	}

	ColorStateList CreateHaloColorStateList(AColor? thumbColor) => CreateColorStateList(nativeColors.Halo,
		thumbColor is AColor color ? AColor.Argb(GetEnabledColor(nativeColors.Halo).A, color.R, color.G, color.B) : null);

	// Material has one halo color, and Android calls this from the base constructor, before the colors exist
	void ShowHaloOfFocusedThumb()
	{
		if ((FocusedThumbIndex is (int)RangeSliderThumb.Upper ? upperHaloColors : lowerHaloColors) is ColorStateList haloColors)
		{
			HaloTintList = haloColors;
		}
	}

	bool CancelNativeTouch(MotionEvent cancel)
	{
		// Material moves the thumb back and raises its events, which would round a value that the app set between two steps
		isIgnoringNativeEvents = true;
		try
		{
			return base.OnTouchEvent(cancel);
		}
		finally
		{
			isIgnoringNativeEvents = false;
			isTracking = false;
		}
	}

	void OnNativeChange(object? sender, ChangeEventArgs e)
	{
		// P1 is the new position and P2 is whether the user changed it
		if (!e.P2 || isIgnoringNativeEvents)
		{
			return;
		}

		var thumb = (RangeSliderThumb)FocusedThumbIndex;

		// The position is a float, which would turn 110 into 110.00000238418579
		var value = screenReaderValue is (RangeSliderThumb readerThumb, double readerValue) && readerThumb == thumb
			? readerValue
			: values.GetValueAtPosition(e.P1);

		ThumbMoved?.Invoke(this, new RangeSliderThumbMovedEventArgs(thumb, value));
	}

	void OnNativeStartTrackingTouch(object? sender, StartTrackingTouchEventArgs e)
	{
		isTracking = true;
		DragStarted?.Invoke(this, EventArgs.Empty);
	}

	void OnNativeStopTrackingTouch(object? sender, StopTrackingTouchEventArgs e)
	{
		if (isIgnoringNativeEvents)
		{
			return;
		}

		isTracking = false;
		DragCompleted?.Invoke(this, EventArgs.Empty);
	}

	// Not through the native value: Material ignores changes under 0.0001, and one step of a long range can be smaller
	void MoveFocusedThumb(RangeSliderMove move)
	{
		var thumb = (RangeSliderThumb)FocusedThumbIndex;
		var previousValue = values.GetValue(thumb);

		ThumbMoved?.Invoke(this, new RangeSliderThumbMovedEventArgs(thumb, values.GetNextValue(thumb, move)));

		if (!values.GetValue(thumb).Equals(previousValue))
		{
			AnnounceValue(thumb);
		}
	}

	// SetValues sends no accessibility event, unlike Material's own key path
	void AnnounceValue(RangeSliderThumb thumb)
	{
		if (nativeAccessibilityDelegate?.JavaCast<ExploreByTouchHelper>() is ExploreByTouchHelper helper)
		{
			helper.SendEventForVirtualView((int)thumb, (int)EventTypes.ViewSelected);
			helper.InvalidateVirtualView((int)thumb);
		}
	}

	void DrawTracks(Canvas canvas)
	{
		var lowerPosition = (float)values.LowerPosition;
		var upperPosition = (float)values.UpperPosition;
		var (leftThumb, leftPosition, rightThumb, rightPosition) = IsRightToLeft
			? (RangeSliderThumb.Upper, 1 - upperPosition, RangeSliderThumb.Lower, 1 - lowerPosition)
			: (RangeSliderThumb.Lower, lowerPosition, RangeSliderThumb.Upper, upperPosition);

		var leftThumbX = TrackSidePadding + leftPosition * TrackWidth;
		var rightThumbX = TrackSidePadding + rightPosition * TrackWidth;
		var selectedRangeLeft = leftThumbX + GetThumbTrackGap(leftThumb);
		var selectedRangeRight = rightThumbX - GetThumbTrackGap(rightThumb);

		if (leftPosition > 0)
		{
			var trackLeft = TrackSidePadding - HalfTrackThickness;
			var trackRight = leftThumbX - GetThumbTrackGap(leftThumb);
			DrawTrack(canvas, trackColors, trackThickness, trackLeft, trackRight, GetOuterCornerRadius(trackRight - trackLeft), TrackInsideCornerSize);
		}

		if (rightPosition < 1)
		{
			var trackLeft = rightThumbX + GetThumbTrackGap(rightThumb);
			var trackRight = TrackSidePadding + TrackWidth + HalfTrackThickness;
			DrawTrack(canvas, trackColors, trackThickness, trackLeft, trackRight, TrackInsideCornerSize, GetOuterCornerRadius(trackRight - trackLeft));
		}

		// A thinner selected range lies on the track
		if (selectedRangeThickness < trackThickness)
		{
			DrawTrack(canvas, trackColors, trackThickness, selectedRangeLeft, selectedRangeRight, TrackInsideCornerSize, TrackInsideCornerSize);
		}

		DrawTrack(canvas, selectedRangeColors, selectedRangeThickness, selectedRangeLeft, selectedRangeRight, selectedRangeCornerRadius, selectedRangeCornerRadius);
	}

	void DrawTrack(Canvas canvas, ColorStateList? colors, int thickness, float left, float right, float leftCornerRadius, float rightCornerRadius)
	{
		if (colors is null || left >= right || thickness is 0)
		{
			return;
		}

		var centerY = MeasuredHeight / 2;

		trackCornerRadii.AsSpan(0, 2).Fill(leftCornerRadius);
		trackCornerRadii.AsSpan(2, 4).Fill(rightCornerRadius);
		trackCornerRadii.AsSpan(6, 2).Fill(leftCornerRadius);

		trackPath.Reset();
		trackPath.AddRoundRect(left, centerY - thickness / 2f, right, centerY + thickness / 2f, trackCornerRadii, APath.Direction.Cw ?? throw new InvalidOperationException("Android has no path direction."));

		// The list is asked at every draw, so the disabled look follows
		trackPaint.Color = new AColor(colors.GetColorForState(GetDrawableState(), new AColor(colors.DefaultColor)));
		canvas.DrawPath(trackPath, trackPaint);
	}

	void DrawThumb(Canvas canvas, RangeSliderThumb thumb, float position, AColor color)
	{
		// Material 3 halves the width of a pressed or key-focused thumb
		var width = ThumbTrackGapSize > 0 && ActiveThumbIndex == (int)thumb ? PressedThumbWidth : ThumbWidth;

		// Material rounds the thumb's position down to a whole pixel, but not the track's
		var left = TrackSidePadding + (int)((IsRightToLeft ? 1 - position : position) * TrackWidth) - width / 2f;
		var top = MeasuredHeight / 2 - ThumbHeight / 2f;

		thumbPaint.Color = color;
		canvas.DrawRoundRect(left, top, left + width, top + ThumbHeight, width / 2f, width / 2f, thumbPaint);
	}

	// With a thumb close to the end, the outer corner gets what the inner one leaves, as in Material
	float GetOuterCornerRadius(float trackPartWidth) => Math.Clamp(trackPartWidth - TrackInsideCornerSize, 0, trackCornerRadius);

	int GetThumbTrackGap(RangeSliderThumb thumb)
	{
		var isThumbNarrow = ThumbTrackGapSize > 0 && Pressed && ActiveThumbIndex == (int)thumb;
		return isThumbNarrow ? ThumbTrackGapSize - (ThumbWidth - PressedThumbWidth) / 2 : ThumbTrackGapSize;
	}

	// Material's nodes hold the native position, so the name, value and range are replaced
	AccessibilityNodeInfo? DescribeThumbNode(int virtualViewId, AccessibilityNodeInfo? node)
	{
		if (node is null || virtualViewId is not (0 or 1) || Context is not Context context || AccessibilityNodeInfoCompat.Wrap(node) is not AccessibilityNodeInfoCompat compatNode)
		{
			return node;
		}

		var thumb = (RangeSliderThumb)virtualViewId;
		var thumbDescription = thumb is RangeSliderThumb.Lower
			? lowerThumbDescription ?? context.GetString(Resource.String.material_slider_range_start)
			: upperThumbDescription ?? context.GetString(Resource.String.material_slider_range_end);
		var name = string.Join(", ", new[] { description, thumbDescription }.Where(static text => !string.IsNullOrEmpty(text)));
		var spokenValue = values.GetSpokenValue(thumb, CultureInfo.CurrentCulture);

		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			compatNode.StateDescription = spokenValue;
			compatNode.ContentDescription = name;
		}
		else
		{
			compatNode.ContentDescription = $"{name}, {spokenValue}";
		}

		compatNode.RangeInfo = AccessibilityNodeInfoCompat.RangeInfoCompat.Obtain(AccessibilityNodeInfoCompat.RangeInfoCompat.RangeTypeFloat,
			(float)values.Minimum, (float)values.Maximum, (float)values.GetValue(thumb));

		if (hint is not null)
		{
			compatNode.HintText = hint;
		}

		return node;
	}

	// Through Material's set-progress, so that it moves the thumb, tells TalkBack and raises Change as for any other user change
	bool PerformThumbAction(AccessibilityNodeProvider nativeProvider, int virtualViewId, AAction action, Bundle? arguments)
	{
		var isSetProgress = (int)action == Android.Resource.Id.AccessibilityActionSetProgress;
		if (virtualViewId is not (0 or 1) || (!isSetProgress && action is not (AAction.ScrollForward or AAction.ScrollBackward)))
		{
			return nativeProvider.PerformAction(virtualViewId, action, arguments);
		}

		if (!Enabled || values.IsRangeEmpty || (isSetProgress && arguments?.ContainsKey(AccessibilityNodeInfoCompat.ActionArgumentProgressValue) is not true))
		{
			return false;
		}

		var thumb = (RangeSliderThumb)virtualViewId;

		// Forward raises the value also in right-to-left, where Material would lower it
		var target = action switch
		{
			AAction.ScrollForward => values.GetNextValue(thumb, RangeSliderMove.IncreaseByLargeStep),
			AAction.ScrollBackward => values.GetNextValue(thumb, RangeSliderMove.DecreaseByLargeStep),
			_ => values.GetSelectableValue(thumb, ToShortestDouble(arguments?.GetFloat(AccessibilityNodeInfoCompat.ActionArgumentProgressValue) ?? float.NaN))
		};
		var targetPosition = (float)((target - values.Minimum) / (values.Maximum - values.Minimum));

		using var progress = new Bundle();
		progress.PutFloat(AccessibilityNodeInfoCompat.ActionArgumentProgressValue, targetPosition);

		screenReaderValue = (thumb, target);
		try
		{
			return nativeProvider.PerformAction(virtualViewId, (AAction)Android.Resource.Id.AccessibilityActionSetProgress, progress);
		}
		finally
		{
			screenReaderValue = null;
		}
	}

	sealed record NativeColors(ColorStateList TrackInactive, ColorStateList TrackActive, ColorStateList TickInactive, ColorStateList Thumb, ColorStateList Halo);

	sealed class ThumbNodeProvider(MauiRangeSlider slider, AccessibilityNodeProvider nativeProvider) : AccessibilityNodeProvider
	{
		public override AccessibilityNodeInfo? CreateAccessibilityNodeInfo(int virtualViewId) =>
			slider.DescribeThumbNode(virtualViewId, nativeProvider.CreateAccessibilityNodeInfo(virtualViewId));

		// The native node doesn't say which thumb it is, and two thumbs at one place have the same bounds
		public override AccessibilityNodeInfo? FindFocus(NodeFocus focus)
		{
			var node = nativeProvider.FindFocus(focus);
			if (node is null)
			{
				return null;
			}

			for (var virtualViewId = 0; virtualViewId <= 1; virtualViewId++)
			{
				if (nativeProvider.CreateAccessibilityNodeInfo(virtualViewId) is AccessibilityNodeInfo thumbNode
					&& (focus is NodeFocus.Accessibility ? thumbNode.AccessibilityFocused : thumbNode.Focused))
				{
					return slider.DescribeThumbNode(virtualViewId, thumbNode);
				}
			}

			return node;
		}

		public override bool PerformAction(int virtualViewId, AAction action, Bundle? arguments) =>
			slider.PerformThumbAction(nativeProvider, virtualViewId, action, arguments);
	}
}