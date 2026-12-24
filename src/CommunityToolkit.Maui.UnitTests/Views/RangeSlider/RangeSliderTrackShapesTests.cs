using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class RangeSliderTrackShapesTests : BaseTest
{
	[Theory]
	[InlineData(null, null, null, null, 4, null, 4, 4, 2, 2)]
	[InlineData(null, null, null, null, 4, 0d, 4, 4, 2, 0)]
	[InlineData(null, null, null, null, 16, 2d, 16, 16, 8, 2)]
	[InlineData(8d, null, null, null, 4, null, 8, 8, 4, 4)]
	[InlineData(8d, null, null, null, 16, 2d, 8, 8, 4, 2)]
	[InlineData(null, 10d, null, null, 4, null, 4, 10, 2, 5)]
	[InlineData(14d, 10d, 7d, 5d, 4, null, 14, 10, 7, 5)]
	[InlineData(14d, 10d, 7d, null, 16, 2d, 14, 10, 7, 5)]
	[InlineData(14d, 10d, null, 3d, 4, null, 14, 10, 7, 3)]
	public void MissingSizes_FallBackToTheTrackThenToThePlatform(
		double? trackThickness, double? selectedRangeThickness, double? trackCornerRadius, double? selectedRangeCornerRadius, double nativeTrackThickness, double? nativeSelectedRangeCornerRadius,
		double expectedTrackThickness, double expectedSelectedRangeThickness, double expectedTrackCornerRadius, double expectedSelectedRangeCornerRadius)
	{
		// Act
		var shapes = new RangeSliderTrackShapes(trackThickness, selectedRangeThickness, trackCornerRadius, selectedRangeCornerRadius, nativeTrackThickness, nativeSelectedRangeCornerRadius);

		// Assert
		shapes.TrackThickness.Should().Be(expectedTrackThickness);
		shapes.SelectedRangeThickness.Should().Be(expectedSelectedRangeThickness);
		shapes.LargestThickness.Should().Be(Math.Max(expectedTrackThickness, expectedSelectedRangeThickness));
		shapes.TrackCornerRadius.Should().Be(expectedTrackCornerRadius);
		shapes.SelectedRangeCornerRadius.Should().Be(expectedSelectedRangeCornerRadius);
	}

	[Fact]
	public void Create_ReadsEachSizeFromTheRangeSlider()
	{
		// Arrange
		var rangeSlider = new RangeSlider
		{
			TrackThickness = 14,
			SelectedRangeThickness = 10,
			TrackCornerRadius = 6,
			SelectedRangeCornerRadius = 3,
		};

		// Act
		var shapes = RangeSliderTrackShapes.Create(rangeSlider, nativeTrackThickness: 4);

		// Assert
		shapes.Should().Be(new RangeSliderTrackShapes(14, 10, 6, 3, nativeTrackThickness: 4));
	}

	[Fact]
	public void Create_WithoutSizes_KeepsThePlatformsSizes()
	{
		// Act
		var shapes = RangeSliderTrackShapes.Create(new RangeSlider(), nativeTrackThickness: 16, nativeSelectedRangeCornerRadius: 2);

		// Assert
		shapes.Should().Be(new RangeSliderTrackShapes(null, null, null, null, nativeTrackThickness: 16, nativeSelectedRangeCornerRadius: 2));
	}

	[Theory]
	[InlineData(8d, null, 0d, null, 16, 2d, 8, 8, 0, 0)]
	[InlineData(8d, null, 0d, 4d, 16, 2d, 8, 8, 0, 4)]
	[InlineData(8d, null, 100d, 100d, 4, null, 8, 8, 4, 4)]
	[InlineData(0d, 6d, null, null, 4, 0d, 0, 6, 0, 0)]
	[InlineData(0d, null, null, null, 4, null, 0, 0, 0, 0)]
	public void CornerRadius_IsAtMostHalfOfTheThickness(
		double? trackThickness, double? selectedRangeThickness, double? trackCornerRadius, double? selectedRangeCornerRadius, double nativeTrackThickness, double? nativeSelectedRangeCornerRadius,
		double expectedTrackThickness, double expectedSelectedRangeThickness, double expectedTrackCornerRadius, double expectedSelectedRangeCornerRadius)
	{
		// Act
		var shapes = new RangeSliderTrackShapes(trackThickness, selectedRangeThickness, trackCornerRadius, selectedRangeCornerRadius, nativeTrackThickness, nativeSelectedRangeCornerRadius);

		// Assert
		shapes.TrackThickness.Should().Be(expectedTrackThickness);
		shapes.SelectedRangeThickness.Should().Be(expectedSelectedRangeThickness);
		shapes.TrackCornerRadius.Should().Be(expectedTrackCornerRadius);
		shapes.SelectedRangeCornerRadius.Should().Be(expectedSelectedRangeCornerRadius);
	}
}