using System.Globalization;

namespace CommunityToolkit.Maui.Core.Views;

sealed record RangeSliderValues
{
	// Above this, a double can't tell neighboring stops apart, and decimal arithmetic can overflow
	const double largestExactNumber = 1e15;

	const double wholeStepTolerance = 1e-6;
	const int mostSpokenDecimals = 10;

	public RangeSliderValues(double minimum, double maximum, double? stepSize, double lowerValue, double upperValue)
	{
		Minimum = minimum;
		Maximum = maximum;
		StepSize = stepSize;
		IsRangeEmpty = !(double.IsFinite(maximum - minimum) && maximum > minimum);

		if (IsRangeEmpty)
		{
			LowerValue = minimum;
			UpperValue = maximum;
		}
		else
		{
			UpperValue = double.IsNaN(upperValue) ? maximum : Math.Clamp(upperValue, minimum, maximum);
			LowerValue = Math.Min(double.IsNaN(lowerValue) ? minimum : Math.Clamp(lowerValue, minimum, maximum), UpperValue);
		}
	}

	public double Minimum { get; }

	public double Maximum { get; }

	public double? StepSize { get; }

	public bool IsRangeEmpty { get; }

	public double LowerValue { get; }

	public double UpperValue { get; }

	public double LowerPosition => IsRangeEmpty ? 0 : (LowerValue - Minimum) / (Maximum - Minimum);

	public double UpperPosition => IsRangeEmpty ? 1 : (UpperValue - Minimum) / (Maximum - Minimum);

	bool IsRangeExactInDecimal => Math.Abs(Minimum) < largestExactNumber && Math.Abs(Maximum) < largestExactNumber;

	public static RangeSliderValues Create(IRangeSlider rangeSlider) =>
		new(rangeSlider.Minimum, rangeSlider.Maximum, rangeSlider.StepSize, rangeSlider.LowerValue, rangeSlider.UpperValue);

	public double GetValue(RangeSliderThumb thumb) => thumb is RangeSliderThumb.Lower ? LowerValue : UpperValue;

	public double GetValueAtPosition(double position) => position switch
	{
		<= 0 => Minimum,
		>= 1 => Maximum,
		_ => Minimum + (position * (Maximum - Minimum))
	};

	public double GetSelectableValue(RangeSliderThumb thumb, double value)
	{
		if (IsRangeEmpty || double.IsNaN(value))
		{
			return GetValue(thumb);
		}

		var valueInRange = Math.Clamp(value, Minimum, Maximum);

		if (!TryGetStepCount(out var stepCount))
		{
			return IsAtOtherThumb(thumb, valueInRange) ? GetValueOfOtherThumb(thumb) : StopAtOtherThumb(thumb, valueInRange);
		}

		var nearestStop = GetNearestStop(valueInRange, stepCount);

		var isPastOtherThumb = thumb is RangeSliderThumb.Lower ? nearestStop > UpperValue : nearestStop < LowerValue;
		if (isPastOtherThumb)
		{
			nearestStop = thumb is RangeSliderThumb.Lower
				? GetStop(GetStopIndexAtOrBelow(UpperValue), stepCount)
				: GetStop(GetStopIndexAtOrAbove(LowerValue), stepCount);
		}

		// The tolerance for whole steps can put a stop a few bits past a thumb that the app placed
		return StopAtOtherThumb(thumb, nearestStop);
	}

	public double GetNextValue(RangeSliderThumb thumb, RangeSliderMove move)
	{
		var currentValue = GetValue(thumb);
		if (IsRangeEmpty)
		{
			return currentValue;
		}

		var isIncrease = move is RangeSliderMove.Increase or RangeSliderMove.IncreaseByLargeStep or RangeSliderMove.ToMaximum;
		var target = move switch
		{
			RangeSliderMove.ToMinimum => Minimum,
			RangeSliderMove.ToMaximum => Maximum,
			_ => GetValueOneMoveAway(currentValue, move, isIncrease)
		};
		var selectableValue = GetSelectableValue(thumb, target);

		return isIncrease ? Math.Max(currentValue, selectableValue) : Math.Min(currentValue, selectableValue);
	}

	public string GetSpokenValue(RangeSliderThumb thumb, CultureInfo culture)
	{
		var decimalCount = Math.Max(2, Math.Max(CountDecimals(StepSize ?? 0), CountDecimals(GetPercentOfRange(1))));

		// A small negative value rounds to negative zero, which a screen reader reads as "minus zero". Adding zero makes it zero.
		var spokenNumber = Math.Round(GetValue(thumb), decimalCount, MidpointRounding.AwayFromZero) + 0d;

		return spokenNumber.ToString($"0.{new string('#', decimalCount)}", culture);
	}

