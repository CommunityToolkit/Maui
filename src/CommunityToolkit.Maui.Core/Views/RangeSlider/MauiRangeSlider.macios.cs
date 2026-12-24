using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using UIKit;

namespace CommunityToolkit.Maui.Core.Views;

/// <summary>
/// The iOS and Mac Catalyst platform view of the RangeSlider: a control that hosts two native sliders.
/// </summary>
// A UIControl, because .NET MAUI turns any other view with a semantic description into one accessibility element, which hides both thumbs
public partial class MauiRangeSlider : UIControl
{
	const double samePlaceTolerance = 1e-6;
	const double smallestTouchSize = 44;
	const float largestThumbShadow = 44;

	readonly UIView track = new() { UserInteractionEnabled = false };
	readonly UIView selectedRange = new() { UserInteractionEnabled = false };
	readonly ThumbSlider lowerSlider = new(RangeSliderThumb.Lower);
	readonly ThumbSlider upperSlider = new(RangeSliderThumb.Upper);

	RangeSliderValues values = new(RangeSliderDefaults.Minimum, RangeSliderDefaults.Maximum, null, RangeSliderDefaults.Minimum, RangeSliderDefaults.Maximum);
	RangeSliderDrag? drag;
	RangeSliderThumb focusedThumb;

	UIColor? trackColor;
	UIColor? selectedRangeColor;
	UIColor? nativeSelectedRangeColor;
	UIColor? lowerThumbColor;
	UIColor? upperThumbColor;
	UIColor? shownLowerThumbColor;
	UIColor? shownUpperThumbColor;
	double? trackThickness;
	double? selectedRangeThickness;
	double? trackCornerRadius;
	double? selectedRangeCornerRadius;

	/// <summary>
	/// Initializes a new instance of <see cref="MauiRangeSlider"/>.
	/// </summary>
	public MauiRangeSlider()
	{
		track.AddSubview(selectedRange);

		// The lower thumb is on top, as on Windows, where it has to be
		AddSubviews(track, upperSlider, lowerSlider);
	}

	internal event EventHandler? ThumbDragStarted;

	internal event EventHandler<RangeSliderThumbMovedEventArgs>? ThumbMoved;

	internal event EventHandler? ThumbDragCompleted;

	internal event EventHandler? ThumbDragCanceled;

	internal event EventHandler? FocusChanged;

	/// <inheritdoc/>
	public override bool CanBecomeFocused => Enabled;

	bool IsRightToLeft => EffectiveUserInterfaceLayoutDirection is UIUserInterfaceLayoutDirection.RightToLeft;

	bool AreThumbsAtOnePlace => values.UpperPosition - values.LowerPosition < samePlaceTolerance;

	CGRect NativeTrackRectangle => lowerSlider.TrackRectForBounds(lowerSlider.Bounds);

	/// <inheritdoc/>
	public override CGSize SizeThatFits(CGSize size)
	{
		double[] heights =
		[
			smallestTouchSize,
			lowerSlider.SizeThatFits(size).Height,
			GetTrackShapes(NativeTrackRectangle.Height).LargestThickness
		];

		return new CGSize(double.IsInfinity(size.Width) ? RangeSliderDefaults.WidthWithoutLimit : size.Width, heights.Max());
	}

	/// <inheritdoc/>
	public override void LayoutSubviews()
	{
		base.LayoutSubviews();

		// Subviews don't inherit the direction, which mirrors the thumbs
		var direction = IsRightToLeft ? UISemanticContentAttribute.ForceRightToLeft : UISemanticContentAttribute.ForceLeftToRight;
		foreach (var slider in (ThumbSlider[])[upperSlider, lowerSlider])
		{
			slider.SemanticContentAttribute = direction;
			slider.Frame = Bounds;
			slider.LayoutIfNeeded();
		}

		LayoutTracks();
		UpdateDisabledMasks();
		UpdateFocusEffect();
	}

