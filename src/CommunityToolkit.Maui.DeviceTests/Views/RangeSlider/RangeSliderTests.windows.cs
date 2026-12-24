using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Windows.System;
using Xunit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using WControl = Microsoft.UI.Xaml.Controls.Control;
using WFocusManager = Microsoft.UI.Xaml.Input.FocusManager;
using WFrameworkElement = Microsoft.UI.Xaml.FrameworkElement;
using WRectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using WSlider = Microsoft.UI.Xaml.Controls.Slider;
using WThumb = Microsoft.UI.Xaml.Controls.Primitives.Thumb;
using WVisualStateManager = Microsoft.UI.Xaml.VisualStateManager;
using WVisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class RangeSliderTests
{
	[Fact]
	public async Task TemplatePartsAreFound()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100 };

		await AttachAsync(view, async handler =>
		{
			var lowerSlider = GetSlider(handler, true);
			var upperSlider = GetSlider(handler, false);

			// Assert
			foreach (var slider in new[] { lowerSlider, upperSlider })
			{
				Assert.NotNull(FindPart<WRectangle>(slider, "HorizontalTrackRect"));
				Assert.NotNull(FindPart<WRectangle>(slider, "HorizontalDecreaseRect"));
				var thumb = Assert.IsType<WThumb>(FindPart<WThumb>(slider, "HorizontalThumb"), false);
				Assert.True(WControl.GetIsTemplateFocusTarget(thumb));
			}

			AotSafeAssert.Equal(0d, FindPart<WRectangle>(lowerSlider, "HorizontalTrackRect")!.Opacity);
			AotSafeAssert.Equal(0d, FindPart<WRectangle>(lowerSlider, "HorizontalDecreaseRect")!.Opacity);
			var track = FindPart<WRectangle>(upperSlider, "HorizontalTrackRect")!;
			var nativeHeight = track.ActualHeight;

			// Act
			view.TrackThickness = 14;

			// Assert
			await AssertEventually(() => Math.Abs(track.ActualHeight - 14) < 1, message: "The track did not get the requested thickness.");

			// Act
			view.TrackThickness = null;

			// Assert
			await AssertEventually(() => track.ActualHeight == nativeHeight, message: "The track did not get its native thickness back.");
		});
	}

	[Fact]
	public async Task WholeControlTakesThePointer()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider();

		await AttachAsync(view, handler =>
		{
			// Assert
			Assert.NotNull(handler.PlatformView.Background);

			// Act
			view.BackgroundColor = Colors.Red;
			view.BackgroundColor = null;

			// Assert
			Assert.NotNull(handler.PlatformView.Background);
		});
	}

	[Fact]
	public async Task NarratorSetValue_LandsOnAStep()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, StepSize = 10, LowerValue = 20, UpperValue = 80 };

		await AttachAsync(view, handler =>
		{
			var lowerSlider = GetSlider(handler, true);

			// Act
			GetRangeValue(lowerSlider).SetValue(37);

			// Assert
			AotSafeAssert.Equal((40d, 80d), (view.LowerValue, view.UpperValue));
			AotSafeAssert.Equal((40d, 40d), (lowerSlider.Value, lowerSlider.IntermediateValue));

			// Act
			GetRangeValue(lowerSlider).SetValue(42);

			// Assert
			AotSafeAssert.Equal(40d, view.LowerValue);
			AotSafeAssert.Equal((40d, 40d), (lowerSlider.Value, lowerSlider.IntermediateValue));

			// Act
			GetRangeValue(lowerSlider).SetValue(90);

			// Assert
			AotSafeAssert.Equal((80d, 80d), (view.LowerValue, view.UpperValue));
			AotSafeAssert.Equal((80d, 80d), (lowerSlider.Value, lowerSlider.IntermediateValue));
		});
	}

	[Fact]
	public async Task AutomationPeers_AreAtTheirThumbs()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, async handler =>
		{
			var lowerPeer = FrameworkElementAutomationPeer.CreatePeerForElement(GetSlider(handler, true));
			var upperPeer = FrameworkElementAutomationPeer.CreatePeerForElement(GetSlider(handler, false));
			var rangeSliderPeer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);
			await AssertEventually(() => upperPeer.GetBoundingRectangle().Width > 0, message: "The upper thumb has no rectangle.");

			// Act
			var lowerRectangle = lowerPeer.GetBoundingRectangle();
			var upperRectangle = upperPeer.GetBoundingRectangle();
			var peerAtLowerThumb = rangeSliderPeer.GetPeerFromPoint(GetCenter(lowerRectangle));
			var peerAtUpperThumb = rangeSliderPeer.GetPeerFromPoint(GetCenter(upperRectangle));

			// Assert
			Assert.True(lowerRectangle.Right < upperRectangle.Left, "The rectangles of the two thumbs overlap.");
			Assert.Equal(lowerPeer.GetName(), peerAtLowerThumb.GetName());
			Assert.Equal(upperPeer.GetName(), peerAtUpperThumb.GetName());
		});

		static Windows.Foundation.Point GetCenter(Windows.Foundation.Rect rectangle) =>
			new(rectangle.X + (rectangle.Width / 2), rectangle.Y + (rectangle.Height / 2));
	}

	[Theory]
	[InlineData(null!, false)]
	[InlineData("Price", true)]
	public async Task AutomationPeer_IsAControlOnlyWithAnAutomationId(string? automationId, bool expectedIsControlElement)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider();
		if (automationId is not null)
		{
			view.AutomationId = automationId;
		}

		await AttachAsync(view, handler =>
		{
			// Act
			var peer = FrameworkElementAutomationPeer.CreatePeerForElement(handler.PlatformView);

			// Assert
			AotSafeAssert.Equal(expectedIsControlElement, peer.IsControlElement());
			Assert.False(peer.IsContentElement());
		});
	}

	[Fact]
	public async Task FocusMovesToTheLowerThumb()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider();

		await AttachAsync(view, async handler =>
		{
			// Act
			var isFocused = view.Focus();

			// Assert
			Assert.True(isFocused);
			await AssertEventually(() => IsFocused(GetSlider(handler, true)) && view.IsFocused, message: "The lower thumb does not have the focus.");
			var focusChanges = 0;
			view.Focused += (_, _) => focusChanges++;
			view.Unfocused += (_, _) => focusChanges++;

			// Act
			GetSlider(handler, false).Focus(Microsoft.UI.Xaml.FocusState.Keyboard);

			// Assert
			await AssertEventually(() => IsFocused(GetSlider(handler, false)), message: "The upper thumb does not have the focus.");
			await VisualBehaviorHelpers.AssertStaysFalseAsync(() => focusChanges > 0, "Moving from one thumb to the other changed the focus of the RangeSlider.");
			Assert.True(view.IsFocused);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Unfocus_TakesTheFocusFromBothThumbs(bool isLowerThumb)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider();

		await AttachAsync(view, async handler =>
		{
			var (lowerSlider, upperSlider) = (GetSlider(handler, true), GetSlider(handler, false));
			GetSlider(handler, isLowerThumb).Focus(Microsoft.UI.Xaml.FocusState.Keyboard);
			await AssertEventually(() => view.IsFocused, message: "The RangeSlider does not have the focus.");

			// Act
			view.Unfocus();

			// Assert
			await AssertEventually(() => !view.IsFocused && !IsFocused(lowerSlider) && !IsFocused(upperSlider), message: "The RangeSlider kept the focus.");
			Assert.True(lowerSlider.IsEnabled && upperSlider.IsEnabled && lowerSlider.IsTabStop && upperSlider.IsTabStop);
		});
	}

	[Fact]
	public async Task LeavingTheWindow_TakesTheFocusFromTheControl()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider();

		await AttachAsync(view, async handler =>
		{
			// Only the foreground window can lose the focus to another one
			BringToFront(handler.PlatformView);
			view.Focus();
			await AssertEventually(() => view.IsFocused, message: "The RangeSlider does not have the focus.");
			var otherWindow = new Microsoft.UI.Xaml.Window();

			try
			{
				// Act
				otherWindow.Activate();

				// Assert
				await AssertEventually(() => !view.IsFocused, timeout: 5000, message: "The RangeSlider is still focused in a window that isn't active.");
			}
			finally
			{
				otherWindow.Close();
				LeaveFront(handler.PlatformView);
			}
		});
	}

	// UserAppTheme doesn't reach the window that a test opens itself, so the shared test sees only the system's theme
	[Fact]
	public async Task ThemeChange_ShowsTheNativeColors()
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
			var sliderView = Assert.IsType<WFrameworkElement>(platformSlider.Handler?.PlatformView, false);
			var root = Assert.IsType<WFrameworkElement>(rangeSliderView.XamlRoot.Content, false);

			// Act
			root.RequestedTheme = Microsoft.UI.Xaml.ElementTheme.Light;

			// Assert
			var lightImage = await GetImageLikeThePlatformSliderAsync(null);

			// Act
			root.RequestedTheme = Microsoft.UI.Xaml.ElementTheme.Dark;

			// Assert
			await GetImageLikeThePlatformSliderAsync(lightImage);

			async Task<ViewImage> GetImageLikeThePlatformSliderAsync(ViewImage? otherThemeImage)
			{
				ViewImage? image = null;
				await AssertEventually(async () =>
				{
					image = await VisualBehaviorHelpers.GetImageAsync(rangeSliderView, MauiContext);
					var expectedImage = await VisualBehaviorHelpers.GetImageAsync(sliderView, MauiContext);

					return new[] { 0.25, 0.5, 0.75 }.All(column => image.HasSameMiddlePixel(expectedImage, column))
						&& otherThemeImage?.HasSameMiddlePixel(image, 0.75) is not true;
				}, timeout: 5000, message: $"The colors in the {root.RequestedTheme} theme are not the platform slider's.");

				return Assert.IsType<ViewImage>(image);
			}
		});
	}

	[Fact]
	public async Task DisabledControl_LetsTouchScrollThePage()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider();

		await AttachAsync(view, handler =>
		{
			// Assert
			AotSafeAssert.Equal(Microsoft.UI.Xaml.Input.ManipulationModes.None, handler.PlatformView.ManipulationMode);

			// Act
			view.IsEnabled = false;

			// Assert
			AotSafeAssert.Equal(Microsoft.UI.Xaml.Input.ManipulationModes.System, handler.PlatformView.ManipulationMode);

			// Act
			view.IsEnabled = true;

			// Assert
			AotSafeAssert.Equal(Microsoft.UI.Xaml.Input.ManipulationModes.None, handler.PlatformView.ManipulationMode);
		});
	}

	[Fact]
	public async Task PressedThumb_LooksLikeAPressedSlider()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, handler =>
		{
			var platformView = handler.PlatformView;
			GetSlider(handler, false).Focus(Microsoft.UI.Xaml.FocusState.Keyboard);

			// Act
			PressPointer(platformView, GetX(handler, 0.75));

			// Assert
			AotSafeAssert.Equal(("Pressed", "Pressed"), GetStates(GetSlider(handler, false)));
			AotSafeAssert.Equal(Microsoft.UI.Xaml.FocusState.Pointer, GetSlider(handler, false).FocusState);

			// Act
			CompletePointerDrag(platformView);

			// Assert
			AotSafeAssert.Equal(("Normal", "Normal"), GetStates(GetSlider(handler, false)));

			// Arrange
			view.LowerValue = 50;
			view.UpperValue = 50;

			// Act
			MovePointer(platformView, GetX(handler, 0.5));

			// Assert
			AotSafeAssert.Equal(("PointerOver", "PointerOver"), GetStates(GetSlider(handler, true)));

			// Act
			PressPointer(platformView, GetX(handler, 0.5));
			MovePointer(platformView, GetX(handler, 0.7));

			// Assert
			AotSafeAssert.Equal(("Pressed", "Pressed"), GetStates(GetSlider(handler, false)));
			AotSafeAssert.Equal(("Normal", "Normal"), GetStates(GetSlider(handler, true)));

			// Act
			CompletePointerDrag(platformView);

			// Assert
			AotSafeAssert.Equal(("Normal", "Normal"), GetStates(GetSlider(handler, true)));
			AotSafeAssert.Equal(("Normal", "Normal"), GetStates(GetSlider(handler, false)));
		});
	}

	[Theory]
	[InlineData(FlowDirection.LeftToRight)]
	[InlineData(FlowDirection.RightToLeft)]
	public async Task DraggingWithTheMouse_StopsAtTheOtherThumb(FlowDirection flowDirection)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75, FlowDirection = flowDirection };
		var events = CountDragEvents(view);

		await AttachAsync(view, async handler =>
		{
			BringToFront(handler.PlatformView);
			await MoveMouseAsync(handler, 0.25);

			try
			{
				// Act
				mouse_event(mouseLeftDown, 0, 0, 0, 0);
				await AssertEventually(() => events.Started is 1, timeout: 5000, message: "The mouse did not start a drag.");
				await DragMouseAsync(handler, 0.25, 0.9);

				// Assert
				await AssertEventually(() => view.LowerValue == 75, timeout: 5000, message: "The lower thumb did not follow the mouse to the upper one.");
			}
			finally
			{
				ReleaseMouse();
				LeaveFront(handler.PlatformView);
			}

			await AssertEventually(() => events.Completed is 1, timeout: 5000, message: "Releasing the mouse did not complete the drag.");
			AotSafeAssert.Equal((75d, 75d), (view.LowerValue, view.UpperValue));
		});
	}

	[Fact]
	public async Task LostPointerCapture_RestoresTheValues()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var events = CountDragEvents(view);

		await AttachAsync(view, async handler =>
		{
			BringToFront(handler.PlatformView);
			await MoveMouseAsync(handler, 0.25);

			try
			{
				mouse_event(mouseLeftDown, 0, 0, 0, 0);
				await AssertEventually(() => events.Started is 1, timeout: 5000, message: "The mouse did not start a drag.");
				await DragMouseAsync(handler, 0.25, 0.5);
				await AssertEventually(() => view.LowerValue > 45, timeout: 5000, message: "The lower thumb did not follow the mouse.");

				// Act
				handler.PlatformView.ReleasePointerCaptures();

				// Assert
				await AssertEventually(() => events.Completed is 1, timeout: 5000, message: "Losing the pointer did not end the drag.");
				AotSafeAssert.Equal((25d, 75d), (view.LowerValue, view.UpperValue));
			}
			finally
			{
				ReleaseMouse();
				LeaveFront(handler.PlatformView);
			}
		});
	}

	// Real key presses: the other tests call what the slider's key handler calls
	[Fact]
	public async Task Keyboard_MovesTheFocusedThumbAndTabsToTheOther()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, async handler =>
		{
			BringToFront(handler.PlatformView);

			try
			{
				// Keys go to whichever window is in front
				await AssertEventually(() => GetForegroundWindow() == GetWindowHandle(handler.PlatformView), timeout: 5000, message: "The test's window is not in front.");
				view.Focus();
				await AssertEventually(() => IsFocused(GetSlider(handler, true)), message: "The lower thumb does not have the focus.");

				// Act
				PressRealKey(VirtualKey.End, withControl: true);
				PressRealKey(VirtualKey.Right);

				// Assert
				await AssertEventually(() => view.LowerValue == 26, timeout: 5000, message: "Right did not move the lower thumb one step, or Ctrl+End moved it too.");
				AotSafeAssert.Equal(Microsoft.UI.Xaml.FocusState.Keyboard, GetSlider(handler, true).FocusState);

				// Act
				PressRealKey(VirtualKey.Tab);

				// Assert
				await AssertEventually(() => IsFocused(GetSlider(handler, false)), timeout: 5000, message: "Tab did not move to the upper thumb.");
			}
			finally
			{
				LeaveFront(handler.PlatformView);
			}
		});
	}

	private static partial (double Lower, double Upper) GetThumbPositions(RangeSliderHandler handler)
	{
		return (GetPosition(GetSlider(handler, true)), GetPosition(GetSlider(handler, false)));

		static double GetPosition(WSlider slider) => (slider.Value - slider.Minimum) / (slider.Maximum - slider.Minimum);
	}

	private static partial void Press(RangeSliderHandler handler, double position) => PressPointer(handler.PlatformView, GetX(handler, position));

	private static partial void DragTo(RangeSliderHandler handler, double position) => MovePointer(handler.PlatformView, GetX(handler, position));

	private static partial void Release(RangeSliderHandler handler) => CompletePointerDrag(handler.PlatformView);

	private static partial void PressKey(RangeSliderHandler handler, bool isLowerThumb, TestKey key)
	{
		var virtualKey = key switch
		{
			TestKey.Left => VirtualKey.Left,
			TestKey.Right => VirtualKey.Right,
			TestKey.Home => VirtualKey.Home,
			TestKey.End => VirtualKey.End,
			TestKey.Up => VirtualKey.Up,
			TestKey.Down => VirtualKey.Down,
			TestKey.PageUp => VirtualKey.PageUp,
			TestKey.PageDown => VirtualKey.PageDown,
			TestKey.Add => VirtualKey.Add,
			TestKey.Subtract => VirtualKey.Subtract,
			_ => throw new ArgumentOutOfRangeException(nameof(key))
		};

		Assert.True(TryPressKeyOn(handler.PlatformView, isLowerThumb, virtualKey));
	}

	private static partial (string Name, string Value, string Hint) GetScreenReaderText(RangeSliderHandler handler, bool isLowerThumb)
	{
		var slider = GetSlider(handler, isLowerThumb);
		var peer = FrameworkElementAutomationPeer.CreatePeerForElement(slider);

		return (peer.GetName(), GetRangeValue(slider).Value.ToString(CultureInfo.CurrentCulture), peer.GetHelpText());
	}

	private static partial void IncreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb)
	{
		var rangeValue = GetRangeValue(GetSlider(handler, isLowerThumb));
		rangeValue.SetValue(rangeValue.Value + rangeValue.LargeChange);
	}

	private static partial void DecreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb)
	{
		var rangeValue = GetRangeValue(GetSlider(handler, isLowerThumb));
		rangeValue.SetValue(rangeValue.Value - rangeValue.LargeChange);
	}

	private static partial View CreatePlatformSlider(double maximum, double value) => new Microsoft.Maui.Controls.Slider { Maximum = maximum, Value = value };

	static WSlider GetSlider(RangeSliderHandler handler, bool isLowerThumb) => Assert.IsType<WSlider>(handler.PlatformView.Children[isLowerThumb ? 0 : 1], exactMatch: false);

	// Null when the template has no part with that name
	static T? FindPart<T>(Microsoft.UI.Xaml.DependencyObject parent, string name) where T : WFrameworkElement
	{
		for (var index = 0; index < WVisualTreeHelper.GetChildrenCount(parent); index++)
		{
			var child = WVisualTreeHelper.GetChild(parent, index);
			if (child is T part && part.Name == name)
			{
				return part;
			}

			if (FindPart<T>(child, name) is T nestedPart)
			{
				return nestedPart;
			}
		}

		return null;
	}

	static IRangeValueProvider GetRangeValue(WSlider slider) =>
		Assert.IsType<IRangeValueProvider>(FrameworkElementAutomationPeer.CreatePeerForElement(slider).GetPattern(PatternInterface.RangeValue), exactMatch: false);

	static bool IsFocused(WSlider slider) => ReferenceEquals(WFocusManager.GetFocusedElement(slider.XamlRoot), slider);

	static double GetX(RangeSliderHandler handler, double position)
	{
		var thumbWidth = FindPart<WThumb>(GetSlider(handler, true), "HorizontalThumb")!.ActualWidth;

		return (thumbWidth / 2) + (position * (handler.PlatformView.ActualWidth - thumbWidth));
	}

	static (string? Slider, string? Thumb) GetStates(WSlider slider)
	{
		return (GetState(slider), GetState(FindPart<WThumb>(slider, "HorizontalThumb")!));

		static string? GetState(WControl control) => WVisualStateManager.GetVisualStateGroups((WFrameworkElement)WVisualTreeHelper.GetChild(control, 0))
			.FirstOrDefault(static group => group.Name is "CommonStates")?.CurrentState?.Name;
	}

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Press")]
	static extern void PressPointer(MauiRangeSlider platformView, double x);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "MoveTo")]
	static extern void MovePointer(MauiRangeSlider platformView, double x);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CompleteDrag")]
	static extern void CompletePointerDrag(MauiRangeSlider platformView);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "TryPressKey")]
	static extern bool TryPressKeyOn(MauiRangeSlider platformView, bool isLowerThumb, VirtualKey key);

	const uint mouseMove = 0x0001;
	const uint mouseLeftDown = 0x0002;
	const uint mouseLeftUp = 0x0004;
	const uint mouseAbsolute = 0x8000;
	const uint keyIsExtended = 0x0001;
	const uint keyIsReleased = 0x0002;
	const uint keepSizeAndPosition = 0x0001 | 0x0002;
	const nint topMost = -1;
	const nint notTopMost = -2;

	static nint GetWindowHandle(MauiRangeSlider platformView) =>
		Microsoft.UI.Win32Interop.GetWindowFromWindowId(platformView.XamlRoot.ContentIslandEnvironment.AppWindowId);

	// The mouse and the keyboard act on whatever is in front
	static void BringToFront(MauiRangeSlider platformView)
	{
		var window = GetWindowHandle(platformView);
		SetWindowPos(window, topMost, 0, 0, 0, 0, keepSizeAndPosition);
		SetForegroundWindow(window);
	}

	static void LeaveFront(MauiRangeSlider platformView) => SetWindowPos(GetWindowHandle(platformView), notTopMost, 0, 0, 0, 0, keepSizeAndPosition);

	static async Task MoveMouseAsync(RangeSliderHandler handler, double position)
	{
		var platformView = handler.PlatformView;
		var point = platformView.TransformToVisual(null).TransformPoint(new(GetX(handler, position), platformView.ActualHeight / 2));
		var scale = platformView.XamlRoot.RasterizationScale;
		var screenPoint = new ScreenPoint();
		ClientToScreen(GetWindowHandle(platformView), ref screenPoint);
		var x = screenPoint.X + (int)Math.Round(point.X * scale);
		var y = screenPoint.Y + (int)Math.Round(point.Y * scale);

		// Absolute mouse input runs from 0 to 65535 across the primary screen. SetCursorPos moves nothing during a press.
		var screenWidth = GetSystemMetrics(0);
		var screenHeight = GetSystemMetrics(1);
		mouse_event(mouseMove | mouseAbsolute, ((x * 65536) + screenWidth - 1) / screenWidth, ((y * 65536) + screenHeight - 1) / screenHeight, 0, 0);

		// The time between two mouse events of a hand, so that Windows does not merge them
		await Task.Delay(30);
	}

	static async Task DragMouseAsync(RangeSliderHandler handler, double fromPosition, double toPosition)
	{
		const int moves = 12;
		for (var move = 1; move <= moves; move++)
		{
			await MoveMouseAsync(handler, fromPosition + ((toPosition - fromPosition) * move / moves));
		}
	}

	static void PressRealKey(VirtualKey key, bool withControl = false)
	{
		// Without the flag, Windows may read an arrow as a key of the numeric keypad
		var extended = key is VirtualKey.Right or VirtualKey.End ? keyIsExtended : 0;

		if (withControl)
		{
			keybd_event((byte)VirtualKey.Control, 0, 0, 0);
		}

		keybd_event((byte)key, 0, extended, 0);
		keybd_event((byte)key, 0, extended | keyIsReleased, 0);

		if (withControl)
		{
			keybd_event((byte)VirtualKey.Control, 0, keyIsReleased, 0);
		}
	}

	// Away from the window, so that no later picture shows the look of a control under the mouse
	static void ReleaseMouse()
	{
		mouse_event(mouseLeftUp, 0, 0, 0, 0);
		mouse_event(mouseMove | mouseAbsolute, 0, 0, 0, 0);
	}

	[StructLayout(LayoutKind.Sequential)]
	struct ScreenPoint
	{
		public int X;
		public int Y;
	}

	[DllImport("user32.dll")]
	static extern int ClientToScreen(nint window, ref ScreenPoint point);

	[DllImport("user32.dll")]
	static extern int SetForegroundWindow(nint window);

	[DllImport("user32.dll")]
	static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	static extern int SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

	[DllImport("user32.dll")]
	static extern int GetSystemMetrics(int index);

	[DllImport("user32.dll")]
	static extern void mouse_event(uint flags, int x, int y, uint data, nint extraInfo);

	[DllImport("user32.dll")]
	static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, nint extraInfo);
}