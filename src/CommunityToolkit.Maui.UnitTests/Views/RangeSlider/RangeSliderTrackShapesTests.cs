using CommunityToolkit.Maui.Core.Views;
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
		double? trackThickness, double? selectedTrackThickness, double? trackCornerRadius, double? selectedTrackCornerRadius, double nativeTrackThickness, double? nativeSelectedTrackCornerRadius,
		double expectedTrackThickness, double expectedSelectedTrackThickness, double expectedTrackCornerRadius, double expectedSelectedTrackCornerRadius)
	{
		// Act
		var shapes = new RangeSliderTrackShapes(trackThickness, selectedTrackThickness, trackCornerRadius, selectedTrackCornerRadius, nativeTrackThickness, nativeSelectedTrackCornerRadius);

		// Assert
		shapes.TrackThickness.Should().Be(expectedTrackThickness);
		shapes.SelectedTrackThickness.Should().Be(expectedSelectedTrackThickness);
		shapes.LargestThickness.Should().Be(Math.Max(expectedTrackThickness, expectedSelectedTrackThickness));
		shapes.TrackCornerRadius.Should().Be(expectedTrackCornerRadius);
		shapes.SelectedTrackCornerRadius.Should().Be(expectedSelectedTrackCornerRadius);
	}

	[Theory]
	[InlineData(8d, null, 0d, null, 16, 2d, 8, 8, 0, 0)]
	[InlineData(8d, null, 0d, 4d, 16, 2d, 8, 8, 0, 4)]
	[InlineData(8d, null, 100d, 100d, 4, null, 8, 8, 4, 4)]
	[InlineData(0d, 6d, null, null, 4, 0d, 0, 6, 0, 0)]
	[InlineData(0d, null, null, null, 4, null, 0, 0, 0, 0)]
	public void CornerRadius_IsAtMostHalfOfTheThickness(
		double? trackThickness, double? selectedTrackThickness, double? trackCornerRadius, double? selectedTrackCornerRadius, double nativeTrackThickness, double? nativeSelectedTrackCornerRadius,
		double expectedTrackThickness, double expectedSelectedTrackThickness, double expectedTrackCornerRadius, double expectedSelectedTrackCornerRadius)
	{
		// Act
		var shapes = new RangeSliderTrackShapes(trackThickness, selectedTrackThickness, trackCornerRadius, selectedTrackCornerRadius, nativeTrackThickness, nativeSelectedTrackCornerRadius);

		// Assert
		shapes.TrackThickness.Should().Be(expectedTrackThickness);
		shapes.SelectedTrackThickness.Should().Be(expectedSelectedTrackThickness);
		shapes.TrackCornerRadius.Should().Be(expectedTrackCornerRadius);
		shapes.SelectedTrackCornerRadius.Should().Be(expectedSelectedTrackCornerRadius);
	}
}