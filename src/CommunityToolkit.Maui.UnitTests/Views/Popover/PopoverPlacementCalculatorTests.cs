using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class PopoverPlacementCalculatorTests
{
	const double tolerance = 1e-9;

	static readonly PopoverArrow presenterArrow = new(13, 21);

	static readonly PopoverPlacement[] placements = Enum.GetValues<PopoverPlacement>();

	[Fact]
	public void CalculateUsableBoundsAboveTheKeyboard_GuideWithoutAFrame_KeepsTheUsableBounds()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 375, 667);

		// Act
		var result = PopoverPlacementCalculator.CalculateUsableBoundsAboveTheKeyboard(usableBounds, Rect.Zero, 0, 0);

		// Assert
		Assert.Equal(usableBounds, result);
	}

	[Fact]
	public void CalculateUsableBoundsAboveTheKeyboard_HiddenKeyboardAsTallAsTheBottomSafeArea_KeepsTheUsableBounds()
	{
		// Arrange
		var usableBounds = new Rect(10, 69, 373, 739);

		// Act
		var result = PopoverPlacementCalculator.CalculateUsableBoundsAboveTheKeyboard(usableBounds, new Rect(0, 818, 393, 34), 34, 10);

		// Assert
		Assert.Equal(usableBounds, result);
	}

	[Fact]
	public void CalculateUsableBoundsAboveTheKeyboard_DockedKeyboard_EndsTheMarginAboveTheKeyboard()
	{
		// Arrange
		var usableBounds = new Rect(10, 69, 373, 739);

		// Act
		var result = PopoverPlacementCalculator.CalculateUsableBoundsAboveTheKeyboard(usableBounds, new Rect(0, 516, 393, 336), 34, 10);

		// Assert
		Assert.Equal(new Rect(10, 69, 373, 437), result);
	}

	[Fact]
	public void CalculateLayout_LeadingBesideACenteredAnchorWithAFramelessKeyboardGuide_ChoosesASideThatFits()
	{
		// Arrange
		var windowBounds = new Rect(0, 0, 375, 667);
		var usableBounds = PopoverPlacementCalculator.CalculateUsableBoundsAboveTheKeyboard(windowBounds, Rect.Zero, 0, 0);
		var anchorBounds = new Rect(157.5, 313.5, 60, 40);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, new Size(200, 100), usableBounds, PopoverPlacement.Leading, false, new PopoverArrow(13, 20), MeasureContentThatNeverWraps(new Size(200, 100)));

		// Assert
		Assert.True(layout.Side is PopoverSide.Top or PopoverSide.Bottom, $"The side was {layout.Side}.");
	}

	[Fact]
	public void CalculateLayout_CopilotGeometry_AnchorBelowUsableArea_StaysInside()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(150, 650, 100, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Top, new Rect(100, 390, 200, 100), 100);
	}

	[Fact]
	public void CalculateLayout_CopilotGeometry_NoArrow_StaysInside()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(150, 650, 100, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(0, 0);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Top, new Rect(100, 400, 200, 100), 100);
	}

	[Fact]
	public void CalculateLayout_Default_FitsBelow_PlacesBelowCentered()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 100, 100, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(100, 150, 200, 100), 100);
	}

	[Fact]
	public void CalculateLayout_Top_FitsAbove_PlacesAbove()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 300, 100, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Top, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Top, new Rect(100, 190, 200, 100), 100);
	}

	[Fact]
	public void CalculateLayout_Top_NoRoomAbove_FlipsBelow()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 50, 100, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Top, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(100, 100, 200, 100), 100);
	}

	[Fact]
	public void CalculateLayout_Bottom_NoRoomBelow_FlipsAbove()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 700, 100, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Bottom, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Top, new Rect(100, 590, 200, 100), 100);
	}

	[Fact]
	public void CalculateLayout_Top_ArrowDoesNotFitAbove_FlipsBelow()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 100, 100, 40);
		var contentSize = new Size(200, 95);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Top, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(100, 150, 200, 95), 100);
	}

	[Fact]
	public void CalculateLayout_Top_NoArrow_FitsAbove()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 100, 100, 40);
		var contentSize = new Size(200, 95);
		var arrow = new PopoverArrow(0, 0);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Top, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Top, new Rect(100, 5, 200, 95), 100);
	}

	[Fact]
	public void CalculateLayout_AnchorAtLeftEdge_ClampsXAndArrowOffset()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(0, 300, 20, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(0, 350, 200, 100), 20);
	}

	[Fact]
	public void CalculateLayout_AnchorAtRightEdge_ClampsXAndArrowOffset()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(380, 300, 20, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(200, 350, 200, 100), 180);
	}

	[Fact]
	public void CalculateLayout_Leading_LeftToRight_IsLeft()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 300, 100, 40);
		var contentSize = new Size(120, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Leading, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Left, new Rect(20, 270, 120, 100), 50);
	}

	[Fact]
	public void CalculateLayout_Trailing_LeftToRight_IsRight()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 300, 100, 40);
		var contentSize = new Size(120, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Trailing, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Right, new Rect(260, 270, 120, 100), 50);
	}

	[Fact]
	public void CalculateLayout_Leading_RightToLeft_IsRight()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 300, 100, 40);
		var contentSize = new Size(120, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Leading, true, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Right, new Rect(260, 270, 120, 100), 50);
	}

	[Fact]
	public void CalculateLayout_Trailing_RightToLeft_IsLeft()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 300, 100, 40);
		var contentSize = new Size(120, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Trailing, true, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Left, new Rect(20, 270, 120, 100), 50);
	}

	[Fact]
	public void CalculateLayout_Leading_AtLeftEdge_FlipsToTrailing()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(10, 300, 40, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Leading, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Right, new Rect(60, 270, 200, 100), 50);
	}

	[Fact]
	public void CalculateLayout_CompactPhone_TrailingAtRightEdge_FlipsToLeading()
	{
		// Arrange
		var usableBounds = new Rect(10, 50, 370, 700);
		var anchorBounds = new Rect(330, 300, 60, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(13, 21);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Trailing, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Left, new Rect(117, 270, 200, 100), 50);
	}

	[Fact]
	public void CalculateLayout_NarrowWindow_LeadingAtLeftEdge_FallsBackToTop()
	{
		// Arrange
		var usableBounds = new Rect(10, 50, 200, 700);
		var anchorBounds = new Rect(10, 300, 60, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(13, 21);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Leading, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Top, new Rect(10, 187, 200, 100), 30);
	}

	[Fact]
	public void CalculateLayout_Default_VerticalSidesTooShort_UsesLeading()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(150, 380, 100, 40);
		var contentSize = new Size(120, 400);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Left, new Rect(20, 100, 120, 400), 300);
	}

	[Fact]
	public void CalculateLayout_Default_RightToLeft_VerticalSidesTooShort_UsesLeadingOnTheRight()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(150, 380, 100, 40);
		var contentSize = new Size(120, 400);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, true, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Right, new Rect(260, 100, 120, 400), 300);
	}

	[Fact]
	public void CalculateLayout_NoSideFits_ShrinksOnTheSideThatShowsTheMost()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(150, 200, 100, 40);
		var contentSize = new Size(380, 480);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(10, 250, 380, 250), 190);
	}

	[Fact]
	public void CalculateLayout_NoSideFits_TieFollowsPreferenceOrder()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(150, 230, 100, 40);
		var contentSize = new Size(380, 480);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(10, 280, 380, 220), 190);
	}

	[Fact]
	public void CalculateLayout_NoSideFits_HorizontalSideCanWin()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(10, 230, 40, 40);
		var contentSize = new Size(360, 480);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Right, new Rect(60, 10, 340, 480), 240);
	}

	[Fact]
	public void CalculateLayout_ContentWiderThanUsableArea_ShrinksWidth()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 100, 100, 40);
		var contentSize = new Size(450, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(0, 150, 400, 100), 200);
	}

	[Fact]
	public void CalculateLayout_PhoneTallList_Default_KeepsFullWidthBelow()
	{
		// Arrange
		var usableBounds = new Rect(10, 50, 370, 700);
		var anchorBounds = new Rect(155, 330, 60, 40);
		var contentSize = new Size(300, 1200);
		var arrow = new PopoverArrow(13, 21);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(35, 383, 300, 367), 150);
	}

	[Fact]
	public void CalculateLayout_PhoneNarrowTallList_Default_UsesTheSideThatShowsMore()
	{
		// Arrange
		var usableBounds = new Rect(10, 50, 370, 700);
		var anchorBounds = new Rect(155, 330, 60, 40);
		var contentSize = new Size(100, 1200);
		var arrow = new PopoverArrow(13, 21);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Left, new Rect(42, 50, 100, 700), 300);
	}

	[Fact]
	public void CalculateLayout_AnchorPartlyLeftOfUsableArea_UsesVisiblePart()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(-30, 300, 60, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(0, 350, 200, 100), 20);
	}

	[Fact]
	public void CalculateLayout_AnchorPartlyAboveUsableArea_UsesVisiblePart()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, -20, 100, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Top, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(100, 30, 200, 100), 100);
	}

	[Fact]
	public void CalculateLayout_NarrowContent_CentersTheArrow()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 100, 100, 40);
		var contentSize = new Size(30, 30);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(185, 150, 30, 30), 15);
	}

	[Fact]
	public void CalculateLayout_ZeroSizeContent_StaysInside()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 100, 100, 40);
		var contentSize = new Size(0, 0);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(200, 150, 0, 0), 0);
	}

	[Fact]
	public void CalculateLayoutOnSide_ShrinksInsteadOfChangingSide()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 700, 100, 40);
		var contentSize = new Size(200, 100);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayoutOnSide(PopoverSide.Bottom, anchorBounds, contentSize, usableBounds, arrow, _ => throw new InvalidOperationException("A vertical side never narrows the content."));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(100, 750, 200, 50), 100);
	}

	[Theory]
	[MemberData(nameof(GetAnyGeometryCases))]
	public void CalculateLayout_AnyGeometry_StaysInsideUsableArea(double anchorX, double anchorY, double contentWidth, double contentHeight, PopoverPlacement placement, bool isRightToLeft, double arrowLength, double arrowMinimumOffset)
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(anchorX, anchorY, 40, 40);
		var contentSize = new Size(contentWidth, contentHeight);
		var arrow = new PopoverArrow(arrowLength, arrowMinimumOffset);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, placement, isRightToLeft, arrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		AssertStaysInside(layout, usableBounds);
	}

	[Fact]
	public void CalculateLayout_SeededRandomGeometries_StayInsideUsableArea()
	{
		// Arrange
		var random = new Random(1234);

		for (var caseNumber = 0; caseNumber < 200; caseNumber++)
		{
			var usableBounds = new Rect(random.NextDouble() * 50, random.NextDouble() * 50, 100 + (random.NextDouble() * 400), 100 + (random.NextDouble() * 800));
			var anchorBounds = new Rect(-100 + (random.NextDouble() * 700), -100 + (random.NextDouble() * 1100), random.NextDouble() * 200, random.NextDouble() * 200);
			var contentSize = new Size(random.NextDouble() * 700, random.NextDouble() * 1200);
			var placement = placements[random.Next(placements.Length)];
			var isRightToLeft = random.NextDouble() < 0.5;

			// Act
			var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, placement, isRightToLeft, new PopoverArrow(13, 21), MeasureContentThatNeverWraps(contentSize));

			// Assert
			AssertStaysInside(layout, usableBounds);
		}
	}

	public static TheoryData<double, double, double, double, PopoverPlacement, bool, double, double> GetAnyGeometryCases()
	{
		var cases = new TheoryData<double, double, double, double, PopoverPlacement, bool, double, double>();
		double[] anchorXs = [-100, 0, 150, 380, 500];
		double[] anchorYs = [-100, 0, 230, 480, 650];
		Size[] contentSizes = [new Size(30, 30), new Size(200, 100), new Size(450, 900)];
		(double Length, double MinimumOffset)[] arrows = [(0, 0), (10, 20)];

		foreach (var anchorX in anchorXs)
		{
			foreach (var anchorY in anchorYs)
			{
				foreach (var contentSize in contentSizes)
				{
					foreach (var placement in placements)
					{
						foreach (var isRightToLeft in new[] { false, true })
						{
							foreach (var (length, minimumOffset) in arrows)
							{
								cases.Add(anchorX, anchorY, contentSize.Width, contentSize.Height, placement, isRightToLeft, length, minimumOffset);
							}
						}
					}
				}
			}
		}

		return cases;
	}

	[Fact]
	public void CalculateLayoutOnSide_SideBesideTheAnchor_UsesTheHeightMeasuredAtTheNarrowedWidth()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(250, 300, 100, 40);
		var contentSize = new Size(300, 50);
		var arrow = new PopoverArrow(10, 20);
		var measuredWidths = new List<double>();

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayoutOnSide(PopoverSide.Left, anchorBounds, contentSize, usableBounds, arrow, MeasureWrappingText);

		// Assert
		Assert.Equal([240d], measuredWidths);
		AssertLayout(layout, PopoverSide.Left, new Rect(0, 270, 240, 100), 50);

		Size MeasureWrappingText(double width)
		{
			measuredWidths.Add(width);
			return new Size(width, 50 * Math.Ceiling(300 / width));
		}
	}

	[Fact]
	public void CalculateLayoutOnSide_ContentThatFits_MeasuresNothingAndKeepsTheLayout()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(250, 300, 100, 40);
		var contentSize = new Size(200, 50);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayoutOnSide(PopoverSide.Left, anchorBounds, contentSize, usableBounds, arrow, _ => throw new InvalidOperationException("The content fits, so nothing is measured again."));

		// Assert
		Assert.Equal(contentSize.Height, layout.Bounds.Height);
		Assert.Equal(contentSize.Width, layout.Bounds.Width);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void CalculateLayoutOnSide_VerticalSide_MeasuresNothingAndKeepsTheLayout(bool isTopSide)
	{
		// Arrange
		var side = isTopSide ? PopoverSide.Top : PopoverSide.Bottom;
		var usableBounds = new Rect(0, 0, 400, 800);
		var anchorBounds = new Rect(150, 300, 100, 40);
		var contentSize = new Size(300, 50);
		var arrow = new PopoverArrow(10, 20);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayoutOnSide(side, anchorBounds, contentSize, usableBounds, arrow, _ => throw new InvalidOperationException("A vertical side never narrows the content."));

		// Assert
		Assert.Equal(contentSize.Height, layout.Bounds.Height);
		Assert.Equal(contentSize.Width, layout.Bounds.Width);
	}

	[Fact]
	public void CalculateLayout_WrappingTextThatOnlyFitsBesideTheAnchor_OpensBesideItAtItsFullHeight()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 200);
		var anchorBounds = new Rect(190, 80, 20, 40);
		var measuredWidths = new List<double>();

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, MeasureWrappingText(1410, 0, usableBounds.Width, usableBounds.Height), usableBounds, PopoverPlacement.Default, false, presenterArrow, MeasureAndRecord);

		// Assert
		AssertLayout(layout, PopoverSide.Left, new Rect(0, 20, 177, 160), 80);
		Assert.Equal([177d, 177d], measuredWidths);

		Size MeasureAndRecord(double width)
		{
			measuredWidths.Add(width);
			return MeasureWrappingText(1410, 0, width, usableBounds.Height);
		}
	}

	[Theory]
	[InlineData(PopoverPlacement.Default, false)]
	[InlineData(PopoverPlacement.Bottom, false)]
	[InlineData(PopoverPlacement.Trailing, true)]
	public void CalculateLayout_LongTextOnAPhoneInLandscape_OpensBesideTheAnchorAtItsFullHeight(PopoverPlacement placement, bool isOpenedOnTheRight)
	{
		// Arrange
		var usableBounds = new Rect(69, 10, 714, 352);
		var anchorBounds = new Rect(396, 174, 60, 44);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, MeasureWrappingText(4200, 16, usableBounds.Width, usableBounds.Height), usableBounds, placement, false, presenterArrow, width => MeasureWrappingText(4200, 16, width, usableBounds.Height));

		// Assert
		Assert.Equal(isOpenedOnTheRight ? PopoverSide.Right : PopoverSide.Left, layout.Side);
		Assert.Equal(332, layout.Bounds.Height, tolerance);
	}

	[Fact]
	public void CalculateLayout_TallScrollingContent_StaysBelowTheAnchor()
	{
		// Arrange
		var usableBounds = new Rect(10, 50, 370, 700);
		var anchorBounds = new Rect(155, 330, 60, 40);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, new Size(300, 700), usableBounds, PopoverPlacement.Default, false, presenterArrow, width => new Size(Math.Min(300, width), 700));

		// Assert
		Assert.Equal(PopoverSide.Bottom, layout.Side);
		Assert.Equal(new Rect(35, 383, 300, 367), layout.Bounds);
	}

	[Fact]
	public void CalculateLayout_SqueezedFixedSizeContent_StaysBelowTheAnchor()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 200);
		var anchorBounds = new Rect(190, 80, 20, 40);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, new Size(300, 80), usableBounds, PopoverPlacement.Default, false, presenterArrow, width => new Size(Math.Min(300, width), 80));

		// Assert
		Assert.Equal(PopoverSide.Bottom, layout.Side);
	}

	[Fact]
	public void CalculateLayout_TextAFractionWiderThanTheUsableWidth_StaysBelowAndMeasuresNothing()
	{
		// Arrange
		var usableBounds = new Rect(8, 32, 396.3, 820);
		var anchorBounds = new Rect(180, 400, 48, 48);
		var measuredWidths = new List<double>();
		var contentSize = MeasureWrappingTextInWholePixels(usableBounds.Width, usableBounds.Height);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, presenterArrow, width =>
		{
			measuredWidths.Add(width);
			return MeasureWrappingTextInWholePixels(width, usableBounds.Height);
		});

		// Assert
		Assert.Equal(PopoverSide.Bottom, layout.Side);
		Assert.Empty(measuredWidths);
	}

	[Theory]
	[InlineData(4500)]
	[InlineData(9000)]
	public void CalculateLayout_TextTooLongForEverySide_UsesTheSideWithTheLargestArea(double textLength)
	{
		// Arrange
		var usableBounds = new Rect(10, 69, 373, 300);
		var anchorBounds = new Rect(166, 180, 60, 40);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, MeasureWrappingText(textLength, 0, usableBounds.Width, 739), usableBounds, PopoverPlacement.Bottom, false, presenterArrow, width => MeasureWrappingText(textLength, 0, width, 739));

		// Assert
		AssertLayout(layout, PopoverSide.Bottom, new Rect(10, 233, 373, 136), 186);
	}

	[Fact]
	public void CalculateLayout_NoRoomOnOneSideOfTheAnchor_MeasuresOnlyTheOtherSide()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 200);
		var anchorBounds = new Rect(0, 80, 20, 40);
		var measuredWidths = new List<double>();

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, MeasureWrappingText(1590, 0, usableBounds.Width, 200), usableBounds, PopoverPlacement.Default, false, presenterArrow, width =>
		{
			measuredWidths.Add(width);
			return MeasureWrappingText(1590, 0, width, 200);
		});

		// Assert
		AssertLayout(layout, PopoverSide.Right, new Rect(33, 50, 367, 100), 50);
		Assert.Equal([367d], measuredWidths);
	}

	// Text of 20 units a line, limited to the space it is measured in as .NET MAUI does
	static Size MeasureWrappingText(double textLength, double padding, double width, double height)
	{
		var lines = Math.Ceiling(textLength / Math.Max(1, width - (2 * padding)));
		return new Size(Math.Min(width, lines > 1 ? width : textLength + (2 * padding)), Math.Min(height, (lines * 20) + (2 * padding)));
	}

	// Android measures in whole pixels
	static Size MeasureWrappingTextInWholePixels(double width, double height)
	{
		var size = MeasureWrappingText(4200, 16, width, height);
		return new Size(Math.Ceiling(size.Width), size.Height);
	}

	[Theory]
	[InlineData(300, 337, 200, 100, 370, 280, "Bottom", 100)]
	[InlineData(300, 163, 200, 100, 370, 280, "Top", 100)]
	[InlineData(153, 250, 200, 100, 370, 280, "Left", 50)]
	[InlineData(447, 250, 200, 100, 370, 280, "Right", 50)]
	[InlineData(13, 337, 200, 100, 0, 280, "Bottom", 21)]
	[InlineData(587, 337, 200, 100, 740, 280, "Bottom", 179)]
	[InlineData(13, 337, 30, 100, 0, 280, "Bottom", 15)]
	[InlineData(300, 13, 200, 254, 370, 280, "Top", 100)]
	[InlineData(300, 12.8, 200, 254.4, 370, 280, "Top", 100)]
	public void TryCalculateLayoutOfPlacedPopover_PopoverBesideTheAnchor_FindsTheSideAndPointsTheArrowAtTheAnchor(double popoverX, double popoverY, double popoverWidth, double popoverHeight, double anchorX, double anchorY, string expectedSideName, double expectedArrowOffset)
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 800, 600);
		var anchorBounds = new Rect(anchorX, anchorY, 60, 40);
		var popoverBounds = new Rect(popoverX, popoverY, popoverWidth, popoverHeight);

		// Act
		var isPlacedBesideAnchor = PopoverPlacementCalculator.TryCalculateLayoutOfPlacedPopover(popoverBounds, anchorBounds, usableBounds, presenterArrow, out var layout);

		// Assert
		Assert.True(isPlacedBesideAnchor);
		Assert.Equal(expectedSideName, layout.Side.ToString());
		Assert.Equal(popoverBounds, layout.Bounds);
		Assert.Equal(expectedArrowOffset, layout.ArrowOffset, tolerance);
	}

	[Fact]
	public void TryCalculateLayoutOfPlacedPopover_AnchorCenterOfThePartInsideTheWindow_PointsTheArrowAtThatCenter()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 800, 600);
		var anchorBounds = new Rect(-20, 280, 120, 40);
		var popoverBounds = new Rect(13, 337, 300, 100);

		// Act
		var isPlacedBesideAnchor = PopoverPlacementCalculator.TryCalculateLayoutOfPlacedPopover(popoverBounds, anchorBounds, usableBounds, presenterArrow, out var layout);

		// Assert
		Assert.True(isPlacedBesideAnchor);
		Assert.Equal(PopoverSide.Bottom, layout.Side);
		Assert.Equal(37, layout.ArrowOffset, tolerance);
	}

	[Theory]
	[InlineData(300, 250)]
	[InlineData(300, 325)]
	public void TryCalculateLayoutOfPlacedPopover_PopoverCoveringOrTooCloseToTheAnchor_HasNoRoomForAnArrow(double popoverX, double popoverY)
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 800, 600);
		var anchorBounds = new Rect(370, 280, 60, 40);
		var popoverBounds = new Rect(popoverX, popoverY, 200, 100);

		// Act
		var isPlacedBesideAnchor = PopoverPlacementCalculator.TryCalculateLayoutOfPlacedPopover(popoverBounds, anchorBounds, usableBounds, presenterArrow, out _);

		// Assert
		Assert.False(isPlacedBesideAnchor);
	}

	static Func<double, Size> MeasureContentThatNeverWraps(Size contentSize) => width => new Size(Math.Min(width, contentSize.Width), contentSize.Height);

	[Fact]
	public void CalculateLayout_AnchorThatFillsTheUsableBounds_CentersABodyWithoutAnArrowOverTheAnchor()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var contentSize = new Size(200, 100);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(usableBounds, contentSize, usableBounds, PopoverPlacement.Bottom, false, presenterArrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		Assert.False(layout.HasArrow);
		Assert.Equal(PopoverSide.Bottom, layout.Side);
		Assert.Equal(new Rect(100, 200, 200, 100), layout.Bounds);
		Assert.Equal(0, layout.ArrowOffset);
	}

	[Fact]
	public void CalculateLayout_AnchorThatLeavesLessThanTheMinimumBodyOnEverySide_HasNoArrowAndStaysOnScreen()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(10, 10, 380, 480);
		var contentSize = new Size(200, 100);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Default, false, presenterArrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		Assert.False(layout.HasArrow);
		Assert.Equal(contentSize, layout.Bounds.Size);
		Assert.True(usableBounds.Contains(layout.Bounds), $"{layout.Bounds} is outside {usableBounds}");
	}

	[Fact]
	public void CalculateLayout_RoomJustAtTheMinimumBodyOnOneSide_KeepsTheArrowOnThatSide()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(0, 0, 400, 500 - 13 - 44);
		var contentSize = new Size(200, 100);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Bottom, false, presenterArrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		Assert.True(layout.HasArrow);
		Assert.Equal(PopoverSide.Bottom, layout.Side);
		Assert.Equal(44, layout.Bounds.Height, tolerance);
	}

	[Fact]
	public void CalculateLayout_SmallContentThatFitsInLessThanTheMinimumBody_StaysBesideTheAnchorWithItsArrow()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(0, 0, 400, 500 - 13 - 20);
		var contentSize = new Size(16, 16);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Bottom, false, presenterArrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		Assert.True(layout.HasArrow);
		Assert.Equal(PopoverSide.Bottom, layout.Side);
		Assert.Equal(contentSize, layout.Bounds.Size);
	}

	[Fact]
	public void CalculateLayout_ContentLargerThanTheUsableBoundsOverAFullAnchor_FillsTheUsableBounds()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var contentSize = new Size(600, 700);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(usableBounds, contentSize, usableBounds, PopoverPlacement.Default, false, presenterArrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		Assert.False(layout.HasArrow);
		Assert.Equal(usableBounds, layout.Bounds);
	}

	[Fact]
	public void CalculateLayoutOverTheAnchor_AnchorPartlyOutsideACorner_ClampsTheBodyInsideTheUsableBounds()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(-50, -50, 80, 80);
		var contentSize = new Size(300, 400);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayoutOverTheAnchor(anchorBounds, contentSize, usableBounds, PopoverSide.Top);

		// Assert
		Assert.False(layout.HasArrow);
		Assert.Equal(new Rect(0, 0, 300, 400), layout.Bounds);
	}

	[Fact]
	public void CalculateLayout_AnchorThatFillsTheUsableBoundsWithAnArrowThatUIKitPlaces_CentersABodyWithoutAnArrowOverTheAnchor()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var contentSize = new Size(200, 100);
		var arrowThatUIKitPlaces = new PopoverArrow(13, 0);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(usableBounds, contentSize, usableBounds, PopoverPlacement.Bottom, false, arrowThatUIKitPlaces, MeasureContentThatNeverWraps(contentSize));

		// Assert
		Assert.False(layout.HasArrow);
		Assert.Equal(new Rect(100, 200, 200, 100), layout.Bounds);
	}

	[Fact]
	public void CalculateLayout_WrappingContentWithOnlyASliverBesideTheAnchor_CoversTheAnchorWithoutAnArrow()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(0, 0, 380, 500);
		var contentSize = new Size(200, 100);
		Func<double, Size> measureTextThatWrapsAtEveryWidth = width => new Size(width, contentSize.Width * contentSize.Height / width);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayout(anchorBounds, contentSize, usableBounds, PopoverPlacement.Trailing, false, presenterArrow, measureTextThatWrapsAtEveryWidth);

		// Assert
		Assert.False(layout.HasArrow);
		Assert.Equal(contentSize, layout.Bounds.Size);
	}

	[Fact]
	public void CalculateLayoutOnSide_LessThanTheMinimumBodyOnThatSide_KeepsTheSideAndTheArrow()
	{
		// Arrange
		var usableBounds = new Rect(0, 0, 400, 500);
		var anchorBounds = new Rect(0, 0, 400, 500 - 13 - 30);
		var contentSize = new Size(200, 100);

		// Act
		var layout = PopoverPlacementCalculator.CalculateLayoutOnSide(PopoverSide.Bottom, anchorBounds, contentSize, usableBounds, presenterArrow, MeasureContentThatNeverWraps(contentSize));

		// Assert
		Assert.True(layout.HasArrow);
		Assert.Equal(PopoverSide.Bottom, layout.Side);
		Assert.Equal(30, layout.Bounds.Height, tolerance);
	}

	static void AssertStaysInside(PopoverLayout layout, Rect usableBounds)
	{
		var bounds = layout.Bounds;
		var isVertical = layout.Side is PopoverSide.Top or PopoverSide.Bottom;
		var edge = isVertical ? bounds.Width : bounds.Height;

		Assert.True(bounds.Left >= usableBounds.Left - tolerance, $"Left {bounds.Left} is outside {usableBounds}");
		Assert.True(bounds.Top >= usableBounds.Top - tolerance, $"Top {bounds.Top} is outside {usableBounds}");
		Assert.True(bounds.Right <= usableBounds.Right + tolerance, $"Right {bounds.Right} is outside {usableBounds}");
		Assert.True(bounds.Bottom <= usableBounds.Bottom + tolerance, $"Bottom {bounds.Bottom} is outside {usableBounds}");
		Assert.True(bounds.Width >= 0 && bounds.Height >= 0);
		Assert.InRange(layout.ArrowOffset, -tolerance, edge + tolerance);
	}

	static void AssertLayout(PopoverLayout layout, PopoverSide expectedSide, Rect expectedBounds, double expectedArrowOffset)
	{
		Assert.Equal(expectedSide, layout.Side);
		Assert.Equal(expectedBounds.X, layout.Bounds.X, tolerance);
		Assert.Equal(expectedBounds.Y, layout.Bounds.Y, tolerance);
		Assert.Equal(expectedBounds.Width, layout.Bounds.Width, tolerance);
		Assert.Equal(expectedBounds.Height, layout.Bounds.Height, tolerance);
		Assert.Equal(expectedArrowOffset, layout.ArrowOffset, tolerance);
	}
}