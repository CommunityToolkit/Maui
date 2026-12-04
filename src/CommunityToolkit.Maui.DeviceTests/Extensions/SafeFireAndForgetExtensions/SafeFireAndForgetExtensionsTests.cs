using CommunityToolkit.Maui.Extensions;

namespace CommunityToolkit.Maui.DeviceTests;

[Category(TestCategory.SafeFireAndForgetExtensions)]
public class SafeFireAndForgetExtensionsTests : CommunityToolkitHandlerTestBase
{
	const string valueTaskOverload = "ValueTask";
	const string valueTaskOfTExceptionOverload = "ValueTask, TException";
	const string taskOverload = "Task";
	const string taskOfTExceptionOverload = "Task, TException";
	const string configureAwaitOptionsOverload = "Task, ConfigureAwaitOptions";
	const string configureAwaitOptionsOfTExceptionOverload = "Task, ConfigureAwaitOptions, TException";

	static readonly TimeSpan outcomeTimeout = TimeSpan.FromSeconds(10);

	public static TheoryData<string, bool> Overloads => new()
	{
		{ valueTaskOverload, false },
		{ valueTaskOverload, true },
		{ valueTaskOfTExceptionOverload, false },
		{ valueTaskOfTExceptionOverload, true },
		{ taskOverload, false },
		{ taskOverload, true },
		{ taskOfTExceptionOverload, false },
		{ taskOfTExceptionOverload, true },
		{ configureAwaitOptionsOverload, false },
		{ configureAwaitOptionsOverload, true },
		{ configureAwaitOptionsOfTExceptionOverload, false },
		{ configureAwaitOptionsOfTExceptionOverload, true }
	};

	public static TheoryData<string> OverloadsOfTException => [valueTaskOfTExceptionOverload, taskOfTExceptionOverload, configureAwaitOptionsOfTExceptionOverload];

	// #3487: CoreCLR on iOS and Mac Catalyst never entered the filtered catch clause of a Debug build, so the exception escaped and crashed the app.
	[Theory]
	[MemberData(nameof(Overloads))]
	public async Task ExceptionReachesTheHandlerAndDoesNotEscape(string overload, bool doesFaultAfterTheStart)
	{
		var failure = new InvalidOperationException("The task failed.");
		var handledSource = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

		var escapedTask = EscapedExceptionRecorder.StartAndFault(failure, doesFaultAfterTheStart, task => StartSafeFireAndForget(overload, task, exception => handledSource.TrySetResult(exception)));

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

		var escapedTask = EscapedExceptionRecorder.StartAndFault(failure, false, task => StartSafeFireAndForgetForInvalidOperationException(overload, task, _ => wasHandlerCalled = true));

		Assert.Same(failure, await escapedTask.WaitAsync(outcomeTimeout));
		Assert.False(wasHandlerCalled);
	}

	static void StartSafeFireAndForget(string overload, Task task, Action<Exception>? onException)
	{
		switch (overload)
		{
			case valueTaskOverload:
				new ValueTask(task).SafeFireAndForget(onException, continueOnCapturedContext: true);
				break;
			case valueTaskOfTExceptionOverload:
				new ValueTask(task).SafeFireAndForget<Exception>(onException, continueOnCapturedContext: true);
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