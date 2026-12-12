using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

// An Expander without a controller must size and place its header and content exactly as v17's Grid of two Auto rows did.
// Without a handler a ContentView measures zero, so the Grids are compared; the device tests compare the Expander itself, with its Padding and Margin
public class ExpanderLayoutParityTests : BaseViewTest
{
	const double headerHeight = 30;
	const double contentHeight = 120;
	const double width = 300;
	const double taller = 400;
	const double precision = 0.000001;

	public enum LayoutSpacing
	{
		None = 0,
		RowSpacing = 1,
		Padding = 2,
		HeaderMargin = 3,
		ContentMargin = 4,
		All = 5
	}

	public static TheoryData<ExpandDirection, bool, int, LayoutSpacing> Rows { get; } = BuildRows();

	[Theory]
	[MemberData(nameof(Rows))]
	public void WithoutAController_MeasuresAndArrangesLikeV17sGrid(ExpandDirection direction, bool isExpandedAtStart, int toggleCount, LayoutSpacing spacing)
	{
		// Arrange
		var header = new FixedHeightView(headerHeight);
		var content = new FixedHeightView(contentHeight);
		var expander = new Maui.Views.Expander { Direction = direction, IsExpanded = isExpandedAtStart, Header = header, Content = content };
		var v17Header = new FixedHeightView(headerHeight);
		var v17Content = new FixedHeightView(contentHeight) { IsVisible = isExpandedAtStart };
		var v17Grid = CreateV17Grid(direction, v17Header, v17Content);

		// Act
		ApplyTheSameSpacing(spacing, expander.ContentGrid, header, content, v17Grid, v17Header, v17Content);

		// Assert
		AssertTheSameLayout(expander.ContentGrid, header, content, v17Grid, v17Header, v17Content);

		for (var toggle = 0; toggle < toggleCount; toggle++)
		{
			expander.IsExpanded = !expander.IsExpanded;
			v17Content.IsVisible = expander.IsExpanded;

			AssertTheSameLayout(expander.ContentGrid, header, content, v17Grid, v17Header, v17Content);
		}
	}

	static void AssertTheSameLayout(Grid layout, View header, View content, Grid v17Grid, View v17Header, View v17Content)
	{
		var size = Measure(layout);
		var v17Size = Measure(v17Grid);

		Assert.True(v17Size.Height >= headerHeight);
		Assert.Equal(v17Size.Width, size.Width, precision);
		Assert.Equal(v17Size.Height, size.Height, precision);

		foreach (var arrangedHeight in new[] { size.Height, taller })
		{
			Arrange(layout, arrangedHeight);
			Arrange(v17Grid, arrangedHeight);

			Assert.Equal(v17Header.Frame, header.Frame);
			Assert.Equal(v17Content.Frame, content.Frame);
		}
	}

	static void ApplyTheSameSpacing(LayoutSpacing spacing, Grid layout, View header, View content, Grid v17Grid, View v17Header, View v17Content)
	{
		switch (spacing)
		{
			case LayoutSpacing.RowSpacing:
				layout.RowSpacing = v17Grid.RowSpacing = 10;
				break;

			case LayoutSpacing.Padding:
				layout.Padding = v17Grid.Padding = new Thickness(5, 7, 9, 11);
				break;

			case LayoutSpacing.HeaderMargin:
				header.Margin = v17Header.Margin = new Thickness(2, 3, 4, 5);
				break;

			case LayoutSpacing.ContentMargin:
				content.Margin = v17Content.Margin = new Thickness(4, 6, 8, 10);
				break;

			case LayoutSpacing.All:
				layout.RowSpacing = v17Grid.RowSpacing = 10;
				layout.Padding = v17Grid.Padding = new Thickness(5);
				header.Margin = v17Header.Margin = new Thickness(2);
				content.Margin = v17Content.Margin = new Thickness(4);
				break;
		}
	}

	static Grid CreateV17Grid(ExpandDirection direction, View header, View content)
	{
		var grid = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto)
			}
		};
		grid.Background = grid.BackgroundColor = null;
		grid.Add(header);
		grid.Add(content);
		grid.SetRow(header, direction is ExpandDirection.Down ? 0 : 1);
		grid.SetRow(content, direction is ExpandDirection.Down ? 1 : 0);

		return grid;
	}

	static Size Measure(IView view) => ((ICrossPlatformLayout)view).CrossPlatformMeasure(width, double.PositiveInfinity);

	static void Arrange(IView view, double height) => ((ICrossPlatformLayout)view).CrossPlatformArrange(new Rect(0, 0, width, height));

	static TheoryData<ExpandDirection, bool, int, LayoutSpacing> BuildRows()
	{
		var rows = new TheoryData<ExpandDirection, bool, int, LayoutSpacing>();

		foreach (var direction in new[] { ExpandDirection.Down, ExpandDirection.Up })
		{
			foreach (var isExpandedAtStart in new[] { false, true })
			{
				foreach (var toggleCount in new[] { 0, 1, 2, 5 })
				{
					foreach (var spacing in Enum.GetValues<LayoutSpacing>())
					{
						rows.Add(direction, isExpandedAtStart, toggleCount, spacing);
					}
				}
			}
		}

		return rows;
	}
}