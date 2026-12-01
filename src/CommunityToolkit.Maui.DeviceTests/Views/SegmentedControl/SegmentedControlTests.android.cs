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

	// The group's CheckedButtonId can name a button that the group then unchecks, so the selection counts only when the buttons agree with it
	static int GetPlatformSelectedIndex(SegmentedControlHandler handler)
	{
		const int inconsistentSelection = -2;

		var buttons = GetPlatformSegmentButtons(handler);
		var checkedButtonId = handler.PlatformView.CheckedButtonId;
		int[] checkedIndexes = [.. Enumerable.Range(0, buttons.Length).Where(index => buttons[index].Checked)];

		return checkedIndexes switch
		{
			[] when checkedButtonId == AView.NoId => -1,
			[var checkedIndex] when buttons[checkedIndex].Id == checkedButtonId => checkedIndex,
			_ => inconsistentSelection,
		};
	}

	static void SelectPlatformSegmentAsUser(SegmentedControlHandler handler, int index) =>
		GetPlatformSegmentButtons(handler)[index].PerformClick();
}