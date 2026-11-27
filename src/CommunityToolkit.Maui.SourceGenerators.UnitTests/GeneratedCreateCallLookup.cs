using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

static class GeneratedCreateCallLookup
{
	public const int DefaultValueArgumentIndex = 3;
	public const int DefaultValueCreatorArgumentIndex = 9;

	public static Compilation RunBindablePropertyGenerator(string source, string assemblyName)
	{
		var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
		var compilation = CSharpCompilation.Create(
			assemblyName,
			[CSharpSyntaxTree.ParseText(source, parseOptions, cancellationToken: TestContext.Current.CancellationToken)],
			GeneratorCultureTests.GetReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)
				.WithSpecificDiagnosticOptions(new Dictionary<string, ReportDiagnostic>
				{
					{ BindablePropertyDiagnostic.BindablePropertyAttributeExperimentalDiagnosticId, ReportDiagnostic.Suppress }
				}));

		var driver = CSharpGeneratorDriver.Create([new BindablePropertyAttributeSourceGenerator().AsSourceGenerator()], parseOptions: parseOptions);
		driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out _, TestContext.Current.CancellationToken);

		return outputCompilation;
	}

	public static (InvocationExpressionSyntax CreateCall, SemanticModel SemanticModel) FindCreateCall(Compilation outputCompilation, string propertyName)
	{
		var expectedPropertyNameLiteral = $"\"{propertyName}\"";

		foreach (var generatedTree in outputCompilation.SyntaxTrees.Where(static tree => tree.FilePath.Contains("CommunityToolkit.Maui.SourceGenerators", StringComparison.Ordinal)))
		{
			var createCall = generatedTree.GetRoot(TestContext.Current.CancellationToken)
				.DescendantNodes()
				.OfType<InvocationExpressionSyntax>()
				.FirstOrDefault(invocation => invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Create" or "CreateReadOnly" }
					&& invocation.ArgumentList.Arguments.Count > DefaultValueCreatorArgumentIndex
					&& invocation.ArgumentList.Arguments[0].Expression.ToString() == expectedPropertyNameLiteral);

			if (createCall is not null)
			{
				return (createCall, outputCompilation.GetSemanticModel(generatedTree));
			}
		}

		throw new InvalidOperationException($"No generated BindableProperty.Create call found for {propertyName}");
	}
}