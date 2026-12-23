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
using LabelFormatter = Google.Android.Material.Slider.LabelFormatter;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using AAction = Android.Views.Accessibility.Action;
using AButtonLayout = Android.Widget.FrameLayout;
using AColor = Android.Graphics.Color;
using ARect = Android.Graphics.Rect;
using ATheme = Android.Content.Res.Resources.Theme;
using Color = Microsoft.Maui.Graphics.Color;
using AView = Android.Views.View;
using MaterialRangeSlider = Google.Android.Material.Slider.RangeSlider;
using MaterialSlider = Google.Android.Material.Slider.Slider;
using View = Microsoft.Maui.Controls.View;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class RangeSliderTests
{
	const int captureTimeoutInMilliseconds = 10_000;

	// The ripple of a press and of a focus animates, and Android doesn't say when it ends
	static readonly TimeSpan rippleDuration = TimeSpan.FromSeconds(1);

	static long touchDownTime;
	static double lastTouchPosition;
	static (MauiRangeSlider? View, bool IsLowerThumb) keyTarget;

	protected override MauiAppBuilder ConfigureBuilder(MauiAppBuilder mauiAppBuilder) =>
		base.ConfigureBuilder(mauiAppBuilder).ConfigureMauiHandlers(static handlers => handlers.AddHandler<PlatformSliderView, PlatformSliderHandler>());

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
			Assert.Equal((0, 0), (events.Started, events.Completed));
			Assert.Equal(valuesBeforeScrolling, (view.LowerValue, view.UpperValue));
		});

		await RunInScrollViewAsync(async (view, events, scrollView, getPoint) =>
		{
			// Act
			await SendGestureAsync(scrollView, [getPoint(0.9)]);

			// Assert
			Assert.Equal((1, 1), (events.Started, events.Completed));
			Assert.Equal(90, view.UpperValue, 0.5);
		});

		await RunInScrollViewAsync(async (view, events, scrollView, getPoint) =>
		{
			// Act
			await SendGestureAsync(scrollView, [getPoint(0.75), getPoint(0.85), getPoint(0.9)]);

			// Assert
			Assert.Equal((1, 1), (events.Started, events.Completed));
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
			Assert.Equal((lowerValue, upperValue), (view.LowerValue, view.UpperValue));
			Assert.Equal((1, 1), (events.Started, events.Completed));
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
			Assert.True(platformView.RequestFocus(), "The slider does not take the focus.");
			SendKey(platformView, Keycode.Tab);

			// Act
			SendKey(platformView, Keycode.DpadRight);
			SendKey(platformView, Keycode.DpadRight);

			// Assert
			Assert.Equal(1, platformView.FocusedThumbIndex);
			Assert.Equal((25, 52), (view.LowerValue, view.UpperValue));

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
			Assert.True(handler.PlatformView.RequestFocus(), "The slider does not take the focus.");

			// Act
			SendKey(handler.PlatformView, Keycode.Equals);

			// Assert
			Assert.Equal((21, 50), (view.LowerValue, view.UpperValue));
		});
	}

	[Theory]
	[InlineData(50, 250, 100, 200, null!, true, null!, 110)]
	[InlineData(50, 250, 100, 200, null!, true, 110f, 110)]
	[InlineData(0, 1, 0.1, 0.9, null!, true, 0.3f, 0.3)]
	[InlineData(0, 1, 0.1, 0.9, null!, false, 0.7f, 0.7)]
	[InlineData(0, 100, 20, 80, 10d, false, 63f, 60)]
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
			Assert.Equal((0, 0), (events.Started, events.Completed));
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
			AssertSamePixels(expected, actual, 0, GetAllowedTrackEdges(native));
		});
	}

	[Theory]
	[InlineData(true, null!, false)]
	[InlineData(true, 0.25, false)]
	[InlineData(true, null!, true)]
	[InlineData(false, null!, false)]
	public async Task OwnThumbFills_LookLikeMaterials(bool isEnabled, double? pressedPosition, bool hasKeyFocus)
	{
		// Arrange
		SetupBuilder();

		await InvokeOnMainThreadAsync(async () =>
		{
			var color = Color.FromArgb("#00FF00");
			var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75, LowerThumbColor = color, UpperThumbColor = Color.FromArgb("#00FE00"), IsEnabled = isEnabled };
			var ours = CreateHandler<RangeSliderHandler>(view).PlatformView;
			var native = CreateNativeRangeSlider(0.25, 0.75);
			native.Enabled = isEnabled;

			int[] disabledState = [-Android.Resource.Attribute.StateEnabled];
			var disabledColor = native.ThumbTintList.GetColorForState(disabledState, new AColor(native.ThumbTintList.DefaultColor));
			var haloAlpha = AColor.GetAlphaComponent(native.HaloTintList.GetColorForState([Android.Resource.Attribute.StateEnabled], new AColor(native.HaloTintList.DefaultColor)));
			native.ThumbTintList = new ColorStateList([disabledState, []], [disabledColor, color.ToPlatform().ToArgb()]);
			native.HaloTintList = ColorStateList.ValueOf(AColor.Argb(haloAlpha, 0, 255, 0));

			// Act
			var expected = await CaptureAloneAsync(native, pressedPosition, hasKeyFocus);
			var actual = await CaptureAloneAsync(ours, pressedPosition, hasKeyFocus);

			// Assert
			AssertSamePixels(expected, actual, 1, null);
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
			Assert.True(platformView.RequestFocus() || platformView.IsFocused, "The slider does not take the focus.");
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
			Assert.True(platformView.RequestFocus() || platformView.IsFocused, "The slider does not take the focus.");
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
		var description = compatNode.ContentDescription?.ToString() ?? string.Empty;
		var hint = compatNode.HintText?.ToString() ?? string.Empty;

		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			return (description, compatNode.StateDescription?.ToString() ?? string.Empty, hint);
		}

		var separator = description.LastIndexOf(", ", StringComparison.Ordinal);

		return (description[..separator], description[(separator + 2)..], hint);
	}

	private static partial void IncreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb) =>
		GetNodeProvider(handler.PlatformView).PerformAction(isLowerThumb ? 0 : 1, AAction.ScrollForward, null);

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
	static async Task<Picture> CaptureAloneAsync(MaterialRangeSlider slider, double? pressedPosition, bool hasKeyFocus = false)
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
				Assert.True(slider.RequestFocus() || slider.IsFocused, "The slider does not take the focus.");
			}

			if (pressedPosition is double position)
			{
				touchDownTime = SystemClock.UptimeMillis();
				SendTouch(slider, MotionEventActions.Down, position);
			}

			if (pressedPosition is not null || hasKeyFocus)
			{
				await Task.Delay(rippleDuration);
			}

			slider.Invalidate();
			await NextFrameAsync(slider);
			await NextFrameAsync(slider);

			return await CaptureAsync(slider);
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
		Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));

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
