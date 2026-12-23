using System.Globalization;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Views;
using FluentAssertions;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Views;

public class RangeSliderValuesTests : BaseTest
{
	public static TheoryData<double, double, double, double[]> Stops => new()
	{
		{ 0, 10, 3, [0, 3, 6, 9, 10] },
		{ 0, 1020, 50, [.. Enumerable.Range(0, 21).Select(static index => index * 50d), 1020] },
		{ 1, 10, 2, [1, 3, 5, 7, 9, 10] },
		{ 0, 1, 0.1, [0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1] },
		{ 0, 5, 10, [0, 5] },
		{ 0, 1, 0.3333333, [0, 0.3333333, 0.6666666, 1] }
	};

	[Theory]
	[InlineData(0, 100, null, 25, 75, 25, 75)]
	[InlineData(0, 100, null, 25, 400, 25, 100)]
	[InlineData(50, 200, null, 25, 175, 50, 175)]
	[InlineData(0, 500, null, 300, 200, 200, 200)]
	[InlineData(0, 100, null, 150, -20, 0, 0)]
	[InlineData(0, 100, 5d, 12, 75, 12, 75)]
	[InlineData(0, 500, null, 100, double.PositiveInfinity, 100, 500)]
	[InlineData(0, 100, null, double.NaN, double.NaN, 0, 100)]
	[InlineData(100, 100, null, 100, 100, 100, 100)]
	[InlineData(200, 100, null, 120, 180, 200, 100)]
	public void ThumbsShowTheNearestValidPlace(double minimum, double maximum, double? stepSize, double lowerValue, double upperValue, double expectedLowerValue, double expectedUpperValue)
	{
		// Arrange
		var isRangeEmpty = maximum <= minimum;
		var expectedLowerPosition = isRangeEmpty ? 0 : (expectedLowerValue - minimum) / (maximum - minimum);
		var expectedUpperPosition = isRangeEmpty ? 1 : (expectedUpperValue - minimum) / (maximum - minimum);

		// Act
		var values = new RangeSliderValues(minimum, maximum, stepSize, lowerValue, upperValue);

		// Assert
		values.LowerValue.Should().Be(expectedLowerValue);
		values.UpperValue.Should().Be(expectedUpperValue);
		values.GetValue(RangeSliderThumb.Lower).Should().Be(expectedLowerValue);
		values.GetValue(RangeSliderThumb.Upper).Should().Be(expectedUpperValue);
		values.LowerPosition.Should().Be(expectedLowerPosition);
		values.UpperPosition.Should().Be(expectedUpperPosition);
		values.IsRangeEmpty.Should().Be(isRangeEmpty);
	}

	[Theory]
	[InlineData(100, 100)]
	[InlineData(200, 100)]
	[InlineData(double.NaN, 100)]
	[InlineData(0, double.NaN)]
	[InlineData(0, double.PositiveInfinity)]
	[InlineData(double.NegativeInfinity, 0)]
	[InlineData(-double.MaxValue, double.MaxValue)]
	public void EmptyRange_ShowsTheThumbsAtTheEnds(double minimum, double maximum)
	{
		// Arrange
		var values = new RangeSliderValues(minimum, maximum, 5, 20, 80);

		foreach (var thumb in Enum.GetValues<RangeSliderThumb>())
		{
			// Act
			var selectableValue = values.GetSelectableValue(thumb, 50);
			var nextValues = Enum.GetValues<RangeSliderMove>().Select(move => values.GetNextValue(thumb, move)).ToList();

			// Assert
			selectableValue.Should().Be(values.GetValue(thumb));
			nextValues.Should().AllSatisfy(nextValue => nextValue.Should().Be(values.GetValue(thumb)));
		}

		// Assert
		values.IsRangeEmpty.Should().BeTrue();
		values.LowerPosition.Should().Be(0);
		values.UpperPosition.Should().Be(1);
		values.LowerValue.Should().Be(minimum);
		values.UpperValue.Should().Be(maximum);
	}

