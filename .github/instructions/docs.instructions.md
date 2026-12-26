---
description: 'Documentation: every change to public API or behavior has a docs pull request in MicrosoftDocs/CommunityToolkit. Which pages it changes, the format of a page, the rules for samples, tables, text and pictures, and how to review it'
applyTo: 'src/CommunityToolkit.Maui/**,src/CommunityToolkit.Maui.Core/**,src/CommunityToolkit.Maui.Camera/**,src/CommunityToolkit.Maui.MediaElement/**,src/CommunityToolkit.Maui*.Analyzers/**,src/CommunityToolkit.Maui*.Analyzers.CodeFixes/**,src/CommunityToolkit.Maui*.SourceGenerators/**,src/**/*.shared.cs,Directory.Build.props'
---

# Documentation

Every pull request that adds, changes or removes public API or behavior has a docs pull request in [MicrosoftDocs/CommunityToolkit](https://github.com/MicrosoftDocs/CommunityToolkit), under `docs/maui/`. This file is the single source of truth for its pages, their format and their samples, for contributors, coding agents and code reviewers (including Copilot). The pages under `docs/maui/markup/` belong to the C# Markup library: their format is in the `docs.instructions.md` of [its own repository](https://github.com/CommunityToolkit/Maui.Markup).

**Strict for what exists today, flexible for what is new.** The tables and lists in this file name what exists today. When they name your kind of page or change, follow them exactly. For something new that they don't name, see "When something new doesn't fit".

**The rules are for what you add or change.** You don't have to correct the rest of a page. For a small change to an existing page, such as a new property, these four sections are usually enough: "Which pages a change needs", "Samples on docs pages", "Tables and facts" and "The docs pull request".

## One page per feature

Each control, converter, behavior or other feature has its own page. It answers everything about the feature, with its enums, event arguments and options.

* **On a new page,** take the headings and the wording from the model page of its kind, not from the docs repository's `.template.md`, which has no tables and no `using` lines. Where the model page differs from "Format of a page" below, follow the format. Then check that no name, description or link of the model page is left.
* **On an existing page,** keep the headings and their order.
* **One page becomes two** only when a part has a name of its own that developers search for, as `PopupOptions` on `views/popup/popup-options.md`, and needs more than one section. The new page goes in a folder with the name of the feature, and both pages go in a menu group with that name. The main page stays where it is, and keeps the heading, a short sample and a link. Enums, event arguments and small options stay on the page of their feature.

| Kind | Folder | Model page | Heading of the first samples |
| --- | --- | --- | --- |
| Alert | `alerts/` | `snackbar.md` | `## Syntax` |
| Animation | `animations/` | `fade-animation.md` | `## Syntax` |
| Behavior | `behaviors/` | `masked-behavior.md` | `## Syntax` |
| Converter | `converters/` | `double-to-int-converter.md` | `## Syntax` |
| Essential (a service that the app's code calls) | `essentials/` | `file-saver.md` | `## Basic usage` |
| Extension methods | `extensions/` | `keyboard-extensions.md` | One heading per method |
| Image source | `imagesources/` | `GravatarImageSource.md` | `## Syntax` |
| Layout | `layouts/` | `DockLayout.md` | `## Building a <layout>` |
| Platform feature | `platform-specific/` | `navigation-bar.md` | `## Syntax` |
| Camera scenario or effect | `scenarios/` | `photo-effects.md` | One heading per step |
| Source generator | `source-generators/` | `bindable-property.md` | `## Syntax` |
| View | `views/` | `color-picker.md` | `## Basic usage` |
| XAML markup extension | `essentials/` | `apptheme-resources.md` | `## Syntax` |

* The kind decides the folder, not the namespace, the package or the number of platforms: a view that works only on Windows is in `views/`, and a behavior that changes the status bar is in `behaviors/`. `platform-specific/` is only for a feature that fits no other row and changes a part of the platform itself, such as the navigation bar of Android.
* A new page has a file name in lower case with hyphens (`color-picker.md`), an entry in `docs/maui/TOC.yml` in its group, and a row in the `index.md` of its folder. Put both in alphabetical order.
* Text that several pages share is in `docs/maui/includes/`. Change it there, never on one page only. Every behavior page includes `behavior-bindings.md`, every page of a converter that derives from `BaseConverter` includes `communitytoolkit-converter.md`, every page of a `ValidationBehavior` includes `validation-behavior.md`, and `xaml-usage.md` is under "Including the XAML namespace" for every type that the `toolkit` prefix finds.
* When a page moves, delete the old file and add a redirect to `.openpublishing.redirection.json` in the root of the docs repository, in the same pull request. Keep every heading that an analyzer's help link opens (`#mctsg005`).

## Which pages a change needs

| The code change | The docs change |
| --- | --- |
| A new feature of a kind in the table above | A new page, with its entry in `TOC.yml` and its row in `index.md` |
| A new property, event, method or enum value | Its row on the feature's page, and a sample or a sentence when the row doesn't show how to use it. When several pages share it, such as an enum or a member of a base class: the include file. |
| A changed default, limit, type, binding mode or behavior | Every page that describes the old one. Search `docs/maui` for the name; the include files have it too. |
| An obsolete API | A `> [!WARNING]` that names the replacement, at the top of the page or next to the member; "(obsolete)" in its row in `index.md`; and no sample on another page uses it any more |
| An experimental API or a prerelease package | A `> [!IMPORTANT]` at the top of the page or next to the member says that the API can still change, and which diagnostic id to turn off. When it becomes stable, remove the note and say what changed, as `source-generators/upgrade-from-experimental.md` does. |
| A sample page or source file that moves or gets another name | The links to it. Search `docs/maui` for the old path. |
| A removed API | No page mentions it any more. When a whole feature goes away, its page says how to migrate, as `views/Map.md` does. |
| A new or changed analyzer or generator diagnostic | Generator diagnostics (`MCTSG...`): a table row and a section in `source-generators/diagnostics.md`. All others: the feature's page, or `get-started.md` for a setup rule. Rules that belong to no feature and no setup call: a diagnostics page of their own (see "When something new doesn't fit"), with `source-generators/diagnostics.md` as the model. Say what it reports and how to fix it. The rule's help link opens that page. |
| A new permission, manifest entry, project setting or minimum OS version | The feature's page, before the first sample, with one tab per platform. When only one member needs it: also the row of that member. For Mac Catalyst, also the entitlement in *Platforms/MacCatalyst/Entitlements.plist*: new .NET MAUI apps use the App Sandbox. |
| A new namespace, or a type that moves to another namespace or package | The `using` line and the XAML prefix, as "Samples on docs pages" says. When the `toolkit` prefix doesn't find the type, the page shows its own `xmlns` line, as `platform-specific/navigation-bar.md` does. After a move: every page with the old line or package, and one sentence that names the last release before the move. |
| A new package, setup call or option, or a project setting for the whole app | A package, setup call or setting: `get-started.md` (one tab per package). An option of `UseMauiCommunityToolkit`: `options.md` (one section per option). An option of another package: the page of its feature. |
| A new platform, or the end of support for one | `docs/maui/index.md` ("Supported versions"), `get-started.md`, every page with one tab per platform, and every page of a feature that works differently there. |
| A package needs a newer .NET, .NET MAUI or OS version | `docs/maui/index.md` ("Supported versions"), `get-started.md` and `native-library-interop/get-started.md`: say what to change in the project file. Also every sample with an API that the new version makes obsolete. |
| A fix for a bug that a page mentions | The page describes the fixed behavior instead. Search `docs/maui` for the issue number. |
| A fix after which the code does what the docs already say, or a change that app developers don't notice (tests, CI, refactoring) | None, and no docs pull request. Write "not needed" and the reason in the PR checklist. |

When a change adds a project that ships in a package, add its folder to `applyTo` at the top of this file and to the path globs in `.github/release-profile.md`.

## When something new doesn't fit

Use these steps only for something new that no table row above covers, or when a row sends you here. A new view, behavior, converter or other feature of a kind in the first table always has a row, whatever its name, namespace, package or platform.

1. **Page.** Something that developers look for by its own name gets its own page. Types that are only used together share one. A small addition is a section on the page that it belongs to.
2. **Place.** Use a folder and its menu group when its name is also right for the new page. A gesture isn't a behavior, so it doesn't go in `behaviors/`. When no name is right, make a new folder with an `index.md` and a group in `TOC.yml`, as the other folders have. A page about the whole toolkit goes directly under `docs/maui/`, as `trimming-and-native-aot.md` does.
3. **Format.** Take the model page of the kind that is most like it, and the parts and their order from "Format of a page". Leave out what doesn't apply, and add a section only for something that no part covers.
4. **Everything else** in this file applies unchanged.
5. **Make it a rule.** Add a row for the new kind to the tables of this file, so that the next page like it has a fixed place and format. Do it in the code pull request, or in its own pull request when no code changes. Never change an existing row to make your page fit. In the docs pull request, name the page that was your model, and say what differs and why.

## Format of a page

Front matter: `title: <Name> - .NET MAUI Community Toolkit`, `author: <your GitHub user name>` (leave it as it is on an existing page), a `description` of one sentence that says what this feature does, and `ms.date: <MM/DD/YYYY>`, the day of your change. Then one `# <Name>` heading and these parts in this order. Leave out what doesn't apply:

1. What the feature does and when to use it, and the include file of its kind. When it needs another package than `CommunityToolkit.Maui`, name the package and link `get-started.md`.
2. `## Culture`, for a converter that uses the culture. `## Platform specific initialization`, with one tab per platform, for a feature that needs setup.
3. The first samples, under the heading in the table above:
   * `### XAML`, with `#### Including the XAML namespace` (the include file, or the page's own `xmlns` line) and `#### Using the <Name>`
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
* When a feature doesn't work on every platform or OS version, name the ones where it works, and say what it does on the others.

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
* Save it as `docs/maui/images/<folder>/<page>-<what it shows>.png` or `.gif`, in lower case. The recording of an animation page needs only the page's name (`bounce-animation.gif`). When the sample or the control looks different after your change, take the picture again. When only the code of the sample changes, keep the picture.

## The docs pull request

* Start from `main` of the docs repository. When the page or the text that you need is only in another open draft, start from the branch of that draft, name the draft in the description, and add a link that shows only your changes: `https://github.com/<user>/<fork>/compare/<commit that you started from>...<your branch>`.
* Open it as a **draft**, and keep it a draft until the release that ships the change is out. Only a pull request that corrects the docs of a released version, and describes nothing that isn't released, is ready for review right away.
* When the release ships, the maintainers usually combine its docs pull requests into one, with your commits and your credit, and ask you to close yours.
* Link it in the PR checklist of the code pull request ("Documentation created or updated"), and link the code pull request in the docs pull request.
* When the API changes again, update the docs pull request in the same round.

## Reviewing (people, coding agents and Copilot)

For every pull request that changes public API or behavior:

1. Flag a missing link to a docs pull request, unless the PR checklist gives a correct reason why no page changes.
2. Open the linked docs pull request and check it against this file: the right pages, the format, the samples, the tables, the text. When its description says that it builds on other open docs pull requests, check only its own changes, with the comparison link in the description.
   * When a table row covers the page or the change, the row decides. Something that no row covers isn't a mistake: check it against "When something new doesn't fit", and ask for the new row when it's missing. When a pull request changes an existing row of this file, say so in a comment, so that a maintainer decides.
   * Comment on the docs pull request, or on the code pull request when you can't comment there.
   * If you can't read the docs pull request, say so in one comment, so that a person checks it. In that comment, name the pages that "Which pages a change needs" asks for. If you can search the default branch of MicrosoftDocs/CommunityToolkit, also name the pages in `docs/maui` that describe the old behavior. A new member that is missing there is no mistake, because that branch describes the released version. Never assume that the docs are fine.
3. Compare each documented name, type, default value, limit and exception with the code of this pull request.
4. Check that every new public member is on its feature's page, and that no page still describes the old behavior.
5. Check the XML docs in this pull request: they say the same as the code, and their samples compile. These samples are short and need no `using` lines.
