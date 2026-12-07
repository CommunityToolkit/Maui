using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Sample.ViewModels.Views;

namespace CommunityToolkit.Maui.Sample.Pages.Views;

/// <summary>Demonstrates barcode scanning using platform-native camera processing.</summary>
public partial class PlatformSpecificBarcodeScanningPage : BasePage<PlatformSpecificBarcodeScanningViewModel>
{
	/// <summary>Initializes the platform-native camera processing barcode scanning page.</summary>
	/// <param name="viewModel">The view model that receives detected barcodes.</param>
	public PlatformSpecificBarcodeScanningPage(PlatformSpecificBarcodeScanningViewModel viewModel) : base(viewModel)
	{
		InitializeComponent();
		Camera.ErrorOccurred += OnCameraErrorOccurred;
		Camera.Scenario = new PlatformBarcodeScanningScenario { Command = viewModel.CodeDetectedCommand };
	}

	void OnCameraErrorOccurred(object? sender, ErrorOccurredEventArgs e) => BindingContext.ShowError(e.Exception);

	/// <inheritdoc/>
	protected override async void OnAppearing()
	{
		base.OnAppearing();

		try
		{
			if (OperatingSystem.IsAndroid() && await Permissions.RequestAsync<Permissions.Camera>() is not PermissionStatus.Granted)
			{
				await DisplayAlertAsync("Camera permission required", "Grant camera access to scan barcodes.", "OK");
				return;
			}

			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
			await BindingContext.RefreshCameras(timeout.Token);
		}
		catch (OperationCanceledException)
		{
			// The camera refresh timed out or was canceled.
		}
		catch (Exception exception)
		{
			System.Diagnostics.Trace.TraceError($"Unable to initialize barcode scanning: {exception}");
		}
	}
}
