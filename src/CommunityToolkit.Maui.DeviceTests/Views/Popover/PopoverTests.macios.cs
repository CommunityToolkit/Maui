using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.DeviceTests;

public partial class PopoverTests
{
	static bool IsNativePopoverShown(PopoverPresenter presenter) => presenter.ViewController?.PresentingViewController is not null;

	static Rect GetNativePopoverBoundsInWindow(PopoverPresenter presenter) => throw new NotImplementedException();

	static Rect GetAnchorBoundsInWindow(View anchor) => throw new NotImplementedException();

	static Rect GetWindowBounds(View anchor) => throw new NotImplementedException();

	Task RunInPageAsync(ContentPage page, Func<Task> scenario) =>
		RunInMauiWindowAsync(page, isPagePresentedModally: false, page, _ => scenario());
}
