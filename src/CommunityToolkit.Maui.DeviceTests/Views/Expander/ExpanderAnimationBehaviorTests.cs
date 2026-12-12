using System.ComponentModel;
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
	const double firstMidRunFraction = 0.1;
	const double lastMidRunFraction = 0.9;

	const int layoutTimeout = 10_000;
	const int transitionEndTimeout = 15_000;

	[Fact]
	public async Task BehaviorLifecycleIsInstantBeforeAttachAnimatedWhileAttachedAndInstantAfterDetach()
	{
		SetupBuilder();
		var rig = CreateRig(CreateExpander(withBehavior: false));
		var expander = rig.Expander;
		var behavior = CreateBehavior();

		await RunRigAsync(rig, async _ =>
		{
			await ToggleInTheSetterAsync(expander, expectedHeight: expandedHeight);
			await ToggleInTheSetterAsync(expander, expectedHeight: headerHeight);

			expander.Behaviors.Add(behavior);

			using (var sampler = new FractionSampler<double>(expander, () => GetPlatformRect(expander).Height))
			{
				await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

				Assert.True(sampler.Samples.Any(sample => sample.IsInTransition && sample.Measure > headerHeight + heightTolerance && sample.Measure < expandedHeight - heightTolerance),
					$"While the behavior was attached, the Expander never had a height between its collapsed and expanded height. Its heights: {string.Join(", ", sampler.Samples.Select(sample => FormatNativeValue(sample.Measure)))}.");
			}

			await TapAndWaitForTheEndAsync(expander, expectedHeight: headerHeight);

			behavior.ExpandingLength = 300;
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);
			await WaitForContentVisibilityAsync(expander, isVisible: true);

			expander.Behaviors.Remove(behavior);

			Assert.Null(expander.ExpansionController);
			await ToggleInTheSetterAsync(expander, expectedHeight: headerHeight);
		});
	}

	[Fact]
	public async Task TwoBehaviorsClearedLeaveChangesInstant()
	{
		SetupBuilder();
		var rig = CreateRig(CreateExpander(withBehavior: false));
		var expander = rig.Expander;
		expander.Behaviors.Add(CreateBehavior());
		expander.Behaviors.Add(CreateBehavior());

		await RunRigAsync(rig, async _ =>
		{
			expander.Behaviors.Clear();

			Assert.Null(expander.ExpansionController);
			await ToggleInTheSetterAsync(expander, expectedHeight: expandedHeight);
		});
	}

	[Fact]
	public async Task TapDuringTheExpandCollapsesFromTheReachedHeight()
	{
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			using var sampler = new FractionSampler<double>(expander, () => GetPlatformRect(expander).Height);
			var fractionAtTheTap = 0.0;
			var samplesBeforeTheTap = 0;

			var runTask = await StartTransitionAndActMidRunAsync(expander, () =>
			{
				fractionAtTheTap = GetShownFraction(expander);
				samplesBeforeTheTap = sampler.Samples.Count;
				Tap(expander);
			});
			await runTask.WaitAsync(waitTimeout);

			var samplesAfterTheTap = sampler.Samples.Skip(samplesBeforeTheTap).Where(static sample => sample.IsInTransition).ToList();
			AotSafeAssert.NotEmpty(samplesAfterTheTap);

			var previousFraction = fractionAtTheTap;
			var previousHeight = double.MaxValue;
			var highestHeightAllowed = headerHeight + (contentHeight * fractionAtTheTap) + heightTolerance;

			foreach (var sample in samplesAfterTheTap)
			{
				Assert.True(sample.Fraction <= previousFraction + 0.001, $"The collapse started over after the tap: the shown fraction went from {previousFraction} to {sample.Fraction} (it was {fractionAtTheTap} at the tap).");
				Assert.True(sample.Measure <= highestHeightAllowed, $"The Expander was {sample.Measure} high after the tap, higher than the {highestHeightAllowed} it had reached.");
				Assert.True(sample.Measure <= previousHeight + heightTolerance, $"The Expander grew from {previousHeight} to {sample.Measure} while it collapsed.");
				previousFraction = sample.Fraction;
				previousHeight = sample.Measure;
			}

			AotSafeAssert.Equal(false, expander.IsExpanded);
			await WaitForPlatformHeightAsync(expander, headerHeight);
			await WaitForContentVisibilityAsync(expander, isVisible: false);
		});
	}

	[Fact]
	public async Task TapDuringTheCollapseEndsExpandedWithTheContentShown()
	{
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);
			using var sampler = new FractionSampler<double>(expander, () => GetPlatformRect(expander).Height);
			var fractionAtTheTap = 0.0;
			var samplesBeforeTheTap = 0;

			var runTask = await StartTransitionAndActMidRunAsync(expander, () =>
			{
				fractionAtTheTap = GetShownFraction(expander);
				samplesBeforeTheTap = sampler.Samples.Count;
				Tap(expander);
			});
			await runTask.WaitAsync(waitTimeout);

			var previousFraction = fractionAtTheTap;

			foreach (var sample in sampler.Samples.Skip(samplesBeforeTheTap).Where(static sample => sample.IsInTransition))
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
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;
		var controller = new PendingController();

		await RunRigAsync(rig, async _ =>
		{
			var runTask = await StartTransitionAndActMidRunAsync(expander, () =>
			{
				expander.ExpansionController = controller;
				Tap(expander);
			});

			await WaitForPlatformHeightAsync(expander, expandedHeight);
			Assert.True(IsShownFractionUnset(expander), "The fraction that the replaced controller reached was still set.");

			controller.End();
			await runTask.WaitAsync(waitTimeout);

			AotSafeAssert.Equal(false, expander.IsExpanded);
			await WaitForPlatformHeightAsync(expander, headerHeight);
		});
	}

	[Fact]
	public async Task TokenOfAFinishedExpandStaysUncancelledWhenTheNextChangeStarts()
	{
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;
		var controller = new RecordingController();
		expander.ExpansionController = controller;

		await RunRigAsync(rig, async _ =>
		{
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);
			AotSafeAssert.Equal(true, controller.ExpandToken.HasValue);

			Tap(expander);
			await WaitForPlatformHeightAsync(expander, headerHeight);

			AotSafeAssert.Equal(false, controller.ExpandToken?.IsCancellationRequested);
		});
	}

	[Fact]
	public async Task ContentTheAppHidesStaysHiddenThroughAnAnimatedCollapse()
	{
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);
			((View)expander.Content).IsVisible = false;
			await WaitForContentVisibilityAsync(expander, isVisible: false);

			using var sampler = new FractionSampler<bool>(expander, () => IsPlatformViewVisible(expander.Content));

			await TapAndWaitForTheEndAsync(expander, expectedHeight: headerHeight);
			await TapAndWaitForTheEndAsync(expander, expectedHeight: headerHeight);

			Assert.True(sampler.Samples.Count > 0, "No transition wrote a fraction.");
			Assert.True(sampler.Samples.All(static sample => !sample.Measure), "The content showed during an animated change that the app had hidden it for.");
			await WaitForContentVisibilityAsync(expander, isVisible: false);
		});
	}

	[Fact]
	public async Task InstantTapDuringAnAnimatedTapResizesOnce()
	{
		SetupBuilder();
		var expander = CreateExpander();
		expander.Behaviors.OfType<ExpanderAnimationBehavior>().Single().CollapsingLength = 0;
		var rig = CreateRig(expander);

		await RunRigAsync(rig, async _ =>
		{
			var resizeCountAtTheTap = 0;

			var runTask = await StartTransitionAndActMidRunAsync(expander, () =>
			{
				resizeCountAtTheTap = expander.ItemsViewResizeCount;
				Tap(expander);
			});
			await runTask.WaitAsync(waitTimeout);
			await WaitForTickerFramesAsync(GetGrid(expander));

			AotSafeAssert.Equal(false, expander.IsExpanded);
			AotSafeAssert.Equal(resizeCountAtTheTap + 1, expander.ItemsViewResizeCount);
		});
	}

	[Fact]
	public async Task WithSystemAnimationsOffEachTapEndsInTheSetter()
	{
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;
		List<bool> expandedChanges = [];
		expander.ExpandedChanged += (_, e) => expandedChanges.Add(e.IsExpanded);

		await RunRigAsync(rig, async handler =>
		{
			await DisableSystemAnimationsAsync(handler);
			using var sampler = new FractionSampler<double>(expander, static () => 0);

			Tap(expander);

			AssertTheStateIsFinalInTheSetter(expander, expectedChangeCount: 1, isExpanded: true);

			Tap(expander);

			AssertTheStateIsFinalInTheSetter(expander, expectedChangeCount: 2, isExpanded: false);
			var fractionWritesInTheSetters = sampler.Samples.Count;

			await WaitForTickerFramesAsync(GetGrid(expander));
			AotSafeAssert.Equal(fractionWritesInTheSetters, sampler.Samples.Count);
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
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async handler =>
		{
			var runTask = await StartTransitionAndActMidRunAsync(expander, () => DisableSystemAnimations(handler));
			await runTask.WaitAsync(waitTimeout);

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
			using var sampler = new FractionSampler<BoxSample>(expander, () => TakeBoxSample(expander));

			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

			var midRunSamples = GetMidRunSamples(sampler);
			AotSafeAssert.NotEmpty(midRunSamples);
			var aboveRect = GetPlatformRect(rig.Above);
			var belowRect = GetPlatformRect(rig.Below);

			foreach (var sample in midRunSamples.Select(static sample => sample.Measure))
			{
				var description = $"{direction} Expander mid-run: grid {sample.Grid}, clip {sample.GridClip?.ToString() ?? "none"}, header {sample.Header} (visible {sample.VisibleHeader?.ToString() ?? "none"}), content {sample.Content} (visible {sample.VisibleContent?.ToString() ?? "none"})";

				Assert.True(sample.GridClip is Rect clip && IsAbout(clip.Width, sample.Grid.Width) && IsAbout(clip.Height, sample.Grid.Height), $"The grid's platform view is not clipped to its own size. {description}");
				Assert.True(sample.VisibleHeader is Rect visibleHeader && IsAbout(visibleHeader.Height, sample.Header.Height) && IsAbout(visibleHeader.Width, sample.Header.Width), $"The header is cut. {description}");
				Assert.True(sample.Content.Height >= contentHeight - heightTolerance, $"The content was squeezed to {sample.Content.Height} instead of being cut off at the edge. {description}");

				if (direction is ExpandDirection.Down)
				{
					Assert.True(IsAbout(sample.Header.Top, sample.Grid.Top), $"The header is not at the top edge. {description}");
					Assert.True(sample.Content.Bottom > sample.Grid.Bottom + heightTolerance, $"The content does not reach past the grid. {description}");
				}
				else
				{
					Assert.True(IsAbout(sample.Header.Bottom, sample.Grid.Bottom), $"The header is not at the bottom edge. {description}");
					Assert.True(sample.Content.Top < sample.Grid.Top - heightTolerance, $"The content does not reach past the grid. {description}");
				}

				if (sample.VisibleContent is Rect visibleContent)
				{
					Assert.True(visibleContent.Top >= Math.Max(sample.Grid.Top, aboveRect.Bottom) - heightTolerance && visibleContent.Bottom <= Math.Min(sample.Grid.Bottom, belowRect.Top) + heightTolerance,
						$"The content shows outside the Expander. {description}; Above {aboveRect}, Below {belowRect}");
				}
			}

			await AssertionExtensions.AssertEventually(() => GetPlatformClip(GetGrid(expander)) is null, timeout: layoutTimeout, message: "The grid's platform view is still clipped at rest.");
		});
	}

	[Fact]
	public async Task IsExpandedTrueBeforeLoadLoadsExpandedWithoutFrames()
	{
		SetupBuilder();
		var expander = CreateExpander();

		// Before the setter: a transition started there writes its first fraction inside the setter, and in this test app
		// .NET MAUI finds no animation manager for a view without a handler, so that write can be the only sign of it
		using var sampler = new FractionSampler<double>(expander, static () => 0);
		// On the UI thread, as in an app: a transition that a broken setter starts then ends inside the setter and fails the sample count below,
		// instead of ending on the thread pool, where Android rejects its layout request and no later test gets a layout
		await InvokeOnMainThreadAsync(() => { expander.IsExpanded = true; });
		var rig = CreateRig(expander);

		await RunRigAsync(rig, async _ =>
		{
			await WaitForPlatformHeightAsync(expander, expandedHeight);
			await WaitForContentVisibilityAsync(expander, isVisible: true);
			await WaitForTickerFramesAsync(GetGrid(expander));

			AotSafeAssert.Equal(0, sampler.Samples.Count);
			Assert.False(IsInTransition(expander), "The Expander loaded in a transition.");
		});
	}

	[Theory]
	[InlineData(double.NaN)]
	[InlineData(double.PositiveInfinity)]
	public async Task NonFiniteEasingNeverWritesANonFiniteFraction(double easingValue)
	{
		SetupBuilder();
		var rig = CreateRig(CreateExpander(easing: new Easing(_ => easingValue)));
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			using var sampler = new FractionSampler<double>(expander, static () => 0);

			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

			Assert.True(sampler.Samples.All(static sample => double.IsFinite(sample.Fraction)), $"The shown fraction was not finite in a frame. Fractions: {string.Join(", ", sampler.Samples.Select(static sample => sample.Fraction))}.");
			await WaitForContentVisibilityAsync(expander, isVisible: true);
		});
	}

	[Fact]
	public async Task ExpanderRemovedFromItsWindowMidExpandIsCollected()
	{
		SetupBuilder();

		var references = await RemoveTheExpanderFromItsWindowMidRunAsync();

		await VisualBehaviorHelpers.WaitForGCAsync(references);
	}

	[Theory]
	[InlineData(ExpandDirection.Down)]
	[InlineData(ExpandDirection.Up)]
	public async Task ExpanderTallerThanItsRowsRevealsInsideTheBox(ExpandDirection direction)
	{
		SetupBuilder();
		const double expanderHeight = 300;

		// On Windows a Label's TextBlock is only as tall as its text, so a Border marks where the header's row ends
		var expander = CreateExpander(direction, header: new Border { HeightRequest = headerHeight, Content = new Label { Text = "Header" } });
		expander.HeightRequest = expanderHeight;
		var rig = CreateRig(expander);

		await RunRigAsync(rig, async _ =>
		{
			await WaitForPlatformHeightAsync(GetGrid(expander), expanderHeight);
			var expanderRect = GetPlatformRect(expander);
			using var sampler = new FractionSampler<BoxSample>(expander, () => TakeBoxSample(expander));

			await TapAndWaitForTheEndAsync(expander, expectedHeight: expanderHeight);

			var midRunSamples = GetMidRunSamples(sampler);
			AotSafeAssert.NotEmpty(midRunSamples);

			foreach (var sample in midRunSamples.Select(static sample => sample.Measure))
			{
				var description = $"{direction} Expander of {expanderHeight} mid-run: expander {expanderRect}, grid {sample.Grid}, header {sample.Header}";

				Assert.True(sample.Grid.Height > headerHeight + heightTolerance && sample.Grid.Height < expandedHeight - heightTolerance, $"The grid is not between its collapsed and expanded height. {description}");

				if (direction is ExpandDirection.Down)
				{
					Assert.True(IsAbout(sample.Header.Top, expanderRect.Top), $"The header left the top of the Expander. {description}");
				}
				else
				{
					Assert.True(IsAbout(sample.Header.Bottom, sample.Grid.Bottom), $"The header is not at the bottom of the grid. {description}");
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
		SetupBuilder();
		var contentA = new BoxView { Color = Colors.Red, HeightRequest = contentHeight };
		var contentB = new BoxView { Color = Colors.Blue, HeightRequest = contentHeight };
		var expander = CreateExpander();
		expander.Content = contentA;
		var rig = CreateRig(expander);

		await RunRigAsync(rig, async _ =>
		{
			if (isExpanded)
			{
				await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);
			}

			Assert.Null(Record.Exception(() => { expander.Content = contentB; }));
			await WaitForContentToBeShownAsync(contentB);

			await WaitForTickerFramesAsync(GetGrid(expander));

			Assert.Null(Record.Exception(() => { expander.Content = contentA; }));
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
		SetupBuilder();
		var rig = CreateRig(CreateExpander());
		var expander = rig.Expander;

		await RunRigAsync(rig, async _ =>
		{
			AssertHeaderAndContentAreChildrenOfTheGrid(expander, "collapsed");

			await TapAndWaitForTheEndAsync(expander, expectedHeight: expandedHeight);

			AssertHeaderAndContentAreChildrenOfTheGrid(expander, "expanded");
		});
	}

	[Fact]
	public async Task InACollectionViewTheItemGrowsToTheContentAndShrinksBack()
	{
		SetupBuilder();
		var expanders = new List<Expander>();
		var collectionView = CreateCollectionView(expanders, rowCount: 3, rowsAreOpen: static _ => false, bindIsExpanded: false);

		await HostInAPageAsync(collectionView, async _ =>
		{
			await AssertionExtensions.AssertEventually(() => FindShownExpander(expanders, 1) is not null, timeout: layoutTimeout, message: "The CollectionView never showed its first two items.");
			var first = GetShownExpander(expanders, 0);
			var second = GetShownExpander(expanders, 1);

			for (var cycle = 1; cycle <= 2; cycle++)
			{
				using (var growingSampler = new FractionSampler<double>(first, () => GetPlatformRect(second).Top))
				{
					await TapAndWaitForTheEndAsync(first, expectedHeight: expandedHeight);
					AotSafeAssert.NotEmpty(growingSampler.Samples);
					AssertTheTopOnlyMovesOneWay(growingSampler.Samples.Select(static sample => sample.Measure), isMovingDown: true, $"expand {cycle}");
				}

				await WaitUntilTheItemsAreStackedAsync(first, second, expandedHeight);

				using (var shrinkingSampler = new FractionSampler<double>(first, () => GetPlatformRect(second).Top))
				{
					await TapAndWaitForTheEndAsync(first, expectedHeight: headerHeight);
					AotSafeAssert.NotEmpty(shrinkingSampler.Samples);
					AssertTheTopOnlyMovesOneWay(shrinkingSampler.Samples.Select(static sample => sample.Measure), isMovingDown: false, $"collapse {cycle}");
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
			var wentTheOtherWay = isMovingDown ? top < previousTop - heightTolerance : top > previousTop + heightTolerance;
			Assert.False(wentTheOtherWay, $"During the {moment}, the next item's top went from {previousTop} to {top}.");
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
		SetupBuilder();
		const int rowCount = 100;
		var expanders = new List<Expander>();
		List<string> fractionWrites = [];
		var collectionView = CreateCollectionView(expanders, rowCount, rowsAreOpen: static row => row % 3 is 0, bindIsExpanded: true, fractionWrites);

		await HostInAPageAsync(collectionView, async _ =>
		{
			foreach (var firstVisibleRow in new[] { 0, 50, 0, 75 })
			{
				collectionView.ScrollTo(firstVisibleRow, position: ScrollToPosition.Start, animate: false);

				await AssertionExtensions.AssertEventually(() => FindShownExpander(expanders, firstVisibleRow) is not null && GetShownExpanders(expanders).All(ShowsTheStateOfItsRow), timeout: layoutTimeout,
					message: $"After scrolling to row {firstVisibleRow}, the shown items did not have the heights of their rows: {DescribeShownExpanders(expanders)}.");
				Assert.True(GetShownExpanders(expanders).Count() > 2, $"Only {GetShownExpanders(expanders).Count()} items are shown.");
			}

			await WaitForTickerFramesAsync(collectionView);
			AotSafeAssert.Equal(0, fractionWrites.Count);
		});
	}

	static bool ShowsTheStateOfItsRow(Expander expander) => expander.BindingContext is ExpanderRow row && IsAbout(GetPlatformRect(expander).Height, row.IsOpen ? expandedHeight : headerHeight);

	static string DescribeShownExpanders(List<Expander> expanders) => string.Join(", ", GetShownExpanders(expanders).Select(static expander =>
		$"{(expander.BindingContext as ExpanderRow)?.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unbound"}: {FormatNativeValue(GetPlatformRect(expander).Height)}"));

	static CollectionView CreateCollectionView(List<Expander> expanders, int rowCount, Func<int, bool> rowsAreOpen, bool bindIsExpanded, List<string>? fractionWrites = null) => new()
	{
		WidthRequest = 300,
		HeightRequest = 500,
		ItemsSource = Enumerable.Range(0, rowCount).Select(number => new ExpanderRow(number, rowsAreOpen(number))).ToList(),
		ItemTemplate = new DataTemplate(() =>
		{
			var expander = CreateExpander();

			if (bindIsExpanded)
			{
				expander.SetBinding(Expander.IsExpandedProperty, static (ExpanderRow row) => row.IsOpen);
			}

			GetAnimatedView(expander).PropertyChanged += (_, e) =>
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
			await AssertionExtensions.AssertEventually(() => GetShownFraction(expander) is > firstMidRunFraction and < lastMidRunFraction, timeout: layoutTimeout, interval: 20, message: "The run never got to its middle.");

			((Grid)rig.Stack.Parent!).Remove(rig.Stack);
			rig.Stack.Handler?.DisconnectHandler();
		});

		return references;
	}

	static VisualElement GetAnimatedView(Expander expander) => expander.ContentGrid;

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

	Task RunRigAsync(ExpanderRig rig, Func<IPlatformViewHandler, Task> test) =>
		RunLoadedAsync(rig.Stack, async (handler, _) =>
		{
			await AssertionExtensions.AssertEventually(() => GetGrid(rig.Expander).Width > 0 && GetPlatformRect(GetGrid(rig.Expander)).Height > 0, timeout: layoutTimeout, message: "The Expander was never laid out.");
			await test(handler);
		});

	Task HostInAPageAsync(View content, Func<IPlatformViewHandler, Task> test) =>
		AttachAndRun(new ContentPage { Content = content }, async handler =>
		{
			await content.OnLoadedAsync();
			await EnableAnimationsAsync(handler);
			await test(handler);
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
		StartAndActMidRunAsync(GetAnimatedView(expander), ShownFractionProperty,
			values => values[^1] is > firstMidRunFraction and < lastMidRunFraction,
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

	static BoxSample TakeBoxSample(Expander expander)
	{
		var grid = GetGrid(expander);
		var header = (IView)expander.Header;
		return new BoxSample(GetPlatformRect(grid), GetPlatformClip(grid), GetPlatformRect(header), GetVisibleRect(header), GetPlatformRect(expander.Content), GetVisibleRect(expander.Content));
	}

	// The platform views show the latest layout, and every platform lays out a fraction only after it is written
	static List<Sample<T>> GetMidRunSamples<T>(FractionSampler<T> sampler) =>
		[.. sampler.Samples.Where(static sample => sample.IsInTransition && sample.LaidOutFraction is > firstMidRunFraction and < lastMidRunFraction)];

	static bool IsAbout(double actual, double expected) => Math.Abs(actual - expected) <= heightTolerance;

	readonly record struct Sample<T>(double Fraction, bool IsInTransition, double LaidOutFraction, T Measure);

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

	sealed class PendingController : IExpansionController
	{
		readonly TaskCompletionSource endSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public void End() => endSource.TrySetResult();

		public Task ExpandContentAsync(Expander expander, CancellationToken token = default) => endSource.Task;

		public Task CollapseContentAsync(Expander expander, CancellationToken token = default) => endSource.Task;
	}

	sealed record BoxSample(Rect Grid, Rect? GridClip, Rect Header, Rect? VisibleHeader, Rect Content, Rect? VisibleContent);

	sealed record ExpanderRig(VerticalStackLayout Stack, Label Above, Expander Expander, Label Below);

	internal sealed class ExpanderRow(int number, bool isOpen)
	{
		public int Number { get; } = number;

		public bool IsOpen { get; } = isOpen;
	}

	// Sampled at each write, which is when the platform views still show the previous frame's layout
	sealed class FractionSampler<T> : IDisposable
	{
		readonly Expander expander;
		readonly VisualElement animatedView;
		readonly Func<T> measure;
		readonly Grid grid;
		bool hasWrittenAFraction;
		double laidOutFraction = double.NaN;

		public FractionSampler(Expander expander, Func<T> measure)
		{
			this.expander = expander;
			this.measure = measure;
			animatedView = GetAnimatedView(expander);
			grid = GetGrid(expander);
			animatedView.PropertyChanged += OnPropertyChanged;
			grid.SizeChanged += OnGridSizeChanged;
		}

		public List<Sample<T>> Samples { get; } = [];

		public void Dispose()
		{
			animatedView.PropertyChanged -= OnPropertyChanged;
			grid.SizeChanged -= OnGridSizeChanged;
		}

		void OnGridSizeChanged(object? sender, EventArgs e)
		{
			if (hasWrittenAFraction)
			{
				laidOutFraction = GetShownFraction(expander);
			}
		}

		void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == ShownFractionProperty.PropertyName)
			{
				Samples.Add(new Sample<T>(GetShownFraction(expander), IsInTransition(expander), laidOutFraction, measure()));
				hasWrittenAFraction = true;
			}
		}
	}
}