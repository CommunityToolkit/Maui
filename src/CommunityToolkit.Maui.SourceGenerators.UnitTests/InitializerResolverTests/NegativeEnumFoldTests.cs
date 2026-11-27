using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class NegativeEnumFoldTests
{
	// Both initializers are constant but not symbolically resolvable, so the generator takes its GetConstantValue fallback.
	const string negativeEnumConstantFoldSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public enum NegativeEnum { Negative = -1, Positive = 1 }

		public enum NegativeSByteEnum : sbyte { Negative = -5, Positive = 1 }

		public partial class TestView : BindableObject
		{
			const bool UseNegative = true;

			[BindableProperty]
			public partial NegativeEnum ConditionalDefault { get; set; } = UseNegative ? NegativeEnum.Negative : NegativeEnum.Positive;

			[BindableProperty]
			public partial NegativeSByteEnum UncheckedCastDefault { get; set; } = unchecked((NegativeSByteEnum)(-5));
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_CompilesWithoutErrors_WhenEnumDefaultFoldsToNegativeConstant(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(negativeEnumConstantFoldSource, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.Findings, static finding => finding.Id is "CS0075");
		GeneratedCodeCompilation.AssertCompilesCleanly(negativeEnumConstantFoldSource, cultureName, "TestView");
	}

	[Theory]
	[InlineData("ConditionalDefault", "TestNamespace.NegativeEnum", -1L)]
	[InlineData("UncheckedCastDefault", "TestNamespace.NegativeSByteEnum", -5L)]
	public void GeneratedCreateCall_PassesTheNegativeEnumMemberAsDefaultValue(string propertyName, string expectedEnumTypeName, long expectedUnderlyingValue)
	{
		var outputCompilation = RunBindablePropertyGenerator(negativeEnumConstantFoldSource);
		var (defaultValueArgument, semanticModel) = FindDefaultValueArgumentOfCreateCall(outputCompilation, propertyName);

		var defaultValueType = semanticModel.GetTypeInfo(defaultValueArgument, TestContext.Current.CancellationToken).Type;
		var defaultValueConstant = semanticModel.GetConstantValue(defaultValueArgument, TestContext.Current.CancellationToken);

		Assert.Equal(expectedEnumTypeName, defaultValueType?.ToDisplayString());
		Assert.True(defaultValueConstant.HasValue, $"Default value argument `{defaultValueArgument}` is not a constant");
		Assert.Equal(expectedUnderlyingValue, Convert.ToInt64(defaultValueConstant.Value, CultureInfo.InvariantCulture));
	}

	static Compilation RunBindablePropertyGenerator(string source)
	{
		var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
		var compilation = CSharpCompilation.Create(
			"NegativeEnumFoldTestsAssembly",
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

	static (ExpressionSyntax DefaultValueArgument, SemanticModel SemanticModel) FindDefaultValueArgumentOfCreateCall(Compilation outputCompilation, string propertyName)
	{
		const int defaultValueArgumentIndex = 3;
		var expectedPropertyNameLiteral = $"\"{propertyName}\"";

		foreach (var generatedTree in outputCompilation.SyntaxTrees.Where(static tree => tree.FilePath.Contains("CommunityToolkit.Maui.SourceGenerators", StringComparison.Ordinal)))
		{
			var createCall = generatedTree.GetRoot(TestContext.Current.CancellationToken)
				.DescendantNodes()
				.OfType<InvocationExpressionSyntax>()
				.FirstOrDefault(invocation => invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Create" or "CreateReadOnly" }
					&& invocation.ArgumentList.Arguments.Count > defaultValueArgumentIndex
					&& invocation.ArgumentList.Arguments[0].Expression.ToString() == expectedPropertyNameLiteral);

			if (createCall is not null)
			{
				return (createCall.ArgumentList.Arguments[defaultValueArgumentIndex].Expression, outputCompilation.GetSemanticModel(generatedTree));
			}
		}

		throw new InvalidOperationException($"No generated BindableProperty.Create call found for {propertyName}");
	}
}
