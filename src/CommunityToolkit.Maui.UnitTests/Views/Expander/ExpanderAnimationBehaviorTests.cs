using CommunityToolkit.Maui.UnitTests.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class ExpanderAnimationBehaviorTests : BaseViewTest
{
	const double headerHeight = ExpanderFrameRig.HeaderHeight;
	const double expandedHeight = ExpanderFrameRig.HeaderHeight + ExpanderFrameRig.ContentHeight;

	public static TheoryData<string> TickerTimings { get; } = BuildTickerTimings();

	public static TheoryData<string, int> TickerTimingsAndFramesBeforeTheSecondChange { get; } = BuildTickerTimingsAndFramesBeforeTheSecondChange();

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void TapWithTheBehavior_ShowsMoreOfTheContentEachFrame(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		// Act
		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		var fractions = rig.Frames.Select(static frame => frame.Fraction).ToList();

		// Assert
		Assert.Equal(0, fractions[0]);
		Assert.Equal(1, fractions[^1]);
		Assert.Contains(fractions, static fraction => fraction is > 0 and < 1);
		Assert.Equal(fractions.OrderBy(static fraction => fraction), fractions);
		Assert.Equal(fractions.Distinct().Count(), fractions.Count);
		Assert.All(rig.Frames.Where(static frame => frame.Fraction is > 0 and < 1), frame => Assert.InRange(frame.Height, headerHeight + 0.001, expandedHeight - 0.001));
		Assert.All(rig.Frames, static frame =>
		{
			Assert.True(frame.IsContentVisible);
			Assert.True(frame.IsClipped);
			Assert.Equal(LayoutOptions.Start, frame.VerticalOptions);
		});
		AssertTheGridIsAtRest(rig, expandedHeight);
		Assert.True(rig.Content.IsVisible);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void CollapseFromRest_ShowsLessOfTheContentEachFrameThenHidesIt(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), isExpanded: true);

		// Act
		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Writing the start value 1 raises no change, because 1 is the default of the fraction
		var fractions = rig.Frames.Select(static frame => frame.Fraction).ToList();

		// Assert
		Assert.Equal(0, fractions[^1]);
		Assert.Contains(fractions, static fraction => fraction is > 0 and < 1);
		Assert.Equal(fractions.OrderByDescending(static fraction => fraction), fractions);
		Assert.All(rig.Frames.Where(static frame => frame.Fraction is > 0 and < 1), frame => Assert.InRange(frame.Height, headerHeight + 0.001, expandedHeight - 0.001));
		Assert.All(rig.Frames, static frame => Assert.True(frame.IsContentVisible));
		Assert.False(rig.Expander.IsExpanded);
		Assert.False(rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, headerHeight);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[InlineData("NaN")]
	[InlineData("PositiveInfinity")]
	public void NonFiniteEasing_NeverWritesANonFiniteFraction(string nonFiniteValueName)
	{
		// Arrange
		var nonFiniteValue = Enum.Parse<NonFiniteValue>(nonFiniteValueName) is NonFiniteValue.NaN ? double.NaN : double.PositiveInfinity;
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart);
		rig.Behavior!.ExpandingEasing = new Easing(_ => nonFiniteValue);

		// Act
		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.NotEmpty(rig.Frames);
		Assert.All(rig.Frames, static frame => Assert.True(double.IsFinite(frame.Fraction)));
		Assert.True(rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, expandedHeight);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void LengthZero_TogglesWithoutAFrame(bool isExpandedAtStart)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpandedAtStart);
		rig.Behavior!.ExpandingLength = 0;
		rig.Behavior.CollapsingLength = 0;

		// Act
		rig.Tap();
		rig.PumpQuietFrames();

		// Assert
		Assert.Empty(rig.Frames);
		Assert.Equal(0, rig.Ticker.FireCount);
		Assert.Equal(!isExpandedAtStart, rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, isExpandedAtStart ? headerHeight : expandedHeight);
	}

	[Theory]
	[MemberData(nameof(TickerTimingsAndFramesBeforeTheSecondChange))]
	public void CollapseDuringTheExpand_GoesOnFromTheReachedFraction(string tickerTimingName, int framesBeforeTheCollapse)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		// Act
		rig.Tap();
		rig.PumpFrames(framesBeforeTheCollapse);
		var reachedFraction = rig.Frames[^1].Fraction;
		var frameCountBeforeTheCollapse = rig.Frames.Count;

		// Assert
		Assert.InRange(reachedFraction, double.Epsilon, 1 - double.Epsilon);

		// Act
		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		var collapseFractions = rig.Frames.Skip(frameCountBeforeTheCollapse).Select(static frame => frame.Fraction).ToList();

		// Assert
		Assert.NotEmpty(collapseFractions);
		Assert.All(collapseFractions, fraction => Assert.InRange(fraction, 0, reachedFraction));
		Assert.Equal(collapseFractions.OrderByDescending(static fraction => fraction), collapseFractions);
		Assert.Contains(collapseFractions, fraction => fraction > 0 && fraction < reachedFraction);
		Assert.Equal(0, collapseFractions[^1]);
		Assert.False(rig.Expander.IsExpanded);
		Assert.False(rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, headerHeight);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(TickerTimingsAndFramesBeforeTheSecondChange))]
	public void ExpandDuringTheCollapse_EndsExpandedWithVisibleContent(string tickerTimingName, int framesBeforeTheExpand)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), isExpanded: true);

		// Act
		rig.Tap();
		rig.PumpFrames(framesBeforeTheExpand);
		var frameCountBeforeTheExpand = rig.Frames.Count;
		var reachedFraction = rig.Frames[^1].Fraction;

		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		var expandFractions = rig.Frames.Skip(frameCountBeforeTheExpand).Select(static frame => frame.Fraction).ToList();

		// Assert
		Assert.NotEmpty(expandFractions);
		Assert.All(expandFractions, fraction => Assert.InRange(fraction, reachedFraction, 1));
		Assert.Equal(expandFractions.OrderBy(static fraction => fraction), expandFractions);
		Assert.Contains(expandFractions, fraction => fraction > reachedFraction && fraction < 1);
		Assert.True(rig.Expander.IsExpanded);
		Assert.True(rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, expandedHeight);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void IsExpandedSetFalseThenTrueInOneMethod_EndsExpandedAndVisible(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), isExpanded: true);

		// Act
		rig.Expander.IsExpanded = false;
		rig.Expander.IsExpanded = true;
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.True(rig.Expander.IsExpanded);
		Assert.True(rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, expandedHeight);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void ChangeWithSystemAnimationsOff_SettlesInsideTheSetter(string tickerTimingName)
	{
		// Arrange
		var dispatchedActions = new Queue<Action>();
		DispatcherProvider.SetCurrent(new MainThreadQueueingDispatcherProvider(dispatchedActions));
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		// Act
		rig.Ticker.SwitchOffSystemAnimations();

		rig.Expander.IsExpanded = true;

		// Assert
		Assert.True(rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, expandedHeight);

		// Act
		rig.Expander.IsExpanded = false;

		// Assert
		Assert.False(rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, headerHeight);
		Assert.Empty(dispatchedActions);

		// Act
		rig.PumpQuietFrames();

		// Assert
		Assert.All(rig.Frames, static frame => Assert.True(frame.Fraction is 0 or 1));
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void BehaviorDetachedDuringATransition_ThenATap_KeepsTheTapsState(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		// Act
		rig.Tap();
		rig.PumpFrames(3);
		rig.Expander.Behaviors.Remove(rig.Behavior!);

		rig.Tap();

		// Assert
		Assert.False(rig.Expander.IsExpanded);
		Assert.False(rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, headerHeight);

		// Arrange
		var fractionChangeCountAfterTheTap = rig.FractionChangeCount;

		// Act
		for (var frame = 0; frame < 10; frame++)
		{
			rig.PumpQuietFrames();
		}

		// Assert
		Assert.Equal(fractionChangeCountAfterTheTap, rig.FractionChangeCount);
		AssertTheGridIsAtRest(rig, headerHeight);
		Assert.Empty(rig.EscapedExceptions);
	}

	[Theory]
	[MemberData(nameof(TickerTimingsAndFramesBeforeTheSecondChange))]
	public void ContentReplacedDuringAnExpand_KeepsRevealingTheNewContent(string tickerTimingName, int framesBeforeTheReplacement)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		// Act
		rig.Tap();
		rig.PumpFrames(framesBeforeTheReplacement);
		var reachedFraction = rig.Frames[^1].Fraction;
		var frameCountBeforeTheReplacement = rig.Frames.Count;
		var replacementContent = new FixedHeightView(ExpanderFrameRig.ContentHeight);

		rig.Expander.Content = replacementContent;
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.True(replacementContent.IsVisible);
		Assert.Null(rig.Content.Parent);

		// Act
		var fractionsAfterTheReplacement = rig.Frames.Skip(frameCountBeforeTheReplacement).Select(static frame => frame.Fraction).ToList();

		// Assert
		Assert.NotEmpty(fractionsAfterTheReplacement);
		Assert.All(fractionsAfterTheReplacement, fraction => Assert.InRange(fraction, reachedFraction, 1));
		Assert.Equal(1, fractionsAfterTheReplacement[^1]);
		AssertTheGridIsAtRest(rig, expandedHeight);
	}

	[Theory]
	[MemberData(nameof(TickerTimingsAndFramesBeforeTheSecondChange))]
	public void ContentReplacedDuringACollapse_HidesTheNewContentAtOnce(string tickerTimingName, int framesBeforeTheReplacement)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), isExpanded: true);

		// Act
		rig.Tap();
		rig.PumpFrames(framesBeforeTheReplacement);
		var replacementContent = new FixedHeightView(ExpanderFrameRig.ContentHeight);

		rig.Expander.Content = replacementContent;

		// Assert
		Assert.False(replacementContent.IsVisible);
		Assert.Equal(headerHeight, rig.MeasureHeight(), 0.000001);

		// Act
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Assert
		Assert.False(replacementContent.IsVisible);
		AssertTheGridIsAtRest(rig, headerHeight);
	}

	[Fact]
	public void Detach_RestoresThePreviousController()
	{
		// Arrange
		var expander = new Maui.Views.Expander();
		var previousController = new MockController();
		expander.ExpansionController = previousController;
		var behavior = new Maui.Behaviors.ExpanderAnimationBehavior();

		// Act
		expander.Behaviors.Add(behavior);

		// Assert
		Assert.Same(behavior, expander.ExpansionController);

		// Act
		expander.Behaviors.Remove(behavior);

		// Assert
		Assert.Same(previousController, expander.ExpansionController);
	}

	[Fact]
	public void TwoBehaviorsRemovedInTheOrderTheyWereAdded_RestoreThePreviousController()
	{
		// Arrange
		var expander = new Maui.Views.Expander();
		var previousController = new MockController();
		expander.ExpansionController = previousController;
		var firstBehavior = new Maui.Behaviors.ExpanderAnimationBehavior();
		var secondBehavior = new Maui.Behaviors.ExpanderAnimationBehavior();

		// Act
		expander.Behaviors.Add(firstBehavior);
		expander.Behaviors.Add(secondBehavior);

		expander.Behaviors.Remove(firstBehavior);
		expander.Behaviors.Remove(secondBehavior);

		// Assert
		Assert.Same(previousController, expander.ExpansionController);
	}

	[Fact]
	public void BehaviorsClearedWithTwoBehaviors_RestoresThePreviousController()
	{
		// Arrange
		var expander = new Maui.Views.Expander();
		var previousController = new MockController();
		expander.ExpansionController = previousController;

		// Act
		expander.Behaviors.Add(new Maui.Behaviors.ExpanderAnimationBehavior());
		expander.Behaviors.Add(new Maui.Behaviors.ExpanderAnimationBehavior());

		expander.Behaviors.Clear();

		// Assert
		Assert.Same(previousController, expander.ExpansionController);
	}

	[Fact]
	public void ControllerAssignedAfterAttaching_IsKeptOnDetach()
	{
		// Arrange
		var expander = new Maui.Views.Expander();
		var behavior = new Maui.Behaviors.ExpanderAnimationBehavior();

		// Act
		expander.Behaviors.Add(behavior);
		var laterController = new MockController();
		expander.ExpansionController = laterController;

		expander.Behaviors.Remove(behavior);

		// Assert
		Assert.Same(laterController, expander.ExpansionController);
	}

	static void AssertTheGridIsAtRest(ExpanderFrameRig rig, double expectedHeight)
	{
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.False(rig.ContentGrid.IsSet(Maui.Views.Expander.ExpanderLayout.ShownContentFractionProperty));
		Assert.False(rig.ContentGrid.IsSet(Layout.IsClippedToBoundsProperty));
		Assert.False(rig.ContentGrid.IsSet(View.VerticalOptionsProperty));
		Assert.Equal(expectedHeight, rig.MeasureHeight(), 0.000001);
	}

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void EachDirection_UsesItsOwnLengthAndEasing(string tickerTimingName)
	{
		// Arrange
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));
		var expandingEasingCalls = 0;
		var collapsingEasingCalls = 0;
		rig.Behavior!.ExpandingLength = 160;
		rig.Behavior.CollapsingLength = 480;
		rig.Behavior.ExpandingEasing = new Easing(progress => { expandingEasingCalls++; return progress; });
		rig.Behavior.CollapsingEasing = new Easing(progress => { collapsingEasingCalls++; return progress; });

		var fireCountBeforeTheExpand = rig.Ticker.FireCount;

		// Act
		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		var expandFrameCount = rig.Ticker.FireCount - fireCountBeforeTheExpand;
		rig.PumpQuietFrames();

		// Assert
		Assert.True(expandingEasingCalls > 0, "The expand did not use ExpandingEasing.");
		Assert.Equal(0, collapsingEasingCalls);

		// Arrange
		var expandingEasingCallsAfterTheExpand = expandingEasingCalls;
		var fireCountBeforeTheCollapse = rig.Ticker.FireCount;

		// Act
		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		var collapseFrameCount = rig.Ticker.FireCount - fireCountBeforeTheCollapse;

		// Assert
		Assert.True(collapsingEasingCalls > 0, "The collapse did not use CollapsingEasing.");
		Assert.Equal(expandingEasingCallsAfterTheExpand, expandingEasingCalls);
		Assert.True(collapseFrameCount >= 2 * expandFrameCount, FormattableString.Invariant($"The expand took {expandFrameCount} frames and the collapse {collapseFrameCount}."));
	}

	static TheoryData<string> BuildTickerTimings()
	{
		var rows = new TheoryData<string>();

		foreach (var timing in Enum.GetValues<TickerTiming>())
		{
			rows.Add(timing.ToString());
		}

		return rows;
	}

	static TheoryData<string, int> BuildTickerTimingsAndFramesBeforeTheSecondChange()
	{
		var rows = new TheoryData<string, int>();

		foreach (var timing in Enum.GetValues<TickerTiming>())
		{
			foreach (var frameCount in new[] { 1, 3, 6 })
			{
				rows.Add(timing.ToString(), frameCount);
			}
		}

		return rows;
	}

	enum NonFiniteValue
	{
		NaN,
		PositiveInfinity
	}

	sealed class MockController : IExpansionController
	{
		public Task ExpandContentAsync(Maui.Views.Expander expander, CancellationToken token = default) => Task.CompletedTask;

		public Task CollapseContentAsync(Maui.Views.Expander expander, CancellationToken token = default) => Task.CompletedTask;
	}
}