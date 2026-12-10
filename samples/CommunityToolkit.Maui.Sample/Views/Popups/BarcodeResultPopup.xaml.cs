using CommunityToolkit.Maui.Sample.ViewModels.Views;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.Sample.Views.Popups;

public partial class BarcodeResultPopup : Popup
{
	public BarcodeResultPopup(BarcodeResultPopupViewModel viewModel)
	{
		InitializeComponent();
		BindingContext = viewModel;
	}

	async void OnScanAgainClicked(object? sender, EventArgs e) => await CloseAsync();
}