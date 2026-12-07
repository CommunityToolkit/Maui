namespace CommunityToolkit.Maui.Extensions;

static class SafeFireAndForgetExtensions
{
	/// <summary>
	/// Awaits a <see cref="Task"/> that its caller can't await, for example because the caller is a synchronous callback,
	/// and hands any exception it throws to <paramref name="onException"/>.
	/// </summary>
	/// <param name="task">The task to await.</param>
	/// <param name="onException">Runs when the task throws. It must not throw, because the exception would end the app.</param>
	/// <param name="continueOnCapturedContext">Whether <paramref name="onException"/> runs on the context that was current at the call.</param>
	internal static void SafeFireAndForget(this Task task, in Action<Exception> onException, in bool continueOnCapturedContext = false)
	{
		HandleSafeFireAndForget(task, continueOnCapturedContext, onException);
	}

	static async void HandleSafeFireAndForget(Task task, bool continueOnCapturedContext, Action<Exception> onException)
	{
		try
		{
			await task.ConfigureAwait(continueOnCapturedContext);
		}
		catch (Exception exception)
		{
			onException(exception);
		}
	}
}
