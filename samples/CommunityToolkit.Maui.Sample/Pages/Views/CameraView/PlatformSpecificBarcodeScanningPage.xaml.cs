using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

public partial class PlatformSpecificBarcodeScanningPage : BasePage<PlatformSpecificBarcodeScanningViewModel>
{
	public PlatformSpecificBarcodeScanningPage(PlatformSpecificBarcodeScanningViewModel viewModel) : base(viewModel)
	{
		InitializeComponent();
		Camera.Scenario = new PlatformBarcodeScanningScenario { Command = viewModel.CodeDetectedCommand };
	}

	protected override async void OnAppearing()
	{
		base.OnAppearing();

		using var cancellationTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(3));
		await BindingContext.RefreshCamerasCommand.ExecuteAsync(cancellationTokenSource.Token);
	}
}