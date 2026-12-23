using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

static class CodeFixTestHelper
{
	public const string HostHeader = "using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n";

	public static string CreateHost(string members, string declaration = "public partial class Host : View") =>
		$"{HostHeader}{declaration}\n{{\n{members}\n}}\n";

	public static async Task VerifyFixAsync<TCodeFix>(string cultureName, string source, string fixedSource, string equivalenceKey, string? expectedTitle, LanguageVersion languageVersion = LanguageVersion.Preview, IReadOnlyList<(string Path, string Source, string FixedSource)>? otherDocuments = null, int? codeActionIndex = null, string? batchFixedSource = null, int? numberOfFixAllIterations = null, bool hasGeneratedCodeErrors = false)
		where TCodeFix : CodeFixProvider, new()
	{
		var test = new BindablePropertyCodeFixTest<TCodeFix>(cultureName, languageVersion)
		{
			TestCode = source,
			FixedCode = fixedSource,
			CodeActionEquivalenceKey = equivalenceKey,
			CodeActionIndex = codeActionIndex,
			NumberOfFixAllIterations = numberOfFixAllIterations,
		};

		if (hasGeneratedCodeErrors)
		{
			test.CompilerDiagnostics = CompilerDiagnostics.None;
		}

		if (batchFixedSource is not null)
		{
			test.BatchFixedCode = batchFixedSource;
			test.FixedState.MarkupHandling = MarkupMode.Allow;
		}

		if (expectedTitle is not null)
		{
			test.CodeActionVerifier = (action, verifier) => verifier.Equal(expectedTitle, action.Title);
		}

		foreach (var (path, otherSource, otherFixedSource) in otherDocuments ?? [])
		{
			test.TestState.Sources.Add((path, otherSource));
			test.FixedState.Sources.Add((path, otherFixedSource));
		}

		await test.RunInCultureAsync(TestContext.Current.CancellationToken);

		if (hasGeneratedCodeErrors)
		{
			AssertFixedSourcesBuildCleanly(cultureName, fixedSource, otherDocuments, languageVersion);
		}
	}

	// The generated code repeats the developer's mistake as compiler errors in generated files, which the harness cannot place in the source markup, so the fixed state is proven clean by a separate build.
	static void AssertFixedSourcesBuildCleanly(string cultureName, string fixedSource, IReadOnlyList<(string Path, string Source, string FixedSource)>? otherDocuments, LanguageVersion languageVersion) =>
		AssertSourcesBuildCleanly(cultureName, [new("Test0.cs", fixedSource), .. (otherDocuments ?? []).Select(static document => new UserSourceFile(document.Path, document.FixedSource))], languageVersion);

	internal static void AssertSourcesBuildCleanly(string cultureName, IReadOnlyList<UserSourceFile> files, LanguageVersion languageVersion = LanguageVersion.Preview)
	{
		var result = GeneratedCodeCompilation.Run(files, cultureName, TestContext.Current.CancellationToken, languageVersion: languageVersion);

		Assert.Empty(result.Findings.Select(static finding => finding.Text));
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		AssertNoNullableWarnings(result);
	}

	// The harness checks this for the fixed state only when compiler diagnostics are on, which the generated code's own errors turn off.
	static void AssertNoNullableWarnings(GeneratedCodeResult result)
	{
		var nullableWarnings = result.AllDiagnostics
			.Where(static diagnostic => BindablePropertyCodeFixTest<CallbackCodeFixProvider>.NullableWarningsAsErrors.ContainsKey(diagnostic.Id))
			.Select(static diagnostic => diagnostic.Text)
			.ToList();
		Assert.Empty(nullableWarnings);
	}

	public static async Task VerifyNoFixAsync<TCodeFix>(string cultureName, string source, LanguageVersion languageVersion = LanguageVersion.Preview, string? equivalenceKey = null, bool hasGeneratedCodeErrors = false, IReadOnlyList<(string Path, string Source)>? otherDocuments = null)
		where TCodeFix : CodeFixProvider, new()
	{
		var test = new BindablePropertyCodeFixTest<TCodeFix>(cultureName, languageVersion)
		{
			TestCode = source,
			FixedCode = source,
			CodeActionEquivalenceKey = equivalenceKey,
		};

		if (hasGeneratedCodeErrors)
		{
			test.CompilerDiagnostics = CompilerDiagnostics.None;
		}

		foreach (var (path, otherSource) in otherDocuments ?? [])
		{
			test.TestState.Sources.Add((path, otherSource));
			test.FixedState.Sources.Add((path, otherSource));
		}

		await test.RunInCultureAsync(TestContext.Current.CancellationToken);
	}
}