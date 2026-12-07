---
description: 'Best practices for writing asynchronous C# code: Task/ValueTask usage, CancellationToken support, avoiding async void, ConfigureAwait guidance'
applyTo: '**/*.cs'
---

# Async Programming Best Practices

This cheat sheet should serve as a quick reminder of best practices when writing asynchronous code. Following these guidelines will help you avoid common pitfalls such as unobserved exceptions, deadlocks, and unexpected UI blocking.

## DOs
- **Await Every Task and ValueTask:**
  Await every `Task` and `ValueTask`, so that no task can fault without anyone knowing. A task doesn't have to be awaited where it starts: return it to the caller, or keep it in a local (or, rarely, a field) and await it later. Await a `ValueTask` exactly once. `Task.Run(() => speech.DisposeAsync())` returns a `Task<ValueTask>` whose `ValueTask` nothing awaits, so write `Task.Run(async () => await speech.DisposeAsync())`. Full rule: [CONTRIBUTING.md](../../CONTRIBUTING.md#await-every-task-and-valuetask).
- **Use Async Task/Task<T> Methods:**
  Prefer returning `Task`, `Task<T>`, `ValueTask` or `ValueTask<T>` over `async void` so that exceptions can be observed, and methods are easily composable and testable.
- **Name Methods with the "Async" Suffix Only When Necessary:**
  Clearly differentiate asynchronous methods (e.g., `GetDataAsync()`) from synchronous ones (e.g., `GetData()`), if there's a synchronous counterpart.
- **Require Cancellation Token as a Parameter for all Asynchronous Methods:**
  Allow cancellation by accepting a `CancellationToken` in async methods.
- **Use ConfigureAwait(false) When Appropriate:**
  In library code use `ConfigureAwait(false)` to avoid unnecessary context switches and potential deadlocks. Do not use it in UI code where you need to resume on the original context.
- **Keep Async Code “Async All the Way”:**
  Propagate async all the way from the entry point (like event handlers or controller actions) rather than mixing sync and async code.
- **Report Progress and Handle Exceptions Properly:**
  Use tools like `IProgress<T>` to report progress and always catch exceptions at the appropriate level when awaiting tasks.

## DON'Ts
- **Avoid async void Methods:**
  Except for event handlers and overriding methods, never use `async void` because their exceptions are not observable and they're difficult to test. An `async` lambda passed where an `Action` is expected is `async void` too, for example `MainThread.BeginInvokeOnMainThread(async () => ...)`: await the awaitable version (`MainThread.InvokeOnMainThreadAsync`), or use `SafeFireAndForget` from code that can't await.
- **Don't Block on Async Code:**
  Avoid using `.Wait()` or `.Result` as these can lead to deadlocks and wrap exceptions in `AggregateException`. If you must block, consider using `GetAwaiter().GetResult()`.
- **Don't Mix Blocking and Async Code:**
  Blocking the calling thread in an otherwise async flow (e.g., by mixing synchronous calls with async ones) may cause deadlocks and performance issues.
- **Avoid Wrapping Return Task in Try/Catch or Using Blocks:**
  When a method returns a `Task`, wrapping it in a try/catch or using block may lead to unexpected behaviour because the task completes outside those blocks.  For these scenarios use `async/await`.
- **Never Discard a Task:**
  Never write `_ = Task.Run(...)` or `_ = LoadAsync()`, and never start a task that nothing keeps: if it faults, nobody knows. CS4014 misses many cases: outside an `async` method it only checks calls to methods declared `async` in the same project, and a discard hides the task from it.
  - From code that can't await, use the `SafeFireAndForget` extension. It awaits the task and hands any fault to its `onException` handler; library code passes one that takes `Exception`.
  - Only a task that can't fault or be canceled needs no `await`: `Task.Delay` without a `CancellationToken`, `Task.CompletedTask`, `Task.FromResult`, or a `TaskCompletionSource` task our code completes only with `SetResult` or `TrySetResult`.
  - In a test, `Assert.Throws<ArgumentNullException>(() => { _ = LoadAsync(null); })` is fine: it proves the method throws before it returns a task.
  - Two exceptions, only where the code can't await, are a code smell and need a comment that says why. Each must handle the fault the way a `catch` block does: log, report or rethrow it, or ignore one exception type you expect, such as `OperationCanceledException`. `_ = task.Exception;` alone doesn't handle it.
    - After the task has completed, read its `Exception` and handle the fault.
    - A `ContinueWith` whose continuation reads `Exception`, handles the fault and can't throw. Pass `TaskScheduler.Default` (CA2008 warns when no scheduler is passed). The task `ContinueWith` returns can't fault, so it may be discarded.
- **Avoid ConfigureAwaitOptions.SuppressThrowing:**
  It swallows every fault of the task, also when passed to `SafeFireAndForget`. Its only use that needs no comment is awaiting a `Task.Delay` with a `CancellationToken`, where it replaces a `try`/`catch (OperationCanceledException)`. Any other use needs a comment that justifies it in full.
  