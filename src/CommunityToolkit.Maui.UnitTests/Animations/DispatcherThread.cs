using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Maui.UnitTests.Mocks;
using Xunit;

namespace CommunityToolkit.Maui.UnitTests.Animations;

// Stands for the UI thread of an app: its SynchronizationContext is not the default one, and a dispatch from any other thread queues to it.
// Unless told otherwise, that thread runs the dispatched action, and everything the action queued, before the dispatching thread goes on
sealed class DispatcherThread : IDispatcher
{
	static readonly TimeSpan waitTimeout = TimeSpan.FromSeconds(5);

	readonly int threadId = Environment.CurrentManagedThreadId;
	readonly SynchronizationContext synchronizationContext = SynchronizationContext.Current ?? throw new InvalidOperationException("Run on an AsyncContext.");
	readonly ConcurrentQueue<string> changesOffTheDispatcherThread = new();

	public DispatcherThread() => DispatcherProvider.SetCurrent(new Provider(this));

	public bool ShouldRefuseDispatch { get; set; }

	public bool ShouldWaitForDispatchedWork { get; set; } = true;

	public bool IsDispatchRequired => Environment.CurrentManagedThreadId != threadId;

	public Label CreateAnimatedView()
	{
		var label = new Label
		{
			Opacity = 0.9,
			Scale = 0.8,
			Rotation = 30,
			RotationX = 20,
			RotationY = 10,
			ScaleX = 1.1,
			ScaleY = 0.9,
			TranslationX = 12,
			TranslationY = 7,
			AnchorY = 0.7
		};
		label.EnableAnimations();
		label.PropertyChanged += RecordChangeOffTheDispatcherThread;

		return label;
	}

	public Task WaitForChangeAsync(VisualElement view)
	{
		var changeSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		view.PropertyChanged += HandlePropertyChanged;

		return changeSource.Task.WaitAsync(waitTimeout, TestContext.Current.CancellationToken);

		void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			view.PropertyChanged -= HandlePropertyChanged;
			changeSource.TrySetResult();
		}
	}

	public void AssertNoChangeOffTheDispatcherThread(string moment) =>
		Assert.True(changesOffTheDispatcherThread.IsEmpty, $"The view changed off the dispatcher thread {moment}: {string.Join(", ", changesOffTheDispatcherThread)}.");

	public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

	public bool Dispatch(Action action)
	{
		if (ShouldRefuseDispatch)
		{
			return false;
		}

		if (!IsDispatchRequired || !ShouldWaitForDispatchedWork)
		{
			synchronizationContext.Post(_ => action(), null);
			return true;
		}

		using var dispatchedWorkRanSignal = new ManualResetEventSlim();
		synchronizationContext.Post(_ =>
		{
			try
			{
				action();
			}
			finally
			{
				synchronizationContext.Post(_ => dispatchedWorkRanSignal.Set(), null);
			}
		}, null);

		if (!dispatchedWorkRanSignal.Wait(waitTimeout))
		{
			throw new TimeoutException("The dispatcher thread did not run the dispatched action.");
		}

		return true;
	}

	public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);

	void RecordChangeOffTheDispatcherThread(object? sender, PropertyChangedEventArgs e)
	{
		if (IsDispatchRequired)
		{
			changesOffTheDispatcherThread.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{e.PropertyName} on thread {Environment.CurrentManagedThreadId}"));
		}
	}

	sealed class Provider(IDispatcher dispatcher) : IDispatcherProvider
	{
		public IDispatcher GetForCurrentThread() => dispatcher;
	}
}
