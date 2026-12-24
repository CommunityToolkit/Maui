using System.Diagnostics;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Layouts;
using Xunit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
#if IOS || MACCATALYST
using PlatformView = UIKit.UIView;
#elif ANDROID
using PlatformView = Android.Views.View;
#elif WINDOWS
using PlatformView = Microsoft.UI.Xaml.FrameworkElement;
#endif

namespace CommunityToolkit.Maui.DeviceTests;

// Positions run from 0 at Minimum to 1 at Maximum, also in right-to-left
[Category(TestCategory.RangeSlider)]
[Collection(TestCollections.DisableParallelization)]
public partial class RangeSliderTests : CommunityToolkitHandlerTestBase
{
	const double positionTolerance = 0.005;

	// About half a thumb of a slider that is 300 wide
	const double thumbInset = 0.045;

	[Fact]
	public async Task RangeSliderResolvesItsToolkitHandler()
	{
		// Arrange
		SetupBuilder();

		// Act
		var handler = await CreateHandlerAsync(new RangeSlider());

		// Assert
		Assert.IsType<RangeSliderHandler>(handler);
	}

	[Fact]
	public async Task NativeThumbsFollowTheProperties()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, handler =>
		{
			// Act
			var initialPositions = GetThumbPositions(handler);
			var initialValue = GetScreenReaderText(handler, false).Value;

			// Assert
			AssertPositions(0.25, 0.75, initialPositions);
			Assert.Equal("75", initialValue);

			// Act
			view.UpperValue = 90;

			// Assert
			AssertPositions(0.25, 0.9, GetThumbPositions(handler));

			// Act
			view.Maximum = 50;

			// Assert
			AssertPositions(0.5, 1, GetThumbPositions(handler));

			// Act
			view.Maximum = 200;

			// Assert
			AssertPositions(0.125, 0.45, GetThumbPositions(handler));

			// Act
			view.LowerValue = 50;

			// Assert
			AssertPositions(0.25, 0.45, GetThumbPositions(handler));

			// Act
			view.Minimum = 40;

			// Assert
			AssertPositions(0.0625, 0.3125, GetThumbPositions(handler));
		});
	}

	[Fact]
	public async Task MovingANativeThumb_ChangesOnlyThatValue()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, handler =>
		{
			// Act
			Drag(handler, 0.25, 0.4);

			// Assert
			Assert.Equal(40, view.LowerValue, 0.5);
			Assert.Equal(75, view.UpperValue);
		});
	}

	[Theory]
	[InlineData(0.23, 0.9, true)]
	[InlineData(0.77, 0.1, false)]
	public async Task NativeThumb_StopsAtTheOtherThumb(double pressedPosition, double releasedPosition, bool isLowerThumbMoved)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 23, UpperValue = 77 };

		await AttachAsync(view, handler =>
		{
			// Act
			Drag(handler, pressedPosition, releasedPosition);

			// Assert
			Assert.Equal(view.LowerValue, view.UpperValue);
			Assert.Equal(isLowerThumbMoved ? 77 : 23, view.LowerValue);
		});
	}

	[Fact]
	public async Task ThumbSitsOnItsStepDuringTheDrag()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 1020, StepSize = 50, LowerValue = 0, UpperValue = 500 };

		await AttachAsync(view, handler =>
		{
			// Act
			Press(handler, GetThumbPositions(handler).Upper);
			DragTo(handler, 0.7);

			// Assert
			Assert.Equal(700, view.UpperValue);
			Assert.Equal(700d / 1020, GetThumbPositions(handler).Upper, positionTolerance);

			// Act
			DragTo(handler, 1);
			Release(handler);

			// Assert
			Assert.Equal(1020, view.UpperValue);
		});
	}

	[Theory]
	[InlineData(0.25)]
	[InlineData(0.75)]
	public async Task TappingAThumb_KeepsItsValue(double position)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			// Act
			Drag(handler, position, position);

			// Assert
			AotSafeAssert.Equal((25d, 75d), (view.LowerValue, view.UpperValue));
			AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));
		});
	}

	[Theory]
	[InlineData(0.1, 10, 75)]
	[InlineData(0.9, 25, 90)]
	public async Task TappingTheTrack_MovesTheNearestThumb(double position, double expectedLowerValue, double expectedUpperValue)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			// Act
			Drag(handler, position, position);

			// Assert
			Assert.Equal(expectedLowerValue, view.LowerValue, 0.5);
			Assert.Equal(expectedUpperValue, view.UpperValue, 0.5);
			AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));
		});
	}

	[Theory]
	[InlineData(0.22, -0.1, 0, 75)]
	[InlineData(0.78, 1.1, 25, 100)]
	public async Task ThumbGrabbedBesideItsCenter_ReachesTheEnd(double pressedPosition, double releasedPosition, double expectedLowerValue, double expectedUpperValue)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, handler =>
		{
			// Act
			Drag(handler, pressedPosition, releasedPosition);

			// Assert
			AotSafeAssert.Equal((expectedLowerValue, expectedUpperValue), (view.LowerValue, view.UpperValue));
		});
	}

	[Fact]
	public async Task DragThatSlowsDownAtTheEnd_ReachesIt()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100_000, StepSize = 1, LowerValue = 25_000, UpperValue = 75_000 };

		await AttachAsync(view, handler =>
		{
			// Act
			Press(handler, 0.75);
			DragTo(handler, 0.99995);
			DragTo(handler, 1.05);
			Release(handler);
			Press(handler, 0.25);
			DragTo(handler, 0.00005);
			DragTo(handler, -0.05);
			Release(handler);

			// Assert
			AotSafeAssert.Equal((0d, 100_000d), (view.LowerValue, view.UpperValue));
		});
	}

	[Theory]
	[InlineData(0.499, 0.8, 50, 80)]
	[InlineData(0.501, 0.2, 20, 50)]
	public async Task TremblingFingerOnThumbsAtOnePlace_DoesNotPickTheWrongOne(double tremblingPosition, double releasedPosition, double expectedLowerValue, double expectedUpperValue)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 50, UpperValue = 50 };

		await AttachAsync(view, handler =>
		{
			// Act
			Press(handler, 0.5);
			DragTo(handler, tremblingPosition);
			DragTo(handler, releasedPosition);
			Release(handler);

			// Assert
			Assert.Equal(expectedLowerValue, view.LowerValue, 0.5);
			Assert.Equal(expectedUpperValue, view.UpperValue, 0.5);
		});
	}

	// For example a filter list that builds its rows again when a value changes
	[Fact]
	public async Task RemovingTheSliderWhileItsValueChanges_KeepsTheNewValue()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };

		await AttachAsync(view, handler =>
		{
			view.LowerValueChanged += (_, _) => ((IElementHandler)handler).DisconnectHandler();

			// Act
			Press(handler, 0.25);
			DragTo(handler, 0.4);

			// Assert
			Assert.Equal(40, view.LowerValue, 0.5);
		});
	}

	[Fact]
	public async Task TappingTwoThumbsAtOnePlace_PicksNeither()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 50, UpperValue = 50 };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			// Act
			Drag(handler, 0.5, 0.5);

			// Assert
			AotSafeAssert.Equal((50d, 50d), (view.LowerValue, view.UpperValue));
			AotSafeAssert.Equal((0, 0), (events.Started, events.Completed));
		});
	}

	[Fact]
	public async Task AppThatCorrectsAValue_MovesTheThumb()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		view.LowerValueChanged += (_, e) => view.LowerValue = Math.Min(e.NewValue, view.UpperValue - 10);

		await AttachAsync(view, handler =>
		{
			// Act
			Press(handler, 0.25);
			DragTo(handler, 0.75);

			// Assert
			Assert.Equal(65, view.LowerValue);
			AssertPositions(0.65, 0.75, GetThumbPositions(handler));

			// Act
			Release(handler);

			// Assert
			Assert.Equal(65, view.LowerValue);
			AssertPositions(0.65, 0.75, GetThumbPositions(handler));
		});
	}

	[Theory]
	[InlineData(0, 0.5, 0, 50)]
	[InlineData(100, 0.5, 50, 100)]
	public async Task ThumbsAtOneEnd_CanBeSeparated(double value, double releasedPosition, double expectedLowerValue, double expectedUpperValue)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = value, UpperValue = value };

		await AttachAsync(view, handler =>
		{
			// Act
			Drag(handler, value / 100, releasedPosition);

			// Assert
			Assert.Equal(expectedLowerValue, view.LowerValue, 0.5);
			Assert.Equal(expectedUpperValue, view.UpperValue, 0.5);
		});
	}

	[Fact]
	public async Task EmptyRange_ShowsAndDoesNotThrow()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 0 };

		await AttachAsync(view, handler =>
		{
			// Act
			Drag(handler, 0.5, 0.7);
			var emptyPositions = GetThumbPositions(handler);
			view.Maximum = 100;

			// Assert
			AssertPositions(0, 1, emptyPositions);
			AotSafeAssert.Equal((0d, 100d), (view.LowerValue, view.UpperValue));
			AssertPositions(0, 1, GetThumbPositions(handler));
		});
	}

	[Theory]
	[InlineData(FlowDirection.LeftToRight)]
	[InlineData(FlowDirection.RightToLeft)]
	public async Task KeysMoveTheFocusedThumb_TwiceInARow(FlowDirection flowDirection)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, StepSize = 10, LowerValue = 20, UpperValue = 50, FlowDirection = flowDirection };
		var increaseKey = flowDirection is FlowDirection.RightToLeft ? TestKey.Left : TestKey.Right;
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			// Act
			PressKey(handler, false, increaseKey);
			PressKey(handler, false, increaseKey);

			// Assert
			AotSafeAssert.Equal((20d, 70d), (view.LowerValue, view.UpperValue));

			// Act
			PressKey(handler, true, TestKey.End);

			// Assert
			AotSafeAssert.Equal((70d, 70d), (view.LowerValue, view.UpperValue));

			// Act
			PressKey(handler, true, TestKey.Home);

			// Assert
			AotSafeAssert.Equal((0d, 70d), (view.LowerValue, view.UpperValue));
			AotSafeAssert.Equal((0, 0), (events.Started, events.Completed));
		});
	}

	[Theory]
	[InlineData(TestKey.Add, 51)]
	[InlineData(TestKey.Subtract, 49)]
	[InlineData(TestKey.PageUp, 55)]
	[InlineData(TestKey.PageDown, 45)]
