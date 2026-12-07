---
description: 'Best practices for writing asynchronous C# code: Task/ValueTask usage, CancellationToken support, avoiding async void, ConfigureAwait guidance'
applyTo: '**/*.cs'
---

# Async Programming Best Practices

This cheat sheet should serve as a quick reminder of best practices when writing asynchronous code. Following these guidelines will help you avoid common pitfalls such as unobserved exceptions, deadlocks, and unexpected UI blocking.

## DOs
- **Await Every Task and ValueTask:**
  Await every `Task` and `ValueTask`, so that no task can fault without anyone knowing. A task doesn't have to be awaited where it starts: keep it in a local (or, rarely, a field) and await it later. Await a `ValueTask` exactly once. `Task.Run(() => speech.DisposeAsync())` returns a `Task<ValueTask>` whose `ValueTask` nothing awaits, so write `Task.Run(async () => await speech.DisposeAsync())`. Full rule: [CONTRIBUTING.md](../../CONTRIBUTING.md#await-every-task-and-valuetask).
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
  Never write `_ = Task.Run(...)` or `_ = LoadAsync()`, and never start a task that nothing keeps: if it faults, nobody knows. CS4014 only checks `async` methods, and a discard hides the task from it. From code that can't await, use the `SafeFireAndForget` extension, which awaits the task and hands any fault to its `onException` handler (in library code, a handler that takes `Exception`). Two exceptions are a code smell and need a comment that says why: after the task completed, reading its `Exception` and handling the fault; and a `ContinueWith` that reads `Exception` and handles the fault, can't throw and passes `TaskScheduler.Default` (the build warns when it's missing, CA2008), whose returned task may then be discarded. Handling means what a `catch` block does: log, report or rethrow it, or ignore one exception type you expect, such as `OperationCanceledException`. `_ = task.Exception;` alone doesn't handle it. Only a task that can't fault needs no `await`: `Task.Delay`, an already-complete task, or a `TaskCompletionSource` task our code never faults.
  