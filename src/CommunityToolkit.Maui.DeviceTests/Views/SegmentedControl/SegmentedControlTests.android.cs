using CommunityToolkit.Maui.Core.Handlers;
using Google.Android.Material.Button;
using AView = Android.Views.View;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SegmentedControlTests
{
	static MaterialButton[] GetPlatformSegmentButtons(SegmentedControlHandler handler) =>
		[.. Enumerable.Range(0, handler.PlatformView.ChildCount).Select(index => Assert.IsType<MaterialButton>(handler.PlatformView.GetChildAt(index)))];

	static string[] GetPlatformSegmentTitles(SegmentedControlHandler handler) =>
		[.. GetPlatformSegmentButtons(handler).Select(button => button.Text ?? string.Empty)];

	static bool[] GetPlatformSegmentEnabledStates(SegmentedControlHandler handler) =>
		[.. GetPlatformSegmentButtons(handler).Select(button => handler.PlatformView.Enabled && button.Enabled)];

	static int GetPlatformSelectedIndex(SegmentedControlHandler handler)
	{
		var checkedButtonId = handler.PlatformView.CheckedButtonId;

		return checkedButtonId == AView.NoId
			? -1
			: Array.FindIndex(GetPlatformSegmentButtons(handler), button => button.Id == checkedButtonId);
	}

	static void SelectPlatformSegmentAsUser(SegmentedControlHandler handler, int index) =>
		GetPlatformSegmentButtons(handler)[index].PerformClick();
}