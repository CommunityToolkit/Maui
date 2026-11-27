using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class NestedUnaryOperatorTests
{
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
		var outputCompilation = GeneratedCreateCallLookup.RunBindablePropertyGenerator(nestedSameSignUnarySource, "NestedUnaryOperatorTestsAssembly");
		var (createCall, semanticModel) = GeneratedCreateCallLookup.FindCreateCall(outputCompilation, propertyName);
		var defaultValueArgument = createCall.ArgumentList.Arguments[GeneratedCreateCallLookup.DefaultValueArgumentIndex].Expression;

		// Falling back to the default value creator is an equally correct fix, so accept a null defaultValue only when a creator is passed.
		if (defaultValueArgument.IsKind(SyntaxKind.NullLiteralExpression))
		{
			var defaultValueCreatorArgument = createCall.ArgumentList.Arguments[GeneratedCreateCallLookup.DefaultValueCreatorArgumentIndex].Expression;
			Assert.False(defaultValueCreatorArgument.IsKind(SyntaxKind.NullLiteralExpression), $"{propertyName} has an initializer but its Create call passes neither a defaultValue nor a defaultValueCreator");
			return;
		}

		var defaultValueConstant = semanticModel.GetConstantValue(defaultValueArgument, TestContext.Current.CancellationToken);

		Assert.True(defaultValueConstant.HasValue, $"Default value argument `{defaultValueArgument}` is not a constant");
		Assert.Equal(expectedDefaultValue, Convert.ToInt64(defaultValueConstant.Value, CultureInfo.InvariantCulture));
	}
}