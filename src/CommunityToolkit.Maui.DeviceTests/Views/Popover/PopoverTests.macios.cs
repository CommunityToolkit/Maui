using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.ViewController?.PresentingViewController is not null;

	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInMauiWindowAsync(page, isPagePresentedModally: false, page, _ => scenario());
}
