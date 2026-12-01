using CommunityToolkit.Maui.Core.Handlers;
using Microsoft.UI.Xaml.Controls;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SegmentedControlTests
{
	static RadioButton[] GetPlatformSegmentButtons(SegmentedControlHandler handler) =>
		[.. handler.PlatformView.Children.Select(child => Assert.IsType<RadioButton>(child))];

	static string[] GetPlatformSegmentTitles(SegmentedControlHandler handler) =>
		[.. GetPlatformSegmentButtons(handler).Select(button => button.Content as string ?? string.Empty)];

	static int GetPlatformSelectedIndex(SegmentedControlHandler handler) =>
		Array.FindIndex(GetPlatformSegmentButtons(handler), button => button.IsChecked is true);

	static void SelectPlatformSegmentAsUser(SegmentedControlHandler handler, int index) =>
		GetPlatformSegmentButtons(handler)[index].IsChecked = true;
}
