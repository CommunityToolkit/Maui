namespace CommunityToolkit.Maui.Core;

sealed class RangeSliderThumbMovedEventArgs(RangeSliderThumb thumb, double value) : EventArgs
{
	public RangeSliderThumb Thumb { get; } = thumb;

	public double Value { get; } = value;
}