using CommunityToolkit.Maui.UnitTests.Animations;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class ExpanderAnimationBehaviorTests : BaseViewTest
{
	const double headerHeight = ExpanderFrameRig.HeaderHeight;
	const double expandedHeight = ExpanderFrameRig.HeaderHeight + ExpanderFrameRig.ContentHeight;

	public static TheoryData<string> TickerTimings { get; } = BuildTickerTimings();

	[Theory]
	[MemberData(nameof(TickerTimings))]
	public void TapWithTheBehavior_ShowsMoreOfTheContentEachFrame(string tickerTimingName)
	{
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName));

		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		var fractions = rig.Frames.Select(static frame => frame.Fraction).ToList();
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
		using var rig = new ExpanderFrameRig(Enum.Parse<TickerTiming>(tickerTimingName), isExpanded: true);

		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		// Writing the start value 1 raises no change, because 1 is the default of the fraction
		var fractions = rig.Frames.Select(static frame => frame.Fraction).ToList();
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
		var nonFiniteValue = Enum.Parse<NonFiniteValue>(nonFiniteValueName) is NonFiniteValue.NaN ? double.NaN : double.PositiveInfinity;
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart);
		rig.Behavior!.ExpandingEasing = new Easing(_ => nonFiniteValue);

		rig.Tap();
		rig.PumpUntilTheTransitionEnds();
		rig.PumpQuietFrames();

		Assert.NotEmpty(rig.Frames);
		Assert.All(rig.Frames, static frame => Assert.True(double.IsFinite(frame.Fraction)));
		Assert.True(rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, expandedHeight);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void LengthZero_TogglesWithoutAFrame(bool isExpanded)
	{
		using var rig = new ExpanderFrameRig(TickerTiming.TickerRestartsInsideStart, isExpanded);
		rig.Behavior!.ExpandingLength = 0;
		rig.Behavior.CollapsingLength = 0;

		rig.Tap();
		rig.PumpQuietFrames();

		Assert.Empty(rig.Frames);
		Assert.Equal(0, rig.Ticker.FireCount);
		Assert.Equal(!isExpanded, rig.Content.IsVisible);
		AssertTheGridIsAtRest(rig, isExpanded ? headerHeight : expandedHeight);
	}

	[Fact]
	public void Detach_RestoresThePreviousController()
	{
		var expander = new Maui.Views.Expander();
		var previousController = new MockController();
		expander.ExpansionController = previousController;
		var behavior = new Maui.Behaviors.ExpanderAnimationBehavior();

		expander.Behaviors.Add(behavior);
		Assert.Same(behavior, expander.ExpansionController);

		expander.Behaviors.Remove(behavior);

		Assert.Same(previousController, expander.ExpansionController);
	}

	[Fact]
	public void ControllerAssignedAfterAttaching_IsKeptOnDetach()
	{
		var expander = new Maui.Views.Expander();
		var behavior = new Maui.Behaviors.ExpanderAnimationBehavior();
		expander.Behaviors.Add(behavior);
		var laterController = new MockController();
		expander.ExpansionController = laterController;

		expander.Behaviors.Remove(behavior);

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

	static TheoryData<string> BuildTickerTimings()
	{
		var rows = new TheoryData<string>();

		foreach (var timing in Enum.GetValues<TickerTiming>())
		{
			rows.Add(timing.ToString());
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
