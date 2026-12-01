using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.UnitTests.Views;

sealed class FakePopoverPresenter : IPopoverPresenter
{
	Action? handleDismissedByUser;

	public int ShowCount { get; private set; }

	public int HideCount { get; private set; }

	public PopoverOptions? Options { get; private set; }

	public View? Anchor { get; private set; }

	public Exception? ShowException { get; init; }

	public Exception? HideException { get; init; }

	public Task ShowAsync(Popover popover, View anchor, PopoverOptions options, Action handleDismissedByUser, CancellationToken token)
	{
		ShowCount++;
		Anchor = anchor;
		Options = options;

		if (ShowException is Exception exception)
		{
			return Task.FromException(exception);
		}

		this.handleDismissedByUser = handleDismissedByUser;
		return Task.CompletedTask;
	}

	public Task HideAsync(CancellationToken token)
	{
		HideCount++;

		if (HideException is Exception exception)
		{
			return Task.FromException(exception);
		}

		handleDismissedByUser = null;
		return Task.CompletedTask;
	}

	public void DismissByUser()
	{
		var handleDismissal = handleDismissedByUser ?? throw new InvalidOperationException("The popover is not shown.");
		handleDismissedByUser = null;
		handleDismissal();
	}
}
