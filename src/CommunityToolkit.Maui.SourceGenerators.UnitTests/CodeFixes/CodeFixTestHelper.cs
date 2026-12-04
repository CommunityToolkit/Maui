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

	public static async Task VerifyFixAsync<TCodeFix>(string cultureName, string source, string fixedSource, string equivalenceKey, string? expectedTitle, LanguageVersion languageVersion = LanguageVersion.Preview, IReadOnlyList<(string Path, string Source, string FixedSource)>? otherDocuments = null, int? codeActionIndex = null, string? batchFixedSource = null, int? numberOfFixAllIterations = null)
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
	}

	public static async Task VerifyNoFixAsync<TCodeFix>(string cultureName, string source, LanguageVersion languageVersion = LanguageVersion.Preview, string? equivalenceKey = null)
		where TCodeFix : CodeFixProvider, new()
	{
		var test = new BindablePropertyCodeFixTest<TCodeFix>(cultureName, languageVersion)
		{
			TestCode = source,
			FixedCode = source,
			CodeActionEquivalenceKey = equivalenceKey,
		};

		await test.RunInCultureAsync(TestContext.Current.CancellationToken);
	}
}