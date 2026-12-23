using System.Globalization;

namespace CommunityToolkit.Maui.Core.Views;

sealed record RangeSliderValues
{
	// Above this, a double can't tell neighboring stops apart, and decimal arithmetic can overflow
	const double largestExactNumber = 1e15;

	// Smaller numbers lose digits, or become zero, as a decimal
	const double smallestDecimalNumber = 1e-15;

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
			return StopAtOtherThumb(thumb, valueInRange);
		}

		var nearestStop = GetNearestStop(valueInRange, stepCount);

		var isPastOtherThumb = thumb is RangeSliderThumb.Lower ? nearestStop > UpperValue : nearestStop < LowerValue;
		if (isPastOtherThumb)
		{
			nearestStop = thumb is RangeSliderThumb.Lower
				? GetStop(GetStopIndexAtOrBelow(UpperValue, stepCount), stepCount)
				: GetStop(GetStopIndexAtOrAbove(LowerValue, stepCount), stepCount);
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
		var decimalCount = Math.Max(2, Math.Max(CountDecimals(StepSize ?? 0), CountDecimals((Maximum - Minimum) / 100)));

		return GetValue(thumb).ToString($"0.{new string('#', decimalCount)}", culture);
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

		// A number too small for ten decimals rounds to zero above, although it needs all of them
		return number is not 0 && decimalNumber is 0 ? mostSpokenDecimals : decimalCount;
	}

	static bool FitsInDecimal(double number) => number is 0 || Math.Abs(number) is >= smallestDecimalNumber and < largestExactNumber;

	// .NET 11 converts every binary digit of a double to decimal (0.1 becomes 0.1000000000000000055511151231).
	// The shortest text that reads back as the same double is the number that was written.
	static decimal ToDecimal(double number) =>
		decimal.Parse(number.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

	static double SnapToWholeStep(double quotient)
	{
		var wholeQuotient = Math.Round(quotient);
		return Math.Abs(quotient - wholeQuotient) <= wholeStepTolerance ? wholeQuotient : quotient;
	}

	double StopAtOtherThumb(RangeSliderThumb thumb, double value) =>
		thumb is RangeSliderThumb.Lower ? Math.Min(value, UpperValue) : Math.Max(value, LowerValue);

	bool TryGetStepCount(out double stepCount)
	{
		stepCount = StepSize is double stepSize && double.IsFinite(stepSize) && stepSize > 0
			// A step longer than the range still leaves two stops, even when the quotient is within the tolerance of zero
			? Math.Max(1, SnapToWholeStep((Maximum - Minimum) / stepSize))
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

		return FitsInDecimal(Minimum) && FitsInDecimal(Maximum) && FitsInDecimal(stepSize)
			? (double)(ToDecimal(Minimum) + (ToDecimal(index) * ToDecimal(stepSize)))
			: Minimum + (index * stepSize);
	}

	double GetStopIndexAtOrBelow(double value, double stepCount) => value >= Maximum
		? Math.Ceiling(stepCount)
		: Math.Floor(SnapToWholeStep((value - Minimum) / StepSize.GetValueOrDefault()));

	double GetStopIndexAtOrAbove(double value, double stepCount) => value >= Maximum
		? Math.Ceiling(stepCount)
		: Math.Min(Math.Ceiling(SnapToWholeStep((value - Minimum) / StepSize.GetValueOrDefault())), Math.Ceiling(stepCount));

	double GetNearestStop(double value, double stepCount)
	{
		var stopBelow = GetStop(GetStopIndexAtOrBelow(value, stepCount), stepCount);
		var stopAbove = GetStop(GetStopIndexAtOrAbove(value, stepCount), stepCount);

		// In double, a value exactly between two stops can look nearer to the lower one
		var isAtLeastHalfway = FitsInDecimal(value) && FitsInDecimal(stopBelow) && FitsInDecimal(stopAbove)
			? ToDecimal(value) - ToDecimal(stopBelow) >= ToDecimal(stopAbove) - ToDecimal(value)
			: value - stopBelow >= stopAbove - value;

		return isAtLeastHalfway ? stopAbove : stopBelow;
	}

	double GetValueOneMoveAway(double currentValue, RangeSliderMove move, bool isIncrease)
	{
		var isLargeStep = move is RangeSliderMove.IncreaseByLargeStep or RangeSliderMove.DecreaseByLargeStep;

		if (TryGetStepCount(out var stepCount))
		{
			// Material's rule for its large step
			var stepsPerMove = isLargeStep && stepCount > 20 ? Math.Round(stepCount / 20, MidpointRounding.AwayFromZero) : 1;
			var index = isIncrease
				? GetStopIndexAtOrBelow(currentValue, stepCount) + stepsPerMove
				: GetStopIndexAtOrAbove(currentValue, stepCount) - stepsPerMove;

			return GetStop(index, stepCount);
		}

		var percentOfRange = isLargeStep ? 5 : 1;
		var direction = isIncrease ? 1 : -1;
		var distance = (Maximum - Minimum) * percentOfRange / 100;

		return FitsInDecimal(Minimum) && FitsInDecimal(Maximum) && FitsInDecimal(currentValue) && FitsInDecimal(distance)
			? (double)(ToDecimal(currentValue) + (direction * (ToDecimal(Maximum) - ToDecimal(Minimum)) * percentOfRange / 100))
			: currentValue + (direction * distance);
	}
}
