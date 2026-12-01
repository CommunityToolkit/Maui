using CommunityToolkit.Maui.Core.Handlers;
using UIKit;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SegmentedControlTests
{
	static string[] GetPlatformSegmentTitles(SegmentedControlHandler handler) =>
		[.. Enumerable.Range(0, (int)handler.PlatformView.NumberOfSegments).Select(index => handler.PlatformView.TitleAt(index) ?? string.Empty)];

	static int GetPlatformSelectedIndex(SegmentedControlHandler handler) => (int)handler.PlatformView.SelectedSegment;

	// UIKit raises ValueChanged only for a touch, so the test sends it as a touch would
	static void SelectPlatformSegmentAsUser(SegmentedControlHandler handler, int index)
	{
		handler.PlatformView.SelectedSegment = index;
		handler.PlatformView.SendActionForControlEvents(UIControlEvent.ValueChanged);
	}
}
