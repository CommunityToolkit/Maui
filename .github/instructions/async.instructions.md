---
description: 'Best practices for writing asynchronous C# code: Task/ValueTask usage, CancellationToken support, avoiding async void, ConfigureAwait guidance'
applyTo: '**/*.cs'
---

# Async Programming Best Practices

This cheat sheet should serve as a quick reminder of best practices when writing asynchronous code. Following these guidelines will help you avoid common pitfalls such as unobserved exceptions, deadlocks, and unexpected UI blocking.

## DOs
- **Await Every Task and ValueTask:**
  Await every `Task` and `ValueTask`, so that no task can fault without anyone knowing. Return it, or keep it in a local (or, rarely, a field) and await it later. Full rule, with the allowed forms and the two exceptions: [CONTRIBUTING.md](../../CONTRIBUTING.md#await-every-task-and-valuetask).
- **Pass TaskScheduler.Default to ContinueWith and Task.Factory.StartNew:**
  Unless the work must run on another scheduler on purpose. Without one, they use the scheduler of whichever task is running at the call (CA2008 warns).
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
  Never write `_ = Task.Run(...)` or `_ = LoadAsync()`, and never start a task that nothing keeps: if it faults, nobody knows. CS4014 misses discards and most calls outside `async` methods. From code that can't await, use `SafeFireAndForget`, in library code with a handler that takes `Exception`. Watch for `Task.Run(() => speech.DisposeAsync())`: it returns a `Task<ValueTask>`, and awaiting it doesn't await the `ValueTask`.
- **Avoid ConfigureAwaitOptions.SuppressThrowing:**
  It swallows every fault of the task. The one valid use is on a `Task.Delay` with a token, where it replaces a `try`/`catch (OperationCanceledException)`: `await Task.Delay(delay, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);`. Like `ConfigureAwait(false)`, it doesn't return to the captured context; to stay on the UI thread, add `| ConfigureAwaitOptions.ContinueOnCapturedContext`. Any other use needs a comment that explains in full why every fault of that task is safe to ignore.
