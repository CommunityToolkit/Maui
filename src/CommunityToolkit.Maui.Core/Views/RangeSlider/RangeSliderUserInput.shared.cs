namespace CommunityToolkit.Maui.Core.Views;

// The only code that writes to IRangeSlider: the control never changes a value the app set, only the user does
sealed class RangeSliderUserInput
{
	(double Lower, double Upper) valuesBeforeDrag;

	public bool IsDragging { get; private set; }

	public bool IsWritingValues { get; private set; }

	public void StartDrag(IRangeSlider rangeSlider)
	{
		if (IsDragging)
		{
			return;
		}

		IsDragging = true;
		valuesBeforeDrag = (rangeSlider.LowerValue, rangeSlider.UpperValue);
		rangeSlider.DragStarted();
	}

	public void MoveThumb(IRangeSlider rangeSlider, RangeSliderThumb thumb, double value)
	{
		var values = RangeSliderValues.Create(rangeSlider);
		if (values.IsRangeEmpty || !rangeSlider.IsEnabled)
		{
			return;
		}

		// A move that leads nowhere must not round a value the app placed between two steps
		if (value.Equals(values.GetValue(thumb)))
		{
			return;
		}

		var newValue = values.GetSelectableValue(thumb, value);
		if (newValue.Equals(values.GetValue(thumb)))
		{
			return;
		}

		var otherThumb = thumb is RangeSliderThumb.Lower ? RangeSliderThumb.Upper : RangeSliderThumb.Lower;

		IsWritingValues = true;

		try
		{
			// First, so that a change handler of the moved value reads a pair that matches the thumbs
			WriteValue(rangeSlider, otherThumb, values.GetValue(otherThumb));
			WriteValue(rangeSlider, thumb, newValue);
		}
		finally
		{
			IsWritingValues = false;
		}
	}

	public void CompleteDrag(IRangeSlider rangeSlider)
	{
		if (!IsDragging)
		{
			return;
		}

		IsDragging = false;
		rangeSlider.DragCompleted();
	}

	public void CancelDrag(IRangeSlider rangeSlider)
	{
		if (!IsDragging)
		{
			return;
		}

		IsWritingValues = true;

		try
		{
			WriteValue(rangeSlider, RangeSliderThumb.Lower, valuesBeforeDrag.Lower);
			WriteValue(rangeSlider, RangeSliderThumb.Upper, valuesBeforeDrag.Upper);
		}
		finally
		{
			IsWritingValues = false;
		}

		CompleteDrag(rangeSlider);
	}

	// An equal value isn't written: the control would count it as set, and it would stop following the range
	static void WriteValue(IRangeSlider rangeSlider, RangeSliderThumb thumb, double value)
	{
		if (thumb is RangeSliderThumb.Lower)
		{
			if (!rangeSlider.LowerValue.Equals(value))
			{
				rangeSlider.LowerValue = value;
			}
		}
		else if (!rangeSlider.UpperValue.Equals(value))
		{
			rangeSlider.UpperValue = value;
		}
	}
}