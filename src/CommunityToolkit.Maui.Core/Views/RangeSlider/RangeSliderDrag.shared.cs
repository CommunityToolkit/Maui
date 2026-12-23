namespace CommunityToolkit.Maui.Core.Views;

readonly record struct RangeSliderThumbPosition(RangeSliderThumb Thumb, double Position);

// All positions run from 0 at Minimum to 1 at Maximum
sealed class RangeSliderDrag
{
	const double samePlaceTolerance = 1e-6;

	readonly double pressedPosition;
	readonly double lowerPosition;
	readonly double upperPosition;

	double grabOffset;
	bool isWaitingForMovement;

	public RangeSliderDrag(double pressedPosition, double lowerPosition, double upperPosition, double thumbRadius)
	{
		this.pressedPosition = pressedPosition;
		this.lowerPosition = lowerPosition;
		this.upperPosition = upperPosition;

		var distanceToLower = Math.Abs(pressedPosition - lowerPosition);
		var distanceToUpper = Math.Abs(pressedPosition - upperPosition);
		var isOnThumb = Math.Min(distanceToLower, distanceToUpper) <= thumbRadius;
		var areThumbsAtOnePlace = Math.Abs(upperPosition - lowerPosition) < samePlaceTolerance;

		isWaitingForMovement = isOnThumb;

		if (areThumbsAtOnePlace)
		{
			if (!isOnThumb)
			{
				Thumb = pressedPosition < lowerPosition ? RangeSliderThumb.Lower : RangeSliderThumb.Upper;
			}

			return;
		}

		Thumb = distanceToLower <= distanceToUpper + samePlaceTolerance ? RangeSliderThumb.Lower : RangeSliderThumb.Upper;

		if (isOnThumb)
		{
			grabOffset = pressedPosition - GetPressedThumbPosition(Thumb.Value);
		}
	}

	public RangeSliderThumb? Thumb { get; private set; }

	public bool TryGetThumbPosition(double pointerPosition, out RangeSliderThumbPosition thumbPosition)
	{
		thumbPosition = default;

		if (isWaitingForMovement && pointerPosition == pressedPosition)
		{
			return false;
		}

		Thumb ??= PickThumbByDirection(pointerPosition);
		if (Thumb is not RangeSliderThumb thumb)
		{
			return false;
		}

		isWaitingForMovement = false;
		thumbPosition = new(thumb, Math.Clamp(pointerPosition - grabOffset, 0, 1));
		return true;
	}

	double GetPressedThumbPosition(RangeSliderThumb thumb) => thumb is RangeSliderThumb.Lower ? lowerPosition : upperPosition;

	RangeSliderThumb? PickThumbByDirection(double pointerPosition)
	{
		RangeSliderThumb? thumb = null;

		if (pointerPosition < pressedPosition && lowerPosition > 0)
		{
			thumb = RangeSliderThumb.Lower;
		}
		else if (pointerPosition > pressedPosition && upperPosition < 1)
		{
			thumb = RangeSliderThumb.Upper;
		}

		if (thumb is RangeSliderThumb pickedThumb)
		{
			grabOffset = pressedPosition - GetPressedThumbPosition(pickedThumb);
		}

		return thumb;
	}
}
