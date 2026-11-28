using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public abstract class BaseTest
{
	protected const string defaultTestClassName = "TestView";
	protected const string defaultTestNamespace = "TestNamespace";

	protected static Task VerifySourceGeneratorAsync<TSourceGenerator>(string source, params List<(string FileName, string GeneratedFile)> expectedGeneratedFilesList)
		where TSourceGenerator : IIncrementalGenerator, new() =>
		VerifySourceGeneratorAsync<TSourceGenerator>(source, [], expectedGeneratedFilesList);

	protected static async Task VerifySourceGeneratorAsync<TSourceGenerator>(string source, IReadOnlyList<DiagnosticResult> expectedDiagnostics, List<(string FileName, string GeneratedFile)> expectedGeneratedFilesList)
		where TSourceGenerator : IIncrementalGenerator, new()
	{
		const string sourceGeneratorNamespace = "CommunityToolkit.Maui.SourceGenerators";
		var sourceGeneratorFullName = typeof(TSourceGenerator).FullName ?? throw new InvalidOperationException("Source Generator Type Path cannot be null");

		var test = new ExperimentalBindablePropertyTest<TSourceGenerator>
		{
			ReferenceAssemblies = TestReferenceAssemblies.Current,
			TestState =
			{
				Sources = { source },

				AdditionalReferences =
				{
					MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Controls.BindableObject).Assembly.Location),
					MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Controls.BindableProperty).Assembly.Location),
					MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Controls.BindingMode).Assembly.Location),
					MetadataReference.CreateFromFile(typeof(CommunityToolkit.Maui.AccessModifier).Assembly.Location),
					MetadataReference.CreateFromFile(typeof(CommunityToolkit.Maui.BindablePropertyAttribute).Assembly.Location),
					MetadataReference.CreateFromFile(typeof(CommunityToolkit.Maui.AttachedBindablePropertyAttribute<>).Assembly.Location),
				}
			}
		};

		test.ExpectedDiagnostics.AddRange(expectedDiagnostics);

		foreach (var generatedFile in expectedGeneratedFilesList.Where(static x => !string.IsNullOrEmpty(x.GeneratedFile)))
		{
			// The generated code is formatted with CRLF, while the expected raw strings carry the line endings of the checkout (LF on macOS and Linux)
			var expectedGeneratedText = Microsoft.CodeAnalysis.Text.SourceText.From(generatedFile.GeneratedFile.ReplaceLineEndings("\r\n"), System.Text.Encoding.UTF8);
			var generatedFilePath = Path.Combine(sourceGeneratorNamespace, sourceGeneratorFullName, generatedFile.FileName);
			test.TestState.GeneratedSources.Add((generatedFilePath, expectedGeneratedText));
		}

		await test.RunAsync(TestContext.Current.CancellationToken);
	}

	// This class can be deleted once [Experimental] is removed from BindablePropertyAttribute
	sealed class ExperimentalBindablePropertyTest<TSourceGenerator> : CSharpSourceGeneratorTest<TSourceGenerator, DefaultVerifier>
		where TSourceGenerator : IIncrementalGenerator, new()
	{
		// The declaration and callback rules are reported by analyzers, which the generator test harness does not run by itself.
		protected override IEnumerable<DiagnosticAnalyzer> GetDiagnosticAnalyzers() =>
			[new BindablePropertyDeclarationAnalyzer(), new BindablePropertyCallbackAnalyzer()];

		protected override CompilationOptions CreateCompilationOptions()
		{
			var compilationOptions = base.CreateCompilationOptions();

			return compilationOptions.WithSpecificDiagnosticOptions(new Dictionary<string, ReportDiagnostic>
			{
				{ BindablePropertyDiagnostic.BindablePropertyAttributeExperimentalDiagnosticId, ReportDiagnostic.Warn }
			});
		}
	}
}