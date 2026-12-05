using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

/// <summary>
/// Runs a code fix, and checks that both generators and both analyzers see the fixed state as a real build does, so it has no MCTSG diagnostic. The harness runs the generators only for its own checks: the document and semantic model the code fix provider gets have no generated trees. <see cref="IdeCodeFixTestHelper"/> covers that IDE case.
/// </summary>
sealed class BindablePropertyCodeFixTest<TCodeFix> : CSharpCodeFixTest<BindablePropertyDeclarationAnalyzer, TCodeFix, DefaultVerifier>
	where TCodeFix : CodeFixProvider, new()
{
	internal static readonly ImmutableDictionary<string, ReportDiagnostic> NullableWarningsAsErrors = GetNullableWarningsAsErrors();

	readonly string cultureName;

	public BindablePropertyCodeFixTest(string cultureName, LanguageVersion languageVersion = LanguageVersion.Preview)
	{
		this.cultureName = cultureName;

		ReferenceAssemblies = TestReferenceAssemblies.Current;
		TestBehaviors |= TestBehaviors.SkipGeneratedSourcesCheck;
		TestState.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Controls.BindableObject).Assembly.Location));
		TestState.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Controls.BindableProperty).Assembly.Location));
		TestState.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Controls.BindingMode).Assembly.Location));
		TestState.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Maui.FlowDirection).Assembly.Location));
		TestState.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Graphics.Color).Assembly.Location));
		TestState.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(AccessModifier).Assembly.Location));
		TestState.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(BindablePropertyAttribute).Assembly.Location));
		TestState.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(AttachedBindablePropertyAttribute<>).Assembly.Location));

		SolutionTransforms.Add((solution, projectId) =>
		{
			var project = solution.GetProject(projectId) ?? throw new ArgumentException("Invalid ProjectId", nameof(projectId));
			var compilationOptions = (CSharpCompilationOptions)(project.CompilationOptions ?? throw new InvalidOperationException("The project has no compilation options."));
			var parseOptions = (CSharpParseOptions)(project.ParseOptions ?? throw new InvalidOperationException("The project has no parse options."));

			return solution
				.WithProjectCompilationOptions(projectId, compilationOptions
					.WithSpecificDiagnosticOptions(compilationOptions.SpecificDiagnosticOptions.SetItems(NullableWarningsAsErrors))
					.WithNullableContextOptions(NullableContextOptions.Enable))
				.WithProjectParseOptions(projectId, parseOptions.WithLanguageVersion(languageVersion));
		});
	}

	public async Task RunInCultureAsync(CancellationToken cancellationToken)
	{
		using var cultureScope = new CultureScope(cultureName);
		await RunAsync(cancellationToken);
	}

	protected override IEnumerable<DiagnosticAnalyzer> GetDiagnosticAnalyzers() =>
		[new BindablePropertyDeclarationAnalyzer(), new BindablePropertyCallbackAnalyzer()];

	protected override IEnumerable<Type> GetSourceGenerators() =>
		[typeof(BindablePropertyAttributeSourceGenerator), typeof(AttachedBindablePropertyAttributeSourceGenerator)];

	static ImmutableDictionary<string, ReportDiagnostic> GetNullableWarningsAsErrors()
	{
		var commandLineArguments = CSharpCommandLineParser.Default.Parse(["/warnaserror:nullable"], baseDirectory: Environment.CurrentDirectory, sdkDirectory: Environment.CurrentDirectory);

		// Workaround for https://github.com/dotnet/roslyn/issues/41610
		return commandLineArguments.CompilationOptions.SpecificDiagnosticOptions
			.SetItem("CS8632", ReportDiagnostic.Error)
			.SetItem("CS8669", ReportDiagnostic.Error);
	}
}