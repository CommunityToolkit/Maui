using System.Diagnostics;
using System.Globalization;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Views.Accessibility;
using AndroidX.AppCompat.App;
using AndroidX.Core.Content.Resources;
using AndroidX.Core.View.Accessibility;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.DeviceTests.Runners.HeadlessRunner;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using AAction = Android.Views.Accessibility.Action;
using AButtonLayout = Android.Widget.FrameLayout;
using AColor = Android.Graphics.Color;
using ARect = Android.Graphics.Rect;
using ATheme = Android.Content.Res.Resources.Theme;
using AView = Android.Views.View;
using Color = Microsoft.Maui.Graphics.Color;
using LabelFormatter = Google.Android.Material.Slider.LabelFormatter;
using MaterialRangeSlider = Google.Android.Material.Slider.RangeSlider;
using MaterialSlider = Google.Android.Material.Slider.Slider;
using View = Microsoft.Maui.Controls.View;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class RangeSliderTests
{
	const int captureTimeoutInMilliseconds = 10_000;

	static long touchDownTime;
	static double lastTouchPosition;
	static (MauiRangeSlider? View, bool IsLowerThumb) keyTarget;

	protected override MauiAppBuilder ConfigureBuilder(MauiAppBuilder mauiAppBuilder) =>
		base.ConfigureBuilder(mauiAppBuilder).ConfigureMauiHandlers(static handlers => handlers.AddHandler<PlatformSliderView, PlatformSliderHandler>());

	// A test that uses RequestFocusFromTouch takes the window out of touch mode, where Material moves the focused thumb instead of the nearest one
	protected override async ValueTask InitializeAsyncCore()
	{
		await base.InitializeAsyncCore();

		var decorView = Platform.CurrentActivity?.Window?.DecorView;
		if (MauiTestInstrumentation.Current is not MauiTestInstrumentation instrumentation || decorView is null || decorView.IsInTouchMode)
		{
			return;
		}

		// A system crash dialog in front would get the touch
		await SoftKeyboardHelpers.EnsureWindowHasFocusAsync(decorView, captureTimeoutInMilliseconds);

		await Task.Run(() =>
		{
			var automation = instrumentation.UiAutomation ?? throw new InvalidOperationException("No UiAutomation.");
			var downTime = SystemClock.UptimeMillis();

			foreach (var action in new[] { MotionEventActions.Down, MotionEventActions.Cancel })
			{
				using var motionEvent = MotionEvent.Obtain(downTime, SystemClock.UptimeMillis(), action, decorView.Width / 2f, decorView.Height / 2f, 0) ?? throw new InvalidOperationException("No motion event.");
				motionEvent.SetSource(InputSourceType.Touchscreen);
				automation.InjectInputEvent(motionEvent, true);
			}
		});

		await AssertEventually(() => decorView.IsInTouchMode, captureTimeoutInMilliseconds, message: "The window never entered touch mode.");
	}

	[Fact]
	public async Task ScrollThatStartsOnTheSlider_RaisesNoDragEvents()
	{
		// Arrange
		SetupBuilder();

		// Act & Assert
		await RunInScrollViewAsync(async (view, events, scrollView, getPoint) =>
		{
			var valuesBeforeScrolling = (view.LowerValue, view.UpperValue);

			// Act
			var (x, y) = getPoint(0.5);
			await SendGestureAsync(scrollView, [(x, y), (x, y - 50), (x, y - 100), (x, y - 150), (x, y - 200)]);

			// Assert
			Assert.True(scrollView.ScrollY > 0, "The page did not scroll, so the gesture proves nothing.");
			AotSafeAssert.Equal((0, 0), (events.Started, events.Completed));
			AotSafeAssert.Equal(valuesBeforeScrolling, (view.LowerValue, view.UpperValue));
		});

		await RunInScrollViewAsync(async (view, events, scrollView, getPoint) =>
		{
			// Act
			await SendGestureAsync(scrollView, [getPoint(0.9)]);

			// Assert
			AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));
			Assert.Equal(90, view.UpperValue, 0.5);
		});

		await RunInScrollViewAsync(async (view, events, scrollView, getPoint) =>
		{
			// Act
			await SendGestureAsync(scrollView, [getPoint(0.75), getPoint(0.85), getPoint(0.9)]);

			// Assert
			AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));
			Assert.Equal(90, view.UpperValue, 0.5);
		});
	}

	[Theory]
	[InlineData(25d, 400d, null!)]
	[InlineData(25d, 75d, 10d)]
	public async Task CanceledTouch_RestoresBothValues(double lowerValue, double upperValue, double? stepSize)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, StepSize = stepSize, LowerValue = lowerValue, UpperValue = upperValue };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			Press(handler, 0.25);
			DragTo(handler, 0.4);
			Assert.Equal(40, view.LowerValue, 0.5);

			// Act
			SendTouch(handler.PlatformView, MotionEventActions.Cancel, lastTouchPosition);

			// Assert
			AotSafeAssert.Equal((lowerValue, upperValue), (view.LowerValue, view.UpperValue));
			AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));
			Assert.Equal(lowerValue / 100, GetThumbPositions(handler).Lower, positionTolerance);
		});
	}

	[Fact]
	public async Task SettingValues_KeepsTheFocusedThumb()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 50 };

		await AttachAsync(view, handler =>
		{
			var platformView = handler.PlatformView;
			Assert.True(platformView.RequestFocusFromTouch(), "The slider does not take the focus.");
			SendKey(platformView, Keycode.Tab);

			// Act
			SendKey(platformView, Keycode.DpadRight);
			SendKey(platformView, Keycode.DpadRight);

			// Assert
			Assert.Equal(1, platformView.FocusedThumbIndex);
			AotSafeAssert.Equal((25, 52), (view.LowerValue, view.UpperValue));

			// Material 3 draws no halo
			if (platformView.ThumbTrackGapSize is 0 && OperatingSystem.IsAndroidVersionAtLeast(23))
			{
				var ripple = Assert.IsType<RippleDrawable>(platformView.Background, false);
				using var hotspot = new ARect();
				ripple.GetHotspotBounds(hotspot);
				Assert.Equal(platformView.TrackSidePadding + 0.52 * platformView.TrackWidth, hotspot.ExactCenterX(), 2d);
			}
		});
	}

	[Fact]
	public async Task EqualsKey_IncreasesTheValue()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, StepSize = 1, LowerValue = 20, UpperValue = 50 };

		await AttachAsync(view, handler =>
		{
			Assert.True(handler.PlatformView.RequestFocusFromTouch(), "The slider does not take the focus.");

			// Act
			SendKey(handler.PlatformView, Keycode.Equals);

			// Assert
			AotSafeAssert.Equal((21, 50), (view.LowerValue, view.UpperValue));
		});
	}

	[Theory]
	[InlineData(50, 250, 100, 200, null!, true, null!, 110)]
	[InlineData(50, 250, 100, 200, null!, true, 110f, 110)]
	[InlineData(0, 1, 0.1, 0.9, null!, true, 0.3f, 0.3)]
	[InlineData(0, 1, 0.1, 0.9, null!, false, 0.7f, 0.7)]
	[InlineData(0, 100, 20, 80, 10d, false, 63f, 60)]
	[InlineData(0, 100_000, 49_995, 50_000, 1d, true, null!, 50_000)]
	[InlineData(0, 100_000, 49_995, 50_000, 1d, true, 49_996f, 49_996)]
	public async Task TalkBackSetProgress_LandsOnAStep(double minimum, double maximum, double lowerValue, double upperValue, double? stepSize, bool isLowerThumb, float? progress, double expectedValue)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Minimum = minimum, Maximum = maximum, StepSize = stepSize, LowerValue = lowerValue, UpperValue = upperValue };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			var nodeProvider = GetNodeProvider(handler.PlatformView);
			using var arguments = new Bundle();
			arguments.PutFloat(AccessibilityNodeInfoCompat.ActionArgumentProgressValue, progress ?? 0);

			// Act
			var isPerformed = nodeProvider.PerformAction(isLowerThumb ? 0 : 1,
				progress is null ? AAction.ScrollForward : (AAction)Android.Resource.Id.AccessibilityActionSetProgress,
				progress is null ? null : arguments);

			// Assert
			Assert.True(isPerformed);
			Assert.Equal(expectedValue, isLowerThumb ? view.LowerValue : view.UpperValue);
			AotSafeAssert.Equal((0, 0), (events.Started, events.Completed));
		});
	}

	[Fact]
	public async Task ClearingSemantics_KeepsBothThumbNodes()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		SemanticProperties.SetDescription(view, "Price");

		await AttachAsync(view, handler =>
		{
			foreach (var (description, expectedLowerValue) in new (string?, double)[] { ("Price", 30), (null, 35), ("Price again", 40) })
			{
				// Arrange
				if (description is null)
				{
					view.ClearValue(SemanticProperties.DescriptionProperty);
				}
				else
				{
					SemanticProperties.SetDescription(view, description);
				}

				var nodeProvider = GetNodeProvider(handler.PlatformView);

				// Act
				nodeProvider.PerformAction(0, AAction.ScrollForward, null);

				// Assert
				Assert.NotNull(nodeProvider.CreateAccessibilityNodeInfo(0));
				Assert.NotNull(nodeProvider.CreateAccessibilityNodeInfo(1));
				Assert.Equal(expectedLowerValue, view.LowerValue);
			}
		});
	}

	[Fact]
	public async Task ThemeChange_UpdatesTheDefaultColors()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var application = Application.Current ?? throw new InvalidOperationException("No application.");

		await AttachAsync(view, async handler =>
		{
			var context = MauiContext.Context ?? throw new InvalidOperationException("No Android context.");
			var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("No activity.");
			List<int> expectedColors = [];

			// A garbage collection empties AndroidX's color cache, so it is filled again right before each switch
			void FillColorCache() => _ = new MauiRangeSlider(context);

			void AssertColors()
			{
				// Material 3's colors come from the overlay that the wrapper puts on the activity's theme
				var onSurface = GetThemeColor(MauiMaterialContextThemeWrapper.Create(activity), global::_Microsoft.Android.Resource.Designer.Resource.Attribute.colorOnSurface);
				expectedColors.Add(onSurface);

				foreach (var slider in new[] { handler.PlatformView, new MauiRangeSlider(context) })
				{
					var colors = slider.TrackActiveTintList;
					var disabledColor = colors.GetColorForState([-Android.Resource.Attribute.StateEnabled], new AColor(colors.DefaultColor));
					Assert.Equal(onSurface & 0xFFFFFF, disabledColor & 0xFFFFFF);
				}

				// The lists can be right while the paint of Material 3's end dots still has the old color
				var platformView = handler.PlatformView;
				if (platformView.ThumbTrackGapSize > 0)
				{
					var dotColors = platformView.TickInactiveTintList;
					var expectedDotColor = dotColors.GetColorForState([Android.Resource.Attribute.StateEnabled], new AColor(dotColors.DefaultColor));
					var actualDotColor = Draw(platformView).GetPixel(platformView.TrackSidePadding, platformView.Height / 2);
					Assert.InRange(GetDifference(expectedDotColor, actualDotColor), 0, 1);
				}
			}

			Task WaitForNightModeAsync(bool isNight) => AssertEventually(
				() => (activity.Resources?.Configuration?.UiMode & UiMode.NightMask) == (isNight ? UiMode.NightYes : UiMode.NightNo),
				captureTimeoutInMilliseconds, message: "The activity never took the theme.");

			try
			{
				foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark, AppTheme.Light })
				{
					// Arrange
					FillColorCache();

					// Act
					application.UserAppTheme = theme;
					await WaitForNightModeAsync(theme is AppTheme.Dark);

					// Assert
					AssertColors();
				}

				Assert.NotEqual(expectedColors[0], expectedColors[1]);

				if (!OperatingSystem.IsAndroidVersionAtLeast(30) || MauiTestInstrumentation.Current is null)
				{
					return;
				}

				// Arrange
				application.UserAppTheme = AppTheme.Unspecified;
				var previousNightMode = AppCompatDelegate.DefaultNightMode;
				var originalSystemNightMode = (await RunShellCommandAsync("cmd uimode night")).Split(':')[^1].Trim();

				// .NET MAUI sees no change from light to a light system, and only its own activity tells AppCompat later
				AppCompatDelegate.DefaultNightMode = AppCompatDelegate.ModeNightFollowSystem;

				try
				{
					foreach (var isNight in new[] { true, false })
					{
						FillColorCache();

						// Act
						await RunShellCommandAsync($"cmd uimode night {(isNight ? "yes" : "no")}");
						await WaitForNightModeAsync(isNight);
						((IApplication)application).ThemeChanged();

						// Assert
						AssertColors();
						Assert.Equal(expectedColors[isNight ? 1 : 0], expectedColors[^1]);
					}
				}
				finally
				{
					await RunShellCommandAsync($"cmd uimode night {originalSystemNightMode}");
					AppCompatDelegate.DefaultNightMode = previousNightMode;
				}
			}
			finally
			{
				application.UserAppTheme = AppTheme.Unspecified;
			}
		});
	}

	[Theory]
	[InlineData(25, 75, FlowDirection.LeftToRight, true, null!, false)]
	[InlineData(2, 98, FlowDirection.LeftToRight, true, null!, false)]
	[InlineData(20, 50, FlowDirection.RightToLeft, true, null!, false)]
	[InlineData(25, 75, FlowDirection.LeftToRight, false, null!, false)]
	// Left-to-right only: Material narrows the wrong gap in right-to-left
	[InlineData(25, 75, FlowDirection.LeftToRight, true, 0.25, false)]
	[InlineData(25, 75, FlowDirection.LeftToRight, true, null!, true)]
	public async Task OwnTracks_LookLikeMaterials(double lowerValue, double upperValue, FlowDirection flowDirection, bool isEnabled, double? pressedPosition, bool hasOddThickness)
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var view = new RangeSlider { Maximum = 100, LowerValue = lowerValue, UpperValue = upperValue, FlowDirection = flowDirection, IsEnabled = isEnabled };
			var ours = CreateHandler<RangeSliderHandler>(view).PlatformView;
			var native = CreateNativeRangeSlider(lowerValue / 100, upperValue / 100);
			native.Enabled = isEnabled;
			native.LayoutDirection = ours.LayoutDirection = flowDirection is FlowDirection.RightToLeft ? Android.Views.LayoutDirection.Rtl : Android.Views.LayoutDirection.Ltr;

			var context = ours.Context ?? throw new InvalidOperationException("No Android context.");
			if (hasOddThickness)
			{
				var thickness = (native.TrackHeight + 4) | 1;
				native.TrackHeight = thickness;

				// Half a pixel less, so that rounding up gives exactly this number of pixels
				view.TrackThickness = context.FromPixels(thickness - 0.5);
			}

			// The platform's own radius, set as an app's value, so that our drawing has to reproduce Material's
			view.SelectedRangeCornerRadius = context.FromPixels(native.TrackInsideCornerSize);

			// Act
			var expected = await CaptureAloneAsync(native, pressedPosition);
			var actual = await CaptureAloneAsync(ours, pressedPosition);

			// Assert
			Assert.True(AColor.GetAlphaComponent(ours.TrackActiveTintList.DefaultColor) is 0, "Material draws the tracks, so the pictures prove nothing.");
			// Blending the halo over our smoothed track can round one color level differently
			AssertSamePixels(expected, actual, pressedPosition is null ? 0 : 1, GetAllowedTrackEdges(native));
		});
	}

	[Theory]
	[InlineData(25, 75, FlowDirection.LeftToRight, true, null!, false)]
	[InlineData(49, 51, FlowDirection.LeftToRight, true, null!, false)]
	[InlineData(25, 75, FlowDirection.RightToLeft, true, null!, false)]
	[InlineData(25, 75, FlowDirection.LeftToRight, true, 0.25, false)]
	[InlineData(25, 75, FlowDirection.LeftToRight, true, 0.75, false)]
	[InlineData(25, 75, FlowDirection.LeftToRight, true, null!, true)]
	[InlineData(25, 75, FlowDirection.LeftToRight, false, null!, false)]
	public async Task OwnThumbFills_LookLikeMaterials(double lowerValue, double upperValue, FlowDirection flowDirection, bool isEnabled, double? pressedPosition, bool hasKeyFocus)
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var color = Color.FromArgb("#00FF00");
			var view = new RangeSlider { Maximum = 100, LowerValue = lowerValue, UpperValue = upperValue, FlowDirection = flowDirection, LowerThumbColor = color, UpperThumbColor = Color.FromArgb("#00FE00"), IsEnabled = isEnabled };
			var ours = CreateHandler<RangeSliderHandler>(view).PlatformView;
			var native = CreateNativeRangeSlider(lowerValue / 100, upperValue / 100);
			native.Enabled = isEnabled;
			native.LayoutDirection = ours.LayoutDirection = flowDirection is FlowDirection.RightToLeft ? Android.Views.LayoutDirection.Rtl : Android.Views.LayoutDirection.Ltr;

			int[] disabledState = [-Android.Resource.Attribute.StateEnabled];
			var disabledColor = native.ThumbTintList.GetColorForState(disabledState, new AColor(native.ThumbTintList.DefaultColor));
			var haloAlpha = AColor.GetAlphaComponent(native.HaloTintList.GetColorForState([Android.Resource.Attribute.StateEnabled], new AColor(native.HaloTintList.DefaultColor)));
			native.ThumbTintList = new ColorStateList([disabledState, []], [disabledColor, color.ToPlatform().ToArgb()]);
			native.HaloTintList = ColorStateList.ValueOf(AColor.Argb(haloAlpha, 0, 255, 0));

			// Act
			var expected = await CaptureAloneAsync(native, pressedPosition, hasKeyFocus);
			var actual = await CaptureAloneAsync(ours, pressedPosition, hasKeyFocus);

			// Assert
			var enabledColor = ours.ThumbTintList.GetColorForState([Android.Resource.Attribute.StateEnabled], AColor.Black);
			Assert.True(AColor.GetAlphaComponent(enabledColor) is 0, "Material draws the thumbs, so the pictures prove nothing.");
			AssertSamePixels(expected, actual, 1, AllowLowerThumbUnderShadow(native, lowerValue, upperValue));
		});
	}

	[Theory]
	[InlineData(-1, 100, 0)]
	[InlineData(100, -1, 0)]
	[InlineData(-1, 100, 180)]
	public async Task SliderIsInTheMiddleOfAHigherPlace(double heightRequest, double rowHeight, double rotation)
	{
		// Arrange
		SetupBuilder();
		var view = CreateRangeSliderWithColoredThumbs(25, 75);
		view.HeightRequest = heightRequest;
		view.Rotation = rotation;
		var grid = new Grid { WidthRequest = 300, HeightRequest = rowHeight, Children = { view } };

		// Act
		await AttachAndRun(grid, async _ =>
		{
			await view.OnLoadedAsync();
			var platformGrid = Assert.IsType<AView>(grid.Handler?.PlatformView, false);

			// Assert
			Assert.Equal(100, view.Height, 1d);
			await VisualBehaviorHelpers.WaitForImageAsync(platformGrid, MauiContext,
				static image => Math.Abs(image.GetVerticalCenter(Colors.Red) - 50) <= 1, "The slider is not in the middle.");
		});
	}

	[Fact]
	public async Task DisablingAFocusedSlider_HidesTheHaloOfTheAppsColor()
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			RangeSlider CreateColored() => new() { Maximum = 100, LowerValue = 25, UpperValue = 75, LowerThumbColor = Colors.Red, UpperThumbColor = Colors.Red };
			var disabled = CreateColored();
			disabled.IsEnabled = false;
			var focused = CreateColored();
			var disabledPlatformView = CreateHandler<RangeSliderHandler>(disabled).PlatformView;
			var focusedPlatformView = CreateHandler<RangeSliderHandler>(focused).PlatformView;

			// Act
			var expected = await CaptureAloneAsync(disabledPlatformView, null);
			var actual = await CaptureAloneAsync(focusedPlatformView, null, true, () => focused.IsEnabled = false);

			// Assert
			AssertSamePixels(expected, actual, 1, null);
		});
	}

	[Theory]
	[InlineData(true, 49)]
	[InlineData(false, 51)]
	public async Task KeyChange_IsToldToAScreenReader(bool isLowerThumb, double expectedValue)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 50, UpperValue = 50 };

		await AttachWithAccessibilityAsync(view, async (handler, events) =>
		{
			// Act
			PressKey(handler, isLowerThumb, isLowerThumb ? TestKey.Left : TestKey.Right);

			// Assert
			await AssertEventually(() => events.Any(static e => e.Type is EventTypes.ViewSelected), message: "The new value was not told.");
			var focusedNode = GetNodeProvider(handler.PlatformView).FindFocus(NodeFocus.Input) ?? throw new InvalidOperationException("No focused node.");
			Assert.Equal((float)expectedValue, AccessibilityNodeInfoCompat.Wrap(focusedNode)?.RangeInfo?.Current ?? float.NaN);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ScreenReader_IsToldWhetherTheThumbsAreEnabled(bool isEnabled)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { IsEnabled = isEnabled };

		await AttachAsync(view, handler =>
		{
			bool[] GetEnabledStates() => [.. new[] { 0, 1 }.Select(thumbId => GetNodeProvider(handler.PlatformView).CreateAccessibilityNodeInfo(thumbId)?.Enabled ?? throw new InvalidOperationException("No thumb node."))];

			// Act
			var states = GetEnabledStates();
			view.IsEnabled = !isEnabled;
			var changedStates = GetEnabledStates();

			// Assert
			AotSafeAssert.All(states, state => Assert.Equal(isEnabled, state));
			AotSafeAssert.All(changedStates, state => Assert.Equal(!isEnabled, state));
		});
	}

	[Theory]
	[InlineData(MetaKeyStates.CtrlOn)]
	[InlineData(MetaKeyStates.AltOn)]
	[InlineData(MetaKeyStates.MetaOn)]
	public async Task KeyWithAModifier_IsLeftToTheApp(MetaKeyStates modifier)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, handler =>
		{
			var now = SystemClock.UptimeMillis();
			using var down = new KeyEvent(now, now, KeyEventActions.Down, Keycode.DpadRight, 0, modifier);

			// Act
			var isHandled = handler.PlatformView.DispatchKeyEvent(down);

			// Assert
			Assert.False(isHandled);
			AotSafeAssert.Equal((25d, 75d), (view.LowerValue, view.UpperValue));
		});
	}

	// Material ignores a change under one ten-thousandth of the range
	[Theory]
	[InlineData(100, 25, 75, 30)]
	[InlineData(100_000, 49_995, 50_000, 50_000)]
	public async Task TalkBackChange_IsToldToAScreenReader(double maximum, double lowerValue, double upperValue, double expectedLowerValue)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = maximum, LowerValue = lowerValue, UpperValue = upperValue };

		await AttachWithAccessibilityAsync(view, async (handler, events) =>
		{
			// Act
			IncreaseWithScreenReader(handler, true);

			// Assert
			await AssertEventually(() => events.Any(static e => e.Type is EventTypes.ViewSelected), message: "The new value was not told.");
			Assert.Equal(expectedLowerValue, view.LowerValue);
		});
	}

	[Fact]
	public async Task NewThumbDescription_IsToldToAScreenReader()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachWithAccessibilityAsync(view, async (_, events) =>
		{
			events.Clear();

			// Act
			view.LowerThumbDescription = "From";

			// Assert
			await AssertEventually(() => events.Any(static e => e is { Type: EventTypes.WindowContentChanged, IsOfWholeSlider: true }), message: "The new name was not told.");
		});
	}

	[Fact]
	public async Task Halo_HasTheColorOfThePressedThumb()
	{
		// Arrange
		SetupBuilder();
		var view = CreateRangeSliderWithColoredThumbs(25, 75);

		await AttachAsync(view, handler =>
		{
			var platformView = handler.PlatformView;
			int GetHaloColor() => platformView.HaloTintList.DefaultColor & 0xFFFFFF;

			// Act
			Press(handler, 0.75);
			var pressedUpperColor = GetHaloColor();
			Release(handler);
			Press(handler, 0.25);
			var pressedLowerColor = GetHaloColor();
			Release(handler);

			// Assert
			Assert.Equal(0x00FF00, pressedUpperColor);
			Assert.Equal(0xFF0000, pressedLowerColor);

			// Act
			Assert.True(platformView.RequestFocusFromTouch() || platformView.IsFocused, "The slider does not take the focus.");
			SendKey(platformView, Keycode.Tab);

			// Assert
			Assert.Equal(0x00FF00, GetHaloColor());
		});
	}

	private static partial (double Lower, double Upper) GetThumbPositions(RangeSliderHandler handler)
	{
		var values = handler.PlatformView.Values;

		return (values[0].FloatValue(), values[1].FloatValue());
	}

	private static partial void Press(RangeSliderHandler handler, double position)
	{
		touchDownTime = SystemClock.UptimeMillis();
		SendTouch(handler.PlatformView, MotionEventActions.Down, position);
	}

	private static partial void DragTo(RangeSliderHandler handler, double position) => SendTouch(handler.PlatformView, MotionEventActions.Move, position);

	private static partial void Release(RangeSliderHandler handler) => SendTouch(handler.PlatformView, MotionEventActions.Up, lastTouchPosition);

	private static partial void PressKey(RangeSliderHandler handler, bool isLowerThumb, TestKey key)
	{
		var platformView = handler.PlatformView;

		// Only once for each thumb, so that a write that moves the focus shows in the next key press
		if (keyTarget != (platformView, isLowerThumb))
		{
			Assert.True(platformView.RequestFocusFromTouch() || platformView.IsFocused, "The slider does not take the focus.");
			platformView.FocusedThumbIndex = isLowerThumb ? 0 : 1;
			keyTarget = (platformView, isLowerThumb);
		}

		SendKey(platformView, key switch
		{
			TestKey.Left => Keycode.DpadLeft,
			TestKey.Right => Keycode.DpadRight,
			TestKey.Up => Keycode.DpadUp,
			TestKey.Down => Keycode.DpadDown,
			TestKey.Home => Keycode.MoveHome,
			TestKey.End => Keycode.MoveEnd,
			TestKey.PageUp => Keycode.PageUp,
			TestKey.PageDown => Keycode.PageDown,
			TestKey.Add => Keycode.Plus,
			TestKey.Subtract => Keycode.Minus,
			_ => throw new ArgumentOutOfRangeException(nameof(key))
		});
	}

	private static partial (string Name, string Value, string Hint) GetScreenReaderText(RangeSliderHandler handler, bool isLowerThumb)
	{
		var node = GetNodeProvider(handler.PlatformView).CreateAccessibilityNodeInfo(isLowerThumb ? 0 : 1) ?? throw new InvalidOperationException("No thumb node.");
		var compatNode = AccessibilityNodeInfoCompat.Wrap(node) ?? throw new InvalidOperationException("The node can't be wrapped.");

		return (compatNode.ContentDescription?.ToString() ?? string.Empty, compatNode.StateDescription?.ToString() ?? string.Empty, compatNode.HintText?.ToString() ?? string.Empty);
	}

	private static partial void IncreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb) =>
		GetNodeProvider(handler.PlatformView).PerformAction(isLowerThumb ? 0 : 1, AAction.ScrollForward, null);

	private static partial void DecreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb) =>
		GetNodeProvider(handler.PlatformView).PerformAction(isLowerThumb ? 0 : 1, AAction.ScrollBackward, null);

	private static partial View CreatePlatformSlider(double maximum, double value) => new PlatformSliderView((float)(value / maximum));

	static Android.Views.Accessibility.AccessibilityNodeProvider GetNodeProvider(MauiRangeSlider platformView) =>
		platformView.AccessibilityNodeProvider ?? throw new InvalidOperationException("The slider has no accessibility nodes.");

	static void SendTouch(AView view, MotionEventActions action, double position)
	{
		var slider = (MaterialRangeSlider)view;
		var screenPosition = slider.LayoutDirection is Android.Views.LayoutDirection.Rtl ? 1 - position : position;
		var x = (float)(slider.TrackSidePadding + screenPosition * slider.TrackWidth);

		lastTouchPosition = position;
		DispatchTouch(view, action, x, slider.Height / 2f);
	}

	static void DispatchTouch(AView view, MotionEventActions action, float x, float y)
	{
		using var motionEvent = MotionEvent.Obtain(touchDownTime, SystemClock.UptimeMillis(), action, x, y, 0) ?? throw new InvalidOperationException("No motion event.");
		motionEvent.SetSource(InputSourceType.Touchscreen);
		view.DispatchTouchEvent(motionEvent);
	}

	static void SendKey(AView view, Keycode keyCode)
	{
		using var down = new KeyEvent(KeyEventActions.Down, keyCode);
		using var up = new KeyEvent(KeyEventActions.Up, keyCode);
		view.DispatchKeyEvent(down);
		view.DispatchKeyEvent(up);
	}

	// Down at the first point, a move to each following one, and up at the last
	static async Task SendGestureAsync(AView view, (float X, float Y)[] points)
	{
		touchDownTime = SystemClock.UptimeMillis();
		DispatchTouch(view, MotionEventActions.Down, points[0].X, points[0].Y);

		foreach (var (x, y) in points.Skip(1))
		{
			await NextFrameAsync(view);
			DispatchTouch(view, MotionEventActions.Move, x, y);
		}

		await NextFrameAsync(view);
		DispatchTouch(view, MotionEventActions.Up, points[^1].X, points[^1].Y);
		await NextFrameAsync(view);
	}

	static Task NextFrameAsync(AView view)
	{
		var frameSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		view.PostOnAnimation(new Java.Lang.Runnable(() => view.Post(() => frameSource.TrySetResult())));

		return frameSource.Task.WaitAsync(TimeSpan.FromMilliseconds(captureTimeoutInMilliseconds));
	}

	// A new ScrollView for each gesture, because a fling takes the next press. Each slider has been dragged once before its gesture
	async Task RunInScrollViewAsync(Func<RangeSlider, DragEventCounter, AView, Func<double, (float X, float Y)>, Task> runTest)
	{
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var events = CountDragEvents(view);
		var scrollView = new ScrollView
		{
			HeightRequest = 200,
			WidthRequest = 300,
			Content = new VerticalStackLayout { Children = { view, new BoxView { HeightRequest = 1000 } } }
		};

		await AttachAndRun(scrollView, async _ =>
		{
			await view.OnLoadedAsync();
			var handler = Assert.IsType<RangeSliderHandler>(view.Handler);
			var platformView = handler.PlatformView;
			var platformScrollView = Assert.IsType<AView>(scrollView.Handler?.PlatformView, false);
			await AssertEventually(() => platformView.TrackWidth > 0, message: "The slider was never laid out.");
			Drag(handler, 0.25, 0.3);
			events.Started = events.Completed = 0;

			(float X, float Y) GetPoint(double position)
			{
				var sliderLocation = new int[2];
				var scrollViewLocation = new int[2];
				platformView.GetLocationInWindow(sliderLocation);
				platformScrollView.GetLocationInWindow(scrollViewLocation);

				return ((float)(sliderLocation[0] - scrollViewLocation[0] + platformView.TrackSidePadding + position * platformView.TrackWidth),
					sliderLocation[1] - scrollViewLocation[1] + platformView.Height / 2f);
			}

			await runTest(view, events, platformScrollView, GetPoint);
		});
	}

	MaterialRangeSlider CreateNativeRangeSlider(double lowerPosition, double upperPosition)
	{
		var slider = new MaterialRangeSlider(CreateThemedContext(MauiContext.Context ?? throw new InvalidOperationException("No Android context."))) { LabelBehavior = LabelFormatter.LabelGone };
		slider.SetValues(Java.Lang.Float.ValueOf((float)lowerPosition), Java.Lang.Float.ValueOf((float)upperPosition));

		return slider;
	}

	static Context CreateThemedContext(Context context)
	{
		var themedContext = MauiMaterialContextThemeWrapper.Create(context);
		if (themedContext.Theme is ATheme theme)
		{
			ResourcesCompat.ClearCachesForTheme(theme);
		}

		return themedContext;
	}

	static int GetThemeColor(Context context, int attribute)
	{
		using var value = new Android.Util.TypedValue();
		if (context.Theme?.ResolveAttribute(attribute, value, true) is not true)
		{
			throw new InvalidOperationException("The activity's theme has no such color.");
		}

		return value.ResourceId is 0 ? value.Data : AndroidX.Core.Content.ContextCompat.GetColor(context, value.ResourceId);
	}

	static async Task<string> RunShellCommandAsync(string command)
	{
		var instrumentation = MauiTestInstrumentation.Current ?? throw new InvalidOperationException("No instrumentation.");

		return await Task.Run(() =>
		{
			var automation = instrumentation.UiAutomation ?? throw new InvalidOperationException("No UiAutomation.");
			using var descriptor = automation.ExecuteShellCommand(command) ?? throw new InvalidOperationException("No shell output.");
			using var stream = new ParcelFileDescriptor.AutoCloseInputStream(descriptor);
			using var reader = new StreamReader(new Android.Runtime.InputStreamInvoker(stream));

			return reader.ReadToEnd();
		});
	}

	static Bitmap Draw(AView view)
	{
		var bitmap = Bitmap.CreateBitmap(view.Width, view.Height, Bitmap.Config.Argb8888 ?? throw new InvalidOperationException("No ARGB bitmap config."))
			?? throw new InvalidOperationException("No bitmap.");
		using var canvas = new Canvas(bitmap);
		view.Draw(canvas);

		return bitmap;
	}

	// One view at a time and always at the same place: smoothed edges come out differently on another row of the window,
	// and outside touch mode only the last pressed view keeps its press
	static async Task<Picture> CaptureAloneAsync(MaterialRangeSlider slider, double? pressedPosition, bool hasKeyFocus = false, System.Action? changeFocusedSlider = null)
	{
		var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("No activity.");
		var content = activity.FindViewById<AButtonLayout>(Android.Resource.Id.Content) ?? throw new InvalidOperationException("The activity has no content view.");
		var density = activity.Resources?.DisplayMetrics?.Density ?? 1;

		using var container = new AButtonLayout(activity);
		using var background = new Android.Util.TypedValue();
		activity.Theme?.ResolveAttribute(Android.Resource.Attribute.ColorBackground, background, true);
		container.SetBackgroundColor(new AColor(background.Data));
		container.AddView(slider, new AButtonLayout.LayoutParams((int)(300 * density), ViewGroup.LayoutParams.WrapContent) { LeftMargin = (int)(24 * density), TopMargin = (int)(96 * density) });
		content.AddView(container, new AButtonLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

		try
		{
			await AssertEventually(() => slider.IsAttachedToWindow && slider.Width > 0 && !slider.IsLayoutRequested, captureTimeoutInMilliseconds, message: "The slider was never laid out.");
			await SoftKeyboardHelpers.EnsureWindowHasFocusAsync(slider, captureTimeoutInMilliseconds);

			if (hasKeyFocus)
			{
				Assert.True(slider.RequestFocusFromTouch() || slider.IsFocused, "The slider does not take the focus.");
			}

			if (pressedPosition is double position)
			{
				touchDownTime = SystemClock.UptimeMillis();
				SendTouch(slider, MotionEventActions.Down, position);
			}

			if (changeFocusedSlider is not null)
			{
				await CaptureSettledAsync(slider);
				changeFocusedSlider();
			}

			return await CaptureSettledAsync(slider);
		}
		finally
		{
			if (pressedPosition is double position)
			{
				SendTouch(slider, MotionEventActions.Up, position);
			}

			container.RemoveView(slider);
			content.RemoveView(container);
		}
	}

	// Android doesn't say when the ripple of a press or of a focus ends, so the picture has to stop changing
	static async Task<Picture> CaptureSettledAsync(AView view)
	{
		const int expectedEqualPictures = 5;
		var stopwatch = Stopwatch.StartNew();
		var picture = await CaptureAsync(view);

		for (var equalPictures = 0; equalPictures < expectedEqualPictures;)
		{
			Assert.True(stopwatch.ElapsedMilliseconds < captureTimeoutInMilliseconds, "The slider never stopped changing.");
			await NextFrameAsync(view);
			await NextFrameAsync(view);
			await NextFrameAsync(view);
			var nextPicture = await CaptureAsync(view);
			equalPictures = nextPicture.Pixels.AsSpan().SequenceEqual(picture.Pixels) ? equalPictures + 1 : 0;
			picture = nextPicture;
		}

		return picture;
	}

	// The pixels on the screen, as a user sees them
	static async Task<Picture> CaptureAsync(AView view)
	{
		var activity = Platform.CurrentActivity ?? throw new InvalidOperationException("No activity.");
		var location = new int[2];

		if (OperatingSystem.IsAndroidVersionAtLeast(26))
		{
			view.GetLocationInWindow(location);
			using var bitmap = Bitmap.CreateBitmap(view.Width, view.Height, Bitmap.Config.Argb8888 ?? throw new InvalidOperationException("No ARGB bitmap config."))
				?? throw new InvalidOperationException("No bitmap.");
			var copySource = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
			using var listener = new CopyListener(copySource);
			using var area = new ARect(location[0], location[1], location[0] + view.Width, location[1] + view.Height);
			using var handler = new Handler(Looper.MainLooper ?? throw new InvalidOperationException("No main looper."));
			PixelCopy.Request(activity.Window ?? throw new InvalidOperationException("No window."), area, bitmap, listener, handler);
			Assert.Equal((int)PixelCopyResult.Success, await copySource.Task.WaitAsync(TimeSpan.FromMilliseconds(captureTimeoutInMilliseconds)));

			return Picture.Create(bitmap, 0, 0, view.Width, view.Height);
		}

		var instrumentation = MauiTestInstrumentation.Current;
		Skip.If(instrumentation is null, "A screenshot needs the headless runner's instrumentation.");
		var automation = await Task.Run(() => instrumentation?.UiAutomation ?? throw new InvalidOperationException("No UiAutomation."));
		view.GetLocationOnScreen(location);
		using var screen = await Task.Run(automation.TakeScreenshot) ?? throw new InvalidOperationException("No screenshot.");

		return Picture.Create(screen, location[0], location[1], view.Width, view.Height);
	}

	static int GetDifference(int expected, int actual) => Math.Max(
		Math.Abs(((expected >> 16) & 0xFF) - ((actual >> 16) & 0xFF)),
		Math.Max(
			Math.Abs(((expected >> 8) & 0xFF) - ((actual >> 8) & 0xFF)),
			Math.Abs((expected & 0xFF) - (actual & 0xFF))));

	static void AssertSamePixels(Picture expected, Picture actual, int tolerance, Func<int, int, bool>? isAllowed)
	{
		AotSafeAssert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));

		List<string> differences = [];
		for (var y = 0; y < expected.Height; y++)
		{
			for (var x = 0; x < expected.Width; x++)
			{
				var expectedPixel = expected.Pixels[y * expected.Width + x];
				var actualPixel = actual.Pixels[y * actual.Width + x];
				if (GetDifference(expectedPixel, actualPixel) > tolerance && isAllowed?.Invoke(x, y) is not true)
				{
					differences.Add(string.Create(CultureInfo.InvariantCulture, $"({x},{y}) expected #{expectedPixel:X8} was #{actualPixel:X8}"));
				}
			}
		}

		Assert.True(differences.Count is 0, $"{differences.Count} pixels differ from Material's: {string.Join("; ", differences.Take(6))}");
	}

	// Below Android 12, Material 2 draws its track without smoothing, and ours is smoothed: only the pixels on the round ends' outline may differ,
	// and on the long edges only when an odd thickness leaves half covered rows there
	static Func<int, int, bool>? GetAllowedTrackEdges(MaterialRangeSlider native)
	{
		if (native.ThumbTrackGapSize > 0 || OperatingSystem.IsAndroidVersionAtLeast(31))
		{
			return null;
		}

		var halfTrack = native.TrackHeight / 2f;
		var hasHalfCoveredRows = native.TrackHeight % 2 is 1;

		// Android 7.1 places a path on a half pixel, which spreads the outline over one more pixel
		var outlineWidth = hasHalfCoveredRows ? 2 : 1;

		return (x, y) =>
		{
			var (start, end) = (native.TrackSidePadding, native.TrackSidePadding + native.TrackWidth);
			var (pixelX, distanceFromMiddle) = (x + 0.5f, y + 0.5f - native.Height / 2);

			if (pixelX >= start && pixelX <= end)
			{
				return hasHalfCoveredRows && Math.Abs(Math.Abs(distanceFromMiddle) - halfTrack) <= 1;
			}

			var distanceFromEndCenter = Math.Sqrt(Math.Pow(pixelX - (pixelX < start ? start : end), 2) + Math.Pow(distanceFromMiddle, 2));

			return Math.Abs(distanceFromEndCenter - halfTrack) <= outlineWidth;
		};
	}

	// Material 2 draws the upper thumb's shadow over the lower thumb, and our fill of the lower thumb covers it
	static Func<int, int, bool>? AllowLowerThumbUnderShadow(MaterialRangeSlider native, double lowerValue, double upperValue)
	{
		if (native.ThumbTrackGapSize > 0 || upperValue - lowerValue > 10)
		{
			return null;
		}

		var centerX = native.TrackSidePadding + lowerValue / 100 * native.TrackWidth;
		var radius = native.ThumbWidth / 2d;

		return (x, y) =>
		{
			var distanceY = Math.Max(0, Math.Abs(y + 0.5 - native.Height / 2) - (native.ThumbHeight / 2d - radius));

			return Math.Sqrt(Math.Pow(x + 0.5 - centerX, 2) + Math.Pow(distanceY, 2)) <= radius + 1.5;
		};
	}

	Task AttachWithAccessibilityAsync(RangeSlider view, Func<RangeSliderHandler, List<(EventTypes Type, bool IsOfWholeSlider)>, Task> runTest) => AttachAsync(view, async handler =>
	{
		var instrumentation = MauiTestInstrumentation.Current;
		Skip.If(instrumentation is null, "Accessibility events need the headless runner's instrumentation.");

		// Android sends accessibility events only while a service runs, and this starts one
		await Task.Run(() => instrumentation?.UiAutomation ?? throw new InvalidOperationException("No UiAutomation."));
		var platformView = handler.PlatformView;
		var context = platformView.Context ?? throw new InvalidOperationException("No Android context.");
		var manager = Assert.IsType<AccessibilityManager>(context.GetSystemService(Context.AccessibilityService), false);
		await AssertEventually(() => manager.IsEnabled, captureTimeoutInMilliseconds, message: "Accessibility never turned on.");

		var parent = Assert.IsType<ViewGroup>(platformView.Parent, false);
		using var recorder = new AccessibilityEventRecorder(context);
		parent.RemoveView(platformView);
		recorder.AddView(platformView);
		parent.AddView(recorder);

		try
		{
			await runTest(handler, recorder.Events);
		}
		finally
		{
			recorder.RemoveView(platformView);
			parent.RemoveView(recorder);
			parent.AddView(platformView);
		}
	});

	sealed class AccessibilityEventRecorder(Context context) : AButtonLayout(context)
	{
		public List<(EventTypes Type, bool IsOfWholeSlider)> Events { get; } = [];

		public override bool OnRequestSendAccessibilityEvent(AView? child, AccessibilityEvent? e)
		{
			if (e is not null)
			{
				Events.Add((e.EventType, child is MauiRangeSlider && e.ContentChangeTypes.HasFlag(ContentChangeTypes.Subtree)));
			}

			return base.OnRequestSendAccessibilityEvent(child, e);
		}
	}

	sealed record Picture(int[] Pixels, int Width, int Height)
	{
		public static Picture Create(Bitmap bitmap, int left, int top, int width, int height)
		{
			var pixels = new int[width * height];
			bitmap.GetPixels(pixels, 0, width, left, top, width, height);

			return new Picture(pixels, width, height);
		}
	}

	sealed class CopyListener(TaskCompletionSource<int> copySource) : Java.Lang.Object, PixelCopy.IOnPixelCopyFinishedListener
	{
		public void OnPixelCopyFinished(int copyResult) => copySource.TrySetResult(copyResult);
	}

	// Android's default Slider of .NET MAUI is a SeekBar, so the platform's own slider is Material's, in a view of its own
	sealed class PlatformSliderView(float position) : View
	{
		public float Position { get; } = position;
	}

	sealed class PlatformSliderHandler() : ViewHandler<PlatformSliderView, MaterialSlider>(ViewMapper)
	{
		protected override MaterialSlider CreatePlatformView() =>
			new(CreateThemedContext(MauiContext?.Context ?? throw new InvalidOperationException("No Android context.")))
			{
				LabelBehavior = LabelFormatter.LabelGone,
				Value = VirtualView.Position
			};
	}
}