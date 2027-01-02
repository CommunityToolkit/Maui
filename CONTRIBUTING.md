# Contributing

Thank you for your interest in contributing to the .NET MAUI Community Toolkit! In this document we'll outline what you need to know about contributing and how to get started.

First and foremost: we're all friends here. Whether you are a first-time contributor or a core team member from one of the associated projects, we welcome any and all people to contribute to our lovely little project. I mean, it is called *community* toolkit after all.

Having that said, if you are a first-timer and you could use some help please reach out to any core member. They will be happy to help you out or find someone who can.

Furthermore, for anyone, we would like you to take into consideration the following guidelines.

## Kindness

### Make an effort to be nice

If you disagree, that's fine. We don't think about everything the same way, be respectful and at some point decide to agree to disagree. If a decision needs to be made, try to involve at least one other person without continuing an endless discussion.

When you disagree with a piece of code that is written, try to be helpful and explain why you disagree or how things can be improved (according to you). Always remember there are numerous ways to solve things, there is not one right way, but it's always good to learn about alternatives.

During a code review try to make a habit out of it to say at least one nice thing. Obviously about something you like in the code. If a change is not that big or so straight-forward that you can't comment nicely on that, find something else to compliment the person. Make an effort to look at their profile of blog and mention something you like, make that persons day a bit better! <3

### Make an effort to see it from their perspective

Remember English is not everyone's native language. Written communication always lacks non-verbal communication. With written communication in a language that is not your native tongue it is even harder to express certain emotions.

Always assume that people mean to do right. Try to read a sentence a couple of times over and take things more literal. Try to place yourself in their shoes and see the message beyond the actual words.

Things might come across different than they were intended, please keep that in mind and always check to see how someone meant it. If you're not sure, pull someone offline in a private channel on Twitter or email and chat about it for a bit. Maybe even jump on a call to collaborate. We're living in the 21st century, all the tools are there, why not use them to get to know each other and be friends?!

Besides language, we understand that contributing to open-source mostly happens in your spare time. Remember that priorities might change and we can only spend our time once. This works as a two-way street: don't expect things to be solved instantly, but also please let us know if you do not have the capacity to finish work you have in progress. There is no shame in that. That way it's clear to other people that they can step in and take over.

### THANK YOU

Lastly, a big thank you for spending your precious time on our project. We appreciate any effort you make to help us with this project.

## Code of Conduct

