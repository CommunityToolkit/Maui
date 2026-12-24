using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using CommunityToolkit.Maui.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class RangeSliderUserInputTests : BaseViewTest
{
	readonly RangeSliderUserInput userInput = new();
	readonly List<string> log = [];

	[Theory]
	[InlineData((int)RangeSliderThumb.Lower, 40, 40, 75)]
	[InlineData((int)RangeSliderThumb.Upper, 60, 25, 60)]
	public void MovingAThumb_WritesOnlyThatValue(int thumb, double value, double expectedLowerValue, double expectedUpperValue)
	{
		// Arrange
		var rangeSlider = CreateRangeSlider(25, 75);

		// Act
		userInput.MoveThumb(rangeSlider, (RangeSliderThumb)thumb, value);

		// Assert
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((expectedLowerValue, expectedUpperValue));
		log.Should().ContainSingle();
	}

	[Theory]
	[InlineData((int)RangeSliderThumb.Lower, 25, 400, 40, "Upper 400 -> 100", "Lower 25 -> 40")]
	[InlineData((int)RangeSliderThumb.Upper, -20, 75, 60, "Lower -20 -> 0", "Upper 75 -> 60")]
	public void MovingAThumb_FirstCorrectsTheOtherValueThatCouldNotBeShown(int thumb, double lowerValue, double upperValue, double value, string expectedFirstChange, string expectedSecondChange)
	{
		// Arrange
		var rangeSlider = CreateRangeSlider(lowerValue, upperValue);

		// Act
		userInput.MoveThumb(rangeSlider, (RangeSliderThumb)thumb, value);

		// Assert
		log.Should().Equal(expectedFirstChange, expectedSecondChange);
	}

	[Theory]
	[InlineData(12, 75, 5, (int)RangeSliderThumb.Upper, 76)]
	[InlineData(25, 400, null, (int)RangeSliderThumb.Lower, 25)]
	[InlineData(double.NaN, 75, null, (int)RangeSliderThumb.Lower, 0)]
	[InlineData(-20, 150, null, (int)RangeSliderThumb.Upper, 100)]
	[InlineData(12, 13, 5, (int)RangeSliderThumb.Lower, 12)]
	[InlineData(12, 13, 5, (int)RangeSliderThumb.Upper, 13)]
	public void MoveThatChangesNothing_WritesNothing(double lowerValue, double upperValue, int? stepSize, int thumb, double value)
	{
		// Arrange
		var rangeSlider = CreateRangeSlider(lowerValue, upperValue);
		rangeSlider.StepSize = stepSize;

		// Act
		userInput.MoveThumb(rangeSlider, (RangeSliderThumb)thumb, value);

		// Assert
		rangeSlider.LowerValue.Should().Be(lowerValue);
		rangeSlider.UpperValue.Should().Be(upperValue);
		log.Should().BeEmpty();
	}

	[Theory]
	[InlineData(100, 100, true)]
	[InlineData(100, 0, true)]
	[InlineData(0, 100, false)]
	public void EmptyRangeOrDisabled_WritesNothing(double minimum, double maximum, bool isEnabled)
	{
		// Arrange
		var rangeSlider = CreateRangeSlider(25, 75);
		rangeSlider.Minimum = minimum;
		rangeSlider.Maximum = maximum;
		rangeSlider.IsEnabled = isEnabled;

		// Act
		userInput.MoveThumb(rangeSlider, RangeSliderThumb.Lower, 40);

		// Assert
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((25, 75));
		log.Should().BeEmpty();
	}

	[Fact]
	public void StartWithoutEnd_AndEndWithoutStart_AreIgnored()
	{
		// Arrange
		var rangeSlider = CreateRangeSlider(25, 75);
		rangeSlider.DragStarted += (_, _) => log.Add("Started");
		rangeSlider.DragCompleted += (_, _) => log.Add("Completed");

		// Act
		userInput.CompleteDrag(rangeSlider);
		userInput.CancelDrag(rangeSlider);
		userInput.StartDrag(rangeSlider);
		userInput.StartDrag(rangeSlider);
		var isDraggingAfterStart = userInput.IsDragging;
		userInput.CompleteDrag(rangeSlider);
		userInput.CompleteDrag(rangeSlider);

		// Assert
		isDraggingAfterStart.Should().BeTrue();
		userInput.IsDragging.Should().BeFalse();
		log.Should().Equal("Started", "Completed");
	}

	[Fact]
	public void CanceledDrag_RestoresBothValues()
	{
		// Arrange
		var rangeSlider = CreateRangeSlider(25, 400);
		rangeSlider.DragCompleted += (_, _) => log.Add("Completed");
		userInput.StartDrag(rangeSlider);
		userInput.MoveThumb(rangeSlider, RangeSliderThumb.Lower, 40);
		log.Clear();

		// Act
		userInput.CancelDrag(rangeSlider);

		// Assert
		(rangeSlider.LowerValue, rangeSlider.UpperValue).Should().Be((25, 400));
		log.Should().Equal("Lower 40 -> 25", "Upper 100 -> 400", "Completed");
	}

	[Fact]
	public void CanceledTap_LeavesUnsetValuesFollowingTheRange()
	{
		// Arrange
		var rangeSlider = new RangeSlider();
		userInput.StartDrag(rangeSlider);

		// Act
		userInput.CancelDrag(rangeSlider);
		rangeSlider.Maximum = 500;

		// Assert
		rangeSlider.UpperValue.Should().Be(500);
	}

	[Fact]
	public void WritingValues_IsReportedWhileTheAppHandlesTheChange()
	{
		// Arrange
		var rangeSlider = CreateRangeSlider(25, 75);
		List<bool> isWritingValues = [];
		rangeSlider.LowerValueChanged += (_, _) => isWritingValues.Add(userInput.IsWritingValues);

		// Act
		userInput.StartDrag(rangeSlider);
		userInput.MoveThumb(rangeSlider, RangeSliderThumb.Lower, 40);
		userInput.CancelDrag(rangeSlider);

		// Assert
		isWritingValues.Should().Equal(true, true);
		userInput.IsWritingValues.Should().BeFalse();
	}

	[Fact]
	public void HandlerThatCorrectsAValue_Wins()
	{
		// Arrange
		var rangeSlider = CreateRangeSlider(25, 75);
		rangeSlider.LowerValueChanged += (_, e) => rangeSlider.LowerValue = Math.Min(e.NewValue, rangeSlider.UpperValue - 10);

		// Act
		userInput.MoveThumb(rangeSlider, RangeSliderThumb.Lower, 75);

		// Assert
		rangeSlider.LowerValue.Should().Be(65);
	}

	RangeSlider CreateRangeSlider(double lowerValue, double upperValue)
	{
		var rangeSlider = new RangeSlider
		{
			Maximum = 100,
			LowerValue = lowerValue,
			UpperValue = upperValue
		};
		rangeSlider.LowerValueChanged += (_, e) => log.Add(FormattableString.Invariant($"Lower {e.OldValue} -> {e.NewValue}"));
		rangeSlider.UpperValueChanged += (_, e) => log.Add(FormattableString.Invariant($"Upper {e.OldValue} -> {e.NewValue}"));

		return rangeSlider;
	}
}