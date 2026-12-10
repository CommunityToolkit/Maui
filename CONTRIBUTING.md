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

#### Added features should have tests, a sample and documentation

We like quality as much as the next person, so please provide tests.

In addition, we would want a new feature or change to be as clear as possible for other developers. Please add a sample to the sample app as part of your PR and also provide a PR to our [documentation repository](https://github.com/MicrosoftDocs/CommunityToolkit).

#### Third-party assets in the sample app

The Toolkit uses the [MIT licence](LICENSE). Third-party assets such as fonts, images, media, label files and pretrained models retain their own terms.

1. **Verify redistribution rights.** Find upstream licensing evidence for each exact file and version. For models, check the pretrained weights or checkpoint, any converted or quantized artifact, and accompanying labels separately. A licence for the implementation alone is insufficient. Raise unclear provenance, terms or obligations with maintainers before merge so they can seek .NET Foundation or legal review as needed.
2. **Record the evidence.** Add an entry to [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) with the repository paths, original publisher and source, version or revision, applicable licence and copyright, and any edits, conversions or renames. Record checksums for model binaries and the source weights when available. Preserve upstream licence text, copyright and applicable NOTICE or attribution material. Reference existing copies in the repository where practical and add any change notices the licence requires.
3. **Check what ships.** Put required readable notices and licence text in the published sample for each target shipping the asset. The sample packages the root notices file via `MauiAsset` and bundles files under `Resources/Raw`. Include any separately referenced notice or licence files in the package too, and inspect the published app bundle, archive or publish directory to confirm their presence. Keep sample assets and dependencies scoped to the sample project. If a change touches shared build or packaging configuration, inspect the affected Toolkit NuGet packages and dependency metadata for unintended additions. Bring intentional NuGet licensing changes to maintainers before merge.
4. **Make the PR reviewable.** Link the notice entry and upstream evidence, summarize the changes to the assets, and report where the notices appear in the published sample. Follow the [.NET Foundation copyright guidance](https://github.com/dotnet-foundation/foundation/blob/master/guidance/copyright.md) and [Contribution License Agreement](https://dotnetfoundation.org/docs/default-source/default-document-library/contribution-license-agreement.pdf). For third-party material, the CLA requires retaining copyright and licence information and identifying the material in the PR description with the phrase `Submission containing materials of a third party:` followed by the third parties, licences and known restrictions.

##### Review example from PR #3506

[PR #3506](https://github.com/CommunityToolkit/Maui/pull/3506/files) proposes two model binaries and two label files. Its licence and source sidecars are under `Resources/Raw`, which the sample includes as app assets. Package contents still need to be checked when the models are published.

* **SqueezeNet 1.1.** The proposed `squeezenet1.1.onnx` matches the ONNX Model Zoo opset 7 release byte for byte (SHA-256 `1eeff551a67ae8d565ca33b572fc4b66e3ef357b0eb2863bb9ff47a918cc4088`). The [artifact's model card](https://huggingface.co/onnxmodelzoo/squeezenet1.1-7) and [upstream model documentation](https://github.com/onnx/models/tree/main/validated/vision/classification/squeezenet) identify Apache 2.0 for this release. The PR renames the model and copies [the Model Zoo's synset list](https://github.com/onnx/models/blob/main/validated/vision/classification/synset.txt) line for line as `imagenet-labels.txt`. Preserve the [Model Zoo licence](https://github.com/onnx/models/blob/main/LICENSE) and its model credits.
* **EfficientDet-D0.** The proposed `efficientdet-d0.onnx` matches its recorded SHA-256 (`42b5cca8d423bb6e6665616d5d0ea3549a68232bf4fdd9481855fb20fb2a952f`). The PR reports an ONNX export with box decoding and non-maximum suppression from the exact `tf_efficientdet_d0_34-f153e0cf.pth` checkpoint. The [PyTorch release](https://github.com/rwightman/efficientdet-pytorch/releases/tag/v0.1) describes the weights as a port from TensorFlow. Its [Apache 2.0 project licence](https://github.com/rwightman/efficientdet-pytorch/blob/master/LICENSE) credits Ross Wightman, and [Google's upstream project](https://github.com/google/automl/tree/master/efficientdet) publishes checkpoints alongside its Apache 2.0 code. The reviewed sources leave the precise Google checkpoint and the licence coverage for the exact converted weights unclear. Ask the contributor for that provenance and licensing evidence, and refer unresolved coverage to maintainers before accepting the export.
* **COCO labels.** All 80 rows of `coco-labels.txt` match the sparse IDs and display names in the [TensorFlow Models label map](https://github.com/tensorflow/models/blob/master/research/object_detection/data/mscoco_label_map.pbtxt), reformatted as tab-separated text. Preserve the [TensorFlow Models Apache 2.0 licence and copyright notice](https://github.com/tensorflow/models/blob/master/LICENSE) for that source alongside the model notices.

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
* [Writing device tests](src/CommunityToolkit.Maui.DeviceTests/README.md): where a test belongs, the base classes, the categories and the patterns. A test that `CommunityToolkit.Maui.UnitTests` can cover belongs there instead.

## Trimming and NativeAOT

The four NuGet packages must stay fully trim-safe and NativeAOT-safe. Every `IL2xxx`, `IL3xxx` and `IL4xxx` warning is a build error, so avoid reflection on unannotated types and string-path bindings, and do not add `[RequiresUnreferencedCode]`, `[RequiresDynamicCode]` or trim or AOT (`IL`) warning suppressions. See [the trimming and NativeAOT instructions](.github/instructions/trimming-aot.instructions.md) for the rules and how to check your change locally with one command: `pwsh eng/trim-audit/run.ps1`.

## Contributing Code - Best Practices

### Code Formatting

To format your code, run `eng/format.ps1`. It runs [`dotnet format`](https://learn.microsoft.com/dotnet/core/tools/dotnet-format) on the samples solution, which includes every project in this repository:

```bash
pwsh eng/format.ps1           # format every project
pwsh eng/format.ps1 -Verify   # change nothing; fail if a file needs formatting
```

Please use the script instead of a plain `dotnet format`. The script passes `--exclude-diagnostics CS0612 CS0618 CS0672 CS1062 CS1064`, which is required because, without it, `dotnet format` applies Roslyn's "Add `[Obsolete]`" code fix for these compiler warnings (see [dotnet/format#1230](https://github.com/dotnet/format/issues/1230)), adding the `[Obsolete]` attribute to every member that uses (CS0612, CS0618, CS1062, CS1064) or overrides (CS0672) an obsolete API. Excluding these diagnostics only affects `dotnet format`; the compiler still reports the warnings when building.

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

### Enums

* Always use `Unknown` at index 0 for return types that may have a value that is not known
* Always use `Default` at index 0 for option types that can use the system default option
* Follow naming guidelines for number (singular, not plural)... `SensorSpeed` not `SensorSpeeds`
* Assign values (0,1,2,3) for all enums

### Naming Conventions

Names tell the story of the code, so it needs no comment that says *what* it does. Apply these rules to code you add or change. Don't rename code you aren't otherwise changing.

* **Methods, `Action`s and `Func`s are verbs** that describe both the action they do and the result they return.
  * `GetOrCreate(view, property)`, not `For(view, property)`
  * `StartAnimationAndGetOriginalValue(currentValue)`, not `Start(currentValue)`
  * A method that handles an event keeps the .NET `On<EventName>` form, such as `OnRegexPropertyChanged`. A callback passed as a parameter is still a verb: `handleFrame`, not `onFrame`.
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
* **Events are past-tense verbs** that describe what happened.
  * `MediaFailed`, `MediaEnded`
* **Union types (C# 15) are named like any other type.**
  * Use a noun for what the cases have in common, such as `Pet`. Never add a `Union` suffix.
  * When the cases are a result and its failure, and the success case already has the concept's name, use `<Success>Or<Failure>`, such as `PopupResultOrException`.
  * Never start a type name with `Try`. `Try` is reserved for methods: Try-Parse methods, and async Try methods that return a result-or-failure union.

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
* We will use `camelCaseFieldName` for naming internal or private fields in both instance and static implementations

Read and follow our [Pull Request template](https://github.com/CommunityToolkit/Maui/blob/main/.github/PULL_REQUEST_TEMPLATE.md)

### Proposals

To propose a change or new feature, review the guidance on [Submitting a New Feature](https://github.com/CommunityToolkit/Maui#submitting-a-new-feature).

#### Non-Starter Topics

The following topics should generally not be proposed for discussion as they are non-starters:

* Large renames of APIs
* Large non-backward-compatible breaking changes
* Platform-Specifics which can be accomplished without changing the .NET MAUI Community Toolkit
* Avoid clutter posts like "+1" which do not serve to further the conversation, please use the emoji responses for that