	/// <inheritdoc/>
	public override void TintColorDidChange()
	{
		base.TintColorDidChange();
		nativeSelectedRangeColor = null;
		ShowSelectedRangeColor();
	}

	/// <inheritdoc/>
	// A glass thumb shows its pressed lens only while UIKit itself tracks the touch on its slider
	public override UIView? HitTest(CGPoint point, UIEvent? uievent)
	{
		if (base.HitTest(point, uievent) is null)
		{
			return null;
		}

		return Enabled && !values.IsRangeEmpty && !AreThumbsAtOnePlace && TryGetGlassThumbAt(point, out var slider) ? slider : this;
	}

	/// <inheritdoc/>
	public override bool BeginTracking(UITouch uitouch, UIEvent? uievent)
	{
		if (!Enabled || values.IsRangeEmpty || drag is not null)
		{
			return false;
		}

		var position = GetPosition(uitouch);
		drag = CreateDrag(position);

		if (drag.Thumb is not null)
		{
			ThumbDragStarted?.Invoke(this, EventArgs.Empty);
			MoveDrag(position);
		}

		return true;
	}

	/// <inheritdoc/>
	public override bool ContinueTracking(UITouch uitouch, UIEvent? uievent)
	{
		MoveDrag(GetPosition(uitouch));
		return drag is not null;
	}

