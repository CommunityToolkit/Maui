using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Maui.Behaviors;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

// Every wait is on a state of the platform views, never on a fixed time, because emulator frames can take 100 ms.
[Category(TestCategory.Expander)]
[Collection(TestCollections.DisableParallelization)]
public partial class ExpanderAnimationBehaviorTests : AnimationTestBase
{
	const double headerHeight = 30;
	const double contentHeight = 120;
	const double expandedHeight = headerHeight + contentHeight;

	// A platform rounds each edge to a whole pixel
	const double heightTolerance = 1;

	// Outside this range a sample is at the start or at the end of a run, where the layout has not followed the first value or has reached the last
	const double lowestMidRunFraction = 0.1;
	const double highestMidRunFraction = 0.9;

	const int layoutTimeout = 10_000;
	const int transitionEndTimeout = 15_000;

	[Fact]
	public async Task BehaviorLifecycleIsInstantBeforeAttachAnimatedWhileAttachedAndInstantAfterDetach()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander(withBehavior: false));
		var expander = rig.Expander;
		var behavior = CreateBehavior();

		await RunRigAsync(rig, async _ =>
		{
			// Act & Assert
			await ToggleInTheSetterAsync(expander, expectedHeight: expandedHeight);
			await ToggleInTheSetterAsync(expander, expectedHeight: headerHeight);

			// Arrange
			expander.Behaviors.Add(behavior);

			using (var sampler = new FractionSampler<double>(expander, () => GetPlatformRect(expander).Height))
			{
				// Act
				await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

				// Assert
				Assert.True(sampler.Samples.Any(sample => sample.IsInTransition && sample.Value > headerHeight + heightTolerance && sample.Value < expandedHeight - heightTolerance),
					$"While the behavior was attached, the Expander never had a height between its collapsed and expanded height. Its heights: {string.Join(", ", sampler.Samples.Select(sample => FormatNativeValue(sample.Value)))}.");
			}

			// Act & Assert
			await TapAndWaitForTheEndAsync(expander, expectedHeight: headerHeight);

			// Arrange
			behavior.ExpandingLength = 300;

			// Act
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

			// Assert
			await WaitForContentVisibilityAsync(expander, isVisible: true);

			// Act
			expander.Behaviors.Remove(behavior);

			// Assert
			Assert.Null(expander.ExpansionController);
			await ToggleInTheSetterAsync(expander, expectedHeight: headerHeight);
		});
	}

	[Fact]
	public async Task TwoBehaviorsClearedLeaveChangesInstant()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander(withBehavior: false));
		var expander = rig.Expander;

		expander.Behaviors.Add(CreateBehavior());
		expander.Behaviors.Add(CreateBehavior());

		await RunRigAsync(rig, async _ =>
		{
			// Act
			expander.Behaviors.Clear();

			// Assert
			Assert.Null(expander.ExpansionController);
			await ToggleInTheSetterAsync(expander, expectedHeight: expandedHeight);
		});
	}

	// In Debug builds on iOS and Mac Catalyst an exception that reaches SafeFireAndForget crashes the app (dotnet/runtime#137632)
	[Fact]
	public async Task ControllerThatThrowsStillExpandsAndTracesTheFault()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander(withBehavior: false));
		var expander = rig.Expander;
		expander.ExpansionController = new ThrowingController();
		var listener = new CapturingTraceListener();

		await RunRigAsync(rig, async _ =>
		{
			Trace.Listeners.Add(listener);
			try
			{
				// Act
				await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

				// Assert
				Assert.True(expander.IsExpanded);
				await AssertionExtensions.AssertEventually(
					() => listener.Messages.Any(static message => message.Contains(ThrowingController.FaultMessage, StringComparison.Ordinal)),
					timeout: transitionEndTimeout,
					message: "The controller's fault was not traced.");
			}
			finally
			{
				Trace.Listeners.Remove(listener);
			}
		});
	}

	[Fact]
	public async Task TapDuringTheExpandCollapsesFromTheReachedHeight()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			using var sampler = new FractionSampler<double>(expander, () => GetPlatformRect(expander).Height);
			var fractionAtTheTap = 0.0;
			var sampleCountBeforeTheTap = 0;

			// Act
			var runTask = await StartTransitionAndActMidRunAsync(expander, () =>
			{
				fractionAtTheTap = GetShownFraction(expander);
				sampleCountBeforeTheTap = sampler.Samples.Count;
				Tap(expander);
			});
			await runTask.WaitAsync(waitTimeout);

			// Assert
			var samplesAfterTheTap = sampler.Samples.Skip(sampleCountBeforeTheTap).Where(static sample => sample.IsInTransition).ToList();
			AotSafeAssert.NotEmpty(samplesAfterTheTap);

			var previousFraction = fractionAtTheTap;
			var previousHeight = double.MaxValue;
			var highestHeightAllowed = headerHeight + (contentHeight * fractionAtTheTap) + heightTolerance;

			foreach (var sample in samplesAfterTheTap)
			{
				Assert.True(sample.Fraction <= previousFraction + 0.001, $"The collapse started over after the tap: the shown fraction went from {previousFraction} to {sample.Fraction} (it was {fractionAtTheTap} at the tap).");
				Assert.True(sample.Value <= highestHeightAllowed, $"The Expander was {sample.Value} high after the tap, higher than the {highestHeightAllowed} it had reached.");
				Assert.True(sample.Value <= previousHeight + heightTolerance, $"The Expander grew from {previousHeight} to {sample.Value} while it collapsed.");
				previousFraction = sample.Fraction;
				previousHeight = sample.Value;
			}

			AotSafeAssert.Equal(false, expander.IsExpanded);
			await WaitForPlatformHeightAsync(expander, headerHeight);
			await WaitForContentVisibilityAsync(expander, isVisible: false);
		});
	}

	[Fact]
	public async Task TapDuringTheCollapseEndsExpandedWithTheContentShown()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			// Arrange
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);
			using var sampler = new FractionSampler<double>(expander, () => GetPlatformRect(expander).Height);
			var fractionAtTheTap = 0.0;
			var sampleCountBeforeTheTap = 0;

			// Act
			var runTask = await StartTransitionAndActMidRunAsync(expander, () =>
			{
				fractionAtTheTap = GetShownFraction(expander);
				sampleCountBeforeTheTap = sampler.Samples.Count;
				Tap(expander);
			});
			await runTask.WaitAsync(waitTimeout);

			// Assert
			var previousFraction = fractionAtTheTap;

			foreach (var sample in sampler.Samples.Skip(sampleCountBeforeTheTap).Where(static sample => sample.IsInTransition))
			{
				Assert.True(sample.Fraction >= previousFraction - 0.001, $"The expand started over after the tap: the shown fraction went from {previousFraction} to {sample.Fraction} (it was {fractionAtTheTap} at the tap).");
				previousFraction = sample.Fraction;
			}

			AotSafeAssert.Equal(true, expander.IsExpanded);
			await WaitForPlatformHeightAsync(expander, expandedHeight);
			await WaitForContentVisibilityAsync(expander, isVisible: true);
		});
	}

	[Fact]
	public async Task ControllerReplacedMidRunGetsTheWholeContent()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;
		var controller = new PendingController();

		await RunRigAsync(rig, async _ =>
		{
			// Act
			var runTask = await StartTransitionAndActMidRunAsync(expander, () =>
			{
				expander.ExpansionController = controller;
				Tap(expander);
			});

			// Assert
			await WaitForPlatformHeightAsync(expander, expandedHeight);
			Assert.True(IsShownFractionUnset(expander), "The fraction that the replaced controller reached was still set.");

			// Act
			controller.End();
			await runTask.WaitAsync(waitTimeout);

			// Assert
			AotSafeAssert.Equal(false, expander.IsExpanded);
			await WaitForPlatformHeightAsync(expander, headerHeight);
		});
	}

	[Fact]
	public async Task TokenOfAFinishedExpandStaysUncancelledWhenTheNextChangeStarts()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;
		var controller = new RecordingController();
		expander.ExpansionController = controller;

		await RunRigAsync(rig, async _ =>
		{
			// Act
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

			// Assert
			AotSafeAssert.Equal(true, controller.ExpandToken.HasValue);

			// Act
			Tap(expander);

			// Assert
			await WaitForPlatformHeightAsync(expander, headerHeight);

			AotSafeAssert.Equal(false, controller.ExpandToken?.IsCancellationRequested);
		});
	}

	[Fact]
	public async Task ContentTheAppHidesStaysHiddenThroughAnAnimatedCollapse()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			// Arrange
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);
			((View)expander.Content).IsVisible = false;
			await WaitForContentVisibilityAsync(expander, isVisible: false);
			using var sampler = new FractionSampler<bool>(expander, () => IsPlatformViewVisible(expander.Content));

			// Act
			await TapAndWaitForTheEndAsync(expander, expectedHeight: headerHeight);
			await TapAndWaitForTheEndAsync(expander, expectedHeight: headerHeight);

			// Assert
			Assert.True(sampler.Samples.Count > 0, "No transition wrote a fraction.");
			Assert.True(sampler.Samples.All(static sample => !sample.Value), "The content showed during an animated change that the app had hidden it for.");
			await WaitForContentVisibilityAsync(expander, isVisible: false);
		});
	}

	[Fact]
	public async Task InstantCollapseDuringAnAnimatedExpandResizesOnce()
	{
		// Arrange
		SetupBuilder();
		var expander = CreateExpander();

		expander.Behaviors.OfType<ExpanderAnimationBehavior>().Single().CollapsingLength = 0;
		var rig = CreateRig(expander);

		await RunRigAsync(rig, async _ =>
		{
			var resizeCountAtTheTap = 0;

			// Act
			var runTask = await StartTransitionAndActMidRunAsync(expander, () =>
			{
				resizeCountAtTheTap = expander.ItemsViewResizeCount;
				Tap(expander);
			});
			await runTask.WaitAsync(waitTimeout);
			await WaitForTickerFramesAsync(GetGrid(expander));

			// Assert
			AotSafeAssert.Equal(false, expander.IsExpanded);
			AotSafeAssert.Equal(resizeCountAtTheTap + 1, expander.ItemsViewResizeCount);
		});
	}

	[Fact]
	public async Task WithSystemAnimationsOffEachTapEndsInTheSetter()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;
		List<bool> expandedChanges = [];
		expander.ExpandedChanged += (_, e) => expandedChanges.Add(e.IsExpanded);

		await RunRigAsync(rig, async handler =>
		{
			await DisableSystemAnimationsAsync(handler);
			using var sampler = new FractionSampler<double>(expander, static () => 0);

			// Act
			Tap(expander);

			// Assert
			AssertTheStateIsFinalInTheSetter(expander, expectedChangeCount: 1, isExpanded: true);

			// Act
			Tap(expander);

			// Assert
			AssertTheStateIsFinalInTheSetter(expander, expectedChangeCount: 2, isExpanded: false);

			// Arrange
			var fractionWriteCountInTheSetters = sampler.Samples.Count;

			// Act
			await WaitForTickerFramesAsync(GetGrid(expander));

			// Assert
			AotSafeAssert.Equal(fractionWriteCountInTheSetters, sampler.Samples.Count);
			await WaitForPlatformHeightAsync(expander, headerHeight);
		});

		void AssertTheStateIsFinalInTheSetter(Expander expanderToCheck, int expectedChangeCount, bool isExpanded)
		{
			AotSafeAssert.Equal(expectedChangeCount, expandedChanges.Count);
			AotSafeAssert.Equal(isExpanded, expandedChanges[^1]);
			Assert.False(IsInTransition(expanderToCheck), "The transition was still running when the setter returned.");
			Assert.True(IsShownFractionUnset(expanderToCheck), "The shown fraction was still set when the setter returned.");
			AotSafeAssert.Equal(isExpanded, ((View)expanderToCheck.Content).IsVisible);
		}
	}

	[Fact]
	public async Task SystemAnimationsSwitchedOffMidRunEndInTheNewState()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async handler =>
		{
			// Act
			var runTask = await StartTransitionAndActMidRunAsync(expander, () => DisableSystemAnimations(handler));
			await runTask.WaitAsync(waitTimeout);

			// Assert
			AotSafeAssert.Equal(true, expander.IsExpanded);
			Assert.False(IsInTransition(expander), "The transition never ended after the system's animations went off.");
			Assert.True(IsShownFractionUnset(expander), "The shown fraction was not cleared at the end.");
			await WaitForPlatformHeightAsync(expander, expandedHeight);
			await WaitForContentVisibilityAsync(expander, isVisible: true);
		});
	}

	[Theory]
	[InlineData(ExpandDirection.Down)]
	[InlineData(ExpandDirection.Up)]
	public async Task MidRunTheContentIsCutAtTheExpandersEdgeAndAtRestNothingIsClipped(ExpandDirection direction)
	{
		// Arrange
		SetupBuilder();
		var headerWithShadow = new Border
		{
			HeightRequest = headerHeight,
			Content = new Label { Text = "Header" },
			Shadow = new Shadow { Brush = Brush.Black, Opacity = 0.5f, Radius = 4, Offset = new Point(0, 2) }
		};
		var rig = CreateRig(CreateExpander(direction, header: headerWithShadow));
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			using var sampler = new FractionSampler<PlatformRects>(expander, () => GetPlatformRects(expander));

			// Act
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

			// Assert
			var midRunSamples = GetMidRunSamples(sampler);
			AotSafeAssert.NotEmpty(midRunSamples);

			var aboveRect = GetPlatformRect(rig.Above);
			var belowRect = GetPlatformRect(rig.Below);

			foreach (var rects in midRunSamples.Select(static sample => sample.Value))
			{
				var description = $"{direction} Expander mid-run: grid {rects.Grid}, clip {rects.GridClip?.ToString() ?? "none"}, header {rects.Header} (visible {rects.VisibleHeader?.ToString() ?? "none"}), content {rects.Content} (visible {rects.VisibleContent?.ToString() ?? "none"})";

				Assert.True(rects.GridClip is Rect clip && IsAbout(clip.Width, rects.Grid.Width) && IsAbout(clip.Height, rects.Grid.Height), $"The grid's platform view is not clipped to its own size. {description}");
				Assert.True(rects.VisibleHeader is Rect visibleHeader && IsAbout(visibleHeader.Height, rects.Header.Height) && IsAbout(visibleHeader.Width, rects.Header.Width), $"The header is cut. {description}");
				Assert.True(rects.Content.Height >= contentHeight - heightTolerance, $"The content was squeezed to {rects.Content.Height} instead of being cut off at the edge. {description}");

				if (direction is ExpandDirection.Down)
				{
					Assert.True(IsAbout(rects.Header.Top, rects.Grid.Top), $"The header is not at the top edge. {description}");
					Assert.True(rects.Content.Bottom > rects.Grid.Bottom + heightTolerance, $"The content does not reach past the grid. {description}");
				}
				else
				{
					Assert.True(IsAbout(rects.Header.Bottom, rects.Grid.Bottom), $"The header is not at the bottom edge. {description}");
					Assert.True(rects.Content.Top < rects.Grid.Top - heightTolerance, $"The content does not reach past the grid. {description}");
				}

				if (rects.VisibleContent is Rect visibleContent)
				{
					Assert.True(visibleContent.Top >= Math.Max(rects.Grid.Top, aboveRect.Bottom) - heightTolerance && visibleContent.Bottom <= Math.Min(rects.Grid.Bottom, belowRect.Top) + heightTolerance,
						$"The content shows outside the Expander. {description}; Above {aboveRect}, Below {belowRect}");
				}
			}

			await AssertionExtensions.AssertEventually(() => GetPlatformClip(GetGrid(expander)) is null, timeout: layoutTimeout, message: "The grid's platform view is still clipped at rest.");
		});
	}

	[Fact]
	public async Task IsExpandedTrueBeforeLoadLoadsExpandedWithoutFrames()
	{
		// Arrange
		SetupBuilder();
		var expander = CreateExpander();

		// Before the setter: a transition started there writes its first fraction inside the setter, and in this test app
		// .NET MAUI finds no animation manager for a view without a handler, so that write can be the only sign of it
		using var sampler = new FractionSampler<double>(expander, static () => 0);

		// Act
		// On the UI thread, as in an app: a transition that a broken setter starts then ends inside the setter and fails the sample count below,
		// instead of ending on the thread pool, where Android rejects its layout request and no later test gets a layout
		await InvokeOnMainThreadAsync(() => { expander.IsExpanded = true; });
		var rig = CreateRig(expander);

		await RunRigAsync(rig, async _ =>
		{
			// Assert
			await WaitForPlatformHeightAsync(expander, expandedHeight);
			await WaitForContentVisibilityAsync(expander, isVisible: true);

			// Act
			await WaitForTickerFramesAsync(GetGrid(expander));

			// Assert
			AotSafeAssert.Equal(0, sampler.Samples.Count);
			Assert.False(IsInTransition(expander), "The Expander loaded in a transition.");
		});
	}

	[Theory]
	[InlineData(double.NaN)]
	[InlineData(double.PositiveInfinity)]
	public async Task NonFiniteEasingNeverWritesANonFiniteFraction(double easingValue)
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander(easing: new Easing(_ => easingValue)));
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			using var sampler = new FractionSampler<double>(expander, static () => 0);

			// Act
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

			// Assert
			Assert.True(sampler.Samples.All(static sample => double.IsFinite(sample.Fraction)), $"The shown fraction was not finite in a frame. Fractions: {string.Join(", ", sampler.Samples.Select(static sample => sample.Fraction))}.");
			await WaitForContentVisibilityAsync(expander, isVisible: true);
		});
	}

	[Fact]
	public async Task ExpanderRemovedFromItsWindowMidExpandIsCollected()
	{
		// Arrange
		SetupBuilder();

		// Act
		var references = await RemoveTheExpanderFromItsWindowMidRunAsync();

		// Assert
		await VisualBehaviorHelpers.WaitForGCAsync(references);
	}

	[Theory]
	[InlineData(ExpandDirection.Down)]
	[InlineData(ExpandDirection.Up)]
	public async Task ExpanderTallerThanItsHeaderAndContentShowsPartOfTheContentMidRun(ExpandDirection direction)
	{
		// Arrange
		SetupBuilder();
		const double expanderHeight = 300;

		// On Windows a Label's TextBlock is only as tall as its text, so a Border marks where the header's row ends
		var expander = CreateExpander(direction, header: new Border { HeightRequest = headerHeight, Content = new Label { Text = "Header" } });
		expander.HeightRequest = expanderHeight;
		var rig = CreateRig(expander);

		await RunRigAsync(rig, async _ =>
		{
			// Arrange
			await WaitForPlatformHeightAsync(GetGrid(expander), expanderHeight);
			var expanderRect = GetPlatformRect(expander);
			using var sampler = new FractionSampler<PlatformRects>(expander, () => GetPlatformRects(expander));

			// Act
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expanderHeight);

			// Assert
			var midRunSamples = GetMidRunSamples(sampler);
			AotSafeAssert.NotEmpty(midRunSamples);

			foreach (var rects in midRunSamples.Select(static sample => sample.Value))
			{
				var description = $"{direction} Expander of {expanderHeight} mid-run: expander {expanderRect}, grid {rects.Grid}, header {rects.Header}";

				Assert.True(rects.Grid.Height > headerHeight + heightTolerance && rects.Grid.Height < expandedHeight - heightTolerance, $"The grid is not between its collapsed and expanded height. {description}");

				if (direction is ExpandDirection.Down)
				{
					Assert.True(IsAbout(rects.Header.Top, expanderRect.Top), $"The header left the top of the Expander. {description}");
				}
				else
				{
					Assert.True(IsAbout(rects.Header.Bottom, rects.Grid.Bottom), $"The header is not at the bottom of the grid. {description}");
				}
			}

			await WaitForPlatformHeightAsync(GetGrid(expander), expanderHeight);
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ContentSwappedAToBToAAfterALayoutShowsA(bool isExpanded)
	{
		// Arrange
		SetupBuilder();
		var contentA = new BoxView { Color = Colors.Red, HeightRequest = contentHeight };
		var contentB = new BoxView { Color = Colors.Blue, HeightRequest = contentHeight };
		var expander = CreateExpander();
		expander.Content = contentA;
		var rig = CreateRig(expander);

		await RunRigAsync(rig, async _ =>
		{
			// Arrange
			if (isExpanded)
			{
				await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);
			}

			// Act & Assert
			Assert.Null(Record.Exception(() => { expander.Content = contentB; }));

			// Assert
			await WaitForContentToBeShownAsync(contentB);

			// Arrange
			await WaitForTickerFramesAsync(GetGrid(expander));

			// Act & Assert
			Assert.Null(Record.Exception(() => { expander.Content = contentA; }));

			// Assert
			await WaitForContentToBeShownAsync(contentA);
		});

		Task WaitForContentToBeShownAsync(IView content) => AssertionExtensions.AssertEventually(
			() => IsDirectPlatformChild(content, GetGrid(rig.Expander)) && IsPlatformViewVisible(content) == isExpanded,
			timeout: layoutTimeout,
			message: $"The content never became a {(isExpanded ? "visible" : "hidden")} child of the grid's platform view.");
	}

	[Fact]
	public async Task HeaderAndContentPlatformViewsAreChildrenOfTheGridsPlatformView()
	{
		// Arrange
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			// Arrange
			AssertHeaderAndContentAreChildrenOfTheGrid(expander, "collapsed");

			// Act
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

			// Assert
			AssertHeaderAndContentAreChildrenOfTheGrid(expander, "expanded");
		});
	}

	[Fact]
	public async Task InACollectionViewTheItemGrowsToTheContentAndShrinksBack()
	{
		// Arrange
		SetupBuilder();
		var expanders = new List<Expander>();
		var collectionView = CreateCollectionView(expanders, rowCount: 3, isRowExpanded: static _ => false, bindIsExpanded: false);

		await HostInAPageAsync(collectionView, async _ =>
		{
			// Arrange
			await AssertionExtensions.AssertEventually(() => FindShownExpander(expanders, 0) is not null && FindShownExpander(expanders, 1) is not null, timeout: layoutTimeout, message: "The CollectionView never showed its first two items.");
			var first = GetShownExpander(expanders, 0);
			var second = GetShownExpander(expanders, 1);

			// Act & Assert
			for (var cycle = 1; cycle <= 2; cycle++)
			{
				using (var growingSampler = new FractionSampler<double>(first, () => GetPlatformRect(second).Top))
				{
					await TapAndWaitForTheEndAsync(first, expectedHeight: expandedHeight);
					AotSafeAssert.NotEmpty(growingSampler.Samples);
					AssertTheTopOnlyMovesOneWay(growingSampler.Samples.Select(static sample => sample.Value), isMovingDown: true, $"expand {cycle}");
				}

				await WaitUntilTheItemsAreStackedAsync(first, second, expandedHeight);

				using (var shrinkingSampler = new FractionSampler<double>(first, () => GetPlatformRect(second).Top))
				{
					await TapAndWaitForTheEndAsync(first, expectedHeight: headerHeight);
					AotSafeAssert.NotEmpty(shrinkingSampler.Samples);
					AssertTheTopOnlyMovesOneWay(shrinkingSampler.Samples.Select(static sample => sample.Value), isMovingDown: false, $"collapse {cycle}");
				}

				await WaitUntilTheItemsAreStackedAsync(first, second, headerHeight);
			}
		});
	}

	static void AssertTheTopOnlyMovesOneWay(IEnumerable<double> tops, bool isMovingDown, string moment)
	{
		var previousTop = isMovingDown ? double.MinValue : double.MaxValue;

		foreach (var top in tops)
		{
			var didTheTopMoveTheOtherWay = isMovingDown ? top < previousTop - heightTolerance : top > previousTop + heightTolerance;
			Assert.False(didTheTopMoveTheOtherWay, $"During the {moment}, the next item's top went from {previousTop} to {top}.");
			previousTop = top;
		}
	}

	static Task WaitUntilTheItemsAreStackedAsync(Expander first, Expander second, double heightOfTheFirst) => AssertionExtensions.AssertEventually(
		() => IsAbout(GetPlatformRect(second).Top - GetPlatformRect(first).Top, heightOfTheFirst),
		timeout: layoutTimeout,
		message: $"The second item never moved to {heightOfTheFirst} below the first. It is {GetPlatformRect(second).Top - GetPlatformRect(first).Top} below.");

	[Fact]
	public async Task ScrolledCollectionViewWithBoundIsExpandedShowsEachItemsStateWithoutFrames()
	{
		// Arrange
		SetupBuilder();
		const int rowCount = 100;
		var expanders = new List<Expander>();
		List<string> fractionWrites = [];
		var collectionView = CreateCollectionView(expanders, rowCount, isRowExpanded: static row => row % 3 is 0, bindIsExpanded: true, fractionWrites);

		await HostInAPageAsync(collectionView, async _ =>
		{
			// Act & Assert
			foreach (var firstVisibleRow in new[] { 0, 50, 0, 75 })
			{
				collectionView.ScrollTo(firstVisibleRow, position: ScrollToPosition.Start, animate: false);

				// Until a scroll's layout settles, UIKit can show the scrolled-to row alone.
				var didTheRowsSettle = await AssertHelpers.Wait(() => FindShownExpander(expanders, firstVisibleRow) is not null && GetShownExpanders(expanders).Count() > 2 && GetShownExpanders(expanders).All(ShowsTheStateOfItsRow), timeout: layoutTimeout);
				Assert.True(didTheRowsSettle, $"After scrolling to row {firstVisibleRow}, the list never showed that row and more than 2 items at the heights of their rows: {DescribeShownExpanders(expanders)}.");
			}

			// Act
			await WaitForTickerFramesAsync(collectionView);

			// Assert
			AotSafeAssert.Equal(0, fractionWrites.Count);
		});
	}

	static bool ShowsTheStateOfItsRow(Expander expander) => expander.BindingContext is ExpanderRow row && IsAbout(GetPlatformRect(expander).Height, row.IsExpanded ? expandedHeight : headerHeight);

	static string DescribeShownExpanders(List<Expander> expanders) => string.Join(", ", GetShownExpanders(expanders).Select(static expander =>
		$"{(expander.BindingContext as ExpanderRow)?.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unbound"}: {FormatNativeValue(GetPlatformRect(expander).Height)}"));

	static CollectionView CreateCollectionView(List<Expander> expanders, int rowCount, Func<int, bool> isRowExpanded, bool bindIsExpanded, List<string>? fractionWrites = null) => new()
	{
		WidthRequest = 300,
		HeightRequest = 500,
		ItemsSource = Enumerable.Range(0, rowCount).Select(number => new ExpanderRow(number, isRowExpanded(number))).ToList(),
		ItemTemplate = new DataTemplate(() =>
		{
			var expander = CreateExpander();

			if (bindIsExpanded)
			{
				expander.SetBinding(Expander.IsExpandedProperty, static (ExpanderRow row) => row.IsExpanded);
			}

			GetGrid(expander).PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == ShownFractionProperty.PropertyName)
				{
					fractionWrites?.Add(e.PropertyName);
				}
			};
			expanders.Add(expander);
			return expander;
		})
	};

	// The template also runs for rows that are only measured, and a recycled item keeps its Expander, so only an Expander that shows on screen with the binding of its row is the one the user sees
	static IEnumerable<Expander> GetShownExpanders(List<Expander> expanders) =>
		expanders.Where(static expander => expander.BindingContext is ExpanderRow && expander.Handler is not null && GetVisibleRect(expander) is not null);

	static Expander? FindShownExpander(List<Expander> expanders, int rowNumber) =>
		GetShownExpanders(expanders).FirstOrDefault(expander => ((ExpanderRow)expander.BindingContext).Number == rowNumber);

	static Expander GetShownExpander(List<Expander> expanders, int rowNumber) =>
		FindShownExpander(expanders, rowNumber) ?? throw new InvalidOperationException($"Row {rowNumber} has no shown Expander.");

	static void AssertHeaderAndContentAreChildrenOfTheGrid(Expander expander, string moment)
	{
		var grid = GetGrid(expander);
		Assert.True(IsDirectPlatformChild((IView)expander.Header, grid), $"The header's platform view is not a child of the grid's platform view when {moment}.");
		Assert.True(IsDirectPlatformChild(expander.Content, grid), $"The content's platform view is not a child of the grid's platform view when {moment}.");
	}

	async Task<WeakReference[]> RemoveTheExpanderFromItsWindowMidRunAsync()
	{
		var expander = CreateExpander();
		var behavior = expander.Behaviors.OfType<ExpanderAnimationBehavior>().Single();
		var rig = CreateRig(expander);
		WeakReference[] references = [];

		await RunRigAsync(rig, async _ =>
		{
			references = [new WeakReference(expander), new WeakReference(behavior), new WeakReference(GetGrid(expander).Handler?.PlatformView)];

			Tap(expander);
			await AssertionExtensions.AssertEventually(() => GetShownFraction(expander) is > lowestMidRunFraction and < highestMidRunFraction, timeout: layoutTimeout, interval: 20, message: "The run never got to its middle.");

			((Grid)rig.Stack.Parent!).Remove(rig.Stack);
			rig.Stack.Handler?.DisconnectHandler();
		});

		return references;
	}

	static BindableProperty ShownFractionProperty => Expander.ExpanderLayout.ShownContentFractionProperty;

	static double GetShownFraction(Expander expander) => expander.ContentGrid.ShownContentFraction;

	static bool IsShownFractionUnset(Expander expander) => !expander.ContentGrid.IsSet(ShownFractionProperty);

	static bool IsInTransition(Expander expander) => expander.ContentGrid.IsInTransition;

	static Grid GetGrid(Expander expander) => (Grid)((ContentView)expander).Content!;

	static ExpanderAnimationBehavior CreateBehavior(Easing? easing = null) => new()
	{
		ExpandingLength = runLength,
		CollapsingLength = runLength,
		ExpandingEasing = easing ?? Easing.Linear,
		CollapsingEasing = easing ?? Easing.Linear
	};

	static Expander CreateExpander(ExpandDirection direction = ExpandDirection.Down, bool withBehavior = true, Easing? easing = null, View? header = null)
	{
		var expander = new Expander
		{
			Direction = direction,
			Header = header ?? new Label { Text = "Header", HeightRequest = headerHeight },
			Content = new BoxView { Color = Colors.Red, HeightRequest = contentHeight }
		};

		if (withBehavior)
		{
			expander.Behaviors.Add(CreateBehavior(easing));
		}

		return expander;
	}

	static ExpanderRig CreateRig(Expander expander)
	{
		var above = new Label { Text = "Above" };
		var below = new Label { Text = "Below" };
		return new ExpanderRig(new VerticalStackLayout { Children = { above, expander, below } }, above, expander, below);
	}

	Task RunRigAsync(ExpanderRig rig, Func<IPlatformViewHandler, Task> runTest) =>
		RunLoadedAsync(rig.Stack, async (handler, _) =>
		{
			await AssertionExtensions.AssertEventually(() => GetGrid(rig.Expander).Width > 0 && GetPlatformRect(GetGrid(rig.Expander)).Height > 0, timeout: layoutTimeout, message: "The Expander was never laid out.");
			await runTest(handler);
		});

	Task HostInAPageAsync(View content, Func<IPlatformViewHandler, Task> runTest) =>
		AttachAndRun(new ContentPage { Content = content }, async handler =>
		{
			await content.OnLoadedAsync();
			await EnableAnimationsAsync(handler);
			await runTest(handler);
		});

	static void Tap(Expander expander) => expander.HandleHeaderTap(new TappedEventArgs(null));

	static Task WaitForTheTransitionEndAsync(Expander expander) =>
		AssertionExtensions.AssertEventually(() => !IsInTransition(expander), timeout: transitionEndTimeout, interval: 20, message: "The transition never ended.");

	static Task WaitForPlatformHeightAsync(IView view, double expectedHeight) => AssertionExtensions.AssertEventually(
		() => IsAbout(GetPlatformRect(view).Height, expectedHeight),
		timeout: layoutTimeout,
		message: $"The platform view never reached a height of {expectedHeight}; it is {GetPlatformRect(view).Height} high.");

	static Task WaitForContentVisibilityAsync(Expander expander, bool isVisible) => AssertionExtensions.AssertEventually(
		() => IsPlatformViewVisible(expander.Content) == isVisible,
		timeout: layoutTimeout,
		message: $"The content's platform view never became {(isVisible ? "visible" : "hidden")}.");

	static async Task TapAndWaitForTheEndAsync(Expander expander, double expectedHeight)
	{
		Tap(expander);
		await WaitForTheTransitionEndAsync(expander);
		await WaitForPlatformHeightAsync(expander, expectedHeight);
	}

	// Without a controller the Expander shows each state inside the setter: no frame has to come first
	static async Task ToggleInTheSetterAsync(Expander expander, double expectedHeight)
	{
		Tap(expander);

		Assert.False(IsInTransition(expander), "A transition started without a controller.");
		Assert.True(IsShownFractionUnset(expander), "A fraction was set without a controller.");
		await WaitForPlatformHeightAsync(expander, expectedHeight);
	}

	// A run that a repeated attempt missed leaves the Expander in the opposite state, so the repeat first taps it back
	static Task<Task> StartTransitionAndActMidRunAsync(Expander expander, Action actMidRun) =>
		StartAndActMidRunAsync(GetGrid(expander), ShownFractionProperty,
			values => values[^1] is > lowestMidRunFraction and < highestMidRunFraction,
			() =>
			{
				Tap(expander);
				return WaitForTheTransitionEndAsync(expander);
			},
			actMidRun,
			async missedRunTask =>
			{
				await missedRunTask;
				Tap(expander);
				await WaitForTheTransitionEndAsync(expander);
			});

	static PlatformRects GetPlatformRects(Expander expander)
	{
		var grid = GetGrid(expander);
		var header = (IView)expander.Header;
		return new PlatformRects(GetPlatformRect(grid), GetPlatformClip(grid), GetPlatformRect(header), GetVisibleRect(header), GetPlatformRect(expander.Content), GetVisibleRect(expander.Content));
	}

	// The platform views show the latest layout, and every platform lays out a fraction only after it is written
	static List<Sample<T>> GetMidRunSamples<T>(FractionSampler<T> sampler) =>
		[.. sampler.Samples.Where(static sample => sample.IsInTransition && sample.LaidOutFraction is > lowestMidRunFraction and < highestMidRunFraction)];

	static bool IsAbout(double actual, double expected) => Math.Abs(actual - expected) <= heightTolerance;

	readonly record struct Sample<T>(double Fraction, bool IsInTransition, double LaidOutFraction, T Value);

	sealed class RecordingController : IExpansionController
	{
		public CancellationToken? ExpandToken { get; private set; }

		public Task ExpandContentAsync(Expander expander, CancellationToken token = default)
		{
			ExpandToken = token;
			return Task.CompletedTask;
		}

		public Task CollapseContentAsync(Expander expander, CancellationToken token = default) => Task.CompletedTask;
	}

	sealed class ThrowingController : IExpansionController
	{
		public const string FaultMessage = "The controller of ControllerThatThrowsStillExpandsAndTracesTheFault failed";

		public Task ExpandContentAsync(Expander expander, CancellationToken token = default) => Task.FromException(new InvalidOperationException(FaultMessage));

		public Task CollapseContentAsync(Expander expander, CancellationToken token = default) => Task.CompletedTask;
	}

	sealed class PendingController : IExpansionController
	{
		readonly TaskCompletionSource endSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public void End() => endSource.TrySetResult();

		public Task ExpandContentAsync(Expander expander, CancellationToken token = default) => endSource.Task;

		public Task CollapseContentAsync(Expander expander, CancellationToken token = default) => endSource.Task;
	}

	sealed record PlatformRects(Rect Grid, Rect? GridClip, Rect Header, Rect? VisibleHeader, Rect Content, Rect? VisibleContent);

	sealed record ExpanderRig(VerticalStackLayout Stack, Label Above, Expander Expander, Label Below);

	internal sealed class ExpanderRow(int number, bool isExpanded)
	{
		public int Number { get; } = number;

		public bool IsExpanded { get; } = isExpanded;
	}

	// Sampled at each write, which is when the platform views still show the previous frame's layout
	sealed class FractionSampler<T> : IDisposable
	{
		readonly Expander expander;
		readonly Func<T> readValue;
		readonly Grid grid;
		bool hasWrittenAFraction;
		double laidOutFraction = double.NaN;

		public FractionSampler(Expander expander, Func<T> readValue)
		{
			this.expander = expander;
			this.readValue = readValue;
			grid = GetGrid(expander);
			grid.PropertyChanged += OnGridPropertyChanged;
			grid.SizeChanged += OnGridSizeChanged;
		}

		public List<Sample<T>> Samples { get; } = [];

		public void Dispose()
		{
			grid.PropertyChanged -= OnGridPropertyChanged;
			grid.SizeChanged -= OnGridSizeChanged;
		}

		void OnGridSizeChanged(object? sender, EventArgs e)
		{
			if (hasWrittenAFraction)
			{
				laidOutFraction = GetShownFraction(expander);
			}
		}

		void OnGridPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == ShownFractionProperty.PropertyName)
			{
				Samples.Add(new Sample<T>(GetShownFraction(expander), IsInTransition(expander), laidOutFraction, readValue()));
				hasWrittenAFraction = true;
			}
		}
	}
}