	[Theory]
	[MemberData(nameof(Stops))]
	public void StopsIncludeTheMaximum(double minimum, double maximum, double stepSize, double[] expectedStops)
	{
		// Act
		var stopsGoingUp = WalkUpperThumb(minimum, maximum, stepSize, minimum, maximum, RangeSliderMove.Increase);
		var stopsGoingDown = WalkUpperThumb(minimum, maximum, stepSize, maximum, minimum, RangeSliderMove.Decrease);

		// Assert
		stopsGoingUp.Should().Equal(expectedStops);
		stopsGoingDown.Should().Equal(expectedStops.Reverse());
	}

	[Theory]
	[InlineData(-10, 10, 200)]
	[InlineData(0, 1, 10)]
	public void PointOneSteps_HaveCleanDecimals(int minimum, int maximum, int stepCount)
	{
		// Arrange
		var expectedStops = Enumerable.Range(0, stepCount + 1).Select(index => (double)(minimum + (index * 0.1m))).ToList();

		// Act
		var stopsGoingUp = WalkUpperThumb(minimum, maximum, 0.1, minimum, maximum, RangeSliderMove.Increase);
		var stopsGoingDown = WalkUpperThumb(minimum, maximum, 0.1, maximum, minimum, RangeSliderMove.Decrease);
		var values = new RangeSliderValues(minimum, maximum, 0.1, minimum, maximum);
		var stopsFromPositions = expectedStops.Select(stop => values.GetSelectableValue(RangeSliderThumb.Upper, stop + 0.04999)).SkipLast(1).ToList();

		// Assert
		stopsGoingUp.Should().Equal(expectedStops);
		stopsGoingDown.Should().Equal(Enumerable.Reverse(expectedStops));
		stopsFromPositions.Should().Equal(expectedStops.SkipLast(1));
	}

	[Theory]
	[InlineData(0, 100, null, 25, 75, (int)RangeSliderThumb.Lower, 90, 75)]
	[InlineData(0, 100, null, 25, 75, (int)RangeSliderThumb.Upper, 10, 25)]
	[InlineData(0, 100, null, 23, 77, (int)RangeSliderThumb.Lower, 76.99999809265137, 77)]
	[InlineData(0, 100, null, 23, 77, (int)RangeSliderThumb.Upper, 23.000000417232513, 23)]
	[InlineData(0, 100, null, 23, 77, (int)RangeSliderThumb.Lower, 76.9999, 76.9999)]
	[InlineData(0, 100, 10d, 20, 75, (int)RangeSliderThumb.Lower, 99, 70)]
	[InlineData(0, 100, 10d, 25, 60, (int)RangeSliderThumb.Upper, 3, 30)]
	[InlineData(0, 10, 3d, 0, 10, (int)RangeSliderThumb.Upper, 9.4, 9)]
	[InlineData(0, 10, 3d, 0, 10, (int)RangeSliderThumb.Upper, 9.5, 10)]
	[InlineData(0, 100, 25d, 25, 75, (int)RangeSliderThumb.Lower, 37.5, 50)]
	[InlineData(0, 1, 0.1, 0, 1, (int)RangeSliderThumb.Upper, 0.31, 0.3)]
	[InlineData(0, 1, 0.1, 0, 1, (int)RangeSliderThumb.Upper, 0.15, 0.2)]
	[InlineData(0, 1, 0.1, 0.30000000000000004, 1, (int)RangeSliderThumb.Upper, 0, 0.30000000000000004)]
	public void MovedThumb_LandsOnTheNearestStopBeforeTheOtherThumb(double minimum, double maximum, double? stepSize, double lowerValue, double upperValue, int thumb, double value, double expectedValue)
	{
		// Arrange
		var values = new RangeSliderValues(minimum, maximum, stepSize, lowerValue, upperValue);

		// Act
		var selectableValue = values.GetSelectableValue((RangeSliderThumb)thumb, value);

		// Assert
		selectableValue.Should().Be(expectedValue);
	}

