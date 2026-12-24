using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class RangeSliderTests
{
	// The finger of a test: the slider whose touch UIKit would track, or nothing when the control tracks it
	static UISlider? touchedSlider;
	static double touchedPosition;

	[Fact]
	public async Task HitTest_ReturnsTheTouchedThumbOrTheContainer()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, handler =>
		{
			var platformView = handler.PlatformView;
			var slider = platformView.GetSlider(RangeSliderThumb.Upper);
			var thumb = GetThumbRectangle(slider, slider.Value);

			// Act
			var onThumb = platformView.HitTest(new CGPoint(thumb.GetMidX(), thumb.GetMidY()), null);
			var onTrack = platformView.HitTest(GetPoint(platformView, 0.5), null);
			view.IsEnabled = false;
			var onDisabledThumb = platformView.HitTest(new CGPoint(thumb.GetMidX(), thumb.GetMidY()), null);

			// Assert
			// Only the glass thumb, which is wider than high, is tracked by UIKit
			Assert.Same(thumb.Width > thumb.Height ? slider : platformView, onThumb);
			Assert.Same(platformView, onTrack);
			// UIKit returns no view for a disabled control on some versions, and the control itself on others
			Assert.False(onDisabledThumb is UISlider);
		});
	}

	[Theory]
	[InlineData(500, 10, false)]
	[InlineData(10, 500, true)]
	public async Task SidewaysPanOfAnotherView_DoesNotBegin(double horizontalVelocity, double verticalVelocity, bool expectedCanBegin)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider();

		await AttachAsync(view, handler =>
		{
			using var otherView = new UIView();
			using var pan = new MovingPanGestureRecognizer(new CGPoint(horizontalVelocity, verticalVelocity));
			otherView.AddGestureRecognizer(pan);

			// Act
			var canBegin = handler.PlatformView.GestureRecognizerShouldBegin(pan);

			// Assert
			Assert.Equal(expectedCanBegin, canBegin);
		});
	}

	[Fact]
	public async Task ThumbsWithOneValue_HaveOneCenter()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 40, UpperValue = 40 };

		await AttachAsync(view, handler =>
		{
			var lowerSlider = handler.PlatformView.GetSlider(RangeSliderThumb.Lower);
			var upperSlider = handler.PlatformView.GetSlider(RangeSliderThumb.Upper);

			// Act
			var lowerThumb = GetThumbRectangle(lowerSlider, lowerSlider.Value);
			var upperThumb = GetThumbRectangle(upperSlider, upperSlider.Value);

			// Assert
			AotSafeAssert.Equal(lowerThumb, upperThumb);
		});
	}

	[Theory]
	[InlineData("", "Range start", "Range end")]
	[InlineData("Price", "Price, Range start", "Price, Range end")]
	public async Task AccessibilityElements_AreTheTwoThumbs(string description, string expectedLowerName, string expectedUpperName)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider();
		if (description.Length > 0)
		{
			SemanticProperties.SetDescription(view, description);
		}

		await AttachAsync(view, handler =>
		{
			// Act
			var array = Assert.IsType<NSArray>(handler.PlatformView.ValueForKey(new NSString("accessibilityElements")), false);
			var elements = NSArray.FromArrayNative<UIView>(array);

			// Assert
			Assert.NotNull(elements);
			Assert.Equal([handler.PlatformView.GetSlider(RangeSliderThumb.Lower), handler.PlatformView.GetSlider(RangeSliderThumb.Upper)], elements);
			Assert.Equal([expectedLowerName, expectedUpperName], elements.Select(static element => element.AccessibilityLabel));
			Assert.False(handler.PlatformView.IsAccessibilityElement);
		});
	}

	[Fact]
	public async Task ValueChangedAfterTheDrag_ChangesNothing()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, StepSize = 10, LowerValue = 20, UpperValue = 70 };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			var slider = handler.PlatformView.GetSlider(RangeSliderThumb.Upper);
			SendTouch(slider.TouchesBegan, GetPoint(handler.PlatformView, 0.7));
			SendTouch(slider.TouchesMoved, GetPoint(handler.PlatformView, 0.88));
			SendTouch(slider.TouchesEnded, GetPoint(handler.PlatformView, 0.88));

			// Act
			slider.Value = 0.33f;
			slider.SendActionForControlEvents(UIControlEvent.ValueChanged);

			// Assert
			AotSafeAssert.Equal((20, 90), (view.LowerValue, view.UpperValue));
			Assert.Equal(0.9f, slider.Value);
			AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));
		});
	}

	// In a scroll view, UIKit reports the end of a tap on a glass thumb before its start, and nothing after that
	[Fact]
	public async Task TapInAScrollView_CompletesTheDrag()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			var slider = handler.PlatformView.GetSlider(RangeSliderThumb.Lower);
			var point = GetPoint(handler.PlatformView, 0.25);

			// Act
			slider.SendActionForControlEvents(UIControlEvent.TouchUpInside);
			slider.SendActionForControlEvents(UIControlEvent.ValueChanged);
			SendTouch(slider.TouchesBegan, point);
			SendTouch(slider.TouchesEnded, point);

			// Assert
			AotSafeAssert.Equal((25, 75), (view.LowerValue, view.UpperValue));
			AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));

			// Act
			Drag(handler, 0.75, 0.6);

			// Assert
			Assert.Equal(60, view.UpperValue, 0.5);
			AotSafeAssert.Equal((2, 2), (events.Started, events.Completed));
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TouchCancel_RestoresTheValues(bool isTrackedByTheSlider)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 400 };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			var platformView = handler.PlatformView;
			var slider = platformView.GetSlider(RangeSliderThumb.Lower);

			// Act
			if (isTrackedByTheSlider)
			{
				SendTouch(slider.TouchesBegan, GetPoint(platformView, 0.25));
				SendTouch(slider.TouchesMoved, GetPoint(platformView, 0.4));
				slider.SendActionForControlEvents(UIControlEvent.TouchCancel);
			}
			else
			{
				using var press = new FingerTouch(GetPoint(platformView, 0.25));
				using var move = new FingerTouch(GetPoint(platformView, 0.4));
				platformView.BeginTracking(press, null);
				platformView.ContinueTracking(move, null);
				platformView.CancelTracking(null);
			}

			// Assert
			AotSafeAssert.Equal((25, 400), (view.LowerValue, view.UpperValue));
			Assert.Equal(0.25f, slider.Value);
			AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));
		});
	}

	[Fact]
	public async Task TabMovesFromTheLowerToTheUpperThumbThenOut()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, StepSize = 1, LowerValue = 20, UpperValue = 50 };

		await AttachAsync(view, handler =>
		{
			var platformView = handler.PlatformView;

			// Act
			var isTabToUpperHandled = platformView.TryHandleKey(UIKeyboardHidUsage.KeyboardTab, "\t", 0);
			platformView.TryHandleKey(UIKeyboardHidUsage.KeyboardRightArrow, string.Empty, 0);
			var isTabOutHandled = platformView.TryHandleKey(UIKeyboardHidUsage.KeyboardTab, "\t", 0);
			var isShiftTabToLowerHandled = platformView.TryHandleKey(UIKeyboardHidUsage.KeyboardTab, "\t", UIKeyModifierFlags.Shift);
			platformView.TryHandleKey(UIKeyboardHidUsage.KeyboardRightArrow, string.Empty, 0);
			var isShiftTabOutHandled = platformView.TryHandleKey(UIKeyboardHidUsage.KeyboardTab, "\t", UIKeyModifierFlags.Shift);

			// Assert
			Assert.True(isTabToUpperHandled);
			Assert.False(isTabOutHandled);
			Assert.True(isShiftTabToLowerHandled);
			Assert.False(isShiftTabOutHandled);
			AotSafeAssert.Equal((21, 51), (view.LowerValue, view.UpperValue));
		});
	}

	[Theory]
	[InlineData((long)UIKeyModifierFlags.Command)]
	[InlineData((long)UIKeyModifierFlags.Alternate)]
	[InlineData((long)UIKeyModifierFlags.Control)]
	public async Task KeyWithAModifier_IsLeftToTheApp(long modifiers)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, handler =>
		{
			// Act
			var isHandled = handler.PlatformView.TryHandleKey(UIKeyboardHidUsage.KeyboardRightArrow, string.Empty, (UIKeyModifierFlags)modifiers);

			// Assert
			Assert.False(isHandled);
			AotSafeAssert.Equal((25d, 75d), (view.LowerValue, view.UpperValue));
		});
	}

	[Fact]
	public async Task AccessibilityFrames_AreAroundEachThumb()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, handler =>
		{
			// Act
			var lowerFrame = handler.PlatformView.GetSlider(RangeSliderThumb.Lower).AccessibilityFrame;
			var upperFrame = handler.PlatformView.GetSlider(RangeSliderThumb.Upper).AccessibilityFrame;

			// Assert
			// The conversion to screen coordinates can lose a fraction of a point
			Assert.True(lowerFrame.Width > 43.5 && upperFrame.Width > 43.5, "A thumb's frame is too small to touch.");
			Assert.True(lowerFrame.Right < upperFrame.Left, "The frames of the two thumbs overlap.");
		});
	}

	[Theory]
	[InlineData(47, 53)]
	[InlineData(50, 50)]
	public async Task OverlappingDisabledThumbs_LookLikeOneDisabledThumb(double lowerValue, double upperValue)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = lowerValue, UpperValue = upperValue, IsEnabled = false };
		var platformSlider = new Slider { Maximum = 100, Value = 50, IsEnabled = false };
		var layout = new VerticalStackLayout { WidthRequest = 300, BackgroundColor = Colors.White, Children = { view, platformSlider } };

		await AttachAndRun(layout, async _ =>
		{
			await platformSlider.OnLoadedAsync();
			var rangeSliderView = Assert.IsType<RangeSliderHandler>(view.Handler).PlatformView;
			var sliderView = Assert.IsType<UIView>(platformSlider.Handler?.PlatformView, false);

			// Act & Assert
			await AssertEventually(async () =>
				(await VisualBehaviorHelpers.GetImageAsync(rangeSliderView, MauiContext))
					.HasSameMiddlePixel(await VisualBehaviorHelpers.GetImageAsync(sliderView, MauiContext), 0.5),
				timeout: 5000, message: "Where the disabled thumbs overlap, something shows through.");

			// Act
			view.TrackThickness = 40;

			// Assert
			await VisualBehaviorHelpers.WaitForImageAsync(rangeSliderView, MauiContext, static image => image.GetColumnHeight(0.5) >= 39, "The track does not show above and below the point where the thumbs cross.");
		});
	}

	[Fact]
	public async Task OneThumbColor_KeepsTheAppsAppearanceOnTheOtherThumb()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var originalColor = await InvokeOnMainThreadAsync(() => UISlider.Appearance.ThumbTintColor);
		await InvokeOnMainThreadAsync(() => UISlider.Appearance.ThumbTintColor = Colors.Purple.ToPlatform());

		try
		{
			await AttachAsync(view, async handler =>
			{
				// Act
				view.LowerThumbColor = Colors.Red;

				// Assert
				await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
					static image => image.Contains(Colors.Red, GetThumbArea(0.25, FlowDirection.LeftToRight, 0.04))
						&& image.Contains(Colors.Purple, GetThumbArea(0.75, FlowDirection.LeftToRight, 0.04)),
					"The other thumb lost the color of the app's UISlider.Appearance.");
			});
		}
		finally
		{
			await InvokeOnMainThreadAsync(() => UISlider.Appearance.ThumbTintColor = originalColor);
		}
	}

	[Fact]
	public async Task ThemeChange_ShowsTheNativeColors()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, UpperValue = 50 };
		var layout = new VerticalStackLayout { WidthRequest = 300, Children = { view } };

		await AttachAndRun(layout, async _ =>
		{
			await view.OnLoadedAsync();
			var rangeSliderView = Assert.IsType<RangeSliderHandler>(view.Handler).PlatformView;
			var layoutView = Assert.IsType<UIView>(layout.Handler?.PlatformView, false);

			foreach (var style in (UIUserInterfaceStyle[])[UIUserInterfaceStyle.Light, UIUserInterfaceStyle.Dark, UIUserInterfaceStyle.Light])
			{
				// Act
				// The test window doesn't follow Application.UserAppTheme
				layoutView.OverrideUserInterfaceStyle = style;
				await AssertEventually(() => rangeSliderView.TraitCollection.UserInterfaceStyle == style, message: $"The views didn't switch to the {style} style.");

				// UISlider doesn't redraw its track for a new style on every iOS version, so only a new one shows the platform's color
				var platformSlider = new Slider { Maximum = 100, Value = 50 };
				layout.Add(platformSlider);
				await platformSlider.OnLoadedAsync();
				var sliderView = Assert.IsType<UIView>(platformSlider.Handler?.PlatformView, false);

				// Assert
				await AssertEventually(async () =>
				{
					var image = await VisualBehaviorHelpers.GetImageAsync(rangeSliderView, MauiContext);
					var expectedImage = await VisualBehaviorHelpers.GetImageAsync(sliderView, MauiContext);

					return new[] { 0.25, 0.5, 0.75 }.All(column => image.HasSameMiddlePixel(expectedImage, column));
				}, timeout: 5000, message: $"The colors in the {style} style are not the platform slider's.");

				layout.Remove(platformSlider);
			}
		});
	}