#if !ANDROID // Up and Down move the focus, as in every Android app
	[InlineData(TestKey.Up, 51)]
	[InlineData(TestKey.Down, 49)]
#endif
	public async Task Key_MovesTheThumbByItsStep(TestKey key, double expectedUpperValue)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, StepSize = 1, LowerValue = 20, UpperValue = 50 };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			// Act
			PressKey(handler, false, key);

			// Assert
			AotSafeAssert.Equal((20d, expectedUpperValue), (view.LowerValue, view.UpperValue));
			AotSafeAssert.Equal((0, 0), (events.Started, events.Completed));
		});
	}

	[Theory]
	[InlineData(true, TestKey.Right)]
	[InlineData(true, TestKey.End)]
	[InlineData(false, TestKey.Left)]
	[InlineData(false, TestKey.Home)]
	public async Task KeyWithoutAStopInItsDirection_ChangesNothing(bool isLowerThumb, TestKey key)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, StepSize = 5, LowerValue = 12, UpperValue = 13 };

		await AttachAsync(view, handler =>
		{
			// Act
			PressKey(handler, isLowerThumb, key);

			// Assert
			AotSafeAssert.Equal((12d, 13d), (view.LowerValue, view.UpperValue));
		});
	}

	[Fact]
	public async Task ScreenReader_GetsNameValueAndSteps()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 30, UpperThumbDescription = "Highest price" };
		SemanticProperties.SetDescription(view, "Price");
		SemanticProperties.SetHint(view, "Swipe up or down");
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			// Act
			var lowerText = GetScreenReaderText(handler, true);
			var upperText = GetScreenReaderText(handler, false);
			IncreaseWithScreenReader(handler, true);
			IncreaseWithScreenReader(handler, true);
			view.ClearValue(SemanticProperties.DescriptionProperty);

			// Assert
			AotSafeAssert.Equal(("Price, Range start", "25", "Swipe up or down"), lowerText);
			AotSafeAssert.Equal(("Price, Highest price", "30", "Swipe up or down"), upperText);
			Assert.Equal(30, view.LowerValue);
			Assert.Equal("Highest price", GetScreenReaderText(handler, false).Name);
			AotSafeAssert.Equal((0, 0), (events.Started, events.Completed));
		});
	}

	[Theory]
	[InlineData(FlowDirection.LeftToRight)]
	[InlineData(FlowDirection.RightToLeft)]
	public async Task ScreenReader_IncreasesAndDecreasesInBothDirections(FlowDirection flowDirection)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75, FlowDirection = flowDirection };

		await AttachAsync(view, handler =>
		{
			// Act
			IncreaseWithScreenReader(handler, true);
			DecreaseWithScreenReader(handler, false);

			// Assert
			AotSafeAssert.Equal((30d, 70d), (view.LowerValue, view.UpperValue));
		});
	}

	// A maximum after a shorter last step, and values that the app put between two steps
	[Theory]
	[InlineData(10, 3, 1, 10, 3, 9)]
	[InlineData(100, 5, 23, 77, 25, 75)]
	public async Task ScreenReader_SkipsNoStep(double maximum, double stepSize, double lowerValue, double upperValue, double expectedLowerValue, double expectedUpperValue)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = maximum, StepSize = stepSize, LowerValue = lowerValue, UpperValue = upperValue };

		await AttachAsync(view, handler =>
		{
			// Act
			IncreaseWithScreenReader(handler, true);
			DecreaseWithScreenReader(handler, false);

			// Assert
			AotSafeAssert.Equal((expectedLowerValue, expectedUpperValue), (view.LowerValue, view.UpperValue));
		});
	}

	[Fact]
	public async Task EmptyThumbDescription_LeavesOnlyTheControlsDescription()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { LowerThumbDescription = string.Empty };
		SemanticProperties.SetDescription(view, "Price");

		await AttachAsync(view, handler =>
		{
			// Act
			var name = GetScreenReaderText(handler, true).Name;

			// Assert
			Assert.Equal("Price", name);
		});
	}

	[Fact]
	public async Task RightToLeft_MirrorsThumbsTracksAndTouch()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 20, UpperValue = 50, FlowDirection = FlowDirection.RightToLeft };

		await AttachAsync(view, handler =>
		{
			// Act
			var positions = GetThumbPositions(handler);
			Drag(handler, 0.9, 0.9);

			// Assert
			AssertPositions(0.2, 0.5, positions);
			Assert.Equal(90, view.UpperValue, 0.5);
		});
	}

	[Fact]
	public async Task FillsItsParent_And200WithoutALimit()
	{
		// Arrange
		SetupBuilder();
		var filling = new RangeSlider();
		var centered = new RangeSlider { HorizontalOptions = LayoutOptions.Center };
		var requested = new RangeSlider { WidthRequest = 250 };
		var requestedBeyondItsParent = new RangeSlider { WidthRequest = 400 };
		var unlimited = new RangeSlider();
		var unlimitedWithMinimum = new RangeSlider { MinimumWidthRequest = 250 };
		var layout = new VerticalStackLayout
		{
			WidthRequest = 300,
			Children = { filling, centered, requested, requestedBeyondItsParent, new HorizontalStackLayout { unlimited }, new HorizontalStackLayout { unlimitedWithMinimum } }
		};

		// Act
		await AttachAndRun(layout, async _ => await unlimitedWithMinimum.OnLoadedAsync());

		// Assert
		Assert.Equal(300, filling.Width, 1d);
		Assert.Equal(300, centered.Width, 1d);
		Assert.Equal(250, requested.Width, 1d);
		Assert.Equal(400, requestedBeyondItsParent.Width, 1d);
		Assert.Equal(200, unlimited.Width, 1d);
		Assert.Equal(250, unlimitedWithMinimum.Width, 1d);
	}

	[Fact]
	public async Task DisabledControl_IgnoresInput()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75, IsEnabled = false };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			// Act
			Drag(handler, 0.25, 0.5);

			// Assert
			AotSafeAssert.Equal((25d, 75d), (view.LowerValue, view.UpperValue));
			AotSafeAssert.Equal((0, 0), (events.Started, events.Completed));
		});
	}

	[Fact]
	public async Task DisconnectingDuringADrag_CompletesItOnce()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			Press(handler, 0.25);
			DragTo(handler, 0.4);

			// Act
			((IElementHandler)handler).DisconnectHandler();

			// Assert
			AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));
			Assert.Equal(40, view.LowerValue, 0.5);
		});
	}

	[Fact]
	public async Task DisablingDuringADrag_CompletesItOnce()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var events = CountDragEvents(view);

		await AttachAsync(view, handler =>
		{
			Press(handler, 0.25);
			DragTo(handler, 0.4);

			// Act
			view.IsEnabled = false;
			Release(handler);

			// Assert
			AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));
			Assert.Equal(40, view.LowerValue, 0.5);

			// Act
			view.IsEnabled = true;
			Drag(handler, 0.9, 0.9);

			// Assert
			Assert.Equal(40, view.LowerValue, 0.5);
			Assert.Equal(90, view.UpperValue, 0.5);
		});
	}

	[Fact]
	public async Task LeavingAndReturningToThePage_KeepsOneSubscription()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var events = CountDragEvents(view);
		var layout = new Grid { WidthRequest = 300, Children = { view } };

		await AttachAndRun(layout, async _ =>
		{
			await view.OnLoadedAsync();
			layout.Remove(view);
			await view.OnUnloadedAsync();
			layout.Add(view);
			await view.OnLoadedAsync();

			// Act
			Drag(Assert.IsType<RangeSliderHandler>(view.Handler), 0.9, 0.9);
		});

		// Assert
		AotSafeAssert.Equal((1, 1), (events.Started, events.Completed));
	}

	[Fact]
	public async Task HandlerAndControl_AreCollected()
	{
		// Arrange
		SetupBuilder();
		WeakReference viewReference = null!, handlerReference = null!, platformViewReference = null!;

		// Act
		await InvokeOnMainThreadAsync(() =>
		{
			var view = new RangeSlider { Maximum = 100 };
			var handler = CreateHandler<RangeSliderHandler>(view);
			viewReference = new(view);
			handlerReference = new(handler);
			platformViewReference = new(handler.PlatformView);
		});

		// Assert
		await VisualBehaviorHelpers.WaitForGCAsync(viewReference, handlerReference, platformViewReference);
	}

	// Counts measure passes: MeasureInvalidated stays silent when a handler or a native view asks for one
	[Fact]
	public async Task ValueChanges_DoNotInvalidateTheParentLayout()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100 };
		var layout = new MeasureCountingGrid { WidthRequest = 300, Children = { view } };

		await AttachAndRun(layout, async _ =>
		{
			await view.OnLoadedAsync();
			var previousCount = -1;
			await AssertEventually(() =>
			{
				var isStable = layout.MeasureCount == previousCount;
				previousCount = layout.MeasureCount;
				return isStable;
			}, timeout: 5000, message: "The layout never stopped measuring.");
			var stableCount = layout.MeasureCount;

			// Act
			view.LowerValue = 20;
			view.UpperValue = 80;
			Drag(Assert.IsType<RangeSliderHandler>(view.Handler), 0.9, 0.5);

			// Assert
			await VisualBehaviorHelpers.AssertStaysFalseAsync(() => layout.MeasureCount != stableCount, "A value change measured the parent layout.");

			// Act
			view.TrackThickness = 60;

			// Assert
			await AssertEventually(() => layout.MeasureCount > stableCount, message: "A thicker track did not measure the parent layout, so the count proves nothing.");
		});
	}

	[Theory]
	[InlineData(25d, 75d, FlowDirection.LeftToRight, 0.5, 0.1, 0.9)]
	[InlineData(20d, 50d, FlowDirection.RightToLeft, 0.65, 0.35, 0.35)]
	[InlineData(0d, 0d, FlowDirection.LeftToRight, null!, 0.5, 0.5)]
	[InlineData(100d, 100d, FlowDirection.LeftToRight, null!, 0.5, 0.5)]
	public async Task Pixels_ShowTheSelectedRangeBetweenTheThumbs(double lowerValue, double upperValue, FlowDirection flowDirection, double? selectedColumn, double firstOtherColumn, double secondOtherColumn)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider
		{
			Maximum = 100,
			LowerValue = lowerValue,
			UpperValue = upperValue,
			FlowDirection = flowDirection,
			TrackColor = Colors.Blue,
			SelectedRangeColor = Colors.Red
		};

		// Material 3 draws a dot in the selected range's color at each end of the track
		var betweenTheEnds = new RectF(0.1f, 0, 0.8f, 1);

		await AttachAsync(view, async handler =>
		{
			// Act & Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				image => (selectedColumn is double column ? image.ShowsOnly(Colors.Red, GetMiddleOfTrack(column)) : !image.Contains(Colors.Red, betweenTheEnds))
					&& image.ShowsOnly(Colors.Blue, GetMiddleOfTrack(firstOtherColumn))
					&& image.ShowsOnly(Colors.Blue, GetMiddleOfTrack(secondOtherColumn)),
				"The selected range is not between the thumbs.");
		});
	}

	[Fact]
	public async Task Pixels_SelectedRangeFollowsTheThumbs()
	{
		// Arrange
		SetupBuilder();
		var view = CreateColoredRangeSlider();

		await AttachAsync(view, async handler =>
		{
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				static image => image.ShowsOnly(Colors.Red, GetMiddleOfTrack(0.5)), "The selected range is not between the thumbs.");

			// Act
			Drag(handler, 0.25, 0.5);

			// Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				static image => image.ShowsOnly(Colors.Blue, GetMiddleOfTrack(0.35)), "The selected range did not follow the dragged thumb.");

			// Act
			view.UpperValue = 100;

			// Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				static image => image.ShowsOnly(Colors.Red, GetMiddleOfTrack(0.79)), "The selected range did not follow the new value.");
		});
	}

	[Fact]
	public async Task Pixels_MirrorWhenTheFlowDirectionChanges()
	{
		// Arrange
		SetupBuilder();
		var view = CreateColoredRangeSlider();
		view.LowerValue = 20;
		view.UpperValue = 50;

		await AttachAsync(view, async handler =>
		{
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				static image => image.ShowsOnly(Colors.Red, GetMiddleOfTrack(0.35)), "The selected range is not on the left.");

			// Act
			view.FlowDirection = FlowDirection.RightToLeft;

			// Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				static image => image.ShowsOnly(Colors.Red, GetMiddleOfTrack(0.65)) && image.ShowsOnly(Colors.Blue, GetMiddleOfTrack(0.35)),
				"The control did not mirror.");
		});
	}

	[Fact]
	public async Task Pixels_KeepTheDisabledLookWithAppColors()
	{
		// Arrange
		SetupBuilder();
		var view = CreateColoredRangeSlider();

		await AttachAsync(view, async handler =>
		{
			await VisualBehaviorHelpers.WaitForPixelsAsync(handler.PlatformView, MauiContext, Colors.Red);

			// Act
			view.IsEnabled = false;

			// Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				static image => image.GetColumnHeight(0.5) > 0 && !image.Contains(Colors.Red),
				"The disabled control still shows the app's selected range color, or nothing at all.");
		});
	}

	[Theory]
	[InlineData(FlowDirection.LeftToRight)]
	[InlineData(FlowDirection.RightToLeft)]
	public async Task Pixels_ShowEachThumbInItsColor(FlowDirection flowDirection)
	{
		// Arrange
		SetupBuilder();
		var view = CreateRangeSliderWithColoredThumbs(20, 50);
		view.FlowDirection = flowDirection;
		var lowerThumbArea = GetThumbArea(0.2, flowDirection, 0.04);
		var upperThumbArea = GetThumbArea(0.5, flowDirection, 0.04);

		await AttachAsync(view, async handler =>
		{
			// Act & Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				image => image.Contains(Colors.Red, lowerThumbArea) && !image.Contains(Colors.Lime, lowerThumbArea)
					&& image.Contains(Colors.Lime, upperThumbArea) && !image.Contains(Colors.Red, upperThumbArea),
				"Each thumb does not show its own color.");
		});
	}

	[Fact]
	public async Task Pixels_ShowTheLowerThumbOnTop()
	{
		// Arrange
		SetupBuilder();
		var view = CreateRangeSliderWithColoredThumbs(49, 51);
		var lowerThumbCenter = GetThumbArea(0.49, FlowDirection.LeftToRight, 0.01);

		await AttachAsync(view, async handler =>
		{
			// Act & Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				image => image.Contains(Colors.Red, lowerThumbCenter) && !image.Contains(Colors.Lime, lowerThumbCenter),
				"The lower thumb is not on top of the upper one.");
		});
	}

	[Fact]
	public async Task Pixels_ShowDisabledThumbsInThePlatformsLook()
	{
		// Arrange
		SetupBuilder();
		var view = CreateRangeSliderWithColoredThumbs(20, 50);

		await AttachAsync(view, async handler =>
		{
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext, static image => image.Contains(Colors.Red), "The lower thumb does not show its color.");

			// Act
			view.IsEnabled = false;

			// Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				static image => !image.Contains(Colors.Red) && !image.Contains(Colors.Lime),
				"A disabled thumb still shows the app's color.");
		});
	}

	[Fact]
	public async Task Pixels_ControlThatGetsEnabled_ShowsItsLatestThumbColors()
	{
		// Arrange
		SetupBuilder();
		var view = CreateRangeSliderWithColoredThumbs(20, 50);
		view.IsEnabled = false;
		var lowerThumbArea = GetThumbArea(0.2, FlowDirection.LeftToRight, 0.04);
		var upperThumbArea = GetThumbArea(0.5, FlowDirection.LeftToRight, 0.04);

		await AttachAsync(view, async handler =>
		{
			// Act
			view.UpperThumbColor = Colors.Red;
			view.IsEnabled = true;

			// Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				image => image.Contains(Colors.Red, lowerThumbArea) && image.Contains(Colors.Red, upperThumbArea) && !image.Contains(Colors.Lime),
				"The enabled control does not show the latest color of each thumb.");
		});
	}

	[Theory]
	[InlineData(14d, 10d, null!, 25d, 75d, FlowDirection.LeftToRight, 0.5)]
	[InlineData(8d, 16d, 0d, 25d, 75d, FlowDirection.LeftToRight, 0.5)]
	[InlineData(30d, 30d, null!, 25d, 75d, FlowDirection.LeftToRight, 0.5)]
	[InlineData(14d, 10d, null!, 20d, 50d, FlowDirection.RightToLeft, 0.65)]
	[InlineData(14d, 10d, null!, 0d, 100d, FlowDirection.LeftToRight, 0.5)]
	public async Task Pixels_ShowBothTrackThicknessesAndCorners(double trackThickness, double selectedRangeThickness, double? cornerRadius, double lowerValue, double upperValue, FlowDirection flowDirection, double selectedColumn)
	{
		// Arrange
		SetupBuilder();
		var view = CreateColoredRangeSlider();
		view.LowerValue = lowerValue;
		view.UpperValue = upperValue;
		view.FlowDirection = flowDirection;
		view.TrackThickness = trackThickness;
		view.SelectedRangeThickness = selectedRangeThickness;
		view.TrackCornerRadius = cornerRadius;

		// Thumbs at both ends leave no track beside the selected one
		var isTrackVisible = lowerValue > 0;

		await AttachAsync(view, async handler =>
		{
			// Act & Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				image => IsAbout(selectedRangeThickness, image.GetColumnHeight(selectedColumn, Colors.Red))
					&& (!isTrackVisible || (IsAbout(trackThickness, image.GetColumnHeight(0.15, Colors.Blue))
						// A straight end is as high as the track from its first column, a round one is clearly lower there
						&& (cornerRadius is 0 ? IsAbout(trackThickness, image.GetEndHeight(Colors.Blue)) : image.GetEndHeight(Colors.Blue) < trackThickness - 3))),
				"The tracks do not have the requested thicknesses and ends.");
		});
	}

	[Fact]
	public async Task Pixels_KeepTheTrackSizesWhenDisabled()
	{
		// Arrange
		SetupBuilder();
		var view = CreateColoredRangeSlider();
		view.TrackThickness = 8;
		view.SelectedRangeThickness = 16;
		view.IsEnabled = false;

		await AttachAsync(view, async handler =>
		{
			// Act & Assert
			await VisualBehaviorHelpers.WaitForImageAsync(handler.PlatformView, MauiContext,
				static image => IsAbout(8, image.GetColumnHeight(0.1)) && IsAbout(16, image.GetColumnHeight(0.5)),
				"The disabled tracks do not have the requested thicknesses.");
		});
	}

	[Fact]
	public async Task Pixels_ResetColorsAndSizes_LookUntouched()
	{
		// Arrange
		SetupBuilder();
		var untouched = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 75 };
		var reset = CreateColoredRangeSlider();
		reset.LowerThumbColor = Colors.Lime;
		reset.UpperThumbColor = Colors.Yellow;
		reset.TrackThickness = 14;
		reset.SelectedRangeThickness = 10;
		reset.TrackCornerRadius = 0;
		reset.SelectedRangeCornerRadius = 0;
		var layout = new VerticalStackLayout { WidthRequest = 300, Children = { untouched, reset } };

		await AttachAndRun(layout, async _ =>
		{
			await reset.OnLoadedAsync();
			var untouchedView = Assert.IsType<RangeSliderHandler>(untouched.Handler).PlatformView;
			var resetView = Assert.IsType<RangeSliderHandler>(reset.Handler).PlatformView;
			await VisualBehaviorHelpers.WaitForImageAsync(resetView, MauiContext, static image => image.Contains(Colors.Lime), "The lower thumb does not show its color.");

			// Act
			reset.TrackColor = null;
			reset.SelectedRangeColor = null;
			reset.LowerThumbColor = null;
			reset.UpperThumbColor = null;
			reset.TrackThickness = null;
			reset.SelectedRangeThickness = null;
			reset.TrackCornerRadius = null;
			reset.SelectedRangeCornerRadius = null;

			// Assert
			await AssertEventually(async () =>
				(await VisualBehaviorHelpers.GetImageAsync(untouchedView, MauiContext)).HasSamePixels(await VisualBehaviorHelpers.GetImageAsync(resetView, MauiContext)),
				timeout: 5000, message: "The reset control does not look like an untouched one.");
		});
	}

	[Theory]
	[InlineData(AppTheme.Light, true)]
	[InlineData(AppTheme.Dark, true)]
	[InlineData(AppTheme.Light, false)]
	[InlineData(AppTheme.Dark, false)]
	public async Task DefaultColors_AreTheNativeOnesInLightAndDark(AppTheme theme, bool isEnabled)
	{
		// Arrange
		SetupBuilder();

		await RunInTheme(theme, async () =>
		{
			var view = new RangeSlider { Maximum = 100, UpperValue = 50, IsEnabled = isEnabled };
			var platformSlider = CreatePlatformSlider(100, 50);
			platformSlider.IsEnabled = isEnabled;
			var layout = new VerticalStackLayout { WidthRequest = 300, Children = { view, platformSlider } };

			await AttachAndRun(layout, async _ =>
			{
				await platformSlider.OnLoadedAsync();
				var rangeSliderView = Assert.IsType<RangeSliderHandler>(view.Handler).PlatformView;
				var sliderView = Assert.IsType<PlatformView>(platformSlider.Handler?.PlatformView, false);

				// Act & Assert
				await AssertEventually(async () =>
				{
					var image = await VisualBehaviorHelpers.GetImageAsync(rangeSliderView, MauiContext);
					var expectedImage = await VisualBehaviorHelpers.GetImageAsync(sliderView, MauiContext);

					// The selected range, the thumb and the rest of the track
					return new[] { 0.25, 0.5, 0.75 }.All(column => image.HasSameMiddlePixel(expectedImage, column))
						&& !image.HasSameColor(0.25, 0.75);
				}, timeout: 5000, message: $"The colors in the {theme} theme, with IsEnabled {isEnabled}, are not the platform slider's.");
			});
		});
	}

	[Fact]
	public async Task ControlGrowsToTheThickerTrack()
	{
		// Arrange
#if WINDOWS
		// WinUI's template keeps 14 above and below the track
		const double expectedHeight = 88;
#else
		const double expectedHeight = 60;
#endif
		SetupBuilder();
		var thick = CreateRangeSliderWithColoredThumbs(25, 75);
		thick.TrackThickness = 60;
		var requested = new RangeSlider { TrackThickness = 60, HeightRequest = 100 };
		var layout = new VerticalStackLayout { WidthRequest = 300, Children = { thick, requested } };

		await AttachAndRun(layout, async _ =>
		{
			// Act
			await requested.OnLoadedAsync();

			// Assert
			Assert.Equal(expectedHeight, thick.Height, 1d);
			Assert.Equal(100, requested.Height, 1d);
			await VisualBehaviorHelpers.WaitForImageAsync(Assert.IsType<RangeSliderHandler>(thick.Handler).PlatformView, MauiContext,
				static image => Math.Abs(image.GetVerticalCenter(Colors.Red) - image.GetVerticalCenter(Colors.Lime)) <= 1,
				"The thumbs are not on one line.");
		});
	}

	[Theory]
	[InlineData(100, 0)]
	public async Task RangeThatStaysReversed_IsTraced(double minimum, double maximum)
	{
		// Arrange
		SetupBuilder();
		using var traces = new TraceRecorder();
		var view = new RangeSlider { Minimum = minimum, Maximum = maximum };

		// Act
		await AttachAsync(view, async _ => await AssertEventually(() => traces.Warnings.Count > 0, timeout: 15000, message: "The reversed range was not traced."));

		// Assert
		Assert.Single(traces.Warnings);
	}

	static RangeSlider CreateColoredRangeSlider() => new()
	{
		Maximum = 100,
		LowerValue = 25,
		UpperValue = 75,
		TrackColor = Colors.Blue,
		SelectedRangeColor = Colors.Red
	};

	static RangeSlider CreateRangeSliderWithColoredThumbs(double lowerValue, double upperValue) => new()
	{
		Maximum = 100,
		LowerValue = lowerValue,
		UpperValue = upperValue,
		LowerThumbColor = Colors.Red,
		UpperThumbColor = Colors.Lime
	};

	static RectF GetThumbArea(double position, FlowDirection flowDirection, double width)
	{
		var center = thumbInset + position * (1 - 2 * thumbInset);
		if (flowDirection is FlowDirection.RightToLeft)
		{
			center = 1 - center;
		}

		return new((float)(center - width / 2), 0, (float)width, 1);
	}

	static RectF GetMiddleOfTrack(double column) => new((float)column - 0.01f, 0.48f, 0.02f, 0.04f);

	static bool IsAbout(double expected, double actual) => Math.Abs(expected - actual) <= 1.5;

	static async Task RunInTheme(AppTheme theme, Func<Task> runTest)
	{
		try
		{
			await InvokeOnMainThreadAsync(() => Application.Current!.UserAppTheme = theme);
			await runTest();
		}
		finally
		{
			await InvokeOnMainThreadAsync(() => Application.Current!.UserAppTheme = AppTheme.Unspecified);
		}
	}

	static DragEventCounter CountDragEvents(RangeSlider view)
	{
		var counter = new DragEventCounter();
		view.DragStarted += counter.CountStarted;
		view.DragCompleted += counter.CountCompleted;

		return counter;
	}

	static void AssertPositions(double expectedLower, double expectedUpper, (double Lower, double Upper) positions)
	{
		Assert.Equal(expectedLower, positions.Lower, positionTolerance);
		Assert.Equal(expectedUpper, positions.Upper, positionTolerance);
	}

	static void Drag(RangeSliderHandler handler, double pressedPosition, double releasedPosition)
	{
		Press(handler, pressedPosition);
		DragTo(handler, releasedPosition);
		Release(handler);
	}

	// Each platform implements these as a finger, a keyboard or a screen reader acts on its native view
	private static partial (double Lower, double Upper) GetThumbPositions(RangeSliderHandler handler);

	private static partial void Press(RangeSliderHandler handler, double position);

	private static partial void DragTo(RangeSliderHandler handler, double position);

	private static partial void Release(RangeSliderHandler handler);

	private static partial void PressKey(RangeSliderHandler handler, bool isLowerThumb, TestKey key);

	private static partial (string Name, string Value, string Hint) GetScreenReaderText(RangeSliderHandler handler, bool isLowerThumb);

	private static partial void IncreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb);

	private static partial void DecreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb);

	// The platform's own slider, to compare colors with
	private static partial View CreatePlatformSlider(double maximum, double value);

	Task AttachAsync(RangeSlider view, Action<RangeSliderHandler> runTest) => AttachAsync(view, handler =>
	{
		runTest(handler);
		return Task.CompletedTask;
	});

	Task AttachAsync(RangeSlider view, Func<RangeSliderHandler, Task> runTest) =>
		AttachAndRun(new Grid { WidthRequest = 300, Children = { view } }, async _ =>
		{
			await view.OnLoadedAsync();
			await runTest(Assert.IsType<RangeSliderHandler>(view.Handler));
		});

	public enum TestKey
	{
		Left = 0,
		Right = 1,
		Home = 2,
		End = 3,
		Up = 4,
		Down = 5,
		PageUp = 6,
		PageDown = 7,
		Add = 8,
		Subtract = 9
	}

	sealed class MeasureCountingGrid : Grid
	{
		public int MeasureCount { get; private set; }

		protected override ILayoutManager CreateLayoutManager() => new CountingLayoutManager(this, new GridLayoutManager(this));

		sealed class CountingLayoutManager(MeasureCountingGrid grid, ILayoutManager layoutManager) : ILayoutManager
		{
			public Size Measure(double widthConstraint, double heightConstraint)
			{
				grid.MeasureCount++;
				return layoutManager.Measure(widthConstraint, heightConstraint);
			}

			public Size ArrangeChildren(Rect bounds) => layoutManager.ArrangeChildren(bounds);
		}
	}

	sealed class DragEventCounter
	{
		public int Started { get; set; }

		public int Completed { get; set; }

		// The control holds its subscribers weakly, so the counter that the test keeps has to be the subscriber
		public void CountStarted(object? sender, EventArgs e) => Started++;

		public void CountCompleted(object? sender, EventArgs e) => Completed++;
	}

	sealed class TraceRecorder : TraceListener
	{
		public TraceRecorder() => Trace.Listeners.Add(this);

		public List<string> Warnings { get; } = [];

		public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
		{
			if (eventType is TraceEventType.Warning && message?.StartsWith("RangeSlider:", StringComparison.Ordinal) is true)
			{
				Warnings.Add(message);
			}
		}

		public override void Write(string? message)
		{
		}

		public override void WriteLine(string? message)
		{
		}

		protected override void Dispose(bool disposing)
		{
			Trace.Listeners.Remove(this);
			base.Dispose(disposing);
		}
	}
}