	/// <inheritdoc/>
	public override void EndTracking(UITouch? uitouch, UIEvent? uievent)
	{
		if (uitouch is not null)
		{
			MoveDrag(GetPosition(uitouch));
		}

		if (drag is not null)
		{
			ForgetDrag();
			ThumbDragCompleted?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <inheritdoc/>
	public override void CancelTracking(UIEvent? uievent) => CancelDrag();

	/// <inheritdoc/>
	// Swipe back, SwipeView and CarouselView would otherwise take a sideways drag away. Vertical scrolling stays possible.
	public override bool GestureRecognizerShouldBegin(UIGestureRecognizer gestureRecognizer)
	{
		if (gestureRecognizer is UIPanGestureRecognizer pan && pan.View != this)
		{
			var velocity = pan.VelocityInView(this);
			if (Math.Abs((double)velocity.X) > Math.Abs((double)velocity.Y))
			{
				return false;
			}
		}

		return base.GestureRecognizerShouldBegin(gestureRecognizer);
	}

	/// <inheritdoc/>
	public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
	{
		base.DidUpdateFocus(context, coordinator);

		if (context.NextFocusedView == this)
		{
			focusedThumb = context.FocusHeading.HasFlag(UIFocusHeading.Previous) ? RangeSliderThumb.Upper : RangeSliderThumb.Lower;
			UpdateFocusEffect();
		}

		FocusChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <inheritdoc/>
	public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
	{
		var isHandled = false;

		// Presses of a focused subview travel through here too
		if (Focused)
		{
			foreach (var press in presses.ToArray<UIPress>())
			{
				isHandled |= press.Key is UIKey key && TryHandleKey(key.KeyCode, key.Characters, key.ModifierFlags);
			}
		}

		if (!isHandled)
		{
			base.PressesBegan(presses, evt);
		}
	}

	internal UISlider GetSlider(RangeSliderThumb thumb) => thumb is RangeSliderThumb.Lower ? lowerSlider : upperSlider;

	internal bool TryHandleKey(UIKeyboardHidUsage keyCode, string characters, UIKeyModifierFlags modifiers)
	{
		if ((modifiers & (UIKeyModifierFlags.Command | UIKeyModifierFlags.Control | UIKeyModifierFlags.Alternate)) is not 0)
		{
			return false;
		}

		if (keyCode is UIKeyboardHidUsage.KeyboardTab)
		{
			return TryFocusOtherThumb(modifiers.HasFlag(UIKeyModifierFlags.Shift));
		}

		if (GetMove(keyCode, characters) is not RangeSliderMove move)
		{
			return false;
		}

		MoveThumb(focusedThumb, move);
		return true;
	}

	internal void UpdateRange(RangeSliderValues newValues)
	{
		values = newValues;
		ShowThumbPositions();
		SetNeedsLayout();
	}

	internal void UpdateTracks(UIColor? newTrackColor, UIColor? newSelectedRangeColor, double? newTrackThickness, double? newSelectedRangeThickness, double? newTrackCornerRadius, double? newSelectedRangeCornerRadius)
	{
		trackColor = newTrackColor;
		selectedRangeColor = newSelectedRangeColor;
		trackThickness = newTrackThickness;
		selectedRangeThickness = newSelectedRangeThickness;
		trackCornerRadius = newTrackCornerRadius;
		selectedRangeCornerRadius = newSelectedRangeCornerRadius;
		SetNeedsLayout();
	}

	internal void UpdateThumbColors(UIColor? newLowerThumbColor, UIColor? newUpperThumbColor)
	{
		lowerThumbColor = newLowerThumbColor;
		upperThumbColor = newUpperThumbColor;
		ShowThumbColors();
	}

	internal void UpdateThumbSemantics(RangeSliderThumb thumb, string label, string? hint)
	{
		var slider = GetSlider(thumb);
		slider.AccessibilityLabel = label;
		slider.AccessibilityHint = hint;
	}

	internal void UpdateIsEnabled(bool isEnabled)
	{
		// First, because UIKit can cancel the touch of a control that gets disabled, which would restore the old values
		if (!isEnabled)
		{
			ForgetDrag();
		}

		Enabled = lowerSlider.Enabled = upperSlider.Enabled = isEnabled;
		track.Alpha = isEnabled ? 1 : 0.5f;
		ShowThumbColors();
		SetNeedsLayout();
	}

	// Without reporting it, so that whatever UIKit still sends for its touch changes nothing
	internal void ForgetDrag() => drag = null;

	static bool IsGlassThumb(CGRect thumb) => thumb.Width > thumb.Height;

	static void SetCornerRadius(UIView view, double radius) => view.Layer.CornerRadius = (nfloat)Math.Min(radius, view.Bounds.Width / 2);

	// Compared with the color set here, not with the slider's: that one also returns an app's UISlider.Appearance, which setting null would remove
	static void SetThumbColor(UISlider slider, UIColor? color, ref UIColor? currentColor)
	{
		if (!Equals(currentColor, color))
		{
			slider.ThumbTintColor = currentColor = color;
		}
	}

	void ShowThumbColors()
	{
		// iOS 15 keeps an app's color on a disabled thumb, later versions drop it
		SetThumbColor(lowerSlider, Enabled ? lowerThumbColor : null, ref shownLowerThumbColor);
		SetThumbColor(upperSlider, Enabled ? upperThumbColor : null, ref shownUpperThumbColor);
	}

	double GetPosition(RangeSliderThumb thumb) => thumb is RangeSliderThumb.Lower ? values.LowerPosition : values.UpperPosition;

	// Can lie beyond the track: a finger that holds the thumb beside its center has to go past the end to bring the thumb there.
	// UIKit mirrors the thumb rectangles in right-to-left, so this needs no direction.
	double GetPosition(UITouch touch)
	{
		var centerAtMinimum = GetThumbRectangle(0).GetMidX();
		var centerAtMaximum = GetThumbRectangle(1).GetMidX();

		return (touch.LocationInView(this).X - centerAtMinimum) / (centerAtMaximum - centerAtMinimum);
	}

	CGRect GetThumbRectangle(double position) => lowerSlider.ThumbRectForBounds(lowerSlider.Bounds, NativeTrackRectangle, (float)position);

	RangeSliderTrackShapes GetTrackShapes(double nativeTrackThickness) =>
		new(trackThickness, selectedRangeThickness, trackCornerRadius, selectedRangeCornerRadius, nativeTrackThickness);

	RangeSliderDrag CreateDrag(double pressedPosition)
	{
		var thumbRadius = GetThumbRectangle(0).Width / 2 / Math.Abs(GetThumbRectangle(1).GetMidX() - GetThumbRectangle(0).GetMidX());

		return new RangeSliderDrag(pressedPosition, values.LowerPosition, values.UpperPosition, thumbRadius);
	}

	void MoveDrag(double position)
	{
		if (drag is not RangeSliderDrag currentDrag)
		{
			return;
		}

		var hadThumb = currentDrag.Thumb is not null;
		if (!currentDrag.TryGetThumbPosition(position, out var thumbPosition))
		{
			return;
		}

		if (!hadThumb)
		{
			ThumbDragStarted?.Invoke(this, EventArgs.Empty);
		}

		ThumbMoved?.Invoke(this, new(thumbPosition.Thumb, values.GetValueAtPosition(thumbPosition.Position)));
	}

	void CancelDrag()
	{
		if (drag is not null)
		{
			ForgetDrag();
			ThumbDragCanceled?.Invoke(this, EventArgs.Empty);
		}
	}

	void MoveThumb(RangeSliderThumb thumb, RangeSliderMove move) => ThumbMoved?.Invoke(this, new(thumb, values.GetNextValue(thumb, move)));

	RangeSliderMove? GetMove(UIKeyboardHidUsage keyCode, string characters) => keyCode switch
	{
		UIKeyboardHidUsage.KeyboardLeftArrow => IsRightToLeft ? RangeSliderMove.Increase : RangeSliderMove.Decrease,
		UIKeyboardHidUsage.KeyboardRightArrow => IsRightToLeft ? RangeSliderMove.Decrease : RangeSliderMove.Increase,
		UIKeyboardHidUsage.KeyboardUpArrow => RangeSliderMove.Increase,
		UIKeyboardHidUsage.KeyboardDownArrow => RangeSliderMove.Decrease,
		UIKeyboardHidUsage.KeyboardPageUp => RangeSliderMove.IncreaseByLargeStep,
		UIKeyboardHidUsage.KeyboardPageDown => RangeSliderMove.DecreaseByLargeStep,
		UIKeyboardHidUsage.KeyboardHome => RangeSliderMove.ToMinimum,
		UIKeyboardHidUsage.KeyboardEnd => RangeSliderMove.ToMaximum,
		// By character, because the keys that type them differ between keyboard layouts
		_ => characters switch
		{
			"+" => RangeSliderMove.Increase,
			"-" => RangeSliderMove.Decrease,
			_ => null
		}
	};

	bool TryFocusOtherThumb(bool isBackward)
	{
		var nextThumb = isBackward ? RangeSliderThumb.Lower : RangeSliderThumb.Upper;
		if (focusedThumb == nextThumb)
		{
			return false;
		}

		focusedThumb = nextThumb;
		UpdateFocusEffect();
		return true;
	}

	void UpdateFocusEffect()
	{
		var thumb = GetThumbRectangle(GetPosition(focusedThumb));
		FocusEffect = UIFocusHaloEffect.Create(UIBezierPath.FromRoundedRect(thumb, thumb.Height / 2));
	}

	bool TryGetGlassThumbAt(CGPoint point, [NotNullWhen(true)] out UISlider? slider)
	{
		var lowerThumb = GetThumbRectangle(values.LowerPosition);
		var upperThumb = GetThumbRectangle(values.UpperPosition);
		var isLowerNearest = Math.Abs(point.X - lowerThumb.GetMidX()) <= Math.Abs(point.X - upperThumb.GetMidX());
		var thumb = isLowerNearest ? lowerThumb : upperThumb;

		slider = IsGlassThumb(thumb) && point.X >= thumb.Left && point.X <= thumb.Right
			? GetSlider(isLowerNearest ? RangeSliderThumb.Lower : RangeSliderThumb.Upper)
			: null;
		return slider is not null;
	}

	void ShowThumbPositions()
	{
		lowerSlider.Value = (float)values.LowerPosition;
		upperSlider.Value = (float)values.UpperPosition;
	}

	void LayoutTracks()
	{
		var nativeTrack = NativeTrackRectangle;
		var shapes = GetTrackShapes(nativeTrack.Height);
		var lowerCenter = GetThumbRectangle(values.LowerPosition).GetMidX();
		var upperCenter = GetThumbRectangle(values.UpperPosition).GetMidX();

		// No ClipsToBounds on the track: a thicker selected range must show
		track.Frame = new CGRect(nativeTrack.X, nativeTrack.GetMidY() - (shapes.TrackThickness / 2), nativeTrack.Width, shapes.TrackThickness);
		selectedRange.Frame = new CGRect(
			Math.Min(lowerCenter, upperCenter) - nativeTrack.X,
			(shapes.TrackThickness - shapes.SelectedRangeThickness) / 2,
			Math.Abs(upperCenter - lowerCenter),
			shapes.SelectedRangeThickness);

		// The glass thumb comes with a fainter track than the round one
		track.BackgroundColor = trackColor ?? (IsGlassThumb(GetThumbRectangle(0)) ? UIColor.Label.ColorWithAlpha(0.1f) : UIColor.SystemFill);
		ShowSelectedRangeColor();

		SetCornerRadius(track, shapes.TrackCornerRadius);
		SetCornerRadius(selectedRange, shapes.SelectedRangeCornerRadius);
	}

	void ShowSelectedRangeColor() =>
		selectedRange.BackgroundColor = selectedRangeColor ?? (nativeSelectedRangeColor ??= CreateNativeSelectedRangeColor(TintColor));

	// UISlider turns gray in an inactive Mac window, unless the app chose its color
	static UIColor? CreateNativeSelectedRangeColor(UIColor? tintColor) => OperatingSystem.IsMacCatalyst() && tintColor is not null
		? UIColor.FromDynamicProvider(traits => (traits.ActiveAppearance is UIUserInterfaceActiveAppearance.Inactive ? UIColor.SecondaryLabel : tintColor).GetResolvedColor(traits))
		: tintColor;

	// Disabled thumbs are translucent: without a hole under each one, the track and the other thumb show through
	void UpdateDisabledMasks()
	{
		if (Enabled || Bounds.IsEmpty)
		{
			track.Layer.Mask = null;
			upperSlider.Layer.Mask = null;
			return;
		}

		var lowerThumb = GetDrawnThumbRectangle(values.LowerPosition);
		var upperThumb = GetDrawnThumbRectangle(values.UpperPosition);
		var tracks = ConvertRectFromView(track.Bounds.UnionWith(selectedRange.Frame), track);

		track.Layer.Mask = CreateMaskWithHoles(track, tracks, lowerThumb, upperThumb);
		upperSlider.Layer.Mask = CreateMaskWithHoles(upperSlider, Bounds.Inset(-largestThumbShadow, -largestThumbShadow), lowerThumb);
	}

	// A picture, because overlapping holes of one path fill each other again, and iOS 17 ignores the mask of a mask
	CALayer CreateMaskWithHoles(UIView view, CGRect visibleArea, params CGRect[] holes)
	{
		var area = ConvertRectToView(visibleArea, view);
		using var renderer = new UIGraphicsImageRenderer(area.Size);
		using var image = renderer.CreateImage(context =>
		{
			UIColor.Black.SetFill();
			context.FillRect(new CGRect(CGPoint.Empty, area.Size));

			foreach (var hole in holes)
			{
				var holeInArea = ConvertRectToView(hole, view);
				holeInArea.Offset(-area.X, -area.Y);
				using var path = UIBezierPath.FromRoundedRect(holeInArea, holeInArea.Height / 2);
				path.Fill(CGBlendMode.Clear, 1);
			}
		});

		return new CALayer { Frame = area, Contents = image.CGImage };
	}

	CGRect GetDrawnThumbRectangle(double position)
	{
		var thumb = GetThumbRectangle(position);
		if (!IsGlassThumb(thumb))
		{
			// UIKit draws the round thumb 27 wide in its 31, and two thirds of a point above the middle
			thumb = thumb.Inset(2, 2);
			thumb.Offset(0, (nfloat)(-2.0 / 3));
		}

		return thumb;
	}

	// It reaches the container through Superview and subscribes without captures: a reference from a child to its parent would leak both
	sealed class ThumbSlider : UISlider
	{
		bool isDragged;

		public ThumbSlider(RangeSliderThumb thumb)
		{
			Thumb = thumb;

			// First: in the Mac idiom the track colors throw otherwise
			if (UIDevice.CurrentDevice.UserInterfaceIdiom is UIUserInterfaceIdiom.Mac)
			{
				PreferredBehavioralStyle = UIBehavioralStyle.Pad;
			}

			MinValue = 0;
			MaxValue = 1;
			Value = thumb is RangeSliderThumb.Lower ? 0 : 1;
			MinimumTrackTintColor = UIColor.Clear;
			MaximumTrackTintColor = UIColor.Clear;

			// While UIKit tracks a touch, and for a while after it, it moves the slider to places the thumb can't have
			ValueChanged += static (sender, _) => ((sender as ThumbSlider)?.Superview as MauiRangeSlider)?.ShowThumbPositions();

			// Also without TouchesCancelled, when the control leaves the window during a drag
			TouchCancel += static (sender, _) => (sender as ThumbSlider)?.CancelDrag();
		}

		public RangeSliderThumb Thumb { get; }

		public override string? AccessibilityValue
		{
			get => Superview is MauiRangeSlider container ? container.values.GetSpokenValue(Thumb, CultureInfo.CurrentCulture) : base.AccessibilityValue;
			set => base.AccessibilityValue = value;
		}

		// Both sliders cover the whole control, so the default frame would be the same for both
		public override CGRect AccessibilityFrame
		{
			get
			{
				if (Superview is not MauiRangeSlider container)
				{
					return base.AccessibilityFrame;
				}

				var thumb = container.GetThumbRectangle(container.GetPosition(Thumb));
				var frame = thumb.Inset(
					(nfloat)Math.Min(0, (thumb.Width - smallestTouchSize) / 2),
					(nfloat)Math.Min(0, (thumb.Height - smallestTouchSize) / 2));

				return UIAccessibility.ConvertFrameToScreenCoordinates(frame, container);
			}
			set => base.AccessibilityFrame = value;
		}

		public override void AccessibilityIncrement() => (Superview as MauiRangeSlider)?.MoveThumb(Thumb, RangeSliderMove.IncreaseByLargeStep);

		public override void AccessibilityDecrement() => (Superview as MauiRangeSlider)?.MoveThumb(Thumb, RangeSliderMove.DecreaseByLargeStep);

		// Not UIKit's touch events: in a scroll view it reports the end of a tap before its start, and nothing after that
		public override void TouchesBegan(NSSet touches, UIEvent? evt)
		{
			base.TouchesBegan(touches, evt);
			isDragged = touches.AnyObject is UITouch touch && Superview is MauiRangeSlider container && container.BeginTracking(touch, evt);
		}

		public override void TouchesMoved(NSSet touches, UIEvent? evt)
		{
			base.TouchesMoved(touches, evt);

			if (isDragged && touches.AnyObject is UITouch touch)
			{
				(Superview as MauiRangeSlider)?.ContinueTracking(touch, evt);
			}
		}

		public override void TouchesEnded(NSSet touches, UIEvent? evt)
		{
			base.TouchesEnded(touches, evt);

			if (isDragged)
			{
				isDragged = false;
				(Superview as MauiRangeSlider)?.EndTracking(touches.AnyObject as UITouch, evt);
			}
		}

		public override void TouchesCancelled(NSSet touches, UIEvent? evt)
		{
			base.TouchesCancelled(touches, evt);
			CancelDrag();
		}

		void CancelDrag()
		{
			if (isDragged)
			{
				isDragged = false;
				(Superview as MauiRangeSlider)?.CancelDrag();
			}
		}
	}

	[Export("accessibilityElements")]
	NSArray GetThumbsLowerFirst() => NSArray.FromNSObjects(lowerSlider, upperSlider);
}