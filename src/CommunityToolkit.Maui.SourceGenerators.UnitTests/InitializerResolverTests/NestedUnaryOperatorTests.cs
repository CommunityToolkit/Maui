using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class NestedUnaryOperatorTests
{
	const int defaultValueArgumentIndex = 3;
	const int defaultValueCreatorArgumentIndex = 9;

	// Two same-sign prefix operators separated by a space are valid C#, but joined without the space they lex as ++ or --.
	const string nestedSameSignUnarySource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public partial class TestView : View
		{
			const int MaxCount = 3;

			[BindableProperty]
			public partial int DoubleNegatedLiteral { get; set; } = - -1;

			[BindableProperty]
			public partial int DoublePlusLiteral { get; set; } = + +1;

			[BindableProperty]
			public partial int DoubleNegatedConstant { get; set; } = - -MaxCount;

			[BindableProperty]
			public partial int ReadOnlyDoubleNegatedLiteral { get; private set; } = - -2;
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_CompilesWithoutErrors_WhenInitializerNestsSameSignUnaryOperators(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(nestedSameSignUnarySource, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.Findings, static finding => finding.Id is "CS1059");
		GeneratedCodeCompilation.AssertCompilesCleanly(nestedSameSignUnarySource, cultureName, "TestView");
	}

	[Theory]
	[InlineData("DoubleNegatedLiteral", 1L)]
	[InlineData("DoublePlusLiteral", 1L)]
	[InlineData("DoubleNegatedConstant", 3L)]
	[InlineData("ReadOnlyDoubleNegatedLiteral", 2L)]
	public void GeneratedCreateCall_DefaultsToTheInitializerValue_WhenInitializerNestsSameSignUnaryOperators(string propertyName, long expectedDefaultValue)
	{
		var outputCompilation = RunBindablePropertyGenerator(nestedSameSignUnarySource);
		var (createCall, semanticModel) = FindCreateCall(outputCompilation, propertyName);
		var defaultValueArgument = createCall.ArgumentList.Arguments[defaultValueArgumentIndex].Expression;

		// Falling back to the default value creator is an equally correct fix, so accept a null defaultValue only when a creator is passed.
		if (defaultValueArgument.IsKind(SyntaxKind.NullLiteralExpression))
		{
			var defaultValueCreatorArgument = createCall.ArgumentList.Arguments[defaultValueCreatorArgumentIndex].Expression;
			Assert.False(defaultValueCreatorArgument.IsKind(SyntaxKind.NullLiteralExpression), $"{propertyName} has an initializer but its Create call passes neither a defaultValue nor a defaultValueCreator");
			return;
		}

		var defaultValueConstant = semanticModel.GetConstantValue(defaultValueArgument, TestContext.Current.CancellationToken);

		Assert.True(defaultValueConstant.HasValue, $"Default value argument `{defaultValueArgument}` is not a constant");
		Assert.Equal(expectedDefaultValue, Convert.ToInt64(defaultValueConstant.Value, CultureInfo.InvariantCulture));
	}

	static Compilation RunBindablePropertyGenerator(string source)
	{
		var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
		var compilation = CSharpCompilation.Create(
			"NestedUnaryOperatorTestsAssembly",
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

	static (InvocationExpressionSyntax CreateCall, SemanticModel SemanticModel) FindCreateCall(Compilation outputCompilation, string propertyName)
	{
		var expectedPropertyNameLiteral = $"\"{propertyName}\"";

		foreach (var generatedTree in outputCompilation.SyntaxTrees.Where(static tree => tree.FilePath.Contains("CommunityToolkit.Maui.SourceGenerators", StringComparison.Ordinal)))
		{
			var createCall = generatedTree.GetRoot(TestContext.Current.CancellationToken)
				.DescendantNodes()
				.OfType<InvocationExpressionSyntax>()
				.FirstOrDefault(invocation => invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Create" or "CreateReadOnly" }
					&& invocation.ArgumentList.Arguments.Count > defaultValueCreatorArgumentIndex
					&& invocation.ArgumentList.Arguments[0].Expression.ToString() == expectedPropertyNameLiteral);

			if (createCall is not null)
			{
				return (createCall, outputCompilation.GetSemanticModel(generatedTree));
			}
		}

		throw new InvalidOperationException($"No generated BindableProperty.Create call found for {propertyName}");
	}
}
