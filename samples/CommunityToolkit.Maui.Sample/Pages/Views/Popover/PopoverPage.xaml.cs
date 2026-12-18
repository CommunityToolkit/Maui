using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class PopoverPage : BasePage<PopoverViewModel>
{
	readonly IReadOnlyList<Button> anchorButtons;

	public PopoverPage(PopoverViewModel viewModel) : base(viewModel)
	{
		InitializeComponent();

		anchorButtons =
		[
			TopStartButton, TopButton, TopEndButton,
			StartButton, CenterButton, EndButton,
			BottomStartButton, BottomButton, BottomEndButton
		];

		PlacementPicker.ItemsSource = Enum.GetValues<PopoverPlacement>().ToList();
		PlacementPicker.SelectedItem = PopoverPlacement.Default;
	}

	Popover<string> CreatePopover(View anchor)
	{
		var popover = new Popover<string> { Padding = 12 };
		var okButton = new Button { Text = "OK" };
		var hideAnchorButton = new Button { Text = "Hide this button" };
		var entry = new Entry { Placeholder = "Your name", WidthRequest = 200 };

		okButton.Clicked += async (_, _) =>
		{
			okButton.IsEnabled = false;
			await popover.TryCloseAsync(entry.Text ?? string.Empty, CancellationToken.None);
		};

		hideAnchorButton.Clicked += (_, _) => anchor.IsVisible = false;

		var layout = new VerticalStackLayout { Spacing = 8 };
		layout.Add(new Label { Text = "What is your name?" });
		layout.Add(entry);
		layout.Add(okButton);
		layout.Add(hideAnchorButton);

		if (LongContentSwitch.IsToggled)
		{
			for (var line = 1; line <= 50; line++)
			{
				layout.Add(new Label { Text = $"Line {line}" });
			}

			popover.Content = new ScrollView { Content = layout };
		}
		else
		{
			popover.Content = layout;
		}

		return popover;
	}

	void OnRightToLeftSwitchToggled(object? sender, ToggledEventArgs e) =>
		FlowDirection = e.Value ? FlowDirection.RightToLeft : FlowDirection.MatchParent;

	void OnShowAllButtonsClicked(object? sender, EventArgs e)
	{
		foreach (var button in anchorButtons)
		{
			button.IsVisible = true;
		}
	}

	async void OnAnchorButtonClicked(object? sender, EventArgs e)
	{
		if (sender is not View anchor)
		{
			return;
		}

		var options = new PopoverOptions
		{
			Placement = PlacementPicker.SelectedItem is PopoverPlacement placement ? placement : PopoverPlacement.Default,
			CanBeDismissedByTappingOutsideOfPopover = CanBeDismissedSwitch.IsToggled
		};

		var popover = CreatePopover(anchor);

		ResultLabel.Text = UseShowAsyncSwitch.IsToggled
			? await ShowAsyncAndDescribeResult(popover, anchor, options)
			: await popover.TryShowAsync(anchor, options, CancellationToken.None) switch
			{
				IPopoverResult<string> { CloseReason: PopoverCloseReason.ClosedByApp } result => $"Hello, {result.Result}!",
				IPopoverResult<string> result => $"The popover closed: {result.CloseReason}.",
				PopoverAnchorUnavailableException exception => $"This button can't show a popover: {exception.Message}",
				Exception exception => $"The popover could not be shown: {exception.Message}"
			};
	}

	static async Task<string> ShowAsyncAndDescribeResult(Popover<string> popover, View anchor, PopoverOptions options)
	{
		try
		{
			var result = await popover.ShowAsync(anchor, options, CancellationToken.None);
			return result.CloseReason is PopoverCloseReason.ClosedByApp
				? $"Hello, {result.Result}!"
				: $"The popover closed: {result.CloseReason}.";
		}
		catch (PopoverAnchorUnavailableException exception)
		{
			return $"This button can't show a popover: {exception.Message}";
		}
		catch (Exception exception)
		{
			return $"The popover could not be shown: {exception.Message}";
		}
	}
}
