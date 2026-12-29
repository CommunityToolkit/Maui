using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class RangeSliderDragTests : BaseTest
{
	const double thumbRadius = 0.05;
	const double precision = 1e-12;

	[Theory]
	[InlineData(0.25, 0.75, 0.1, (int)RangeSliderThumb.Lower)]
	[InlineData(0.25, 0.75, 0.4, (int)RangeSliderThumb.Lower)]
	[InlineData(0.25, 0.75, 0.5, (int)RangeSliderThumb.Lower)]
	[InlineData(0.25, 0.75, 0.6, (int)RangeSliderThumb.Upper)]
	[InlineData(0.25, 0.75, 0.9, (int)RangeSliderThumb.Upper)]
	[InlineData(0.3, 0.7, 0.5, (int)RangeSliderThumb.Lower)]
	[InlineData(0.5, 0.5, 0.2, (int)RangeSliderThumb.Lower)]
	[InlineData(0.5, 0.5, 0.8, (int)RangeSliderThumb.Upper)]
	public void PressOnTheTrack_MovesTheNearestThumbThere(double lowerPosition, double upperPosition, double pressedPosition, int expectedThumb)
	{
		// Arrange
		var drag = new RangeSliderDrag(pressedPosition, lowerPosition, upperPosition, thumbRadius);

		// Act
		var isMoving = drag.TryGetThumbPosition(pressedPosition, out var thumbPosition);

		// Assert
		isMoving.Should().BeTrue();
		thumbPosition.Should().Be(new RangeSliderThumbPosition((RangeSliderThumb)expectedThumb, pressedPosition));
		drag.Thumb.Should().Be((RangeSliderThumb)expectedThumb);
	}

	[Theory]
	[InlineData(0.28, (int)RangeSliderThumb.Lower, 0.25)]
	[InlineData(0.72, (int)RangeSliderThumb.Upper, 0.75)]
	public void PressOnAThumb_MovesNothingUntilThePointerMoves(double pressedPosition, int expectedThumb, double thumbCenter)
	{
		// Arrange
		var drag = new RangeSliderDrag(pressedPosition, 0.25, 0.75, thumbRadius);

		// Act
		var isMovingAtPress = drag.TryGetThumbPosition(pressedPosition, out _);

		// Assert
		isMovingAtPress.Should().BeFalse();
		drag.Thumb.Should().Be((RangeSliderThumb)expectedThumb);

		// Act
		var isMovingAfterTheMove = drag.TryGetThumbPosition(pressedPosition + 0.1, out var movedPosition);
		var isMovingBackAtPress = drag.TryGetThumbPosition(pressedPosition, out var returnedPosition);

		// Assert
		isMovingAfterTheMove.Should().BeTrue();
		movedPosition.Position.Should().BeApproximately(thumbCenter + 0.1, precision);
		isMovingBackAtPress.Should().BeTrue();
		returnedPosition.Position.Should().BeApproximately(thumbCenter, precision);
	}

	[Theory]
	[InlineData(0.5, 0.4, (int)RangeSliderThumb.Lower, 0.4)]
	[InlineData(0.5, 0.6, (int)RangeSliderThumb.Upper, 0.6)]
	[InlineData(0.52, 0.42, (int)RangeSliderThumb.Lower, 0.4)]
	[InlineData(0.52, 0.62, (int)RangeSliderThumb.Upper, 0.6)]
	public void ThumbsAtOnePlace_FirstMovementPicksTheThumb(double pressedPosition, double pointerPosition, int expectedThumb, double expectedPosition)
	{
		// Arrange
		var drag = new RangeSliderDrag(pressedPosition, 0.5, 0.5, thumbRadius);

		// Act
		var isMovingAtPress = drag.TryGetThumbPosition(pressedPosition, out _);

		// Assert
		isMovingAtPress.Should().BeFalse();
		drag.Thumb.Should().BeNull();

		// Act
		var isMoving = drag.TryGetThumbPosition(pointerPosition, out var thumbPosition);

		// Assert
		isMoving.Should().BeTrue();
		drag.Thumb.Should().Be((RangeSliderThumb)expectedThumb);
		thumbPosition.Thumb.Should().Be((RangeSliderThumb)expectedThumb);
		thumbPosition.Position.Should().BeApproximately(expectedPosition, precision);
	}

	[Theory]
	[InlineData(0.499, 0.7, (int)RangeSliderThumb.Upper)]
	[InlineData(0.501, 0.3, (int)RangeSliderThumb.Lower)]
	public void ThumbsAtOnePlace_TremblingFingerPicksNoThumb(double tremblingPosition, double pointerPosition, int expectedThumb)
	{
		// Arrange
		var drag = new RangeSliderDrag(0.5, 0.5, 0.5, thumbRadius);

		// Act
		var didTremblingMoveAThumb = drag.TryGetThumbPosition(tremblingPosition, out _);
		var thumbAfterTrembling = drag.Thumb;
		var didDragMoveAThumb = drag.TryGetThumbPosition(pointerPosition, out var thumbPosition);

		// Assert
		didTremblingMoveAThumb.Should().BeFalse();
		thumbAfterTrembling.Should().BeNull();
		didDragMoveAThumb.Should().BeTrue();
		thumbPosition.Should().Be(new RangeSliderThumbPosition((RangeSliderThumb)expectedThumb, pointerPosition));
	}

	[Fact]
	public void PressOnThumbsLessThanTheToleranceApart_PicksNoThumbUntilThePointerMoves()
	{
		// Arrange
		var drag = new RangeSliderDrag(0.5, 0.5, 0.5000001, thumbRadius);

		// Act
		var isMovingAtPress = drag.TryGetThumbPosition(0.5, out _);

		// Assert
		isMovingAtPress.Should().BeFalse();
		drag.Thumb.Should().BeNull();
	}

	[Theory]
	[InlineData(0, 0.01, 0, 0.21, (int)RangeSliderThumb.Upper, 0.2)]
	[InlineData(1, 0.99, 1, 0.79, (int)RangeSliderThumb.Lower, 0.8)]
	public void ThumbsAtOneEnd_OnlyTheThumbThatCanMoveIsPicked(double thumbsPosition, double pressedPosition, double wrongWayPosition, double rightWayPosition, int expectedThumb, double expectedPosition)
	{
		// Arrange
		var drag = new RangeSliderDrag(pressedPosition, thumbsPosition, thumbsPosition, thumbRadius);

		// Act
		var isMovingTheWrongWay = drag.TryGetThumbPosition(wrongWayPosition, out _);

		// Assert
		isMovingTheWrongWay.Should().BeFalse();
		drag.Thumb.Should().BeNull();

		// Act
		var isMovingBack = drag.TryGetThumbPosition(rightWayPosition, out var thumbPosition);

		// Assert
		isMovingBack.Should().BeTrue();
		thumbPosition.Thumb.Should().Be((RangeSliderThumb)expectedThumb);
		thumbPosition.Position.Should().BeApproximately(expectedPosition, precision);
	}

	[Theory]
	[InlineData(0.25, 0.75, 0.25, 0.3, 0.9, (int)RangeSliderThumb.Lower)]
	[InlineData(0.25, 0.75, 0.75, 0.7, 0.1, (int)RangeSliderThumb.Upper)]
	[InlineData(0.5, 0.5, 0.5, 0.4, 0.8, (int)RangeSliderThumb.Lower)]
	public void ChosenThumb_StaysChosen(double lowerPosition, double upperPosition, double pressedPosition, double firstPosition, double passingPosition, int expectedThumb)
	{
		// Arrange
		var drag = new RangeSliderDrag(pressedPosition, lowerPosition, upperPosition, thumbRadius);
		drag.TryGetThumbPosition(firstPosition, out _);

		// Act
		var isMoving = drag.TryGetThumbPosition(passingPosition, out var thumbPosition);

		// Assert
		isMoving.Should().BeTrue();
		thumbPosition.Thumb.Should().Be((RangeSliderThumb)expectedThumb);
		thumbPosition.Position.Should().BeApproximately(passingPosition, precision);
	}

	[Theory]
	[InlineData(-0.5, 0)]
	[InlineData(1.5, 1)]
	public void PointerBeyondTheTrack_KeepsTheThumbOnIt(double pointerPosition, double expectedPosition)
	{
		// Arrange
		var drag = new RangeSliderDrag(0.25, 0.25, 0.75, thumbRadius);

		// Act
		drag.TryGetThumbPosition(pointerPosition, out var thumbPosition);

		// Assert
		thumbPosition.Position.Should().Be(expectedPosition);
	}
}