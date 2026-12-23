using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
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
		var outputCompilation = GeneratedCreateCallLookup.RunBindablePropertyGenerator(negativeEnumConstantFoldSource, "NegativeEnumFoldTestsAssembly");
		var (createCall, semanticModel) = GeneratedCreateCallLookup.FindCreateCall(outputCompilation, propertyName);
		var defaultValueArgument = createCall.ArgumentList.Arguments[GeneratedCreateCallLookup.DefaultValueArgumentIndex].Expression;

		var defaultValueType = semanticModel.GetTypeInfo(defaultValueArgument, TestContext.Current.CancellationToken).Type;
		var defaultValueConstant = semanticModel.GetConstantValue(defaultValueArgument, TestContext.Current.CancellationToken);

		Assert.Equal(expectedEnumTypeName, defaultValueType?.ToDisplayString());
		Assert.True(defaultValueConstant.HasValue, $"Default value argument `{defaultValueArgument}` is not a constant");
		Assert.Equal(expectedUnderlyingValue, Convert.ToInt64(defaultValueConstant.Value, CultureInfo.InvariantCulture));
	}
}