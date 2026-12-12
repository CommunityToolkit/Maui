using System.Collections.Concurrent;

namespace CommunityToolkit.Maui.UnitTests.Mocks;

// Unlike QueueingDispatcher, a dispatch is only required off the thread that created it, so a test can tell a worker thread from the UI thread
sealed class ThreadAwareQueueingDispatcherProvider(ConcurrentQueue<Action> dispatchedActions) : IDispatcherProvider
{
	readonly ThreadAwareQueueingDispatcher dispatcher = new(Environment.CurrentManagedThreadId, dispatchedActions);

	public IDispatcher? GetForCurrentThread() => dispatcher;
}

sealed class ThreadAwareQueueingDispatcher(int uiThreadId, ConcurrentQueue<Action> dispatchedActions) : IDispatcher
{
	public bool IsDispatchRequired => Environment.CurrentManagedThreadId != uiThreadId;

	public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

	public bool Dispatch(Action action)
	{
		dispatchedActions.Enqueue(action);
		return true;
	}

	public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
}