#if MACCATALYST
	[Theory]
	[InlineData(UIUserInterfaceActiveAppearance.Active)]
	[InlineData(UIUserInterfaceActiveAppearance.Inactive)]
	public async Task DefaultColors_AreTheNativeOnesInActiveAndInactiveWindows(UIUserInterfaceActiveAppearance windowAppearance)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, UpperValue = 50 };
		var platformSlider = CreatePlatformSlider(100, 50);
		var layout = new VerticalStackLayout { WidthRequest = 300, Children = { view, platformSlider } };

		await AttachAndRun(layout, async _ =>
		{
			await platformSlider.OnLoadedAsync();
			var rangeSliderView = Assert.IsType<RangeSliderHandler>(view.Handler).PlatformView;
			var sliderView = Assert.IsType<UIView>(platformSlider.Handler?.PlatformView, false);

			// Act
			rangeSliderView.TraitOverrides.ActiveAppearance = windowAppearance;
			sliderView.TraitOverrides.ActiveAppearance = windowAppearance;

			// Assert
			await AssertEventually(async () =>
			{
				var image = await VisualBehaviorHelpers.GetImageAsync(rangeSliderView, MauiContext);
				var expectedImage = await VisualBehaviorHelpers.GetImageAsync(sliderView, MauiContext);

				return new[] { 0.25, 0.75 }.All(column => image.HasSameMiddlePixel(expectedImage, column));
			}, timeout: 5000, message: $"The colors in a window that is {windowAppearance} are not the platform slider's.");
		});
	}
