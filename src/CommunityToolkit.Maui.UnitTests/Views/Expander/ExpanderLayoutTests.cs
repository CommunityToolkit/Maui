using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class ExpanderLayoutTests : BaseViewTest
{
	const double headerHeight = 30;
	const double contentHeight = 120;
	const double width = 300;
	const double precision = 0.000001;

	[Theory]
	[InlineData(ExpandDirection.Down)]
	[InlineData(ExpandDirection.Up)]
	public void AtRest_MeasuresAndArrangesLikeAGrid(ExpandDirection direction)
	{
		// Arrange
		var rig = CreateRig(direction);
		rig.Content.Margin = new Thickness(4);

		// Act
		ConfigureSpacing(rig.ContentGrid);
		var stockHeader = new FixedHeightView(headerHeight);
		var stockContent = new FixedHeightView(contentHeight) { Margin = new Thickness(4) };
		var stockGrid = CreateStockGrid(direction, stockHeader, stockContent);
		ConfigureSpacing(stockGrid);

		var size = MeasureAndArrange(rig.ContentGrid, null);
		var stockSize = MeasureAndArrange(stockGrid, null);

		// Assert
		Assert.Equal(178, size.Height, precision);
		Assert.Equal(stockSize, size);
		Assert.Equal(stockHeader.Frame, rig.Header.Frame);
		Assert.Equal(stockContent.Frame, rig.Content.Frame);
		Assert.Equal(direction is ExpandDirection.Down ? new Rect(5, 5, 290, 30) : new Rect(5, 143, 290, 30), rig.Header.Frame);
	}

	[Theory]
	[InlineData(0, 30)]
	[InlineData(0.25, 60)]
	[InlineData(0.5, 90)]
	[InlineData(1, 150)]
	public void DuringATransition_MeasuresTheHeaderPlusTheShownPartOfTheContent(double fraction, double expectedHeight)
	{
		// Arrange
		var rig = CreateRig(ExpandDirection.Down);

		// Act
		rig.ContentGrid.StartTransition();
		rig.ContentGrid.ShownContentFraction = fraction;

		var size = Measure(rig.ContentGrid);

		// Assert
		Assert.Equal(expectedHeight, size.Height, precision);
	}

	[Fact]
	public void DirectionDown_KeepsTheHeaderAtTheTopAndTheContentAtFullHeight()
	{
		// Arrange
		var rig = CreateRig(ExpandDirection.Down);

		// Act
		rig.ContentGrid.StartTransition();
		rig.ContentGrid.ShownContentFraction = 0.5;

		var size = MeasureAndArrange(rig.ContentGrid, null);

		// Assert
		Assert.Equal(90, size.Height, precision);
		Assert.Equal(new Rect(0, 0, width, headerHeight), rig.Header.Frame);
		Assert.Equal(new Rect(0, headerHeight, width, contentHeight), rig.Content.Frame);
	}

	[Theory]
	[InlineData(0.25, null, 30, -90)]
	[InlineData(0.5, null, 60, -60)]
	[InlineData(0.5, 30d, 0, -120)]
	public void DirectionUp_KeepsTheHeaderAtTheBottomEdge(double fraction, double? arrangedHeight, double expectedHeaderTop, double expectedContentTop)
	{
		// Arrange
		var rig = CreateRig(ExpandDirection.Up);

		// Act
		rig.ContentGrid.StartTransition();
		rig.ContentGrid.ShownContentFraction = fraction;

		MeasureAndArrange(rig.ContentGrid, arrangedHeight);

		// Assert
		Assert.Equal(new Rect(0, expectedHeaderTop, width, headerHeight), rig.Header.Frame);
		Assert.Equal(new Rect(0, expectedContentTop, width, contentHeight), rig.Content.Frame);
	}

	[Theory]
	[InlineData(ExpandDirection.Down)]
	[InlineData(ExpandDirection.Up)]
	public void CollapsedContent_IsLeftOutWhateverTheFraction(ExpandDirection direction)
	{
		// Arrange
		var rig = CreateRig(direction);

		// Act
		// Assert
		Assert.Equal(150, Measure(rig.ContentGrid).Height, precision);

		// Act
		rig.ContentGrid.StartTransition();
		rig.Content.IsVisible = false;
		rig.ContentGrid.ShownContentFraction = 0.5;

		var size = Measure(rig.ContentGrid);

		// Assert
		Assert.Equal(headerHeight, size.Height, precision);
	}

	[Theory]
	[InlineData(ExpandDirection.Down)]
	[InlineData(ExpandDirection.Up)]
	public void FractionBelowZero_KeepsTheHeadersRow(ExpandDirection direction)
	{
		// Arrange
		var rig = CreateRig(direction);

		// Act
		rig.ContentGrid.StartTransition();
		rig.ContentGrid.ShownContentFraction = -0.2;

		var size = MeasureAndArrange(rig.ContentGrid, null);

		// Assert
		Assert.Equal(headerHeight, size.Height, precision);
		Assert.InRange(rig.Header.Frame.Top, -precision, precision);
		Assert.InRange(rig.Header.Frame.Bottom, headerHeight - precision, headerHeight + precision);
	}

	[Theory]
	[InlineData(ExpandDirection.Down, 174, 0, 30)]
	[InlineData(ExpandDirection.Up, 174, 144, 24)]
	public void FractionAboveOne_GrowsPastTheContentWithTheHeaderInside(ExpandDirection direction, double expectedHeight, double expectedHeaderTop, double expectedContentTop)
	{
		// Arrange
		var rig = CreateRig(direction);

		// Act
		rig.ContentGrid.StartTransition();
		rig.ContentGrid.ShownContentFraction = 1.2;

		var size = MeasureAndArrange(rig.ContentGrid, null);

		// Assert
		Assert.Equal(expectedHeight, size.Height, precision);
		Assert.Equal(expectedHeaderTop, rig.Header.Frame.Top, precision);
		Assert.Equal(expectedContentTop, rig.Content.Frame.Top, precision);
	}

	[Fact]
	public void FractionChange_InvalidatesTheMeasureOfTheLayoutAndTheExpander()
	{
		// Arrange
		var rig = CreateRig(ExpandDirection.Down);

		// Act
		rig.ContentGrid.StartTransition();
		var layoutInvalidations = 0;
		var expanderInvalidations = 0;
		rig.ContentGrid.MeasureInvalidated += (_, _) => layoutInvalidations++;
		rig.Expander.MeasureInvalidated += (_, _) => expanderInvalidations++;

		rig.ContentGrid.ShownContentFraction = 0.5;

		// Assert
		Assert.Equal(1, layoutInvalidations);
		Assert.Equal(1, expanderInvalidations);
	}

	[Fact]
	public void EndTransition_WithoutATransition_ChangesNothingAndAsksForNoMeasure()
	{
		// Arrange
		var rig = CreateRig(ExpandDirection.Down);
		var layoutInvalidations = 0;
		rig.ContentGrid.MeasureInvalidated += (_, _) => layoutInvalidations++;

		// Act
		rig.ContentGrid.EndTransition();

		// Assert
		AssertTheLayoutIsAtRest(rig.ContentGrid);
		Assert.Equal(0, layoutInvalidations);
	}

	[Theory]
	[InlineData(ExpandDirection.Down)]
	[InlineData(ExpandDirection.Up)]
	public void TogglingWithoutAController_NeverTouchesTheLayoutsValuesAndInvalidatesLikeAStockGrid(ExpandDirection direction)
	{
		// Arrange
		var rig = CreateRig(direction);

		// Act
		rig.Expander.IsExpanded = false;
		var stockHeader = new FixedHeightView(headerHeight);
		var stockContent = new FixedHeightView(contentHeight) { IsVisible = false };
		var stockGrid = CreateStockGrid(direction, stockHeader, stockContent);
		var layoutInvalidations = 0;
		var stockGridInvalidations = 0;
		rig.ContentGrid.MeasureInvalidated += (_, _) => layoutInvalidations++;
		stockGrid.MeasureInvalidated += (_, _) => stockGridInvalidations++;

		// Assert
		for (var toggle = 0; toggle < 10; toggle++)
		{
			rig.Expander.IsExpanded = !rig.Expander.IsExpanded;
			stockContent.IsVisible = rig.Expander.IsExpanded;

			AssertTheLayoutIsAtRest(rig.ContentGrid);
			Assert.Equal(stockGridInvalidations, layoutInvalidations);
		}

		Assert.True(layoutInvalidations > 0);
	}

	[Fact]
	public void TransitionValues_AreClearedSoThatTheDefaultsApplyAgain()
	{
		// Arrange
		var rig = CreateRig(ExpandDirection.Down);

		// Act
		rig.ContentGrid.StartTransition();
		rig.ContentGrid.ShownContentFraction = 0.5;

		// Assert
		AssertTheTransitionValues(rig.ContentGrid);

		// Act
		rig.ContentGrid.EndTransition();

		// Assert
		AssertTheLayoutIsAtRest(rig.ContentGrid);
		Assert.Equal(LayoutOptions.Fill, rig.ContentGrid.VerticalOptions);
		Assert.False(rig.ContentGrid.IsClippedToBounds);
		Assert.Equal(1, rig.ContentGrid.ShownContentFraction);
	}

	[Fact]
	public void TransitionValues_AreClearedSoThatAGridStyleForDerivedTypesAppliesAgain()
	{
		// Act
		Application.Current!.Resources.Add(new Style(typeof(Grid))
		{
			ApplyToDerivedTypes = true,
			Setters =
			{
				new Setter { Property = View.VerticalOptionsProperty, Value = LayoutOptions.End },
				new Setter { Property = Layout.IsClippedToBoundsProperty, Value = true }
			}
		});
		var rig = CreateRig(ExpandDirection.Down);
		Application.Current.Windows[0].Page = new ContentPage { Content = rig.Expander };

		rig.ContentGrid.StartTransition();

		// Assert
		AssertTheTransitionValues(rig.ContentGrid);

		// Act
		rig.ContentGrid.EndTransition();

		// Assert
		Assert.False(rig.ContentGrid.IsInTransition);
		Assert.False(rig.ContentGrid.IsSet(Maui.Views.Expander.ExpanderLayout.ShownContentFractionProperty));
		Assert.Equal(LayoutOptions.End, rig.ContentGrid.VerticalOptions);
		Assert.True(rig.ContentGrid.IsClippedToBounds);
	}

	[Fact]
	public void HeaderAndContent_AreChildrenOfTheExpandersOwnGrid()
	{
		// Arrange
		var rig = CreateRig(ExpandDirection.Down);

		// Act
		// Assert
		AssertTheGridHolds(rig, rig.Content);

		// Act
		rig.ContentGrid.StartTransition();

		// Assert
		AssertTheGridHolds(rig, rig.Content);

		// Act
		rig.ContentGrid.EndTransition();

		// Assert
		AssertTheGridHolds(rig, rig.Content);
	}

	[Theory]
	[InlineData(ExpandDirection.Down, false)]
	[InlineData(ExpandDirection.Down, true)]
	[InlineData(ExpandDirection.Up, false)]
	[InlineData(ExpandDirection.Up, true)]
	public void ContentSwappedAToBToA_KeepsOneAInTheGrid(ExpandDirection direction, bool isExpanded)
	{
		// Arrange
		var rig = CreateRig(direction);

		// Act
		rig.Expander.IsExpanded = isExpanded;
		var contentA = rig.Content;
		var contentB = new FixedHeightView(contentHeight);

		// Assert
		for (var pass = 0; pass < 2; pass++)
		{
			rig.Expander.Content = contentB;
			rig.Expander.Content = contentA;

			AssertTheGridHolds(rig, contentA);
			Assert.Null(contentB.Parent);
			Assert.Equal(direction is ExpandDirection.Down ? 1 : 0, Grid.GetRow(contentA));
			Assert.Equal(isExpanded, contentA.IsVisible);

			rig.ContentGrid.StartTransition();
		}

		// Act
		rig.Expander.Content = contentB;
		rig.Expander.Content = contentA;

		// Assert
		AssertTheGridHolds(rig, contentA);
		Assert.Null(contentB.Parent);
	}

	[Fact]
	public void ContentSetToNull_RemovesTheOldContentFromTheGrid()
	{
		// Arrange
		var rig = CreateRig(ExpandDirection.Down);

		// Act
		rig.Expander.SetValue(Maui.Views.Expander.ContentProperty, null);

		// Assert
		Assert.Null(rig.Content.Parent);
		Assert.Same(rig.Header, Assert.Single(rig.ContentGrid.Children));
	}

	static void AssertTheTransitionValues(Maui.Views.Expander.ExpanderLayout layout)
	{
		Assert.True(layout.IsInTransition);
		Assert.Equal(LayoutOptions.Start, layout.VerticalOptions);
		Assert.True(layout.IsClippedToBounds);
	}

	static void AssertTheLayoutIsAtRest(Maui.Views.Expander.ExpanderLayout layout)
	{
		Assert.False(layout.IsInTransition);
		Assert.False(layout.IsSet(Maui.Views.Expander.ExpanderLayout.ShownContentFractionProperty));
		Assert.False(layout.IsSet(View.VerticalOptionsProperty));
		Assert.False(layout.IsSet(Layout.IsClippedToBoundsProperty));
	}

	static void AssertTheGridHolds(Rig rig, View content)
	{
		Assert.Equal(2, rig.ContentGrid.Children.Count);
		Assert.Contains(rig.Header, rig.ContentGrid.Children);
		Assert.Contains(content, rig.ContentGrid.Children);
		Assert.Same(rig.ContentGrid, content.Parent);
		Assert.Same(rig.ContentGrid, rig.Header.Parent);
		Assert.Same(rig.ContentGrid, ((ContentView)rig.Expander).Content);
	}

	static void ConfigureSpacing(Grid grid)
	{
		grid.RowSpacing = 10;
		grid.Padding = new Thickness(5);
	}

	static Grid CreateStockGrid(ExpandDirection direction, View header, View content)
	{
		var grid = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto)
			}
		};
		grid.Add(header);
		grid.Add(content);
		grid.SetRow(header, direction is ExpandDirection.Down ? 0 : 1);
		grid.SetRow(content, direction is ExpandDirection.Down ? 1 : 0);

		return grid;
	}

	static Rig CreateRig(ExpandDirection direction)
	{
		var header = new FixedHeightView(headerHeight);
		var content = new FixedHeightView(contentHeight);
		var expander = new Maui.Views.Expander
		{
			Direction = direction,
			IsExpanded = true,
			Header = header,
			Content = content
		};

		return new Rig(expander, header, content);
	}

	static Size Measure(IView layout) => ((ICrossPlatformLayout)layout).CrossPlatformMeasure(width, double.PositiveInfinity);

	static Size MeasureAndArrange(IView layout, double? arrangedHeight)
	{
		var crossPlatformLayout = (ICrossPlatformLayout)layout;
		var measuredSize = crossPlatformLayout.CrossPlatformMeasure(width, double.PositiveInfinity);

		return crossPlatformLayout.CrossPlatformArrange(new Rect(0, 0, width, arrangedHeight ?? measuredSize.Height));
	}

	sealed record Rig(Maui.Views.Expander Expander, FixedHeightView Header, FixedHeightView Content)
	{
		public Maui.Views.Expander.ExpanderLayout ContentGrid => Expander.ContentGrid;
	}
}