Please see our [Code of Conduct](https://dotnetfoundation.org/code-of-conduct).

As should be clear by now: we assume everyone tries to do their best, everyone should be treated with respect and equally.

In the unfortunate event that doesn't happen, please feel free to report it to any of the team members or reach out to [Gerald](mailto:gerald.versluis@microsoft.com) directly.

We will take appropriate actions and measures if necessary.

## Prerequisites

1. Install latest stable [.NET SDK](https://dotnet.microsoft.com/en-us/download)
1. Install .NET MAUI workloads (we recommend using Visual Studio installer)

> You will need to complete a Contribution License Agreement before any pull request can be accepted. Complete the CLA at <https://cla.dotnetfoundation.org/>. This will also be triggered whenever you open a PR and the link should guide you through it.

## Reporting a bug

If you found something that looks like a bug don't hesitate in opening an issue reporting it. We strongly recommend you to follow our template, if you don't follow your issue can be closed, and that's because we don't have a lot of resources, so we will focus on issues that have most information that we need to work with. And, we would say, the most important part is the reproduction sample that shows the bug.

### Bug reproduction

We always request a reproduction sample, and that's not to make your life hard or anything like that... The reason of having a reproduction is to save us time to identify and fix the bug. Create a new project; download the MCT NuGet; write UI; ViewModel; create a service; run it. As you can see it's a lot of timing consuming for us that we could spend fixing the actual issue. So **PLEASE** create a small reproduction project, upload it on GitHub or GitLab and paste the link in the issue.

> We don't accept `.zip` files as reproduction samples, for security reasons. So if you send us a `.zip` file we will kindly ask you to upload it to GitHub or GitLab and share the link

And most important: **Please, help us to help you ❤️**

## Opening a PR process

### TL;DR

* Find an issue/feature, make sure that the issue/feature has been `Approved` and is welcomed (also see [New Features](https://github.com/CommunityToolkit/Maui#submitting-a-new-feature))
* Fork repository
* Create branch
* Implement
* Open a PR
* We merge
* High-fives all-around

### Please consider

#### Tabs vs. Spaces?

[Tabs](https://www.reddit.com/r/javascript/comments/c8drjo/nobody_talks_about_the_real_reason_to_use_tabs/).

#### Make your changes small, don't keep adding

We love your enthusiasm, but small changes and small PRs are easier to digest. We're all doing this in our spare time, it is easier to review a couple of small things and merge that and iterate from there than to have a PR with 100+ files changed that will sit there forever.

#### PR titles say what the PR does

The PR title becomes the squash-merge commit message and the PR's line in the release notes, so it must say what the PR actually changes. Start with a verb, for example `Find the Windows System Media Session Reliably in the Device Tests`. Describe the change, not the bug report: "Color conversion not behaving as expected" describes a symptom, while "Write Culture-Invariant Color Strings When No Culture Is Passed" describes the PR. When the scope of a PR changes, update its title and description with it.

#### Focus on what real apps do

Fix, test and review the flows that real app developers write and their users hit. Don't spin your wheels on far-fetched edge cases that no developer would run into in a real app, for example:

* app code (an event handler, a property-changed handler, a custom controller's cancellation callback) that changes the same control again, or throws, while the control is still handling a change;
* several handlers writing the same state, or values no app would use.

Reviewers, people and AI alike, report such a case at most once, as a Low and optional finding, never as a blocker, and never ask for guards stacked on guards. Fix one only when the fix is small, safe and breaks no realistic flow. A bug reported from a real app is always realistic.

#### Added features should have tests, a sample and documentation

We like quality as much as the next person, so please provide tests, and a [device test](#device-tests) for a change that depends on a platform.

Every test method (unit and device) is split into three parts marked with the comments `// Arrange`, `// Act` and `// Assert`, in that order. A test with nothing to arrange still marks `// Act` and `// Assert`. When acting and asserting interleave, such as a sequence of taps that are each checked, use the labels per step: `// Act`, `// Assert`, `// Act`, `// Assert`. A step that needs its own setup starts with `// Arrange`. When the act runs inside the assertion, such as `Assert.Throws`, mark it `// Act & Assert`.

In addition, we would want a new feature or change to be as clear as possible for other developers. Please add a sample to the sample app as part of your PR and also provide a PR to our [documentation repository](https://github.com/MicrosoftDocs/CommunityToolkit).

#### Third-party assets in the sample app

The Toolkit uses the [MIT license](LICENSE). Third-party fonts, images and media retain their own terms.

1. Verify that the upstream license for the exact asset permits redistribution in the repository and sample app. Ask maintainers about unclear rights before merge.
2. Add the asset path, upstream source, license and any modifications to [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). Preserve required license text, copyright and attribution, including any applicable upstream NOTICE.
3. Keep sample assets and dependencies in the sample project. For assets supplied by a package, pin the reviewed version and add it to the ignore list in [.github/dependabot.yml](.github/dependabot.yml) so updates receive a fresh license review.
4. Follow the [.NET Foundation copyright guidance](https://github.com/dotnet-foundation/foundation/blob/master/guidance/copyright.md) and [Contribution License Agreement](https://dotnetfoundation.org/docs/default-source/default-document-library/contribution-license-agreement.pdf). In the PR description, include `Submission containing materials of a third party:` followed by the third parties, licenses and known restrictions.

#### Documentation

Every PR that changes public API or behavior has a docs PR in [MicrosoftDocs/CommunityToolkit](https://github.com/MicrosoftDocs/CommunityToolkit), under `docs/maui/`. A fix after which the code does what the docs already say needs no docs PR: write "not needed" and the reason in the PR checklist.

* **One page per feature.** Each control, converter, behavior or other feature has its own page. All pages of a kind have the same format, and each kind has a model page, for example [`ColorPicker`](https://learn.microsoft.com/dotnet/communitytoolkit/maui/views/color-picker) for views.
* **Compile and run every sample that you add or change,** and check that it does what the text says. Show the `using` lines, and set `x:DataType` in XAML samples with bindings.
* **Copy names, types and default values from the code,** never from memory.
* Open the docs PR as a **draft** and leave it a draft until the release that ships the change is out. Only a PR that corrects the docs of a released version is ready for review right away.
* Link the docs PR in the PR checklist of [the Pull Request template](.github/PULL_REQUEST_TEMPLATE.md).
* When the API changes again, update the docs PR in the same round.
* Reviewers, people and AI alike, review the docs PR together with the code PR.
* Never use the null-forgiving operator (`!`) in documentation, except to show what not to do. This covers every code sample we publish: docs pages, XML docs, the wiki, READMEs and release notes. Developers copy our samples, and the operator hides a warning instead of handling `null`. Use the element's name, a type pattern or a null check:

```csharp
// Don't
((Button)sender!).IsEnabled = false;

// Do - use the name of the element
SaveButton.IsEnabled = false;

// Do - use a type pattern
if (sender is Button button)
{
    button.IsEnabled = false;
}
```

The full rules, with the pages that a change needs, the format of a page and the rules for samples, tables and text, are in [.github/instructions/docs.instructions.md](.github/instructions/docs.instructions.md).

#### Breaking changes and release notes

A PR that breaks the public API (it removes, renames or changes a public member):

* gets the `breaking change` label, and
* ships in a new major version of the library, which can come at any time of the year.

A PR that changes only behavior may need the label too, and then it also waits for a new major version. A maintainer makes the final decision, based on:

* the impact on existing apps, and
* whether it is a bug fix that only affects apps that used the library incorrectly.

Both kinds of PR have a "Breaking changes and release notes" section in their description that says what changes, who is affected and how to migrate.

#### Link every issue the PR fixes

List each open issue that your PR fixes in the PR description, one `- Fixes #N` line per issue. GitHub then links the issue and closes it when the PR merges. A partial fix gets `Related to #N`, without a closing keyword. An issue in another repository is `Fixes <owner>/<repo>#N`.

#### Sample pages

Every new or changed Sample page starts with a header: a first `Label` that says in one to three short sentences what the page demonstrates and how to use it, with `TextColor="{StaticResource NormalLabelTextColor}"` like the other Sample pages. A page that only lists other pages describes that list. See [.github/instructions/sample-pages.instructions.md](.github/instructions/sample-pages.instructions.md).

## Where to make your changes?

If you are unsure on where to locate the changes you need to make then please use the following section and flowchart.

![New Code Workflow](https://user-images.githubusercontent.com/13558917/145694198-7addbd35-0e5f-4816-b351-759a01ec2672.png)

### CommunityToolkit.Maui.Core

In general, this project will have all the basement to develop our Toolkit, including some primitive types, interfaces and base classes, base views, and common code. This will be referenced by other Frameworks/Toolkit based on .NET MAUI that wants to have the same features that us.

We ask that all classes in `CommunityToolkit.Maui.Core` are `public`. This allows developers to extend `CommunityToolkit.Maui.Core`. The `[EditorBrowsable(EditorBrowsableState.Never)]` attribute can be added to classes that we don't recommend developers discovering.

Here is an example of classes that will 

* BaseViews, could be Views that will be used by other Views, like PaddingButton (that's used by Snackbar) or the MauiPopup (used by Popup) that will be a native control implemented in a way that can work with our handler. This same approach is used here

* Primitives, which will be base types that can be used by everyone, like our MathOperator. So other frameworks may not have the concept of Behavior or Converter but they can mimic them as helper classes/methods and use our primitives.

* Common Code, this will be all generic code (platform-specific or not) that can be used by other Frameworks/Toolkits

* Layout Managers, were introduced on .NET MAUI and they live on Microsoft.Maui.Core so makes sense to have our managers on Core as well.

* Handlers, on Core will be the most general Handler with the majority of features.

### CommunityToolkit.Maui

This project has a reference to the Core project. Here will live the implementation of our Controls, Views, Behaviors, Animations, etc. In other words, this project will work with the .NET MAUI and will be MVVM friendly. Also, other Toolkits/Frameworks can reference this package if needed.

Here we will have some:

* View Implementation, with BindableProperties, support to attach effects, behaviors, triggers, and all that jazz.

* Platform Configuration, that is Platform-specific features, that can relate to some control - like the ArrowDirection that is part of Popup and works just on iOS - or the application itself - like the StatusBarColorEffect from XCT.

* Handlers Implementation, We will add to our PropertyMapper and/or CommandMapper any Platform Configuration that some Handler/View may have. We also can implement here some features that we think will not be great to have on Core. Here is a reference for this

* Layout, will be the implementation of ours custom layouts and will use the Layout Managers on Core

## Device tests

A change that depends on what a platform does comes with a device test that proves it: a handler, a platform view, a platform service, a window, the app's lifecycle, a claim about how a platform behaves (an analyzer rule, an exception, XML docs or a docs page that says what happens there, such as "crashes on Android"), or a workaround for a .NET MAUI bug. A unit test runs none of the platform's code, so it passes while the feature is broken on a device.

What a unit test can check stays a unit test. If you leave a device test out, the PR says why. When you review a PR, a change of this kind without a device test is a finding.

Code that only runs on a platform (handlers, platform views, platform services, and the `*.android.cs`, `*.ios.cs`, `*.macos.cs`, `*.macios.cs` and `*.windows.cs` files) is tested by the device test app `src/CommunityToolkit.Maui.DeviceTests`. The `Device Tests` check of every pull request builds and runs it on Android, iOS, Mac Catalyst and Windows. `dotnet test` does not run them. The `Trimmed Device Tests` check of every pull request runs them fully trimmed and with NativeAOT ([Trimmed and NativeAOT runs](eng/devices/README.md#trimmed-and-nativeaot-runs)).

Run them on your machine before you push, with one command from the repository root:

```bash
pwsh eng/devices/run.ps1
```

```powershell
powershell -ExecutionPolicy Bypass -File eng\devices\run.ps1
```

It runs every platform that your machine can run (on a Mac the iOS simulator and Mac Catalyst, on Windows the packaged and the unpackaged app, and on both Android, on the emulator that is running or on an AVD that it boots) and ends with a summary of the tests that passed, failed and were skipped. `-DryRun` shows what it would run. If you changed one feature, narrow the run with `-Platform` and `-TestFilter`, for example `pwsh eng/devices/run.ps1 -Platform ios -TestFilter 'Category=IconTintColorBehavior'`.

* [Running the device tests on your machine](eng/devices/LOCAL.md): the one command, running a test app from Visual Studio, Rider or Visual Studio Code, running the tests that need a person, and what a local run does differently from CI.
* [Device test scripts and CI](eng/devices/README.md): every script and parameter, the exit codes, the capability declarations, code coverage and the CI jobs.
* [Writing device tests](src/CommunityToolkit.Maui.DeviceTests/README.md): where a test belongs, the base classes, the categories and the patterns.

## Trimming and NativeAOT

The four NuGet packages must stay fully trim-safe and NativeAOT-safe. Every `IL2xxx`, `IL3xxx` and `IL4xxx` warning is a build error, so avoid reflection on unannotated types and string-path bindings, and do not add `[RequiresUnreferencedCode]`, `[RequiresDynamicCode]` or trim or AOT (`IL`) warning suppressions. See [the trimming and NativeAOT instructions](.github/instructions/trimming-aot.instructions.md) for the rules and how to check your change locally with one command: `pwsh eng/trim-audit/run.ps1`.

## Contributing Code - Best Practices

### Supported .NET and C# versions

The libraries target one .NET version. We don't guarantee backwards compatibility beyond that version, and that includes its C# version.

* Code, tests, docs and release notes cover the targeted .NET version and the C# version that ships with it. They don't cover an older .NET version or an older `LangVersion` setting.
* When a change needs a newer C# feature, it isn't a breaking change for that reason, and it needs no note for older language versions.
* When you review a PR, don't ask for support, tests or notes for older versions.
* A .NET MAUI bug that is fixed only in the next .NET major version gets a repair here only when a maintainer approves it. The repair then goes inside `#if NET<current>_0` (today `#if NET11_0`), together with its tests, so that the next .NET major upgrade leaves it out by itself. A bug that .NET MAUI fixes in a release that ships soon gets no repair: the dependency is updated instead.

### Mark OS-version limits with [SupportedOSPlatform]

When a feature needs a newer OS version than the library's minimum for that platform, mark its public API with `[SupportedOSPlatform("<platform><version>")]`. The platform compatibility analyzer (CA1416) then warns developers whose apps target older versions at build time, instead of failing at run time. For example, `RecognizeAsync` reads audio from a file on Android only from Android 13, so every public way to call it carries `[SupportedOSPlatform("android33.0")]`.

* **Cover every way in:** interface members, static wrappers, implementation classes and extension methods, with the same version as the runtime check.
* **Spell it in lowercase,** `<platform><version>` as in Microsoft's documentation (`android33.0`, `ios17.0`). The analyzer ignores case, so older capitalized spellings still work.
* **On a shared declaration, put a single-platform attribute under that platform's `#if`:**

  ```csharp
  #if ANDROID
  	[SupportedOSPlatform("android33.0")]
  #endif
  	Task<SpeechToTextResult> RecognizeAsync(Stream stream, SpeechToTextOptions options, CancellationToken cancellationToken = default);
  ```

  A `[SupportedOSPlatform]` list makes the API unsupported on every platform it does not name, so an unconditional Android attribute would also warn iOS, Mac Catalyst and Windows callers. Don't copy the full platform list that `FileSaver` and `FolderPicker` use for a limit that applies to one platform.
* **Keep the runtime check and the documented failure,** because callers can suppress the warning: `OperatingSystem.IsAndroidVersionAtLeast(33)` and the `FeatureNotSupportedException` that the API documents (`RecognizeAsync` returns it in a failed `SpeechToTextResult`).
* **State the minimum in the XML docs.**
* **Add no CA1416 warning and no suppression** in library or Sample code. Guard the call instead. The analyzer does not accept the early return `if (OperatingSystem.IsAndroid() && !OperatingSystem.IsAndroidVersionAtLeast(33)) return;`. Put the version check on its own under `#if ANDROID` instead:

  ```csharp
  #if ANDROID
  	if (!OperatingSystem.IsAndroidVersionAtLeast(33))
  	{
  		return;
  	}
  #endif
  ```
* **Test both sides of the version** where an emulator or device exists.

### Code Formatting

A nightly bot runs `eng/format.ps1` and opens a pull request with the result, so you don't have to run it. To format your code yourself, run the script. It runs [`dotnet format`](https://learn.microsoft.com/dotnet/core/tools/dotnet-format) on the samples solution, which includes every project in this repository, and then puts members in order:

```bash
pwsh eng/format.ps1           # format every project
pwsh eng/format.ps1 -Verify   # change nothing; fail if a file needs formatting or reordering
```

Please use the script instead of a plain `dotnet format`. The script passes `--exclude-diagnostics CS0612 CS0618 CS0672 CS1062 CS1064`, which is required because, without it, `dotnet format` applies Roslyn's "Add `[Obsolete]`" code fix for these compiler warnings (see [dotnet/format#1230](https://github.com/dotnet/format/issues/1230)), adding the `[Obsolete]` attribute to every member that uses (CS0612, CS0618, CS1062, CS1064) or overrides (CS0672) an obsolete API. Excluding these diagnostics only affects `dotnet format`; the compiler still reports the warnings when building.

For the member order, the script references `StyleCop.Analyzers` ([eng/member-order.props](eng/member-order.props)) for its own run only and restores the projects without it afterwards. No project references StyleCop, so builds, IDEs and pull request CI don't report its warnings.

### Member order

Write members in order from the start: by kind (fields, constructors, finalizers, delegates, events, enums, interfaces, extension blocks, properties, indexers, conversion operators, operators, methods, nested types), then by access level, static before instance, readonly fields first. The full order, and how to keep members that must not move, are in [Element Positioning](.github/instructions/codestyle.instructions.md#element-positioning).

In a review, don't comment on member order or formatting: the nightly bot fixes them, so they never block a pull request.

### Comments

* Write code that reads like a book: the names of types, members and variables should tell the reader what the code does.
* Don't write a comment that explains *what* the code does. If the code is hard to follow without one, rename things or extract a well-named method instead.
* Write a comment only to explain *why*: a decision that is not intuitive, a platform quirk or workaround (link the issue), an ordering or timing constraint, or code that looks unexpected or out of scope but is needed.
* XML documentation comments on public APIs are different: they document the API for its callers, so every public API keeps them.

e.g.

```csharp
// Avoid - the comment repeats what the code says
// Check whether the user can retry
if (attempts < 3 && !isCancelled)
{
	await RetryAsync(token);
}

// Prefer - the names say what the code does
var canRetry = attempts < maximumAttempts && !isCancelled;
if (canRetry)
{
	await RetryAsync(token);
}

// Prefer - a comment that explains why
// AVPlayerItem reports an indefinite duration until its asset has loaded, so wait for ReadyToPlay before reading it
await readyToPlaySource.Task.WaitAsync(token);
var duration = playerItem.Duration;
```

### Debug Logging

* Always use `Trace.WriteLine()` instead of `Debug.WriteLine` for debug logging because `Debug.WriteLine` is removed by the compiler in Release builds

### Methods Returning Task and ValueTask

* Always include a `CancellationToken` as a parameter to every method returning `Task` or `ValueTask`
* If the method is public, provide the default value for the `CancellationToken` (e.g. `CancellationToken token = default`)
  * If the method is not public, do not provide a default value for the `CancellationToken`
* Use `CancellationToken.ThrowIfCancellationRequested()` to verify the `CancellationToken`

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
// Don't - if DisposeAsync faults, nobody knows
_ = Task.Run(() => speech.DisposeAsync());

// Don't - this awaits the Task<ValueTask>, not the ValueTask, so its fault is lost
await Task.Run(() => speech.DisposeAsync());

// Do - start it now, await it later
var disposeTask = Task.Run(async () => await speech.DisposeAsync());
// ...
await disposeTask;

// Do - from a synchronous callback that can't await
LoadImageAsync(source).SafeFireAndForget(static ex => Trace.WriteLine(ex));
```

### Enums

* Always use `Unknown` at index 0 for return types that may have a value that is not known
* Always use `Default` at index 0 for option types that can use the system default option
* Follow naming guidelines for number (singular, not plural)... `SensorSpeed` not `SensorSpeeds`
* Assign values (0,1,2,3) for all enums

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

* Don't use the empty property pattern `is { }` (e.g. `x is { } value`, or `{ Parent: { } parent }` inside another pattern) to check for a non-null value. It doesn't read well.
* Use a **type pattern** (`x is Type value`) instead, with the expression's exact type (for a nullable value type `Size?`, `is Size size`): it both confirms the type and binds the value, and reads clearly.
* For a pure non-null check with no binding, use `is not null` (see [Null checking](#null-checking)).

e.g.

```csharp
// Don't - the empty property pattern doesn't read well
if (someColor is { } color && color != Colors.Transparent)
{
}

// Do - a type pattern reads clearly and binds the value
if (someColor is Color color && color != Colors.Transparent)
{
}
```

### Prefer native controls

When a platform has a native control for the job, use it. People get the look, gestures, keyboard support, screen reader support, right-to-left layout and dark theme they know from other apps on that platform, and the platform keeps them up to date. So:

* Build a new control as a `View` with an interface and a handler for each platform in `CommunityToolkit.Maui.Core`, as `ColorPicker` and `SegmentedControl` do. The handler maps the control's properties to the native control.
* Decide for each platform separately. When only some platforms have the native control, use it there, and build the others in their handlers from that platform's own native classes. One platform without it is no reason to give up the native control on all of them.
* The control behaves the same on every platform, even where the native controls differ: the handler makes up for the difference.
* Draw a control, or put it together from .NET MAUI views, only when native controls can't do the job, and say why in the PR description.
* This applies to new controls and to controls you redesign. Don't rewrite a shipped control only for this rule.

### Keep view hierarchies flat

Every layout level costs a measure and an arrange pass each time the layout changes, on every platform, and lists pay it for every item. So:

* Don't wrap a view in a `ContentView`, `Grid`, `Border` or `StackLayout` only to clip, animate, pad, color or position it. Set the property on the view itself, or on the layout that already holds it.
* In a control, put its parts in its own single internal layout, as the Expander does with its Grid: header and content are direct children.
* When a stock layout can't do it, subclass that layout or give it its own `ILayoutManager`, instead of adding a level.
* Changing the depth of a shipped control is a behavior change: app code that walks `Parent` sees it. List it in the PR description.

### Culture

Always test Turkish (`tr-TR`), Azerbaijani (`az-Latn-AZ`) and a comma-decimal culture. Turkish case-maps `i`/`I` to `İ`/`ı`, so culture-default casing and comparison corrupt ASCII keywords, and its comma decimal turns `"3.5"` into 35.

* Machine strings (keywords, enum names, binding paths, URLs, generated code, dictionary keys) use `Ordinal`/`OrdinalIgnoreCase`, `ToLowerInvariant`/`ToUpperInvariant`, `CultureInfo.InvariantCulture` and `FormattableString.Invariant`. Only user-visible text uses the current culture.
* The source generators run in the developer's culture, so everything they emit must be invariant.
* Every culture-taking API gets tr-TR test cases (xUnit `[InlineData("tr-TR")]`), both with a passed culture and with `CurrentCulture`/`CurrentUICulture` set and restored (`BaseTest` restores both cultures).
* Before every push that touches strings, numbers or cultures, run the whole unit-test suite once more under Turkish: `dotnet test --project src/CommunityToolkit.Maui.UnitTests -c Release -- --culture tr-TR`, or on macOS and Linux `LANG=tr_TR.UTF-8 LC_ALL=tr_TR.UTF-8 dotnet test --project src/CommunityToolkit.Maui.UnitTests -c Release`.
* See [.github/instructions/culture.instructions.md](.github/instructions/culture.instructions.md).

### Source generators

A source generator runs in the developer's IDE and in every build of their app, so a slow one slows down every app that uses the toolkit. New generators, and the parts of existing ones that you change, follow the C# team's [Incremental Generators Cookbook](https://github.com/dotnet/roslyn/blob/main/docs/features/incremental-generators.cookbook.md) and our own rules:

* **Find code through a marker attribute** with `ForAttributeWithMetadataName`. Never search the app for classes that implement an interface or derive from a base class: that check runs for every class after every edit.
* **Pass comparable values:** `record`s with text, `bool`s, numbers and `EquatableArray<T>`. No symbols, syntax nodes, locations or compilations.
* **Write plain text.** Don't build `SyntaxNode`s, and don't call `NormalizeWhitespace`.
* **Report problems in a separate analyzer,** with a code fix.
* **Prove it with tests:** the output compiles, and an unrelated edit reuses every cached output.

Generators that don't follow these rules yet are listed in [#3624](https://github.com/CommunityToolkit/Maui/issues/3624). See [.github/instructions/source-generators.instructions.md](.github/instructions/source-generators.instructions.md) for all rules and the reasons.

### Obsolete APIs

* When you obsolete an API, name its replacement in the `[Obsolete]` message and say that it will be removed in the next .NET major release.
* Remove `[Obsolete]` APIs only in the .NET major upgrade (for example the move to .NET 12), together with their tests, Sample usage and docs. Never in a minor or patch release.
* List every removed API under "Breaking changes and release notes" in the PR description.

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

Please avoid adding new code that throws a `NotImplementedException`. According to the [Microsoft Docs](https://docs.microsoft.com/dotnet/api/system.notimplementedexception), we should only "throw a `NotImplementedException` exception in properties or methods in your own types when that member is still in development and will only later be implemented in production code. In other words, a NotImplementedException exception should be synonymous with 'still in development.'"

In other words, `NotImplementedException` implies that a feature is still in development, indicating that the Pull Request is incomplete.

### Bug Fixes

If you're looking for something to fix, please browse [open issues](https://github.com/CommunityToolkit/Maui/issues).

Follow the style used by the [.NET Foundation](https://github.com/dotnet/runtime/blob/master/docs/coding-guidelines/coding-style.md), with two primary exceptions:

* We do not use the `private` keyword as it is the default accessibility level in C#.
* We will **not** use `_` or `s_` as a prefix for internal or private field names
* We will use `camelCaseFieldName` for private and protected fields, both instance and static, and `PascalCaseFieldName` for public and internal fields, constants included

Read and follow our [Pull Request template](https://github.com/CommunityToolkit/Maui/blob/main/.github/PULL_REQUEST_TEMPLATE.md)

### Proposals

To propose a change or new feature, review the guidance on [Submitting a New Feature](https://github.com/CommunityToolkit/Maui#submitting-a-new-feature).

* A new feature or API change starts as a Discussion; once it's approved, open a Proposal issue with the [feature proposal issue form](.github/ISSUE_TEMPLATE/open-a-new-feature-proposal.yml) and fill in every field, in the form's order. Blank issues are disabled.
* The form adds the `new` and `proposal` labels and puts the issue on the [CommunityToolkit project board](https://github.com/orgs/CommunityToolkit/projects/12). Keep both.
* Open a PR only after the Proposal is championed and approved (README, Submitting a New Feature).

#### Non-Starter Topics

The following topics should generally not be proposed for discussion as they are non-starters:

* Large renames of APIs
* Large non-backward-compatible breaking changes
* Platform-Specifics which can be accomplished without changing the .NET MAUI Community Toolkit
* Avoid clutter posts like "+1" which do not serve to further the conversation, please use the emoji responses for that
