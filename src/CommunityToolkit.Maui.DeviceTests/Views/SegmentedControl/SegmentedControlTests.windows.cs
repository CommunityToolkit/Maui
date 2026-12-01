using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Core.Handlers;
using CommunityToolkit.Maui.Views;
using Microsoft.Maui.Platform;
using static CommunityToolkit.Maui.DeviceTests.AssertHelpers;
using WContentPresenter = Microsoft.UI.Xaml.Controls.ContentPresenter;
using WFocusState = Microsoft.UI.Xaml.FocusState;
using WRadioButton = Microsoft.UI.Xaml.Controls.RadioButton;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;
using WVisualTreeHelper = Microsoft.UI.Xaml.Media.VisualTreeHelper;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class SegmentedControlTests
{
	const int visualStateTimeout = 5000;

	[Fact]
	public async Task SelectedSegmentShowsTheSelectedColorsAfterTheyChange()
	{
		SetupBuilder();
		var view = new SegmentedControl
		{
			Segments = ["Day", "Week"],
			SelectedIndex = 0,
			SelectedSegmentColor = Colors.Red,
			SelectedTextColor = Colors.Yellow,
		};

		await AttachAndRun<SegmentedControlHandler>(view, async handler =>
		{
			await view.OnLoadedAsync();
			await AssertSelectedSegmentColorsEventually(handler, Colors.Red, Colors.Yellow);

			view.SelectedSegmentColor = Colors.Green;
			view.SelectedTextColor = Colors.Blue;

			await AssertSelectedSegmentColorsEventually(handler, Colors.Green, Colors.Blue);
		});
	}

	[Fact]
	public async Task FocusedSegmentKeepsTheKeyboardFocusWhenTheColorsOrTheSegmentsChange()
	{
		SetupBuilder();
		ObservableCollection<string> segments = ["Day", "Week", "Month"];
		var view = new SegmentedControl
		{
			Segments = segments,
			SelectedIndex = 0,
		};

		await AttachAndRun<SegmentedControlHandler>(view, async handler =>
		{
			await view.OnLoadedAsync();
			Assert.True(GetPlatformSegmentButtons(handler)[1].Focus(WFocusState.Keyboard), "The segment does not take the keyboard focus.");

			// Two rebuilds before the first replacement is loaded
			view.SelectedSegmentColor = Colors.Red;
			view.SelectedTextColor = Colors.White;

			await AssertEventually(
				() => GetPlatformSegmentButtons(handler)[1].FocusState is WFocusState.Keyboard,
				timeout: visualStateTimeout,
				message: "The segment that replaced the focused segment never took the keyboard focus.");

			segments.Insert(0, "Hour");

			await AssertEventually(
				() => GetPlatformSegmentButtons(handler)[2].FocusState is WFocusState.Keyboard,
				timeout: visualStateTimeout,
				message: "The focused segment, now third, never took the keyboard focus back.");
		});
	}

	static WRadioButton[] GetPlatformSegmentButtons(SegmentedControlHandler handler) =>
		[.. handler.PlatformView.Children.Select(child => Assert.IsType<WRadioButton>(child))];

	static string[] GetPlatformSegmentTitles(SegmentedControlHandler handler) =>
		[.. GetPlatformSegmentButtons(handler).Select(button => button.Content as string ?? string.Empty)];

	static bool[] GetPlatformSegmentEnabledStates(SegmentedControlHandler handler) =>
		[.. GetPlatformSegmentButtons(handler).Select(button => button.IsEnabled)];

	static int GetPlatformSelectedIndex(SegmentedControlHandler handler) =>
		Array.FindIndex(GetPlatformSegmentButtons(handler), button => button.IsChecked is true);

	static void SelectPlatformSegmentAsUser(SegmentedControlHandler handler, int index) =>
		GetPlatformSegmentButtons(handler)[index].IsChecked = true;

	// The toggle button template shows the selected segment's colors on its ContentPresenter through a visual state storyboard
	static Task AssertSelectedSegmentColorsEventually(SegmentedControlHandler handler, Color backgroundColor, Color textColor) =>
		AssertEventually(() =>
		{
			var selectedSegmentButton = GetPlatformSegmentButtons(handler)[GetPlatformSelectedIndex(handler)];

			return WVisualTreeHelper.GetChildrenCount(selectedSegmentButton) > 0
				&& WVisualTreeHelper.GetChild(selectedSegmentButton, 0) is WContentPresenter contentPresenter
				&& contentPresenter.Background is WSolidColorBrush background
				&& contentPresenter.Foreground is WSolidColorBrush foreground
				&& background.Color == backgroundColor.ToWindowsColor()
				&& foreground.Color == textColor.ToWindowsColor();
		}, timeout: visualStateTimeout, message: "The selected segment never showed the selected colors.");
}