	[Theory]
	[InlineData(0, 100, 5, 0, 10, (int)RangeSliderThumb.Upper, (int)RangeSliderMove.Increase, 15)]
	[InlineData(0, 100, 5, 0, 10, (int)RangeSliderThumb.Upper, (int)RangeSliderMove.Decrease, 5)]
	[InlineData(0, 100, 5, 0, 12, (int)RangeSliderThumb.Upper, (int)RangeSliderMove.Increase, 15)]
	[InlineData(0, 100, 5, 0, 12, (int)RangeSliderThumb.Upper, (int)RangeSliderMove.Decrease, 10)]
	[InlineData(0, 100, 5, 12, 100, (int)RangeSliderThumb.Lower, (int)RangeSliderMove.Increase, 15)]
	[InlineData(0, 100, 5, 12, 100, (int)RangeSliderThumb.Lower, (int)RangeSliderMove.Decrease, 10)]
	[InlineData(0, 10, 3, 0, 10, (int)RangeSliderThumb.Upper, (int)RangeSliderMove.Decrease, 9)]
	[InlineData(0, 10, 3, 10, 10, (int)RangeSliderThumb.Lower, (int)RangeSliderMove.Decrease, 9)]
	[InlineData(0, 10, 3, 0, 9.001, (int)RangeSliderThumb.Upper, (int)RangeSliderMove.Decrease, 9)]
	[InlineData(0, 100, 5, 70, 75, (int)RangeSliderThumb.Lower, (int)RangeSliderMove.Increase, 75)]
	[InlineData(0, 100, 5, 75, 75, (int)RangeSliderThumb.Lower, (int)RangeSliderMove.Increase, 75)]
	[InlineData(0, 100, 5, 75, 80, (int)RangeSliderThumb.Upper, (int)RangeSliderMove.Decrease, 75)]
	[InlineData(0, 100, 5, 70, 72, (int)RangeSliderThumb.Lower, (int)RangeSliderMove.ToMaximum, 70)]
	[InlineData(0, 100, 5, 12, 75, (int)RangeSliderThumb.Upper, (int)RangeSliderMove.ToMinimum, 15)]
	[InlineData(0, 100, 5, 25, 75, (int)RangeSliderThumb.Lower, (int)RangeSliderMove.ToMinimum, 0)]
	[InlineData(0, 100, 5, 25, 75, (int)RangeSliderThumb.Lower, (int)RangeSliderMove.ToMaximum, 75)]
	[InlineData(0, 100, 5, 25, 75, (int)RangeSliderThumb.Upper, (int)RangeSliderMove.ToMinimum, 25)]
	[InlineData(0, 10, 3, 0, 3, (int)RangeSliderThumb.Upper, (int)RangeSliderMove.ToMaximum, 10)]
	public void NextValue_IsTheNextStopInThatDirection(double minimum, double maximum, double stepSize, double lowerValue, double upperValue, int thumb, int move, double expectedValue)
	{
		// Arrange
		var values = new RangeSliderValues(minimum, maximum, stepSize, lowerValue, upperValue);

		// Act
		var nextValue = values.GetNextValue((RangeSliderThumb)thumb, (RangeSliderMove)move);

		// Assert
		nextValue.Should().Be(expectedValue);
	}

	[Theory]
	[InlineData((int)RangeSliderThumb.Lower, (int)RangeSliderMove.ToMinimum, 0)]
	[InlineData((int)RangeSliderThumb.Lower, (int)RangeSliderMove.ToMaximum, 75)]
	[InlineData((int)RangeSliderThumb.Upper, (int)RangeSliderMove.ToMinimum, 25)]
	[InlineData((int)RangeSliderThumb.Upper, (int)RangeSliderMove.ToMaximum, 100)]
	public void MoveToAnEndWithoutStepSize_StopsAtTheEndOrTheOtherThumb(int thumb, int move, double expectedValue)
	{
		// Arrange
		var values = new RangeSliderValues(0, 100, null, 25, 75);

		// Act
		var nextValue = values.GetNextValue((RangeSliderThumb)thumb, (RangeSliderMove)move);

		// Assert
		nextValue.Should().Be(expectedValue);
	}

	[Theory]
	[InlineData(-5, -1.8, 0, -5)]
	[InlineData(-5, -1.8, 1, -1.8)]
	[InlineData(-5, -1.8, -0.1, -5)]
	[InlineData(-5, -1.8, 1.1, -1.8)]
	[InlineData(0, 100, 0.253, 25.3)]
	public void ValueAtPosition_IsNotRoundedAndStaysInTheRange(double minimum, double maximum, double position, double expectedValue)
	{
		// Arrange
		var values = new RangeSliderValues(minimum, maximum, 5, minimum, maximum);

		// Act
		var value = values.GetValueAtPosition(position);

		// Assert
		value.Should().Be(expectedValue);
	}

