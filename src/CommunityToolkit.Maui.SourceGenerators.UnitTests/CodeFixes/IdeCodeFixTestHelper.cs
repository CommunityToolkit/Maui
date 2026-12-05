using System.Collections.Immutable;
using CommunityToolkit.Maui.Analyzers.BindableProperty;
using CommunityToolkit.Maui.SourceGenerators.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

/// <summary>
/// Runs a code fix the way an IDE does: the project has both generators as an analyzer reference, so the document the provider sees has the generated trees in its compilation. The Roslyn test harness runs generators only for its own checks, so the provider's semantic model there never contains generator output.
/// </summary>
static class IdeCodeFixTestHelper
{
	const string userDocumentPath = "/0/Test0.cs";

	sealed class BindablePropertyGeneratorsReference : AnalyzerReference
	{
		// Roslyn keys the generator driver state by generator instance, so every call must return the same wrappers.
		readonly ImmutableArray<ISourceGenerator> generators = [new BindablePropertyAttributeSourceGenerator().AsSourceGenerator(), new AttachedBindablePropertyAttributeSourceGenerator().AsSourceGenerator()];

		public override string? FullPath => null;
		public override object Id => nameof(BindablePropertyGeneratorsReference);
		public override string Display => nameof(BindablePropertyGeneratorsReference);
		public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzers(string language) => [];
		public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzersForAllLanguages() => [];
		public override ImmutableArray<ISourceGenerator> GetGenerators(string language) => generators;
		public override ImmutableArray<ISourceGenerator> GetGeneratorsForAllLanguages() => GetGenerators(LanguageNames.CSharp);
	}

	public static async Task VerifyFixAsync<TCodeFix>(string cultureName, string source, string fixedSource, string diagnosticId, string equivalenceKey, IReadOnlyList<(string Path, string Source)>? otherDocuments = null, string? expectedTitle = null)
		where TCodeFix : CodeFixProvider, new()
	{
		using var cultureScope = new CultureScope(cultureName);
		var cancellationToken = TestContext.Current.CancellationToken;

		var actions = await GetActionsAsync<TCodeFix>(source, diagnosticId, equivalenceKey, otherDocuments, cancellationToken);
		var action = Assert.Single(actions);
		if (expectedTitle is not null)
		{
			Assert.Equal(expectedTitle, action.Title);
		}


		var operations = await action.GetOperationsAsync(cancellationToken);
		var changedSolution = Assert.IsType<ApplyChangesOperation>(Assert.Single(operations)).ChangedSolution;
		var fixedDocument = changedSolution.Projects.Single().Documents.Single(static document => document.FilePath == userDocumentPath);
		Assert.Equal(fixedSource, (await fixedDocument.GetTextAsync(cancellationToken)).ToString());

		var fixedCompilation = (await changedSolution.Projects.Single().GetCompilationAsync(cancellationToken))!;
		Assert.Empty(fixedCompilation.GetDiagnostics(cancellationToken).Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error));
		var fixedAnalyzerDiagnostics = await fixedCompilation.WithAnalyzers(GetAnalyzers()).GetAnalyzerDiagnosticsAsync(cancellationToken);
		Assert.DoesNotContain(fixedAnalyzerDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
	}

	public static async Task VerifyNoFixAsync<TCodeFix>(string cultureName, string source, string diagnosticId, string equivalenceKey, IReadOnlyList<(string Path, string Source)>? otherDocuments = null)
		where TCodeFix : CodeFixProvider, new()
	{
		using var cultureScope = new CultureScope(cultureName);
		var actions = await GetActionsAsync<TCodeFix>(source, diagnosticId, equivalenceKey, otherDocuments, TestContext.Current.CancellationToken);
		Assert.Empty(actions);
	}

	static ImmutableArray<DiagnosticAnalyzer> GetAnalyzers() =>
		[new BindablePropertyDeclarationAnalyzer(), new BindablePropertyCallbackAnalyzer()];

	static async Task<List<CodeAction>> GetActionsAsync<TCodeFix>(string source, string diagnosticId, string equivalenceKey, IReadOnlyList<(string Path, string Source)>? otherDocuments, CancellationToken cancellationToken)
		where TCodeFix : CodeFixProvider, new()
	{
		var references = (await TestReferenceAssemblies.Current.ResolveAsync(LanguageNames.CSharp, cancellationToken)).ToList();
		references.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Controls.BindableObject).Assembly.Location));
		references.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Controls.BindingMode).Assembly.Location));
		references.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Maui.FlowDirection).Assembly.Location));
		references.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Graphics.Color).Assembly.Location));
		references.Add(MetadataReference.CreateFromFile(typeof(AccessModifier).Assembly.Location));
		references.Add(MetadataReference.CreateFromFile(typeof(BindablePropertyAttribute).Assembly.Location));
		references.Add(MetadataReference.CreateFromFile(typeof(AttachedBindablePropertyAttribute<>).Assembly.Location));

		using var workspace = new AdhocWorkspace();
		var projectId = ProjectId.CreateNewId();
		var documentId = DocumentId.CreateNewId(projectId);
		var solution = workspace.CurrentSolution
			.AddProject(ProjectInfo.Create(projectId, VersionStamp.Default, "IdeProject", "IdeProject", LanguageNames.CSharp,
				compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
				parseOptions: new CSharpParseOptions(LanguageVersion.Preview),
				metadataReferences: references.Distinct(),
				analyzerReferences: [new BindablePropertyGeneratorsReference()]))
			.AddDocument(documentId, "Test0.cs", SourceText.From(source), filePath: userDocumentPath);
		foreach (var (path, otherSource) in otherDocuments ?? [])
		{
			solution = solution.AddDocument(DocumentId.CreateNewId(projectId), Path.GetFileName(path), SourceText.From(otherSource), filePath: path);
		}

		var document = solution.GetDocument(documentId)!;
		var compilation = (await document.Project.GetCompilationAsync(cancellationToken))!;

		var diagnostics = (await compilation.WithAnalyzers(GetAnalyzers()).GetAnalyzerDiagnosticsAsync(cancellationToken)).Where(diagnostic => diagnostic.Id == diagnosticId).ToList();
		Assert.NotEmpty(diagnostics);

		var actions = new List<CodeAction>();
		foreach (var diagnostic in diagnostics)
		{
			await new TCodeFix().RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), cancellationToken));
		}

		return [.. actions.Where(action => action.EquivalenceKey == equivalenceKey)];
	}
}