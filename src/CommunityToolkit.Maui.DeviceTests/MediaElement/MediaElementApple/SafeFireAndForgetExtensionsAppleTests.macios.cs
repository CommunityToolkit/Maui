using CommunityToolkit.Maui.Media.Services;

namespace CommunityToolkit.Maui.DeviceTests;

// MediaElement's own copy of SafeFireAndForget runs MediaManager's AVPlayerItem status handler. #3487: CoreCLR on iOS and Mac Catalyst never
// entered its filtered catch clause in a Debug build, so a canceled handler crashed the app and a failed MediaOpened handler was not logged.
[Category(TestCategory.MediaElementApple)]
public class SafeFireAndForgetExtensionsAppleTests : AppleMediaElementTestBase
{
	const string valueTaskOverload = "ValueTask";
	const string valueTaskOfTOverload = "ValueTask<T>";
	const string valueTaskOfTExceptionOverload = "ValueTask, TException";
	const string valueTaskOfTOfTExceptionOverload = "ValueTask<T>, TException";
	const string taskOverload = "Task";
	const string taskOfTExceptionOverload = "Task, TException";
	const string configureAwaitOptionsOverload = "Task, ConfigureAwaitOptions";
	const string configureAwaitOptionsOfTExceptionOverload = "Task, ConfigureAwaitOptions, TException";

	static readonly TimeSpan outcomeTimeout = TimeSpan.FromSeconds(10);

	static readonly string[] overloads =
	[
		valueTaskOverload, valueTaskOfTOverload, valueTaskOfTExceptionOverload, valueTaskOfTOfTExceptionOverload,
		taskOverload, taskOfTExceptionOverload, configureAwaitOptionsOverload, configureAwaitOptionsOfTExceptionOverload
	];

	public static TheoryData<string, bool> Overloads
	{
		get
		{
			var data = new TheoryData<string, bool>();
			foreach (var overload in overloads)
			{
				data.Add(overload, false);
				data.Add(overload, true);
			}

			return data;
		}
	}

	public static TheoryData<string> OverloadsOfTException =>
		[valueTaskOfTExceptionOverload, valueTaskOfTOfTExceptionOverload, taskOfTExceptionOverload, configureAwaitOptionsOfTExceptionOverload];

	[Theory]
	[MemberData(nameof(Overloads))]
	public async Task ExceptionReachesTheHandlerAndDoesNotEscape(string overload, bool doesFaultAfterTheStart)
	{
		var failure = new OperationCanceledException("The handler of a replaced item was canceled.");
		var handledSource = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

		var escapedTask = EscapedExceptionRecorder.StartAndFault(failure, doesFaultAfterTheStart,
			task => StartSafeFireAndForget(overload, task, exception => handledSource.TrySetResult(exception)));

		var outcomeTask = await Task.WhenAny(handledSource.Task, escapedTask).WaitAsync(outcomeTimeout);
		Assert.Same(handledSource.Task, outcomeTask);
		Assert.Same(failure, await handledSource.Task);
	}

	[Theory]
	[MemberData(nameof(Overloads))]
	public async Task ExceptionEscapesWithoutAHandler(string overload, bool doesFaultAfterTheStart)
	{
		var failure = new InvalidOperationException("The task failed.");

		var escapedTask = EscapedExceptionRecorder.StartAndFault(failure, doesFaultAfterTheStart, task => StartSafeFireAndForget(overload, task, null));

		Assert.Same(failure, await escapedTask.WaitAsync(outcomeTimeout));
	}

	[Theory]
	[MemberData(nameof(OverloadsOfTException))]
	public async Task ExceptionOfAnotherTypeEscapesWithoutReachingTheHandler(string overload)
	{
		var failure = new OperationCanceledException("The task was canceled.");
		var wasHandlerCalled = false;

		var escapedTask = EscapedExceptionRecorder.StartAndFault(failure, false,
			task => StartSafeFireAndForgetForInvalidOperationException(overload, task, _ => wasHandlerCalled = true));

		Assert.Same(failure, await escapedTask.WaitAsync(outcomeTimeout));
		Assert.False(wasHandlerCalled);
	}

	static async Task<int> GetResultAsync(Task task)
	{
		await task;
		return 0;
	}

	static void StartSafeFireAndForget(string overload, Task task, Action<Exception>? onException)
	{
		switch (overload)
		{
			case valueTaskOverload:
				new ValueTask(task).SafeFireAndForget(onException, continueOnCapturedContext: true);
				break;
			case valueTaskOfTOverload:
				new ValueTask<int>(GetResultAsync(task)).SafeFireAndForget(onException, continueOnCapturedContext: true);
				break;
			case valueTaskOfTExceptionOverload:
				new ValueTask(task).SafeFireAndForget<Exception>(onException, continueOnCapturedContext: true);
				break;
			case valueTaskOfTOfTExceptionOverload:
				new ValueTask<int>(GetResultAsync(task)).SafeFireAndForget<int, Exception>(onException, continueOnCapturedContext: true);
				break;
			case taskOverload:
				task.SafeFireAndForget(onException, continueOnCapturedContext: true);
				break;
			case taskOfTExceptionOverload:
				task.SafeFireAndForget<Exception>(onException, continueOnCapturedContext: true);
				break;
			case configureAwaitOptionsOverload:
				task.SafeFireAndForget(ConfigureAwaitOptions.ContinueOnCapturedContext, onException);
				break;
			case configureAwaitOptionsOfTExceptionOverload:
				task.SafeFireAndForget<Exception>(ConfigureAwaitOptions.ContinueOnCapturedContext, onException);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(overload), overload, null);
		}
	}

	static void StartSafeFireAndForgetForInvalidOperationException(string overload, Task task, Action<InvalidOperationException> onException)
	{
		switch (overload)
		{
			case valueTaskOfTExceptionOverload:
				new ValueTask(task).SafeFireAndForget(onException, continueOnCapturedContext: true);
				break;
			case valueTaskOfTOfTExceptionOverload:
				new ValueTask<int>(GetResultAsync(task)).SafeFireAndForget(onException, continueOnCapturedContext: true);
				break;
			case taskOfTExceptionOverload:
				task.SafeFireAndForget(onException, continueOnCapturedContext: true);
				break;
			case configureAwaitOptionsOfTExceptionOverload:
				task.SafeFireAndForget(ConfigureAwaitOptions.ContinueOnCapturedContext, onException);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(overload), overload, null);
		}
	}
}