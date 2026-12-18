using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.UnitTests.Views;

public abstract class BasePopoverTest : BaseViewTest
{
	protected BasePopoverTest()
	{
		Window = Application.Current?.Windows[0] ?? throw new InvalidOperationException("Unable to locate Window");
		Window.Page = new ContentPage { Content = Anchor };
		Anchor.Arrange(new Rect(0, 0, 100, 40));
	}

	protected Button Anchor { get; } = new();

	protected Window Window { get; }

	internal static Popover CreatePopover(FakePopoverPresenter presenter) => new() { CreatePresenter = () => presenter };

	internal static Popover<T> CreatePopover<T>(FakePopoverPresenter presenter) => new() { CreatePresenter = () => presenter };

	protected static Button CreateArrangedAnchorInNewWindow(out Window newWindow)
	{
		var newAnchor = new Button();
		newWindow = new Window(new ContentPage { Content = newAnchor });
		newAnchor.Arrange(new Rect(0, 0, 100, 40));
		return newAnchor;
	}
}