#endif

	static CGRect GetThumbRectangle(UISlider slider, double position) =>
		slider.ThumbRectForBounds(slider.Bounds, slider.TrackRectForBounds(slider.Bounds), (float)position);

	// Where a finger is when it points at a position of the track, in the control's coordinates
	static CGPoint GetPoint(MauiRangeSlider platformView, double position)
	{
		var slider = platformView.GetSlider(RangeSliderThumb.Lower);
		var centerAtMinimum = GetThumbRectangle(slider, 0).GetMidX();
		var centerAtMaximum = GetThumbRectangle(slider, 1).GetMidX();

		return new CGPoint(centerAtMinimum + ((nfloat)position * (centerAtMaximum - centerAtMinimum)), platformView.Bounds.GetMidY());
	}

	private static partial (double Lower, double Upper) GetThumbPositions(RangeSliderHandler handler) =>
		(handler.PlatformView.GetSlider(RangeSliderThumb.Lower).Value, handler.PlatformView.GetSlider(RangeSliderThumb.Upper).Value);

	// UIKit asks the control which view a new touch belongs to, and sends the touch there
	private static partial void Press(RangeSliderHandler handler, double position)
	{
		var platformView = handler.PlatformView;
		var point = GetPoint(platformView, position);

		touchedPosition = position;
		touchedSlider = platformView.HitTest(point, null) as UISlider;

		if (touchedSlider is not null)
		{
			SendTouch(touchedSlider.TouchesBegan, point);
		}
		else
		{
			using var touch = new FingerTouch(point);
			platformView.BeginTracking(touch, null);
		}
	}

	private static partial void DragTo(RangeSliderHandler handler, double position)
	{
		var point = GetPoint(handler.PlatformView, position);
		touchedPosition = position;

		if (touchedSlider is not null)
		{
			SendTouch(touchedSlider.TouchesMoved, point);
		}
		else
		{
			using var touch = new FingerTouch(point);
			handler.PlatformView.ContinueTracking(touch, null);
		}
	}

	private static partial void Release(RangeSliderHandler handler)
	{
		var point = GetPoint(handler.PlatformView, touchedPosition);

		if (touchedSlider is not null)
		{
			SendTouch(touchedSlider.TouchesEnded, point);
			touchedSlider = null;
		}
		else
		{
			using var touch = new FingerTouch(point);
			handler.PlatformView.EndTracking(touch, null);
		}
	}

	static void SendTouch(Action<NSSet, UIEvent?> sendTouches, CGPoint point)
	{
		using var touch = new FingerTouch(point);
		using var touches = new NSSet(touch);
		sendTouches(touches, null);
	}

	private static partial void PressKey(RangeSliderHandler handler, bool isLowerThumb, TestKey key)
	{
		var platformView = handler.PlatformView;
		platformView.TryHandleKey(UIKeyboardHidUsage.KeyboardTab, "\t", isLowerThumb ? UIKeyModifierFlags.Shift : 0);

		var (keyCode, characters) = key switch
		{
			TestKey.Left => (UIKeyboardHidUsage.KeyboardLeftArrow, string.Empty),
			TestKey.Right => (UIKeyboardHidUsage.KeyboardRightArrow, string.Empty),
			TestKey.Up => (UIKeyboardHidUsage.KeyboardUpArrow, string.Empty),
			TestKey.Down => (UIKeyboardHidUsage.KeyboardDownArrow, string.Empty),
			TestKey.PageUp => (UIKeyboardHidUsage.KeyboardPageUp, string.Empty),
			TestKey.PageDown => (UIKeyboardHidUsage.KeyboardPageDown, string.Empty),
			TestKey.Home => (UIKeyboardHidUsage.KeyboardHome, string.Empty),
			TestKey.End => (UIKeyboardHidUsage.KeyboardEnd, string.Empty),
			TestKey.Add => (UIKeyboardHidUsage.KeyboardEqualSign, "+"),
			TestKey.Subtract => (UIKeyboardHidUsage.KeyboardHyphen, "-"),
			_ => throw new ArgumentOutOfRangeException(nameof(key))
		};

		Assert.True(platformView.TryHandleKey(keyCode, characters, 0));
	}

	private static partial (string Name, string Value, string Hint) GetScreenReaderText(RangeSliderHandler handler, bool isLowerThumb)
	{
		var slider = handler.PlatformView.GetSlider(isLowerThumb ? RangeSliderThumb.Lower : RangeSliderThumb.Upper);

		return (slider.AccessibilityLabel ?? string.Empty, slider.AccessibilityValue ?? string.Empty, slider.AccessibilityHint ?? string.Empty);
	}

	private static partial void IncreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb) =>
		handler.PlatformView.GetSlider(isLowerThumb ? RangeSliderThumb.Lower : RangeSliderThumb.Upper).AccessibilityIncrement();

	private static partial void DecreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb) =>
		handler.PlatformView.GetSlider(isLowerThumb ? RangeSliderThumb.Lower : RangeSliderThumb.Upper).AccessibilityDecrement();

	private static partial View CreatePlatformSlider(double maximum, double value) => new Slider { Maximum = maximum, Value = value };

	sealed class FingerTouch(CGPoint location) : UITouch
	{
		public override CGPoint LocationInView(UIView? view) => location;
	}

	sealed class MovingPanGestureRecognizer(CGPoint velocity) : UIPanGestureRecognizer
	{
		public override CGPoint VelocityInView(UIView? view) => velocity;
	}
}