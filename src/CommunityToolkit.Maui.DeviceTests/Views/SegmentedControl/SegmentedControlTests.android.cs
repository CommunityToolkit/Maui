using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;
using Google.Android.Material.Button;
using AView = Android.Views.View;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SegmentedControlTests
{
	[Fact]
	public async Task FocusedSegmentKeepsTheFocusWhenTheSegmentsChange()
	{
		SetupBuilder();
		ObservableCollection<string> segments = ["Day", "Week"];
		var view = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 0,
		};

		await AttachAndRun<SegmentedControlHandler>(view, handler =>
		{
			// A keyboard user isn't in touch mode, where a button can't take the focus; RequestFocusFromTouch leaves touch mode as a key press does
			Assert.True(GetPlatformSegmentButtons(handler)[1].RequestFocusFromTouch(), "The segment does not take the focus.");

			segments.Add("Month");

			Assert.True(GetPlatformSegmentButtons(handler)[1].IsFocused, "The segment that replaced the focused segment does not have the focus.");
		});
	}

	static MaterialButton[] GetPlatformSegmentButtons(SegmentedControlHandler handler) =>
		[.. Enumerable.Range(0, handler.PlatformView.ChildCount).Select(index => Assert.IsType<MaterialButton>(handler.PlatformView.GetChildAt(index)))];

	static string[] GetPlatformSegmentTitles(SegmentedControlHandler handler) =>
		[.. GetPlatformSegmentButtons(handler).Select(button => button.Text ?? string.Empty)];

	static bool[] GetPlatformSegmentEnabledStates(SegmentedControlHandler handler) =>
		[.. GetPlatformSegmentButtons(handler).Select(button => button.Enabled)];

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