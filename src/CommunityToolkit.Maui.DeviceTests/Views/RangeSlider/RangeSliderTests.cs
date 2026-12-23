using System.Diagnostics;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;
using Xunit;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;

namespace CommunityToolkit.Maui.DeviceTests;

// Positions run from 0 at Minimum to 1 at Maximum, also in right-to-left
[Category(TestCategory.RangeSlider)]
[Collection(TestCollections.DisableParallelization)]
public partial class RangeSliderTests : CommunityToolkitHandlerTestBase
{
	const double positionTolerance = 0.005;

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
			Assert.Equal((25, 75), (view.LowerValue, view.UpperValue));
			Assert.Equal((1, 1), (events.Started, events.Completed));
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
			Assert.Equal((1, 1), (events.Started, events.Completed));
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
			Assert.Equal((0, 100), (view.LowerValue, view.UpperValue));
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

		await AttachAsync(view, handler =>
		{
			// Act
			PressKey(handler, false, increaseKey);
			PressKey(handler, false, increaseKey);

			// Assert
			Assert.Equal((20, 70), (view.LowerValue, view.UpperValue));

			// Act
			PressKey(handler, true, TestKey.End);

			// Assert
			Assert.Equal((70, 70), (view.LowerValue, view.UpperValue));

			// Act
			PressKey(handler, true, TestKey.Home);

			// Assert
			Assert.Equal((0, 70), (view.LowerValue, view.UpperValue));
		});
	}

	[Fact]
	public async Task ScreenReader_GetsNameValueAndSteps()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100, LowerValue = 25, UpperValue = 30, UpperThumbDescription = "Highest price" };
		SemanticProperties.SetDescription(view, "Price");

		await AttachAsync(view, handler =>
		{
			// Act
			var lowerText = GetScreenReaderText(handler, true);
			var upperText = GetScreenReaderText(handler, false);
			IncreaseWithScreenReader(handler, true);
			IncreaseWithScreenReader(handler, true);
			view.ClearValue(SemanticProperties.DescriptionProperty);
			view.Handler?.UpdateValue(nameof(IView.Semantics));

			// Assert
			Assert.Equal(("Price, Range start", "25"), lowerText);
			Assert.Equal(("Price, Highest price", "30"), upperText);
			Assert.Equal(30, view.LowerValue);
			Assert.Equal("Highest price", GetScreenReaderText(handler, false).Name);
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
		var unlimited = new RangeSlider();
		var layout = new VerticalStackLayout
		{
			WidthRequest = 300,
			Children = { filling, centered, requested, new HorizontalStackLayout { unlimited } }
		};

		// Act
		await AttachAndRun(layout, async _ => await unlimited.OnLoadedAsync());

		// Assert
		Assert.Equal(300, filling.Width, 1d);
		Assert.Equal(300, centered.Width, 1d);
		Assert.Equal(250, requested.Width, 1d);
		Assert.Equal(200, unlimited.Width, 1d);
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
			Assert.Equal((25, 75), (view.LowerValue, view.UpperValue));
			Assert.Equal((0, 0), (events.Started, events.Completed));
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
			Assert.Equal((1, 1), (events.Started, events.Completed));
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
			Assert.Equal((1, 1), (events.Started, events.Completed));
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
		Assert.Equal((1, 1), (events.Started, events.Completed));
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

	[Fact]
	public async Task ValueChanges_DoNotInvalidateTheParentLayout()
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider { Maximum = 100 };
		var layout = new Grid { WidthRequest = 300, Children = { view } };
		var invalidationCount = 0;

		await AttachAndRun(layout, async _ =>
		{
			await view.OnLoadedAsync();
			layout.MeasureInvalidated += (_, _) => invalidationCount++;

			// Act
			view.LowerValue = 20;
			view.UpperValue = 80;
			Drag(Assert.IsType<RangeSliderHandler>(view.Handler), 0.9, 0.5);
			await Task.Delay(100);
		});

		// Assert
		Assert.Equal(0, invalidationCount);
	}

	[Theory]
	[InlineData(25, 75, FlowDirection.LeftToRight, true)]
	[InlineData(20, 50, FlowDirection.RightToLeft, true)]
	[InlineData(0, 0, FlowDirection.LeftToRight, false)]
	[InlineData(100, 100, FlowDirection.LeftToRight, false)]
	public async Task Pixels_ShowTheSelectedTrackBetweenTheThumbs(double lowerValue, double upperValue, FlowDirection flowDirection, bool isSelectedTrackVisible)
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
			SelectedTrackColor = Colors.Red
		};

		await AttachAsync(view, async handler =>
		{
			// Act & Assert
			await VisualBehaviorHelpers.WaitForPixelsAsync(handler.PlatformView, MauiContext, isSelectedTrackVisible ? Colors.Red : Colors.Blue, isSelectedTrackVisible ? [] : [Colors.Red]);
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
			await AssertEventually(async () =>
			{
				try
				{
					await VisualBehaviorHelpers.WaitForPixelsAsync(handler.PlatformView, MauiContext, Colors.Red);
					return false;
				}
				catch (Xunit.Sdk.XunitException)
				{
					return true;
				}
			}, timeout: 10000, message: "The disabled control still shows the app's selected track color.");
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Pixels_ShowEachThumbInItsColor(bool isRightToLeft)
	{
		// Arrange
		SetupBuilder();
		var view = new RangeSlider
		{
			Maximum = 100,
			LowerValue = 20,
			UpperValue = 50,
			FlowDirection = isRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
			LowerThumbColor = Colors.Red,
			UpperThumbColor = Colors.Lime
		};

		await AttachAsync(view, async handler =>
		{
			// Act & Assert
			await VisualBehaviorHelpers.WaitForPixelsAsync(handler.PlatformView, MauiContext, Colors.Red);
			await VisualBehaviorHelpers.WaitForPixelsAsync(handler.PlatformView, MauiContext, Colors.Lime);
		});
	}

	[Theory]
	[InlineData(14d, 10d, null!)]
	[InlineData(8d, 16d, 0d)]
	public async Task Pixels_ShowBothTrackThicknessesAndCorners(double trackThickness, double selectedTrackThickness, double? cornerRadius)
	{
		// Arrange
		SetupBuilder();
		var view = CreateColoredRangeSlider();
		view.TrackThickness = trackThickness;
		view.SelectedTrackThickness = selectedTrackThickness;
		view.TrackCornerRadius = cornerRadius;

		await AttachAsync(view, async handler =>
		{
			// Act & Assert
			await VisualBehaviorHelpers.WaitForPixelsAsync(handler.PlatformView, MauiContext, Colors.Red);
			await VisualBehaviorHelpers.WaitForPixelsAsync(handler.PlatformView, MauiContext, Colors.Blue);
		});
	}

	[Fact]
	public async Task ControlGrowsToTheThickerTrack()
	{
		// Arrange
		SetupBuilder();
		var thick = new RangeSlider { TrackThickness = 60 };
		var requested = new RangeSlider { TrackThickness = 60, HeightRequest = 100 };
		var layout = new VerticalStackLayout { WidthRequest = 300, Children = { thick, requested } };

		// Act
		await AttachAndRun(layout, async _ => await requested.OnLoadedAsync());

		// Assert
		Assert.Equal(60, thick.Height, 1d);
		Assert.Equal(100, requested.Height, 1d);
	}

	[Fact]
	public async Task RangeThatStaysReversed_TracesOnce()
	{
		// Arrange
		SetupBuilder();
		using var traces = new TraceRecorder();
		var view = new RangeSlider { Minimum = double.Parse("100", System.Globalization.CultureInfo.InvariantCulture), Maximum = 0 };

		// Act
		await AttachAsync(view, async _ => await Task.Delay(TimeSpan.FromSeconds(6)));

		// Assert
		Assert.Single(traces.Warnings);
	}

	static RangeSlider CreateColoredRangeSlider() => new()
	{
		Maximum = 100,
		LowerValue = 25,
		UpperValue = 75,
		TrackColor = Colors.Blue,
		SelectedTrackColor = Colors.Red
	};

	static DragEventCounter CountDragEvents(RangeSlider view)
	{
		var counter = new DragEventCounter();
		view.DragStarted += (_, _) => counter.Started++;
		view.DragCompleted += (_, _) => counter.Completed++;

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

	private static partial (string Name, string Value) GetScreenReaderText(RangeSliderHandler handler, bool isLowerThumb);

	private static partial void IncreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb);

	Task AttachAsync(RangeSlider view, Action<RangeSliderHandler> test) => AttachAsync(view, handler =>
	{
		test(handler);
		return Task.CompletedTask;
	});

	Task AttachAsync(RangeSlider view, Func<RangeSliderHandler, Task> test) =>
		AttachAndRun(new Grid { WidthRequest = 300, Children = { view } }, async _ =>
		{
			await view.OnLoadedAsync();
			await test(Assert.IsType<RangeSliderHandler>(view.Handler));
		});

	enum TestKey
	{
		Left = 0,
		Right = 1,
		Home = 2,
		End = 3
	}

	sealed class DragEventCounter
	{
		public int Started { get; set; }

		public int Completed { get; set; }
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