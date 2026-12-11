namespace CommunityToolkit.Maui.UnitTests.Mocks;

// IsDispatchRequired is false like on the main thread, but a dispatched action waits: unlike MockDispatcher, it shows whether the update ran inline
sealed class MainThreadQueueingDispatcherProvider(Queue<Action> dispatchedActions) : IDispatcherProvider
{
	readonly MainThreadQueueingDispatcher dispatcher = new(dispatchedActions);

	public IDispatcher? GetForCurrentThread() => dispatcher;
}

sealed class MainThreadQueueingDispatcher(Queue<Action> dispatchedActions) : IDispatcher
{
	public bool IsDispatchRequired => false;

	public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

	public bool Dispatch(Action action)
	{
		dispatchedActions.Enqueue(action);
		return true;
	}

	public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
}
