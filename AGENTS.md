# Agent instructions

This is the .NET MAUI Community Toolkit: four NuGet packages (`CommunityToolkit.Maui`, `.Core`, `.Camera`, `.MediaElement`) in `src/`, a sample app in `samples/`, unit tests (`src/CommunityToolkit.Maui.UnitTests`) and device tests (`src/CommunityToolkit.Maui.DeviceTests`).

## Build and test

* Solution: `src/CommunityToolkit.Maui.slnx`. Pinned SDK: `global.json`.
* We don't guarantee backwards compatibility beyond the .NET version the libraries target, and that includes its C# version: no code, tests, docs or release notes for older .NET versions or older `LangVersion` settings. Full rules: [CONTRIBUTING.md](CONTRIBUTING.md#supported-net-and-c-versions).
* Build a library: `dotnet build src/CommunityToolkit.Maui/CommunityToolkit.Maui.csproj -c Release`
* Unit tests: `dotnet test --project src/CommunityToolkit.Maui.UnitTests -c Release`. For code that touches strings, numbers or cultures also run `-- --culture tr-TR`.
* Analyzer, code fix and source generator tests: the unit test command above with `--project src/CommunityToolkit.Maui.Analyzers.UnitTests`, `src/CommunityToolkit.Maui.SourceGenerators.UnitTests` or `src/CommunityToolkit.Maui.MediaElement.SourceGenerators.UnitTests`. Run them when you change an analyzer, a code fix or a source generator.
* Code coverage: `dotnet test --project src/CommunityToolkit.Maui.UnitTests -c Release --coverage --coverage-output-format cobertura --coverage-output "$PWD/artifacts/coverage/unit-tests.cobertura.xml"`, then `pwsh eng/coverage-report.ps1 -Report artifacts/coverage` writes `artifacts/coverage-report/summary.md` and `artifacts/coverage-report/report/index.html`. CI's `Code Coverage` job publishes one report of the unit and device tests together (job summary and the `code-coverage-report` artifact). Device test coverage: see [eng/devices/README.md](eng/devices/README.md#code-coverage).
* Format and member order: a nightly bot runs `eng/format.ps1` and opens a pull request with the result. Running `pwsh eng/format.ps1` yourself is optional.
* Device tests: see `eng/devices/README.md`.

## Trimming and NativeAOT are required

Every change to the four packages must keep them fully trim-safe and NativeAOT-safe. The trim, AOT and single-file analyzers run in every library build, every `IL2xxx`, `IL3xxx` and `IL4xxx` warning is an error, and a guard fails the build with `CTMTRIM001-004` if an analyzer is ever off or `IsAotCompatible` is not `true`. Do not use reflection on unannotated types or string-path bindings, and do not add `[RequiresUnreferencedCode]`, `[RequiresDynamicCode]` or trim or AOT (`IL`) warning suppressions. Read [.github/instructions/trimming-aot.instructions.md](.github/instructions/trimming-aot.instructions.md) before changing code, and check your change with `pwsh eng/trim-audit/run.ps1` (packs the libraries, builds the Sample with NativeAOT or full trimming and prints PASS or FAIL).

## Mark OS-version limits with [SupportedOSPlatform]

