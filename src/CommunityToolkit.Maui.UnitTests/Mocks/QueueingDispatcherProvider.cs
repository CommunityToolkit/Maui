namespace CommunityToolkit.Maui.UnitTests.Mocks;

// Unlike MockDispatcher, it keeps every dispatched action, so a test decides when (and whether) it runs
sealed class QueueingDispatcherProvider(Queue<Action> dispatchedActions) : IDispatcherProvider
{
	readonly QueueingDispatcher dispatcher = new(dispatchedActions);

	public IDispatcher? GetForCurrentThread() => dispatcher;
}

sealed class QueueingDispatcher(Queue<Action> dispatchedActions) : IDispatcher
{
	public bool IsDispatchRequired => true;

	public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

	public bool Dispatch(Action action)
	{
		dispatchedActions.Enqueue(action);
		return true;
	}

	public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);
}
