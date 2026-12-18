using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class PopoverPage : BasePage<PopoverViewModel>
{
	public PopoverPage(PopoverViewModel viewModel) : base(viewModel)
	{
		InitializeComponent();
	}

	static Popover<string> CreateNamePopover()
	{
		var popover = new Popover<string> { Padding = 12 };
		var entry = new Entry { Placeholder = "Your name", WidthRequest = 200 };
		var okButton = new Button { Text = "OK" };
		okButton.Clicked += async (_, _) =>
		{
			okButton.IsEnabled = false;
			await popover.TryCloseAsync(entry.Text ?? string.Empty, CancellationToken.None);
		};

		popover.Content = new VerticalStackLayout
		{
			Spacing = 8,
			Children =
			{
				new Label { Text = "What is your name?" },
				entry,
				okButton
			}
		};

		return popover;
	}

	async void OnTopButtonClicked(object? sender, EventArgs e) => await ShowPopoverAsync(sender, PopoverPlacement.Top, CancellationToken.None);

	async void OnLeadingButtonClicked(object? sender, EventArgs e) => await ShowPopoverAsync(sender, PopoverPlacement.Leading, CancellationToken.None);

	async void OnDefaultButtonClicked(object? sender, EventArgs e) => await ShowPopoverAsync(sender, PopoverPlacement.Default, CancellationToken.None);

	async void OnTrailingButtonClicked(object? sender, EventArgs e) => await ShowPopoverAsync(sender, PopoverPlacement.Trailing, CancellationToken.None);

	async void OnBottomButtonClicked(object? sender, EventArgs e) => await ShowPopoverAsync(sender, PopoverPlacement.Bottom, CancellationToken.None);

	async Task ShowPopoverAsync(object? sender, PopoverPlacement placement, CancellationToken token)
	{
		if (sender is not View anchor)
		{
			return;
		}

		var options = new PopoverOptions
		{
			Placement = placement,
			CanBeDismissedByTappingOutsideOfPopover = CanBeDismissedSwitch.IsToggled
		};

		ResultLabel.Text = await CreateNamePopover().TryShowAsync(anchor, options, token) switch
		{
			IPopoverResult<string> { CloseReason: PopoverCloseReason.ClosedByApp } result => $"Hello, {result.Result}!",
			IPopoverResult<string> result => $"The popover closed: {result.CloseReason}.",
			PopoverAnchorUnavailableException exception => $"This button can't show a popover: {exception.Message}",
			Exception exception => $"The popover could not be shown: {exception.Message}"
		};
	}
}
