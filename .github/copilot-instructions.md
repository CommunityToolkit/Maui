# Overview
This document provides guidelines for using GitHub Copilot to contribute to the .NET MAUI Community Toolkit. It includes instructions on setting up your environment, writing code, and following best practices specific to .NET MAUI.

## Prerequisites
1.	Install the latest stable [.NET SDK](https://dotnet.microsoft.com/en-us/download).
2.	Install .NET MAUI workloads (we recommend using Visual Studio installer).

## Setting Up GitHub Copilot
1.	Ensure you have GitHub Copilot installed and enabled in Visual Studio.
2.	Familiarize yourself with the basic usage of GitHub Copilot by reviewing the [official documentation](https://docs.github.com/en/copilot).

## Writing Code with GitHub Copilot
### General Guidelines
* Use GitHub Copilot to assist with code completion, documentation, and generating boilerplate code.
* Always review and test the code suggested by GitHub Copilot to ensure it meets the project's standards and requirements.
* When reviewing a pull request, don't comment on member order or formatting: the nightly formatting bot fixes them. They never block a pull request or cost another review round.

### Specific to .NET MAUI
* Ensure that any UI components or controls are compatible with .NET MAUI.
* Avoid using Xamarin.Forms-specific code unless there is a direct .NET MAUI equivalent.
* Follow the project's coding style and best practices as outlined in the [contributing](https://github.com/CommunityToolkit/Maui/blob/main/CONTRIBUTING.md) document.

### Third-party assets
* When adding, replacing or reviewing third-party assets, follow the [third-party asset review instructions](instructions/third-party-assets.instructions.md).

### .NET and .NET MAUI Versions
* We don't guarantee backwards compatibility beyond the .NET version the libraries target, and that includes its C# version: no code, tests, docs or release notes for older .NET versions or older `LangVersion` settings. Full rules: [CONTRIBUTING.md](https://github.com/CommunityToolkit/Maui/blob/main/CONTRIBUTING.md#supported-net-and-c-versions).
* The libraries pin the first .NET SDK of each major version (11.0.100) and the oldest .NET MAUI release they support (`MauiPackageVersion` in `Directory.Build.props`), so apps can use any later release.
* Raise a pinned version only when a bug fix or a feature requires it. `MauiPackageVersion` is 11.0.10, not 11.0.0: .NET MAUI 11.0.0 crashes on iOS 17 and earlier when a view with a managed KVO observer is collected (dotnet/maui#38662).
* The sample app builds with the latest .NET MAUI release in CI: its build step passes `-p:MauiPackageVersion="*"`. Don't pin the sample's `Microsoft.Maui.Controls` to a different version than the libraries: two .NET MAUI versions in one Windows app fail PRI generation (PRI277).
* The device test app builds with the pinned `MauiPackageVersion`, so the device tests run on the .NET MAUI version that the packages declare.
* The Build workflow runs the unit tests on the pinned `MauiPackageVersion` and again on the latest .NET MAUI release (`-p:MauiPackageVersion="*"`), because servicing releases change behavior (dotnet/maui#38063). A failure in either run stops the packages.
* CI pins one .NET workload set per build in `.github/workflows/shared.env`, each with the exact Xcode it needs: the libraries the lowest set of their SDK band whose Xcode the runner image still has, the sample and device tests the newest set whose Xcode GitHub's runner image has as a GA release. The nightly bot moves them; never change a set without its Xcode.

### Trimming and NativeAOT
* The four packages must stay fully trim-safe and NativeAOT-safe: every `IL2xxx`, `IL3xxx` and `IL4xxx` warning is a build error. Never add reflection on unannotated types, string-path bindings, or `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]` on a public API. A trim or AOT (`IL`) warning suppression needs maintainer approval and proof; an `eng/trim-audit/allow.tsv` line needs maintainer approval and a reason that names the issue or upstream blocker.
* The rules, the local checks and the platform support table are in [.github/instructions/trimming-aot.instructions.md](https://github.com/CommunityToolkit/Maui/blob/main/.github/instructions/trimming-aot.instructions.md). Read it before changing package code, MSBuild files or source generators, and flag violations when reviewing.

### C# File Naming
* Platform-suffix naming is required for files in projects that produce NuGet packages.
* Determine package-producing projects by checking for NuGet metadata in the `.csproj` (for example `PackageId`) and by following the pack targets in `.github/workflows/dotnet-build.yml`.
* For package-producing projects, C# files must use one of these patterns: `*.shared.cs`, `*.net.cs`, `*.ios.cs`, `*.macos.cs`, `*.macios.cs`, `*.android.cs`, `*.windows.cs`.
* Projects that do not produce NuGet packages (for example samples, tests, analyzers, and benchmarks) should keep standard `*.cs` naming, ignoring generated patterns like `*.xaml.cs` and `*.Designer.cs`.

## Best Practices
* Use **Trace.WriteLine()** for debug logging instead of **Debug.WriteLine()**.
* Include a **CancellationToken** as a parameter for methods returning **Task** or **ValueTask**.
* Use **is** for null checking and type checking.
* Use file-scoped namespaces to reduce code verbosity.
* Write comments only to explain **why** (a non-intuitive decision, a platform quirk or workaround, code that looks out of scope); never to explain **what** the code does. Use descriptive names instead.
* Avoid using the **!** null forgiving operator.
* Split every test method (unit and device) into three parts marked with the comments `// Arrange`, `// Act` and `// Assert`, in that order. A test with nothing to arrange still marks `// Act` and `// Assert`; when acting and asserting interleave, label each step (`// Act`, `// Assert`, `// Act`, `// Assert`). A step that needs its own setup starts with `// Arrange`. When the act runs inside the assertion, such as `Assert.Throws`, mark it `// Act & Assert`.
* Follow the Naming Conventions section below, and the naming guidelines for enums and property names.
* Code that reads or formats with **CurrentCulture** or takes a **CultureInfo** must be tested in Turkish (tr-TR, az-Latn-AZ) and the other notorious cultures; see `.github/instructions/culture.instructions.md`.
* Source generators follow the C# team's guidelines and our own rules: find code through a marker attribute with `ForAttributeWithMetadataName`, never by scanning classes for an interface or a base type; pass only comparable values (`record`s, `EquatableArray<T>`) through the pipeline, never symbols, syntax nodes, locations or compilations; write plain text, without `NormalizeWhitespace`; report diagnostics in a separate analyzer; and test that an unrelated edit reuses every cached output. Don't copy an existing generator without checking it: [#3624](https://github.com/CommunityToolkit/Maui/issues/3624) lists the ones that don't follow the rules yet. See `.github/instructions/source-generators.instructions.md`.
* Every pattern that an analyzer reports, and every similar pattern that it must not report, needs a test, with `tr-TR` and `az-Latn-AZ` cases for what the analyzer and its code fixes emit.
* Prefer native controls. When a platform has a native control for the job, use it through a handler: a `View` with an interface and a handler per platform in `CommunityToolkit.Maui.Core`, as `ColorPicker` and `SegmentedControl` do. Decide per platform: where one has no such control, build it in that platform's handler from its own native classes, and keep the native control on the others. Draw a control, or compose it from .NET MAUI views, only when native controls can't do the job, and say why in the PR description. When you review a PR, flag a new control that skips an available native one. Full rules: [CONTRIBUTING.md](../CONTRIBUTING.md#prefer-native-controls).
* Keep view hierarchies flat. Never add a layout or `ContentView` level only to wrap a view, for example to clip, animate or pad it: every level adds its own measure and arrange to each layout pass, which costs most in lists. Use the view or layout that is already there (its own properties, Grid rows, a custom `ILayoutManager`). Full rules: [CONTRIBUTING.md](../CONTRIBUTING.md#keep-view-hierarchies-flat).
* Handler lifecycle: confirmed in .NET MAUI 11.0.10, `CreatePlatformView` runs once per handler in a real app; do not ask for guards against a second call; see `.github/instructions/handler-lifecycle.instructions.md`.

### Sample pages

Every new or changed Sample page starts with a header: a first `Label` that says in one to three short sentences what the page demonstrates and how to use it, with `TextColor="{StaticResource NormalLabelTextColor}"` like the other Sample pages. A page that only lists other pages describes that list.

### Mark OS-version limits with [SupportedOSPlatform]
* When a feature needs a newer OS version than the library's minimum for that platform, mark every public way in (interface members, static wrappers, implementation classes, extension methods) with `[SupportedOSPlatform("<platform><version>")]` in lowercase, for example `android33.0` on `RecognizeAsync`.
* On a shared declaration, put a single-platform attribute under that platform's `#if` (for example `#if ANDROID`): a `[SupportedOSPlatform]` list makes the API unsupported on every platform it does not name.
* Keep the runtime check (`OperatingSystem.IsAndroidVersionAtLeast(33)`) and the documented failure (`RecognizeAsync` returns a failed result with `FeatureNotSupportedException`), and state the minimum in the XML docs.
* Add no CA1416 warnings or suppressions: guard callers with `#if ANDROID` and `if (!OperatingSystem.IsAndroidVersionAtLeast(33)) return;`. The early return `if (OperatingSystem.IsAndroid() && !OperatingSystem.IsAndroidVersionAtLeast(33)) return;` does not satisfy the analyzer.
* Full rules: CONTRIBUTING.md, "Mark OS-version limits with [SupportedOSPlatform]".

### Element Positioning
Write new and modified C# code in this order: by kind (fields, constructors, finalizers, delegates, events, enums, interfaces, extension blocks, properties, indexers, conversion operators, operators, methods, nested types), then by access level, static before instance, readonly fields first (StyleCop rules SA1201, SA1202, SA1204, SA1214 and SA1215). Full order, with the exceptions: [Element Positioning](instructions/codestyle.instructions.md#element-positioning).

The nightly bot runs `eng/format.ps1`, which formats the code and puts members in order, and opens a pull request with the result. No project references StyleCop.

### Debug Logging
* Always use `Trace.WriteLine()` instead of `Debug.WriteLine` for debug logging because `Debug.WriteLine` is removed by the compiler in Release builds

### Methods Returning Task and ValueTask
* Always include a `CancellationToken` as a parameter to every method returning `Task` or `ValueTask`
* If the method is public, provide a the default value for the `CancellationToken` (e.g. `CancellationToken token = default`)
* If the method is not public, do not provide a default value for the `CancellationToken`
* If the method is used outside of a .net MAUI control, Use `CancellationToken.ThrowIfCancellationRequested()` to verify the `CancellationToken`, as it is not possible to catch exceptions in XAML.

### Await every Task and ValueTask
Await every `Task` and `ValueTask`, so that no task can fault without anyone knowing. This applies to tests too: an unobserved fault hides a failing test.

**Allowed:**

* `await` the task where it starts, return it so the caller awaits it, or keep it in a local and await it later in the same method, for example with `Task.WhenAll`.
* Rarely, keep it in a field and await it later, for example in the next call or in `DisposeAsync`. Await the old task before anything overwrites the field.
* From code that can't await, such as a synchronous callback, call the internal `SafeFireAndForget` extension. It awaits the task and hands any fault to `onException`. Library code passes a handler that takes `Exception`, never the `SafeFireAndForget<TException>` overload: a fault that no handler takes crashes the app. `CommunityToolkit.Maui` and `CommunityToolkit.Maui.MediaElement` each have a copy; another project adds one when it needs it.
* Skip the `await` only for a task that can't fault or be canceled: `Task.Delay` without a token or with `CancellationToken.None`, `Task.CompletedTask`, `Task.FromResult`, and a `TaskCompletionSource` task that our code completes only with `SetResult` or `TrySetResult`, for example `SpeechRecognizerLifetime.Released` in the Windows `SpeechToTextImplementation`. Every other task must be awaited, also when it loses a `Task.WhenAny`.
* In a test that proves a method throws before it returns its task, discard the task inside `Assert.Throws`: `Assert.Throws<ArgumentNullException>(() => { _ = LoadAsync(null!); })`. xunit.v3 rejects the form without `_ =`, and `Assert.ThrowsAsync` can't tell a throw at the call from a faulted task. For a `ValueTask`, discard its `AsTask()`.

**Never:**

* Discard a task (`_ = Task.Run(...)`, `_ = LoadAsync()`) or start one that nothing keeps. CS4014 is an error, but a discard hides the task from it, and outside an `async` method it only checks calls to `async` methods of the same project.
* Pass an `async` lambda where an `Action` is expected, as in `MainThread.BeginInvokeOnMainThread(async () => ...)`: it becomes `async void`. Await the awaitable version instead (`await MainThread.InvokeOnMainThreadAsync(async () => ...)`), or use `SafeFireAndForget`.
* Use `ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing)`: it swallows every fault, also when passed to `SafeFireAndForget`. The one valid use is on a `Task.Delay` with a token, where it replaces a `try`/`catch (OperationCanceledException)`, for example after you cancel a `Task.Delay` that lost a `Task.WhenAny`: `await Task.Delay(delay, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);`. Like `ConfigureAwait(false)`, it doesn't return to the captured context, so code that must stay on the UI thread adds `| ConfigureAwaitOptions.ContinueOnCapturedContext`. Any other use needs a comment that explains in full why every fault of that task is safe to ignore.

**Two exceptions,** only where the code can't await and `SafeFireAndForget` doesn't fit. They are a code smell, so add a comment that says why. Each handles the fault the way a `catch` block would: log, report or rethrow it; ignoring one exception type you expect, such as `OperationCanceledException`, is fine. Reading `Exception` only to mark the fault observed (`_ = task.Exception;`) doesn't handle it.

* After the task has completed, read its `Exception` and handle the fault. Checking `IsFaulted` alone leaves the fault unobserved.
* A `ContinueWith` whose continuation reads the task's `Exception`, logs or reports it, and can't throw. The task that `ContinueWith` returns then can't fault, so it may be discarded (`_ = task.ContinueWith(...)`).

**Traps:**

* `Task.WhenAny` returns the first task to finish without observing it: await that task too.
* Await a `ValueTask` exactly once; to use it twice, call `AsTask()` once and keep the `Task`. CA2012 warns about some misuse.
* `Task.Run(() => speech.DisposeAsync())` returns a `Task<ValueTask>`, and awaiting it doesn't await the `ValueTask`. Write `Task.Run(async () => await speech.DisposeAsync())`.
* Pass `TaskScheduler.Default` to `ContinueWith` and `Task.Factory.StartNew`, unless the work must run on another scheduler on purpose. Without one, they use the scheduler of whichever task is running at the call, which isn't always the thread pool. CA2008 warns when no scheduler is passed.

e.g.

```csharp
// Avoid - if DisposeAsync faults, nobody knows
_ = Task.Run(() => speech.DisposeAsync());

// Avoid - this awaits the Task<ValueTask>, not the ValueTask, so its fault is lost
await Task.Run(() => speech.DisposeAsync());

// Prefer - start it now, await it later
var disposeTask = Task.Run(async () => await speech.DisposeAsync());
// ...
await disposeTask;

// Prefer - from a synchronous callback that can't await
LoadImageAsync(source).SafeFireAndForget(static ex => Trace.WriteLine(ex));
```

### Enums
* Always use `Unknown` at index 0 for return types that may have a value that is not known
* Always use `Default` at index 0 for option types that can use the system default option
* Follow naming guidelines for number (singular, not plural)... `SensorSpeed` not `SensorSpeeds`
* Assign values (0,1,2,3) for all enums, if not marked with a `Flags` attribute. This is to ensure that the enum can be serialized and deserialized correctly across platforms.

### Naming Conventions

Names tell the story of the code, so it needs no comment that says *what* it does. Apply these rules to code you add or change. Don't rename code you aren't otherwise changing.

* **A name explains itself.** A developer understands what it is or does from the name alone, without reading its code or XML docs. Reviewers flag a name that needs its code or docs to be understood.
* **Methods, `Action`s and `Func`s are verbs** that describe both the action they do and the result they return.
  * `GetOrCreate(view, property)`, not `For(view, property)`
  * `StartAnimationAndGetOriginalValue(currentValue)`, not `Start(currentValue)`
  * A method that handles an event keeps the .NET `On<EventName>` form, such as `OnRegexPropertyChanged`. A callback passed as a parameter is still a verb: `handleFrame`, not `onFrame`.
  * Name every delegate for what calling it does, wherever it is stored (parameter, field, property or local): `runTest`, `getExpectedHeight`, `cancelTheLatestTransition`, not `test`, `height`, `cancellation`. A delegate is a verb even where other fields, properties and locals are nouns.
  * A delegate that returns a `bool` asks a question, like the method `IsLatest(animationId)`: `isRowExpanded(index)`, not `rowsAreOpen`.
* **Past tense is only for events.** A method that records that something happened still starts with a verb.
  * `RecordHandOverToApp(animationId)`, not `HandedOverToApp(animationId)`
* **A method that returns a `bool` to say whether it succeeded follows the [Try-Parse pattern](https://learn.microsoft.com/dotnet/standard/design-guidelines/exceptions-and-performance#try-parse-pattern).**
  * Start its name with `Try` and return `true` on success.
  * Return any other result through an `out` parameter. The parameter is `null` when the method returns `false`, and `[NotNullWhen(true)]` tells the compiler it isn't `null` when the method returns `true`.
  * A method that only answers a question, such as `IsLatest(animationId)`, is not a `Try` method.
  * Exception: an async `Try<Verb>Async` method can't have an `out` parameter. It returns `Task<<Success>Or<Failure>>`, a union such as `PopupResultOrException`, instead of `bool` + `out`. It never throws for the operation's own failures, and it still throws `ArgumentNullException` (at the call) for invalid arguments.

  ```csharp
  public bool TryGetTracker(VisualElement view, [NotNullWhen(true)] out AnimatedPropertyTracker? tracker)
  ```

* **Properties, fields and local variables are nouns.** A `bool` is a question.
  * `public bool DidAnimationComplete { get; private set; }`
  * `var wasTranslationInterrupted = ...`, not `var translationWasInterrupted = ...`
  * A `Task` or `TaskCompletionSource` ends with what it is: `peakReachedTask` and `animationEndedSource`, not `peakReached` and `animationEnded`.
* **Events say when they are raised:** past tense after a change (`MediaFailed`, `ExpandedChanged`), the -ing form just before one, paired with its past-tense event (`ExpandedChanging`). Never use a `Before` or `After` prefix.
  * `ExpandedChanging`, then `ExpandedChanged`
* **Union types (C# 15) are named like any other type.**
  * Use a noun for what the cases have in common, such as `Pet`. Never add a `Union` suffix.
  * When the cases are a result and its failure, and the success case already has the concept's name, use `<Success>Or<Failure>`, such as `PopupResultOrException`.
  * Never start a type name with `Try`. `Try` is reserved for methods: Try-Parse methods, and async Try methods that return a result-or-failure union.
* **In public API, read each new name the way an app developer sees it in IntelliSense.**
  * Expose one fact, not two members whose values always go together or follow from each other: `ExpandedChangingEventArgs.State`, not `OldIsExpanded` and `NewIsExpanded`, which always hold opposite values.
  * When a `bool` reads well for only one of its values, use an `enum` that names each case: `ExpanderState.Collapsing`, not `IsExpanding == false`.
  * Members that belong together read the same way: `ExpandingLength` and `CollapsingLength`, not `ExpandingLength` and `CollapseLength`.
* **A test method's name states the behavior it checks and the result it expects.**
  * `ControllerThatThrows_EndsInTheNewStateAndReportsTheFault`, not `ControllerExceptionTest`

### Property Names
* Include units only if one of the platforms includes it in their implementation. For instance HeadingMagneticNorth implies degrees on all platforms, but PressureInHectopascals is needed since platforms don't provide a consistent API for this.

### Units
* Use the standard units and most well accepted units when possible. For instance Hectopascals are used on UWP/Android and iOS uses Kilopascals so we have chosen Hectopascals.

### Comments
* Never write a comment that explains what the code does: the names of types, members and variables carry that. When code seems to need a "what" comment, rename it or extract a well-named method instead.
* Write a comment only when it explains why: a non-intuitive decision, a platform quirk or workaround (with the issue link), an ordering or timing constraint, or code that looks unexpected or out of scope.
* Keep XML documentation comments on public APIs: they document the contract for callers.

e.g.

```csharp
// Avoid - the comment repeats the code
// Check whether the user can retry
if (attempts < 3 && !isCancelled)
{
}

// Prefer - the name says what the code does
var canRetry = attempts < maximumAttempts && !isCancelled;
if (canRetry)
{
}

// Prefer - a comment that explains why
// AVPlayerItem reports an indefinite duration until its asset has loaded, so wait for ReadyToPlay before reading it
await readyToPlaySource.Task.WaitAsync(token);
```

### Pattern matching
#### Null checking
* Prefer using `is` when checking for null instead of `==`.

e.g.

```csharp
// null
if (something is null)
{

}

// or not null
if (something is not null)
{
   
}
```

* Avoid using the `!` [null forgiving operator](https://docs.microsoft.com/en-us/dotnet/csharp/language-reference/operators/null-forgiving) to avoid the unintended introduction of bugs.

#### Type checking
* Prefer `is` when checking for types instead of casting.

e.g.

```csharp
if (something is Bucket bucket)
{
   bucket.Empty();
}
```

#### Property patterns (non-null checks)
* Never use the empty property pattern `is { }` (e.g. `x is { } value`, or nested: `{ Parent: { } parent }`) to check for a non-null value: it doesn't read well.
* Use a **type pattern** (`x is Type value`) instead, with the expression's exact type (for a nullable value type `Size?`, `is Size size`).
* For a pure non-null check with no binding, use `is not null`.

e.g.

```csharp
// Avoid
if (someColor is { } color && color != Colors.Transparent)
{
}

// Prefer
if (someColor is Color color && color != Colors.Transparent)
{
}
```

### Use collection initializers or expressions
* Use [Use collection initializers or expressions](https://learn.microsoft.com/en-gb/dotnet/fundamentals/code-analysis/style-rules/ide0028) Use collection initializers or expressions.

e.g.

```csharp
List<int> list = [1, 2, 3];
List<int> list = [];
```

### File Scoped Namespaces
* Use [file scoped namespaces](https://docs.microsoft.com/en-us/dotnet/csharp/language-reference/proposals/csharp-10.0/file-scoped-namespaces) to help reduce code verbosity.

e.g.

```csharp
namespace CommunityToolkit.Maui.Converters;

using System;

class BoolToObjectConverter
{
}
```

### Braces
Please use `{ }` after `if`, `for`, `foreach`, `do`, `while`, etc.

e.g.

```csharp
if (something is not null)
{
   ActOnIt();
}
```

### `NotImplementedException`
* Please avoid adding new code that throws a `NotImplementedException`. According to the [Microsoft Docs](https://docs.microsoft.com/dotnet/api/system.notimplementedexception), we should only "throw a `NotImplementedException` exception in properties or methods in your own types when that member is still in development and will only later be implemented in production code. In other words, a NotImplementedException exception should be synonymous with 'still in development.'"
In other words, `NotImplementedException` implies that a feature is still in development, indicating that the Pull Request is incomplete.

### Bug Fixes
If you're looking for something to fix, please browse [open issues](https://github.com/CommunityToolkit/Maui/issues).

Follow the style used by the [.NET Foundation](https://github.com/dotnet/runtime/blob/master/docs/coding-guidelines/coding-style.md), with two primary exceptions:

* We do **not** use the `private` keyword as it is the default accessibility level in C#.
* We will **not** use `_` or `s_` as a prefix for internal or private field names
* We will use `camelCaseFieldName` for private and protected fields, both instance and static, and `PascalCaseFieldName` for public and internal fields, constants included

Read and follow our [Pull Request template](https://github.com/CommunityToolkit/Maui/blob/main/.github/PULL_REQUEST_TEMPLATE.md)

## Device Tests
* A change that depends on what a platform does comes with a device test that proves it: a handler, a platform view, a platform service, a window, the app's lifecycle, a claim about how a platform behaves (an analyzer rule, an exception, XML docs or a docs page that says what happens there, such as "crashes on Android"), or a workaround for a .NET MAUI bug. What a unit test can check stays a unit test. If a device test is left out, the pull request says why.
* When reviewing a pull request, flag a change of this kind without a device test.
* Platform code that the `net11.0` unit tests cannot reach is covered by device tests that run inside real apps on Android, iOS, Mac Catalyst and Windows, built like dotnet/maui's device tests (xUnit, dotnet/maui's test runner, XHarness).
* There is one test app for every shipped package: `src/CommunityToolkit.Maui.DeviceTests` (`CommunityToolkit.Maui`, `.Core`, `.MediaElement` and `.Camera`).
* Give every test class a `[Category(TestCategory.X)]` and name platform-specific test files with the same suffixes as the libraries (`.android.cs`, `.ios.cs`, `.macos.cs`, `.macios.cs`, `.windows.cs`). How to write them is in [src/CommunityToolkit.Maui.DeviceTests/README.md](https://github.com/CommunityToolkit/Maui/blob/main/src/CommunityToolkit.Maui.DeviceTests/README.md).
* Device tests run on the newest release of every supported major iOS and Android version (`.github/workflows/device-tests.yml`). When the newest release of an Android major ships only as a 16 KB page-size image, the newest 4 KB release of that major runs too. The Ensure CI Always Tests Latest Operating Systems workflow (`ensure-ci-always-tests-latest-operating-systems.yml`) keeps the Android levels, Xcode and the Ubuntu and Windows runners current every night; [eng/devices/README.md](https://github.com/CommunityToolkit/Maui/blob/main/eng/devices/README.md#ci) lists what it leaves to a person. A PR that raises an OS minimum, adds a supported major version, or changes the device-test CI must keep that true; point out a PR that drops or skips one.
* `dotnet test` does not run them. Use `eng/devices/run.ps1`, which runs every platform the machine can run and is the command of the `Device Tests` workflow on every pull request (one `-Platform` per job), or one platform's script (`android.ps1`, `ios.ps1`, `catalyst.ps1` or `windows.ps1`), as described in [eng/devices/LOCAL.md](https://github.com/CommunityToolkit/Maui/blob/main/eng/devices/LOCAL.md) and [eng/devices/README.md](https://github.com/CommunityToolkit/Maui/blob/main/eng/devices/README.md).

## Failing and Flaky Tests
* A failed CI run blocks a release. Keep every unit-test and device-test check green.
* Fixing a flaky test is welcome: find the race (in the test, the library or the platform), prove it with evidence (logs, stacks, repeated runs) and fix the cause.
* Never delete, skip, weaken or blanket-retry a valid test to get green. Improve the test instead.
* Retry only infrastructure failures and proven platform crashes with a narrow signature. `eng/devices` retries a leg once on CI for infrastructure failures, and once for each of up to two different Android platform crashes listed in `eng/devices/README.md`, only when the crash explains every failure, and shows every retry in the run summary and `gate.json`.

## Realistic Scenarios
* Review, fix and test the flows that real app developers write and their users hit.
* A far-fetched edge case that no developer would run into in a real app is never a blocker. Examples: app code (an event handler, a property-changed handler, a custom controller's cancellation callback) that changes the same control again, or throws, while the control is still handling a change; several handlers writing the same state; values no app would use.
* Report such a case at most once, as Low and optional, and never ask for guards stacked on guards. Don't raise it again in later reviews unless new commits caused it.
* A bug reported from a real app is always realistic. Full rules: [CONTRIBUTING.md](https://github.com/CommunityToolkit/Maui/blob/main/CONTRIBUTING.md#focus-on-what-real-apps-do).

## Pull Request Titles
* The title becomes the squash-merge commit message and the pull request's line in the release notes, so it must say what the pull request actually changes.
* Start it with a verb, for example `Find the Windows System Media Session Reliably in the Device Tests`. Describe the change, not the symptom from the bug report.
* When the scope of a pull request changes, update its title and description with it.
* When reviewing a pull request, flag a title that doesn't describe the diff, such as one that still describes the original bug or misses the main change, and suggest a title that does.

## Documentation and Samples in Every Pull Request
* Every pull request that adds, changes or removes public API or behavior has a docs pull request in [MicrosoftDocs/CommunityToolkit](https://github.com/MicrosoftDocs/CommunityToolkit), under `docs/maui/` (published at https://learn.microsoft.com/dotnet/communitytoolkit/maui/).
* Open the docs pull request as a **draft** and leave it a draft until the release ships. Link it in the PR template's checklist line ("Documentation created or updated").
* Each control, converter, behavior or other feature has its own docs page, in the fixed format of its kind. Its samples are compiled and run before they are published, and it shows the `using` lines that they need. The pages that a change needs, their format and the rules for samples, tables and text: [docs.instructions.md](instructions/docs.instructions.md).
* Never use the null-forgiving operator (`!`) in documentation, except to show what not to do: docs pages, XML docs, the wiki, READMEs and release notes, code samples included. Developers copy our samples. Use the element's name (`SaveButton.IsEnabled = false`), a type pattern (`sender is Button button`) or a null check. When you review a pull request, flag it.
* Add or update the matching usage in the sample app (`samples/CommunityToolkit.Maui.Sample`) and tests for the change. If either is omitted, the description says why.
* When reviewing, flag a change to public API or behavior that has no docs pull request link, unless the PR checklist gives a correct reason why no page changes.
* When reviewing, check the linked docs pull request too, by the list at the end of [docs.instructions.md](instructions/docs.instructions.md). It also says what to do when you can't read the docs pull request.

## Breaking Changes, Release Notes and Obsolete APIs
* A pull request that breaks the public API gets the `breaking change` label. One that changes only behavior may need the label too: a maintainer decides, based on the impact on existing apps and on whether it is a bug fix that only affects apps that used the library incorrectly. When reviewing, point out the behavior change and leave the decision to the maintainer. Both kinds have a "Breaking changes and release notes" section in their description: what changed, who is affected and how to migrate.
* Breaking changes ship in a new major version of the library, which can come at any time of year. The yearly .NET major upgrade is always one such major version.
* When obsoleting an API, name its replacement in the `[Obsolete]` message and say it will be removed in the next .NET major release.
* Remove `[Obsolete]` APIs only in the .NET major upgrade, never in a minor or patch release. Delete each one together with its tests, sample usage and docs mentions, and list it under breaking changes in the pull request and release notes.
* Link every open issue a pull request fixes, one `- Fixes #N` line per issue in the PR template's issue section. A partial fix gets "Related to #N" instead. Scan the open issues before opening the pull request and again after a push that changes its scope.

## Proposals
* A new feature or API change starts as a Discussion; once it's approved, open a Proposal issue with the repository's form, `.github/ISSUE_TEMPLATE/open-a-new-feature-proposal.yml`. Use its exact field headings in order, meet every required field and checkbox, and keep its labels (`new`, `proposal`) and its project (`CommunityToolkit/projects/12`). Blank issues are disabled; never bypass the form.
* Bugs use `.github/ISSUE_TEMPLATE/bug_report_template.yml` the same way.
* Open a PR only after the Proposal is championed and approved (README, Submitting a New Feature). A pull request for a feature links its Proposal; flag one without it.

## Submitting Contributions
1.	Fork the repository and create a new branch for your changes.
2.	Implement your changes using GitHub Copilot as needed.
3.	Ensure your changes include tests, samples, and documentation (a draft docs pull request).
4.	Open a pull request whose title says what it changes (see Pull Request Titles) and follow the [Pull Request template](https://github.com/CommunityToolkit/Maui/blob/main/.github/PULL_REQUEST_TEMPLATE.md).

## Additional Resources
* [GitHub Copilot Documentation](https://docs.github.com/en/copilot)
* [.NET MAUI Documentation](https://learn.microsoft.com/en-us/dotnet/maui/)

By following these guidelines, you can effectively use GitHub Copilot to contribute to the .NET MAUI Community Toolkit. Thank you for your contributions!
