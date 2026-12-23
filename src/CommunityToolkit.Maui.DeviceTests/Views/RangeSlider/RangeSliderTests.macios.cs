using CommunityToolkit.Maui.Core.Handlers;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class RangeSliderTests
{
	// The iOS and Mac Catalyst view is still bare: its implementation replaces these
	private static partial (double Lower, double Upper) GetThumbPositions(RangeSliderHandler handler) => throw new NotImplementedException();

	private static partial void Press(RangeSliderHandler handler, double position) => throw new NotImplementedException();

	private static partial void DragTo(RangeSliderHandler handler, double position) => throw new NotImplementedException();

	private static partial void Release(RangeSliderHandler handler) => throw new NotImplementedException();

	private static partial void PressKey(RangeSliderHandler handler, bool isLowerThumb, TestKey key) => throw new NotImplementedException();

	private static partial (string Name, string Value) GetScreenReaderText(RangeSliderHandler handler, bool isLowerThumb) => throw new NotImplementedException();

	private static partial void IncreaseWithScreenReader(RangeSliderHandler handler, bool isLowerThumb) => throw new NotImplementedException();
}