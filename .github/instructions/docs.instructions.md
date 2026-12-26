---
description: 'Documentation: every change to public API or behavior has a docs pull request in MicrosoftDocs/CommunityToolkit. Which pages it changes, the format of a page, the rules for samples, tables, text and pictures, and how to review it'
applyTo: 'src/CommunityToolkit.Maui/**,src/CommunityToolkit.Maui.Core/**,src/CommunityToolkit.Maui.Camera/**,src/CommunityToolkit.Maui.MediaElement/**,src/CommunityToolkit.Maui*.Analyzers/**,src/CommunityToolkit.Maui*.Analyzers.CodeFixes/**,src/CommunityToolkit.Maui*.SourceGenerators/**'
---

# Documentation

Every pull request that adds, changes or removes public API or behavior has a docs pull request in [MicrosoftDocs/CommunityToolkit](https://github.com/MicrosoftDocs/CommunityToolkit), under `docs/maui/`. This file is the single source of truth for its pages, their format and their samples, for contributors, coding agents and code reviewers (including Copilot). The pages under `docs/maui/markup/` belong to the C# Markup library: their format is in the `docs.instructions.md` of [its own repository](https://github.com/CommunityToolkit/Maui.Markup).

**The rules are for what you add or change.** You don't have to correct the rest of a page. For a small change to an existing page, such as a new property, these four sections are usually enough: "Which pages a change needs", "Samples on docs pages", "Tables and facts" and "The docs pull request".

## One page per feature

Each control, converter, behavior or other feature has its own page. It answers everything about the feature, with its enums, event arguments and options.

* **On a new page,** take the headings and the wording from the model page of its kind, not from the docs repository's `.template.md`, which has no tables and no `using` lines. Where the model page differs from "Format of a page" below, follow the format. Then check that no name, description or link of the model page is left.
* **On an existing page,** keep the headings and their order.

| Kind | Folder | Model page | Heading of the first samples |
| --- | --- | --- | --- |
| Alert | `alerts/` | `snackbar.md` | `## Syntax` |
| Animation | `animations/` | `fade-animation.md` | `## Syntax` |
| Behavior | `behaviors/` | `masked-behavior.md` | `## Syntax` |
| Converter | `converters/` | `double-to-int-converter.md` | `## Syntax` |
| Essential (an API without a view) | `essentials/` | `file-saver.md` | `## Basic usage` |
| Extension methods | `extensions/` | `keyboard-extensions.md` | One heading per method |
| Image source | `imagesources/` | `GravatarImageSource.md` | `## Syntax` |
| Layout | `layouts/` | `DockLayout.md` | `## Building a <layout>` |
| Platform feature | `platform-specific/` | `navigation-bar.md` | `## Syntax` |
| Camera scenario or effect | `scenarios/` | `photo-effects.md` | One heading per step |
| Source generator | `source-generators/` | `bindable-property.md` | `## Syntax` |
| View | `views/` | `color-picker.md` | `## Basic usage` |

* A new page has a file name in lower case with hyphens (`color-picker.md`), an entry in `docs/maui/TOC.yml` in its group, and a row in the `index.md` of its folder. Put both in alphabetical order.
* Text that several pages share is in `docs/maui/includes/`. Change it there, never on one page only. Every behavior page includes `behavior-bindings.md`, every page of a converter that derives from `BaseConverter` includes `communitytoolkit-converter.md`, every page of a `ValidationBehavior` includes `validation-behavior.md`, and `xaml-usage.md` is under "Including the XAML namespace".
* When a page moves, delete the old file and add a redirect to `.openpublishing.redirection.json` in the root of the docs repository, in the same pull request. Keep every heading that an analyzer's help link opens (`#mctsg005`).

## Which pages a change needs

| The code change | The docs change |
| --- | --- |
| A new feature of a kind in the table above | A new page, with its entry in `TOC.yml` and its row in `index.md` |
| A new property, event, method or enum value | Its row on the feature's page, and a sample or a sentence when the row doesn't show how to use it. When it is in a shared base class: the include file. |
| A changed default, limit, type, binding mode or behavior | Every page that describes the old one. Search `docs/maui` for the name; the include files have it too. |
| An obsolete API | A `> [!WARNING]` that names the replacement, at the top of the page or next to the member; "(obsolete)" in its row in `index.md`; and no sample on another page uses it any more |
| A sample page or source file that moves or gets another name | The links to it. Search `docs/maui` for the old path. |
| A removed API | No page mentions it any more. When a whole feature goes away, its page says how to migrate, as `views/Map.md` does. |
| A new or changed analyzer or generator diagnostic | Generator diagnostics (`MCTSG...`): a table row and a section in `source-generators/diagnostics.md`. All others: the feature's page, or `get-started.md` for a setup rule. Say what it reports and how to fix it. The rule's help link opens that page. |
| A new permission, manifest entry, project setting or minimum OS version | The feature's page, before the first sample, with one tab per platform. When only one member needs it: also the row of that member. |
| A new package, setup call or toolkit option | `get-started.md` (one tab per package) or `options.md` (one section per option) |
| A package needs a newer .NET, .NET MAUI or OS version | `docs/maui/index.md` ("Supported versions"), `get-started.md` and `native-library-interop/get-started.md`: say what to change in the project file. Also every sample with an API that the new version makes obsolete. |
| A fix for a bug that a page mentions | The page describes the fixed behavior instead. Search `docs/maui` for the issue number. |
| A fix after which the code does what the docs already say, or a change that app developers don't notice (tests, CI, refactoring) | None, and no docs pull request. Write "not needed" and the reason in the PR checklist. |

## Format of a page

Front matter: `title: <Name> - .NET MAUI Community Toolkit`, `author: <your GitHub user name>` (leave it as it is on an existing page), a `description` of one sentence that says what this feature does, and `ms.date: <MM/DD/YYYY>`, the day of your change. Then one `# <Name>` heading and these parts in this order. Leave out what doesn't apply:

1. What the feature does and when to use it, and the include file of its kind.
2. `## Culture`, for a converter that uses the culture. `## Platform specific initialization`, with one tab per platform, for a feature that needs setup.
3. The first samples, under the heading in the table above:
   * `### XAML`, with `#### Including the XAML namespace` (the include file) and `#### Using the <Name>`
   * `### C#`
   * `### C# Markup`, on the pages of behaviors and converters
4. One `##` section for each further task, for example `## Custom prompt character`.
5. `## Properties`, `## Events`, `## Methods`, each with a table, and a `###` section for each enum, options class and event arguments class.
6. Details: `## Behavior` (animations), `## Platform notes`, and `## Accessibility`, which says what a screen reader reads for a view.
7. `## Examples`, with a link to the sample page, and `## API`, with a link to the source code.

## Samples on docs pages

These rules are for the code on docs pages. The Sample app has [its own rules](sample-pages.instructions.md).

* **Compile and run every sample that you add or change** in a new .NET MAUI app that uses the code of your pull request (its `Build` run has the NuGet packages in the `packages` artifact), or the released package when you fix the docs of a released version. The Sample app hides mistakes, because it has its own resources and base classes. Check that the sample does what the text says: change the control and look at the view model, change the view model and look at the control, run the command.
* **Show every `using` line** that a new .NET MAUI app doesn't have, such as `CommunityToolkit.Maui.Converters`, `.Behaviors`, `.Views`, `.Layouts`, `.Alerts` or `.Storage`, and `.Core` for most enums and event arguments. Put it at the top of the first C# sample and the first C# Markup sample that need it, or in one sentence before a group of short samples. Later samples don't have to repeat it.
* **Declare every XAML prefix** in the sample, or say in one sentence what to declare, for example `xmlns:views="clr-namespace:MyLittleApp.Views"`. Only `toolkit` needs no explanation when the page includes `xaml-usage.md`.
* **XAML samples with bindings set `x:DataType`** on the page and on every `DataTemplate`, so that the bindings are compiled and also work in a trimmed app. A sample that shows only a part of a page says in one sentence to set it on the page.
* **Bind with a lambda in C#:** `SetBinding(property, static (ViewModel vm) => vm.Name)`. `Binding` has no constructor that takes a lambda. In a `MultiBinding`, use `BindingBase.Create(static (ViewModel vm) => vm.Name)`. A string path is only for a setting that the lambda methods don't have, such as `ConverterCulture`.
* **C# Markup needs type arguments when `Bind` has a converter:** the types of the control, the view model, the source property and the target property. With a `converterParameter`, its type comes before the last one.
* **Set `BindingContext` before you use it.** It is `null` in a constructor until the sample sets it, and a behavior never gets it from its control. In C#, give the behavior's bindings a `source: viewModel`. In XAML, bind the behavior's `BindingContext` as below.
* **A control that the user changes also writes to the view model:** `Mode=TwoWay` when the property doesn't bind two-way by default, and a setter lambda in C# Markup's `Bind`.
* **Give a command its parameter.** A command that takes a `CancellationToken`, such as `CaptureImageCommand`, does nothing without one and shows no error. Set `CommandParameter="{x:Static threading:CancellationToken.None}"`, with `xmlns:threading="clr-namespace:System.Threading;assembly=System.Runtime"`.
* **Use only what the reader has.** No resource, base class or view model of the Sample app (`NormalLabelTextColor`, `BasePage`), nothing `internal`, and no picture from a website. Say what the reader must add: the type of a view model property, a named control, a registration in `MauiProgram.cs`. A sample that shows the `CreateMauiApp` method shows all of it, from `UseMauiApp<App>()` to `return builder.Build();`. A sample for one option or registration can show only that call.
* The XAML, C# and C# Markup samples of a page show the same thing with the same names, in the shortest correct code. A code-behind sample has the namespace and the class name of the XAML's `x:Class`, and uses only controls that the XAML names with `x:Name`. A page class never has the name of a toolkit type.
* Every view in a `Grid` with more than one cell sets its row and column. A `ContentPage` and a `Border` have one child. Text is readable in the light and in the dark theme.
* No obsolete API of the toolkit or of .NET MAUI (`ListView`, `DisplayAlert`, `ScaleTo`, named font sizes), except on a page that says that it is obsolete. No null-forgiving operator (`sender!`) and no `is { }`. Event handlers take `object? sender`.

```csharp
using CommunityToolkit.Maui.Converters;
using CommunityToolkit.Maui.Markup;

// Correct
label.SetBinding(Label.IsVisibleProperty, static (GameViewModel vm) => vm.Level, converter: new IsEqualConverter(), converterParameter: 10);

// Wrong: doesn't compile
label.SetBinding(Label.IsVisibleProperty, new Binding(static (GameViewModel vm) => vm.Level, converter: new IsEqualConverter(), converterParameter: 10));

// Correct, with C# Markup
label.Bind<Label, GameViewModel, int, object, bool>(Label.IsVisibleProperty, static (GameViewModel vm) => vm.Level, converter: new IsEqualConverter(), converterParameter: 10);

// Wrong: doesn't compile, because the compiler can't tell the type of the target property
label.Bind(Label.IsVisibleProperty, static (GameViewModel vm) => vm.Level, converter: new IsEqualConverter(), converterParameter: 10);
```

```xaml
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:toolkit="http://schemas.microsoft.com/dotnet/2022/maui/toolkit"
             xmlns:vm="clr-namespace:MyLittleApp.ViewModels"
             x:Class="MyLittleApp.SearchPage"
             x:DataType="vm:SearchViewModel">
    <!-- Without the BindingContext line, Command stays null and the behavior does nothing -->
    <Entry x:Name="SearchEntry" Placeholder="Search">
        <Entry.Behaviors>
            <toolkit:UserStoppedTypingBehavior
                BindingContext="{Binding Path=BindingContext, Source={x:Reference SearchEntry}, x:DataType=Entry}"
                Command="{Binding SearchCommand}" />
        </Entry.Behaviors>
    </Entry>
</ContentPage>
```

## Tables and facts

* **Copy names, types, default values and limits from the code of this pull request,** never from memory or from another page. Prove every other statement with the source or a run before you write it.
* A table has every public property, method and event that the type declares. Leave out inherited .NET MAUI members, overrides and `Dispose`. An overload that does something more, such as one that opens a given folder, has its own row or a sample. List every value of an enum, and name the visual states that the feature sets.
* A property's row says its default value, its binding mode when that isn't one-way, and what happens with `null` or a value out of range ("throws an `ArgumentOutOfRangeException`", "is ignored"). A command's row says what its parameter is. A method's row says when it throws, for example before the control is on the screen or on a platform without support.
* Say which platforms don't support a feature, and what it does there.

## Text and links

* Short, plain sentences for developers whose first language may not be English. Write ".NET MAUI", never "MAUI" alone. American spelling. No "simply", "just" or "easily".
* When a behavior changed, name the last release with the old behavior, never "now" or "previously": "Through CommunityToolkit.Maui v18.0.0, the call threw an exception." Don't guess the number of the next release: it is decided when it ships. For a release that is out, "From CommunityToolkit.Maui v18.0.0" is fine too.
* No sample depends on a bug of the toolkit, so that it stays right after the fix. When readers would run into the bug, say so in one sentence with "currently" or "yet", and link the issue, so that the sentence is found when the bug is fixed. Don't mention the toolkit's pull requests or Proposals.
* Links to Microsoft Learn have no domain and no locale (`/dotnet/maui/...`). Links to our own pages are relative (`../behaviors/animation-behavior.md`).
* Links to the sample page and the source code start with `https://github.com/CommunityToolkit/Maui/blob/main/` (`tree/main/` for a folder), and the file or folder is on `main` or in the code pull request. Open every link that you add or change.

## Pictures

* A page has a picture when it shows more than words can: a view, a layout, a popup, an alert, or a behavior or converter that changes how something looks. Movement gets a short GIF of 2 to 4 seconds, below 500 KB. A line of plain text or a `true` needs no picture. If you can't take the picture, say so in the docs pull request, and a maintainer takes it before the release.
* Take it from the page's own sample, running with the code of this pull request, in the light theme. Cut it to the content, at most 640 pixels wide and 900 high. When it shows the whole width of the screen, add a thin gray frame, because a white screen has no visible edge on a white page. Change nothing else, and never draw a picture.
* Put it right after the sample that it shows. The picture of a view can also be in the introduction. Write alt text that says what it shows, and name the platform when the look depends on it.
* Save it as `docs/maui/images/<folder>/<page>-<what it shows>.png` or `.gif`, in lower case. The recording of an animation page needs only the page's name (`bounce-animation.gif`). When the sample or the look of the control changes, take the picture again.

## The docs pull request

* Open it as a **draft**, and keep it a draft until the release that ships the change is out. Only a pull request that corrects the docs of a released version, and describes nothing that isn't released, is ready for review right away.
* When the release ships, the maintainers usually combine its docs pull requests into one, with your commits and your credit, and ask you to close yours.
* Link it in the PR checklist of the code pull request ("Documentation created or updated"), and link the code pull request in the docs pull request.
* When the API changes again, update the docs pull request in the same round.

## Reviewing (people, coding agents and Copilot)

For every pull request that changes public API or behavior:

1. Flag a missing link to a docs pull request, unless the PR checklist gives a correct reason why no page changes.
2. Open the linked docs pull request and check it against this file: the right pages, the format, the samples, the tables, the text. Comment on the docs pull request, or on the code pull request when you can't comment there. If you can't read the docs pull request, say so in one comment, and list the new and changed public names, types, default values and exceptions of this pull request, so that a person can compare them. Never assume that the docs are fine.
3. Compare each documented name, type, default value, limit and exception with the code of this pull request.
4. Check that every new public member is on its feature's page, and that no page still describes the old behavior.
5. Check the XML docs in this pull request: they say the same as the code, and their samples compile. These samples are short and need no `using` lines.
