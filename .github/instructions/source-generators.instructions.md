---
description: 'Source generators: the C# team''s guidelines for incremental generators (marker attributes, equatable models, plain text output, diagnostics in analyzers), the toolkit''s own rules, and the tests that prove them'
applyTo: 'src/CommunityToolkit.Maui*.SourceGen*/**/*.cs'
---

# Source Generators

An incremental generator runs inside the developer's IDE and in every build of their app. The IDE runs it again after edits that have nothing to do with it, so a careless generator slows down typing in every app that uses the toolkit. Most of these rules come from the C# team's [Incremental Generators Cookbook](https://github.com/dotnet/roslyn/blob/main/docs/features/incremental-generators.cookbook.md); read it before you write or change a generator. The rules about culture, `global::`, file names, exceptions, sharing checks and tests are the toolkit's own.

They apply to every new generator and to the parts of a generator that you change. Don't copy an existing generator without checking it against them: the ones that don't follow a rule yet are listed in [#3624](https://github.com/CommunityToolkit/Maui/issues/3624). Don't rework those as a side effect of another PR.

## Find the code through a marker attribute
* Implement `IIncrementalGenerator`, never `ISourceGenerator`.
* Let developers mark their code with an attribute, and find it with `SyntaxProvider.ForAttributeWithMetadataName`. The C# team says it is at least 99 times more efficient than `CreateSyntaxProvider`, because Roslyn looks only at code that has the attribute.
* The attribute also states what the developer wants. An analyzer can then report why nothing was generated.
* Never look for classes through an interface, a base class, or an attribute on a base type. The generator would have to check every class of the app after every edit, and that work can't be cached.
* Make the attribute `sealed`. An attribute that derives from it would bring the same search back, and the generator can't read the values that it passes to `base(...)`. On a new attribute, set `Inherited = false` when only the marked class gets code.
* Put the attribute into the library's assembly. If a generator has to add its own marker type to the app, put `Microsoft.CodeAnalysis.EmbeddedAttribute` on it (`AddEmbeddedAttributeDefinition`), so that projects with `InternalsVisibleTo` don't see it twice.

## Pass values that can be compared
Roslyn skips the rest of a pipeline when a step returns a value that equals the previous one. It can only do that when the values compare by content.
* Use `record`s with `string`, `bool`, `enum` and number members.
* Never pass an `ISymbol`, a `SyntaxNode`, a `Location` or a `Compilation` from one step to the next. Read what you need from them in the first `transform`, and store it as text.
* Arrays, `ImmutableArray<T>` and `List<T>` compare by reference. Wrap them in the repository's `EquatableArray<T>`.
* `CompilationProvider` changes with every edit. Reduce it to a small, comparable value in the very next `Select`, or don't use it.

## Write text
* Write the code as text, with a raw string literal or a small wrapper around `StringBuilder` that keeps track of the indentation. Don't build `SyntaxNode`s, and don't format the result with `NormalizeWhitespace`, which is slow.
* Start every file with `GeneratedCodePragmas.Header` (see [trimming-aot.instructions.md](trimming-aot.instructions.md)).
* Everything the generator writes is culture-invariant (see [culture.instructions.md](culture.instructions.md)) and deterministic: the same code gives the same text, in the same order.
* Write types with `global::`, so that a class of the app with the same name can't change the meaning.
* Give each file a hint name that is unique without regard to upper and lower case, also for nested and generic types and for two classes of the same name.

## Only add code
* A generator adds code. It never changes the developer's code and never replaces a language feature.
* Generators normally don't see each other's output. Don't rely on code that another generator writes, also not one from .NET MAUI or from this repository.

## Report problems in an analyzer
* Diagnostics belong in a separate analyzer, with its code fix. A generator that reports them needs source positions, which change with every edit above them. Keeping its results reusable is then hard.
* Share the check between the generator and the analyzer, so that they never disagree.
* A generator never throws for code that a developer can write, also not while they are typing. After an exception, the app gets none of that generator's code.

## Tests
Every generator has tests that prove that:
* the generated code compiles without errors, and without warnings, except for the ones that [trimming-aot.instructions.md](trimming-aot.instructions.md) allows;
* an edit in an unrelated file reuses every cached output (`TrackedOutputSteps` are all `Cached` or `Unchanged`);
* an edit of one marked class writes only that class's file again;
* no pipeline value holds a symbol, a syntax node, a location or a compilation (`TrackedPipelineOutputs_HoldNoSymbolsSyntaxOrCompilations` shows how);
* the output is the same under `tr-TR`.

## When you review
Report a new generator, or a new step in an existing one, that breaks one of these rules, and name the rule. A scan of all classes needs a reason in the PR description that says why an attribute can't do the job.