When a feature needs a newer OS version than the library's minimum for that platform, mark every public way in (interface members, static wrappers, implementation classes, extension methods) with `[SupportedOSPlatform("<platform><version>")]`, for example `android33.0` on `RecognizeAsync`. On a shared declaration, put it under `#if ANDROID` (or the platform's symbol): a `[SupportedOSPlatform]` list makes the API unsupported on every platform it does not name. Keep the runtime check and its documented failure, document the minimum in the XML docs, and add no CA1416 suppressions. Full rules: [CONTRIBUTING.md](CONTRIBUTING.md#mark-os-version-limits-with-supportedosplatform).

## Naming

* A name explains itself: a developer understands what it is or does from the name alone, without reading its code or XML docs. In public API, read each new name as an app developer sees it in IntelliSense: expose one fact, not two members whose values always go together (`State`, not `OldIsExpanded` + `NewIsExpanded`), use an `enum` when a `bool` reads well for only one of its values (`ExpanderState.Collapsing`, not `IsExpanding == false`), and name pairs the same way (`ExpandingLength`/`CollapsingLength`).
* Methods, `Action`s and `Func`s are verbs that say the action and the result: `GetOrCreate`, not `For`. Past tense is only for events. A method that handles an event keeps the .NET `On<EventName>` form (`OnRegexPropertyChanged`); a callback parameter is a verb (`handleFrame`).
* Name every delegate for what calling it does, wherever it is stored, even in a field, property or local: `runTest`, `getExpectedHeight`, not `test`, `height`. One that returns a `bool` asks a question: `isRowExpanded(index)`, not `rowsAreOpen`.
* A method that returns a `bool` to say whether it succeeded starts with `Try` and returns any other result through a `[NotNullWhen(true)] out` parameter. A method that only answers a question, such as `IsLatest`, is not a `Try` method. Exception: an async `Try<Verb>Async` method can't have an `out` parameter. It returns `Task<<Success>Or<Failure>>`, a union such as `PopupResultOrException`, instead of `bool` + `out`. It never throws for the operation's own failures, and it still throws `ArgumentNullException` (at the call) for invalid arguments.
* Properties, fields and locals are nouns; a `bool` is a question (`DidAnimationComplete`). A `Task` ends with `Task` and a `TaskCompletionSource` with `Source` (`peakReachedTask`, `animationEndedSource`).
* A union (C# 15) is named like any other type: a noun for what its cases share (`Pet`), never a `Union` suffix. For a result and its failure where the success case has the concept's name, use `<Success>Or<Failure>` (`PopupResultOrException`). Never start a type name with `Try`. `Try` is reserved for methods: Try-Parse methods, and async Try methods that return a result-or-failure union.
* A test method's name states the behavior it checks and the result it expects (`ControllerThatThrows_EndsInTheNewStateAndReportsTheFault`).
* Apply this to code you add or change. Don't rename code you aren't otherwise changing. Full rules: [CONTRIBUTING.md](CONTRIBUTING.md#naming-conventions).

## Code style

* Never use the empty property pattern `is { }` to check for a non-null value, also not nested (`{ Parent: { } parent }`). Use a type pattern with the expression's exact type (`someColor is Color color`; for `Size?`, `is Size size`), or `is not null` when nothing is bound. Full rules: [.github/instructions/codestyle.instructions.md](.github/instructions/codestyle.instructions.md).
* Never use the null-forgiving operator (`!`) in documentation: docs pages, XML docs, the wiki, READMEs and release notes, code samples included. Use the element's name (`SaveButton.IsEnabled = false`), a type pattern (`sender is Button button`) or a null check. In code, avoid it too. Full rules: [CONTRIBUTING.md](CONTRIBUTING.md#documentation).
* Await every `Task` and `ValueTask`, so that no task can fault without anyone knowing. Never discard one (`_ = Task.Run(...)`) or pass an `async` lambda where an `Action` is expected. Returning a task, or keeping it in a local and awaiting it later, is fine; from code that can't await, use `SafeFireAndForget`, in library code with a handler that takes `Exception`. Full rules, with the few exceptions: [CONTRIBUTING.md](CONTRIBUTING.md#await-every-task-and-valuetask).
* Prefer native controls. When a platform has a native control for the job, use it through a handler: a `View` with an interface and a handler per platform in `CommunityToolkit.Maui.Core`, as `ColorPicker` and `SegmentedControl` do. Decide per platform: where one has no such control, build it in that platform's handler from its own native classes, and keep the native control on the others. Draw a control, or compose it from .NET MAUI views, only when native controls can't do the job, and say why in the PR description. When you review a PR, flag a new control that skips an available native one. Full rules: [CONTRIBUTING.md](CONTRIBUTING.md#prefer-native-controls).
* Keep view hierarchies flat. Never add a layout or `ContentView` level only to wrap a view, for example to clip, animate or pad it: every level adds its own measure and arrange to each layout pass, which costs most in lists. Use the view or layout that is already there (its own properties, Grid rows, a custom `ILayoutManager`). Full rules: [CONTRIBUTING.md](CONTRIBUTING.md#keep-view-hierarchies-flat).
* Write members in the order of [Element Positioning](.github/instructions/codestyle.instructions.md#element-positioning). In a review, don't comment on member order or formatting: the nightly bot fixes them.
* Comments say why, never what. Name things well, or extract a method, instead.
* Use `Ordinal` or `Invariant` casing, comparison and formatting for machine strings, and test Turkish (`tr-TR`). Full rules: [.github/instructions/culture.instructions.md](.github/instructions/culture.instructions.md).
* Source generators follow the C# team's guidelines and our own rules: find code through a marker attribute with `ForAttributeWithMetadataName`, never by scanning classes for an interface or a base type; pass only comparable values (`record`s, `EquatableArray<T>`) through the pipeline, never symbols, syntax nodes, locations or compilations; write plain text, without `NormalizeWhitespace`; report diagnostics in a separate analyzer; and test that an unrelated edit reuses every cached output. Don't copy an existing generator without checking it: [#3624](https://github.com/CommunityToolkit/Maui/issues/3624) lists the ones that don't follow the rules yet. Full rules: [.github/instructions/source-generators.instructions.md](.github/instructions/source-generators.instructions.md).

## Realistic scenarios

* Fix, test and review the flows real apps hit. A far-fetched edge case (app code that changes the same control again, or throws, while the control is still handling a change; several handlers writing the same state; values no app would use) is never a blocker: report it at most once, as Low and optional, and never ask for guards stacked on guards. Full rules: [CONTRIBUTING.md](CONTRIBUTING.md#focus-on-what-real-apps-do).

## Tests

* Every test method (unit and device) is split into three parts marked with the comments `// Arrange`, `// Act` and `// Assert`, in that order. With nothing to arrange, still mark `// Act` and `// Assert`; when acting and asserting interleave, label each step (`// Act`, `// Assert`, `// Act`, `// Assert`). A step with its own setup starts with `// Arrange`; an act that runs inside the assertion (`Assert.Throws`) is marked `// Act & Assert`. Full rules: [CONTRIBUTING.md](CONTRIBUTING.md#added-features-should-have-tests-a-sample-and-documentation).

## Device tests

* A change that depends on what a platform does comes with a device test that proves it: a handler, a platform view, a platform service, a window, the app's lifecycle, a claim about how a platform behaves (an analyzer rule, an exception, XML docs or a docs page that says what happens there, such as "crashes on Android"), or a workaround for a .NET MAUI bug. What a unit test can check stays a unit test. If you leave a device test out, the PR says why. When you review a PR, flag a change of this kind that has no device test. Full rules: [CONTRIBUTING.md](CONTRIBUTING.md#device-tests).

## Sample pages

* Every new or changed Sample page starts with a header: a first `Label` that says in one to three short sentences what the page demonstrates and how to use it, with `TextColor="{StaticResource NormalLabelTextColor}"` like the other Sample pages. A page that only lists other pages describes that list. Full rules: [.github/instructions/sample-pages.instructions.md](.github/instructions/sample-pages.instructions.md).

## Pull requests

* **Title.** The PR title becomes the squash-merge commit message and the PR's line in the release notes. It must say what the PR actually changes, starting with a verb (`Find the Windows System Media Session Reliably in the Device Tests`), not repeat the bug report. When a PR's scope changes, update its title and description with it. When you review a PR, flag a title that doesn't describe the diff. Full rules: [CONTRIBUTING.md](CONTRIBUTING.md#pr-titles-say-what-the-pr-does).
* **Linked issues.** Scan the open issues and list every one the PR fixes as a `- Fixes #N` line in the PR template's issue section, so GitHub closes it on merge. A partial fix gets `Related to #N`, with no closing keyword.
* **Documentation.** Every PR that changes public API or behavior gets a PR in [MicrosoftDocs/CommunityToolkit](https://github.com/MicrosoftDocs/CommunityToolkit) (pages under `docs/maui/`), opened as a draft and kept draft until the release ships. Check the PR template's documentation line and link the docs PR. Update the docs PR when the API changes. Every feature has its own page, in the fixed format of its kind, with samples that were compiled and run. Read [.github/instructions/docs.instructions.md](.github/instructions/docs.instructions.md) before you write or review docs. When you review a PR, review its docs PR too. Docs: https://learn.microsoft.com/dotnet/communitytoolkit/maui/
* **Breaking changes.** A PR that breaks the public API gets the `breaking change` label and ships only in a new major version of the library. A PR that changes only behavior may need the label too: a maintainer decides, based on the impact on existing apps and on whether it is a bug fix that only affects apps that used the library incorrectly. Both kinds of PR have a "Breaking changes and release notes" section in their body that says what changes, who is affected and how to migrate.
* **`[Obsolete]`.** An obsolete API names its replacement and says in the `[Obsolete]` message that it will be removed in the next .NET major release. Obsolete APIs are removed only in the .NET major upgrade, with their tests, sample usage and docs mentions, and listed under breaking changes. Never in a minor or patch release.

## Proposals

* A new feature or API change starts as a Discussion; once it's approved, open a Proposal issue with the form `.github/ISSUE_TEMPLATE/open-a-new-feature-proposal.yml`. Use its exact field headings, in order, and meet every required field and checkbox. The form sets the `new` and `proposal` labels and adds the issue to the [CommunityToolkit project 12](https://github.com/orgs/CommunityToolkit/projects/12); check both.
* Blank issues are off. `gh issue create` skips the form, so a CLI-filed issue must still use the form's exact field headings in order, pass the form's labels (`--label new,proposal`), start the title with `[Proposal] `, and be added to project 12 (`gh project item-add 12 --owner CommunityToolkit --url <issue>`). Bugs use `bug_report_template.yml`.
* Open a PR only after the Proposal is championed and approved (README, Submitting a New Feature). Link the Proposal with `Fixes #N`.

## Releases

* To publish releases or write release notes, use the `maui-toolkit-release` skill in [.claude/skills/maui-toolkit-release/](.claude/skills/maui-toolkit-release/SKILL.md). The team process, with every repo-specific rule, is in [.github/release-profile.md](.github/release-profile.md). Never create a release, post or comment without the releasing maintainer's go-ahead.

## Instructions

* [.github/copilot-instructions.md](.github/copilot-instructions.md): general rules for contributors and agents
* [.github/instructions/trimming-aot.instructions.md](.github/instructions/trimming-aot.instructions.md): trimming and NativeAOT
* [.github/instructions/codestyle.instructions.md](.github/instructions/codestyle.instructions.md): C# style
* [.github/instructions/async.instructions.md](.github/instructions/async.instructions.md): asynchronous code
* [.github/instructions/culture.instructions.md](.github/instructions/culture.instructions.md): culture-safe code and Turkish tests
* [.github/instructions/source-generators.instructions.md](.github/instructions/source-generators.instructions.md): source generators (the C# team's guidelines and our own rules)
* [.github/instructions/sample-pages.instructions.md](.github/instructions/sample-pages.instructions.md): Sample page headers
* [.github/instructions/docs.instructions.md](.github/instructions/docs.instructions.md): the docs PR: pages, format, samples, text, review
* [.github/instructions/third-party-assets.instructions.md](.github/instructions/third-party-assets.instructions.md): adding, replacing or reviewing third-party assets
* [.github/instructions/device-tests.instructions.md](.github/instructions/device-tests.instructions.md): device tests
* [.github/instructions/mobile-memory-leaks.instructions.md](.github/instructions/mobile-memory-leaks.instructions.md): memory leaks on mobile
* [.github/instructions/handler-lifecycle.instructions.md](.github/instructions/handler-lifecycle.instructions.md): handler lifecycle (`CreatePlatformView` runs once per handler)
* [CONTRIBUTING.md](CONTRIBUTING.md): contribution process
