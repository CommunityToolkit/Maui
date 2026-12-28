using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Views;

namespace CommunityToolkit.Maui.UnitTests.Views;

sealed class FakePopoverPresenter : IPopoverPresenter
{
	readonly TaskCompletionSource shownSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
	readonly TaskCompletionSource hideStartedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public PopoverAnchorAvailability AnchorAvailability { get; set; } = PopoverAnchorAvailability.Available;

	public TaskCompletionSource? ShowCompletionSource { get; init; }

	public TaskCompletionSource? HideCompletionSource { get; init; }

	public bool StopsShowingWhenTheTokenIsCanceled { get; init; }

	public Exception? ShowException { get; init; }

	public Exception? HideException { get; init; }

	public bool ThrowsSynchronouslyFromHide { get; init; }

	public int ShowCount { get; private set; }

	public int HideCount { get; private set; }

	public Task HideStartedTask => hideStartedSource.Task;

	public Task ShownTask => shownSource.Task;

	public PopoverPresentationRequest? Request { get; private set; }

	public PopoverAnchorAvailability GetAnchorAvailability(View anchor) => AnchorAvailability;

	public Task ShowAsync(PopoverPresentationRequest request)
	{
		ShowCount++;
		Request = request;
		shownSource.TrySetResult();

		if (ShowException is Exception exception)
		{
			return Task.FromException(exception);
		}

		return StopsShowingWhenTheTokenIsCanceled && ShowCompletionSource is not null
			? ShowCompletionSource.Task.WaitAsync(request.Token)
			: ShowCompletionSource?.Task ?? Task.CompletedTask;
	}

	public Task HideAsync()
	{
		HideCount++;
		hideStartedSource.TrySetResult();

		if (ThrowsSynchronouslyFromHide)
		{
			throw HideException ?? new InvalidOperationException("Hide failed synchronously");
		}

		if (HideException is Exception exception)
		{
			return Task.FromException(exception);
		}

		return HideCompletionSource?.Task ?? Task.CompletedTask;
	}

	public void DismissByUser() => CloseNatively(PopoverCloseReason.DismissedByUser);

	public void CloseNatively(PopoverCloseReason closeReason)
	{
		var request = Request ?? throw new InvalidOperationException("The popover is not shown.");
		request.HandleNativePopoverClosed(closeReason);
	}

	public void ReportAnchorUnavailable()
	{
		var request = Request ?? throw new InvalidOperationException("The popover is not shown.");
		request.HandleAnchorUnavailable();
	}
}