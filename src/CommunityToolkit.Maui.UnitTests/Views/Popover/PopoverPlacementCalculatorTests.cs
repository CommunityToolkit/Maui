using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopoverPlacementCalculatorTests
{
	static readonly Rect windowBounds = new(0, 0, 400, 800);
	static readonly Size popoverSize = new(200, 100);

	[Fact]
	public void CalculateLayout_DefaultWithSpaceBelow_PlacesBelowCenteredOnAnchor()
	{
		var anchorBounds = new Rect(150, 100, 100, 40);

		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, popoverSize, windowBounds, PopoverPlacement.Default, false);

		layout.Placement.Should().Be(PopoverPlacement.Bottom);
		layout.Bounds.Should().Be(new Rect(100, 140, 200, 100));
	}

	[Fact]
	public void CalculateLayout_TopWithSpaceAbove_PlacesAbove()
	{
		var anchorBounds = new Rect(150, 400, 100, 40);

		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, popoverSize, windowBounds, PopoverPlacement.Top, false);

		layout.Placement.Should().Be(PopoverPlacement.Top);
		layout.Bounds.Should().Be(new Rect(100, 300, 200, 100));
	}

	[Fact]
	public void CalculateLayout_BottomWithoutSpaceBelow_FlipsAbove()
	{
		var anchorBounds = new Rect(150, 740, 100, 40);

		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, popoverSize, windowBounds, PopoverPlacement.Bottom, false);

		layout.Placement.Should().Be(PopoverPlacement.Top);
		layout.Bounds.Should().Be(new Rect(100, 640, 200, 100));
	}

	[Fact]
	public void CalculateLayout_TopWithoutSpaceAbove_FlipsBelow()
	{
		var anchorBounds = new Rect(150, 20, 100, 40);

		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, popoverSize, windowBounds, PopoverPlacement.Top, false);

		layout.Placement.Should().Be(PopoverPlacement.Bottom);
	}

	[Fact]
	public void CalculateLayout_AnchorNearEdge_ClampsIntoWindow()
	{
		var anchorBounds = new Rect(0, 100, 40, 40);

		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, popoverSize, windowBounds, PopoverPlacement.Bottom, false);

		layout.Bounds.X.Should().Be(0);
		layout.Bounds.Right.Should().BeLessThanOrEqualTo(windowBounds.Right);
	}

	[Theory]
	[InlineData(PopoverPlacement.Leading, false, 200)]
	[InlineData(PopoverPlacement.Leading, true, 600)]
	[InlineData(PopoverPlacement.Trailing, false, 600)]
	[InlineData(PopoverPlacement.Trailing, true, 200)]
	public void CalculateLayout_LeadingAndTrailing_FollowFlowDirection(PopoverPlacement placement, bool isRightToLeft, double expectedX)
	{
		var wideWindowBounds = new Rect(0, 0, 1000, 800);
		var anchorBounds = new Rect(400, 400, 200, 40);

		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, popoverSize, wideWindowBounds, placement, isRightToLeft);

		layout.Placement.Should().Be(placement);
		layout.Bounds.Should().Be(new Rect(expectedX, 370, 200, 100));
	}

	[Fact]
	public void CalculateLayout_NoSideFits_UsesLargestSideAndShrinksPopover()
	{
		var smallWindowBounds = new Rect(0, 0, 300, 300);
		var anchorBounds = new Rect(0, 100, 300, 60);
		var tallPopoverSize = new Size(100, 250);

		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, tallPopoverSize, smallWindowBounds, PopoverPlacement.Bottom, false);

		layout.Placement.Should().Be(PopoverPlacement.Bottom);
		layout.Bounds.Y.Should().Be(160);
		layout.Bounds.Height.Should().Be(140);
		layout.Bounds.Bottom.Should().BeLessThanOrEqualTo(smallWindowBounds.Bottom);
	}
}