	static int CountDecimals(double number)
	{
		if (!(Math.Abs(number) < largestExactNumber))
		{
			return 0;
		}

		var decimalNumber = ToDecimal(number);
		var decimalCount = 0;
		while (decimalCount < mostSpokenDecimals && Math.Round(decimalNumber, decimalCount) != decimalNumber)
		{
			decimalCount++;
		}

		return decimalCount;
	}

	// .NET 11 converts every binary digit of a double to decimal (0.1 becomes 0.1000000000000000055511151231).
	// The shortest text that reads back as the same double is the number that was written.
	static decimal ToDecimal(double number) =>
		decimal.Parse(number.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

	// In decimal, -10 + 10.0 is negative zero, which an app would show as "-0". Adding zero makes it zero.
	static double ToDouble(decimal number) => (double)number + 0d;

	static double SnapToWholeStep(double quotient)
	{
		var wholeQuotient = Math.Round(quotient);
		return Math.Abs(quotient - wholeQuotient) <= wholeStepTolerance ? wholeQuotient : quotient;
	}

	double GetValueOfOtherThumb(RangeSliderThumb thumb) => thumb is RangeSliderThumb.Lower ? UpperValue : LowerValue;

	// Android and iOS give a position as a float: a thumb stopped by one at 77 comes back as 76.99999809265137
	bool IsAtOtherThumb(RangeSliderThumb thumb, double value)
	{
		var otherPosition = thumb is RangeSliderThumb.Lower ? UpperPosition : LowerPosition;

		return (float)((value - Minimum) / (Maximum - Minimum)) == (float)otherPosition;
	}

	double StopAtOtherThumb(RangeSliderThumb thumb, double value) =>
		thumb is RangeSliderThumb.Lower ? Math.Min(value, UpperValue) : Math.Max(value, LowerValue);

	bool TryGetStepCount(out double stepCount)
	{
		stepCount = StepSize is double stepSize && double.IsFinite(stepSize) && stepSize > 0
			? SnapToWholeStep((Maximum - Minimum) / stepSize)
			: double.NaN;

		return stepCount < largestExactNumber;
	}

	// The stops are Minimum + index * StepSize, plus Maximum when the last step is shorter than the others
	double GetStop(double index, double stepCount)
	{
		if (index >= Math.Ceiling(stepCount))
		{
			return Maximum;
		}

		if (index <= 0)
		{
			return Minimum;
		}

		var stepSize = StepSize.GetValueOrDefault();

		return IsRangeExactInDecimal
			? ToDouble(ToDecimal(Minimum) + (ToDecimal(index) * ToDecimal(stepSize)))
			: Minimum + (index * stepSize);
	}

	double GetStopIndexAtOrBelow(double value) => Math.Floor(SnapToWholeStep((value - Minimum) / StepSize.GetValueOrDefault()));

	double GetStopIndexAtOrAbove(double value) => Math.Ceiling(SnapToWholeStep((value - Minimum) / StepSize.GetValueOrDefault()));

	double GetNearestStop(double value, double stepCount)
	{
		var stopBelow = GetStop(GetStopIndexAtOrBelow(value), stepCount);
		var stopAbove = GetStop(GetStopIndexAtOrAbove(value), stepCount);

		// In double, a value exactly between two stops can look nearer to the lower one
		var isAtLeastHalfway = IsRangeExactInDecimal
			? ToDecimal(value) - ToDecimal(stopBelow) >= ToDecimal(stopAbove) - ToDecimal(value)
			: value - stopBelow >= stopAbove - value;

		return isAtLeastHalfway ? stopAbove : stopBelow;
	}

	double GetPercentOfRange(int percent) => IsRangeExactInDecimal
		? ToDouble((ToDecimal(Maximum) - ToDecimal(Minimum)) * percent / 100)
		: (Maximum - Minimum) * percent / 100;

	double GetValueOneMoveAway(double currentValue, RangeSliderMove move, bool isIncrease)
	{
		var isLargeStep = move is RangeSliderMove.IncreaseByLargeStep or RangeSliderMove.DecreaseByLargeStep;

		if (TryGetStepCount(out var stepCount))
		{
			// Material's rule for its large step
			var stepsPerMove = isLargeStep ? Math.Max(1, Math.Round(stepCount / 20, MidpointRounding.AwayFromZero)) : 1;
			var index = isIncrease
				? GetStopIndexAtOrBelow(currentValue) + stepsPerMove
				: GetStopIndexAtOrAbove(currentValue) - stepsPerMove;

			return GetStop(index, stepCount);
		}

		var distance = GetPercentOfRange(isLargeStep ? 5 : 1) * (isIncrease ? 1 : -1);

		return IsRangeExactInDecimal
			? ToDouble(ToDecimal(currentValue) + ToDecimal(distance))
			: currentValue + distance;
	}
}