	[Fact]
	public void StepToZeroFromANegativeMinimum_IsNotNegativeZero()
	{
		// Arrange
		var values = new RangeSliderValues(-20, 40, 1, -20, 40);

		// Act
		var selectableValue = values.GetSelectableValue(RangeSliderThumb.Lower, 0.2);

		// Assert
		selectableValue.ToString(CultureInfo.InvariantCulture).Should().Be("0");
	}

	[Fact]
	public void WalkThroughZero_IsNeverNegativeZero()
	{
		// Act
		var stopsGoingUp = WalkUpperThumb(-10, 10, 0.1, -10, 10, RangeSliderMove.Increase);
		var stopsGoingDown = WalkUpperThumb(-10, 10, 0.1, 10, -10, RangeSliderMove.Decrease);

		// Assert
		stopsGoingUp.Concat(stopsGoingDown).Where(static stop => stop is 0).Should().HaveCount(2)
			.And.OnlyContain(static stop => !double.IsNegative(stop));
	}

	[Fact]
	public void IncreaseToZeroWithoutStepSize_IsNotNegativeZero()
	{
		// Arrange
		var upperValue = -1d;

		// Act
		for (var pressCount = 0; pressCount < 50; pressCount++)
		{
			upperValue = new RangeSliderValues(-1, 1, null, -1, upperValue).GetNextValue(RangeSliderThumb.Upper, RangeSliderMove.Increase);
		}

		// Assert
		upperValue.ToString(CultureInfo.InvariantCulture).Should().Be("0");
	}

	[Fact]
	public void NextValueWithoutStepSize_IsOnePercentOfTheRange()
	{
		// Arrange
		var expectedIncreases = Enumerable.Range(1, 100).Select(static pressCount => (double)(pressCount * 0.01m)).ToList();
		var expectedDecreases = Enumerable.Range(0, 100).Select(static percent => (double)(percent * 0.01m)).Reverse().ToList();

		// Act
		var increases = PressRepeatedly(RangeSliderMove.Increase, 0);
		var decreases = PressRepeatedly(RangeSliderMove.Decrease, 1);

		var decreasedValue = new RangeSliderValues(50, 250, null, 50, 150).GetNextValue(RangeSliderThumb.Upper, RangeSliderMove.Decrease);

		// Assert
		increases.Should().Equal(expectedIncreases);
		decreases.Should().Equal(expectedDecreases);
		decreasedValue.Should().Be(148);

		static List<double> PressRepeatedly(RangeSliderMove move, double start)
		{
			List<double> results = [];
			var upperValue = start;

			for (var pressCount = 0; pressCount < 100; pressCount++)
			{
				upperValue = new RangeSliderValues(0, 1, null, 0, upperValue).GetNextValue(RangeSliderThumb.Upper, move);
				results.Add(upperValue);
			}

			return results;
		}
	}

	[Theory]
	[InlineData(10, 1d, 1)]
	[InlineData(20, 1d, 1)]
	[InlineData(100, 1d, 5)]
	[InlineData(1000, 1d, 50)]
	[InlineData(200, null, 10)]
	[InlineData(4, 1d, 1)]
	[InlineData(48, 1d, 2)]
	[InlineData(50, 1d, 3)]
	public void LargeStep_FollowsTheTwentyStepRule(double maximum, double? stepSize, double expectedDistance)
	{
		// Arrange
		var middle = maximum / 2;
		var values = new RangeSliderValues(0, maximum, stepSize, middle, middle);

		// Act
		var increasedValue = values.GetNextValue(RangeSliderThumb.Upper, RangeSliderMove.IncreaseByLargeStep);
		var decreasedValue = values.GetNextValue(RangeSliderThumb.Lower, RangeSliderMove.DecreaseByLargeStep);

		// Assert
		increasedValue.Should().Be(middle + expectedDistance);
		decreasedValue.Should().Be(middle - expectedDistance);
	}

