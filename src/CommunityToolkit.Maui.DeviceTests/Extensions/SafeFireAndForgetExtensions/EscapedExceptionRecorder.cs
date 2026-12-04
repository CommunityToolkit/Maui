namespace CommunityToolkit.Maui.DeviceTests;

// An exception that escapes an async void method, such as SafeFireAndForget's, is posted to the SynchronizationContext that was current when the
// method started. Without this recorder it would reach the app's main loop and crash the app.
sealed class EscapedExceptionRecorder : SynchronizationContext
{
	readonly TaskCompletionSource<Exception> escapedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public Task<Exception> EscapedTask => escapedSource.Task;

	/// <summary>Runs <paramref name="start"/> with a task that faults with <paramref name="failure"/> before or after it starts.</summary>
	/// <returns>The exception that escaped.</returns>
	public static Task<Exception> StartAndFault(Exception failure, bool doesFaultAfterTheStart, Action<Task> start)
	{
		var recorder = new EscapedExceptionRecorder();
		var taskSource = new TaskCompletionSource();
		if (!doesFaultAfterTheStart)
		{
			taskSource.SetException(failure);
		}

		var previousContext = Current;
		SetSynchronizationContext(recorder);
		try
		{
			start(taskSource.Task);
		}
		finally
		{
			SetSynchronizationContext(previousContext);
		}

		if (doesFaultAfterTheStart)
		{
			taskSource.SetException(failure);
		}

		return recorder.EscapedTask;
	}

	public override void Post(SendOrPostCallback d, object? state)
	{
		try
		{
			d(state);
		}
		catch (Exception exception)
		{
			escapedSource.TrySetResult(exception);
		}
	}

	public override void Send(SendOrPostCallback d, object? state) => Post(d, state);
}