	[Theory]
	[InlineData((int)RangeSliderThumb.Lower, (int)RangeSliderMove.Increase)]
	[InlineData((int)RangeSliderThumb.Lower, (int)RangeSliderMove.IncreaseByLargeStep)]
	[InlineData((int)RangeSliderThumb.Lower, (int)RangeSliderMove.ToMaximum)]
	[InlineData((int)RangeSliderThumb.Upper, (int)RangeSliderMove.Decrease)]
	[InlineData((int)RangeSliderThumb.Upper, (int)RangeSliderMove.DecreaseByLargeStep)]
	[InlineData((int)RangeSliderThumb.Upper, (int)RangeSliderMove.ToMinimum)]
	public void Move_NeverTakesAThumbTheOtherWay(int thumb, int move)
	{
		// Arrange
		var values = new RangeSliderValues(0, 100, 5, 12, 13);

		// Act
		var nextValue = values.GetNextValue((RangeSliderThumb)thumb, (RangeSliderMove)move);

		// Assert
		nextValue.Should().Be(values.GetValue((RangeSliderThumb)thumb));
	}

	[Theory]
	[InlineData("en-US")]
	[InlineData("tr-TR")]
	[InlineData("de-DE")]
	[InlineData("ar-SA")]
	public void SpokenValue_IsTheRealNumberInTheCulture(string cultureName)
	{
		// Arrange
		var culture = CultureInfo.GetCultureInfo(cultureName);

		(RangeSliderValues Values, string ExpectedInvariantText)[] cases =
		[
			(new(0, 200, 1, 0, 100), "100"),
			(new(0, 100, null, 0, 12.5), "12.5"),
			(new(0, 100, null, 0, 12.3456), "12.35"),
			(new(0, 100, 0.25, 0, 12.25), "12.25"),
			(new(0, 100, 0.1, 0, 12.3456), "12.35"),
			(new(0, 1, 0.125, 0, 0.125), "0.125"),
			(new(0, 0.001, null, 0, 0.00055), "0.00055"),
			(new(0, 1, 1e-12, 0, 0.12345678912), "0.1234567891"),
			(new(0, 4.4, null, 0, 2.009872143), "2.01"),
			(new(0, 0.7, null, 0, 0.3197523864), "0.32"),
			(new(-10, 10, null, -10, -0.004), "0")
		];

		foreach (var (values, expectedInvariantText) in cases)
		{
			// Act
			var spokenValue = values.GetSpokenValue(RangeSliderThumb.Upper, culture);

			// Assert
			spokenValue.Should().Be(expectedInvariantText.Replace(".", culture.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal));
		}
	}

	[Theory]
	[InlineData(0, 100, double.NaN)]
	[InlineData(0, 100, -1)]
	[InlineData(0, 100, double.PositiveInfinity)]
	[InlineData(0, 100, 1e-300)]
	[InlineData(0, 100, 1e300)]
	[InlineData(-1e300, 1e300, 1e299)]
	[InlineData(1e20, 2e20, 1e19)]
	public void ExtremeNumbers_KeepEveryThumbInTheRange(double minimum, double maximum, double stepSize)
	{
		// Arrange
		var values = new RangeSliderValues(minimum, maximum, stepSize, minimum, maximum);

		foreach (var thumb in Enum.GetValues<RangeSliderThumb>())
		{
			// Act
			var results = Enum.GetValues<RangeSliderMove>().Select(move => values.GetNextValue(thumb, move))
				.Append(values.GetSelectableValue(thumb, values.GetValueAtPosition(0.7)))
				.Append(values.GetSelectableValue(thumb, double.NaN))
				.ToList();
			var spokenValue = values.GetSpokenValue(thumb, CultureInfo.InvariantCulture);

			// Assert
			results.Should().AllSatisfy(result => result.Should().BeInRange(minimum, maximum));
			spokenValue.Should().NotBeNullOrEmpty();
		}
	}

	static List<double> WalkUpperThumb(double minimum, double maximum, double stepSize, double start, double end, RangeSliderMove move)
	{
		List<double> stops = [start];

		while (stops[^1] != end && stops.Count < 1_000)
		{
			stops.Add(new RangeSliderValues(minimum, maximum, stepSize, minimum, stops[^1]).GetNextValue(RangeSliderThumb.Upper, move));
		}

		return stops;
	}
}