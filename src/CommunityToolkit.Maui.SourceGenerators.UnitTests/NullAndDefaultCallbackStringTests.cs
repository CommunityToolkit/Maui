using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class NullAndDefaultCallbackStringTests
{
	public static TheoryData<string, string, string> NamedArguments { get; } = BuildNamedArguments();

	static TheoryData<string, string, string> BuildNamedArguments()
	{
		var data = new TheoryData<string, string, string>();
		foreach (var culture in new[] { "", "tr-TR", "az-Latn-AZ" })
		{
			foreach (var argument in new[] { "ValidateValueMethodName", "PropertyChangedMethodName", "PropertyChangingMethodName", "CoerceValueMethodName", "DefaultValueCreatorMethodName" })
			{
				foreach (var keyword in new[] { "null", "default" })
				{
					data.Add(culture, argument, keyword);
				}
			}
		}

		return data;
	}

	static string CreateRegularSource(string argument, string keyword) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace N;

		public partial class D1 : View
		{
			[BindableProperty({{argument}} = "{{keyword}}")]
			public partial string P1 { get; set; }
		}
		""";

	static string CreateAttachedSource(string argument, string keyword) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace N;

		[AttachedBindableProperty<int>("Foo", {{argument}} = "{{keyword}}")]
		public partial class D1a : View
		{
		}
		""";

	[Theory]
	[MemberData(nameof(NamedArguments))]
	public void RegularProperty_NullOrDefaultCallbackString_CompilesCleanlyAndPassesTheKeywordAsWritten(string cultureName, string argument, string keyword)
	{
		var source = CreateRegularSource(argument, keyword);

		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, "D1.g.cs");
		AssertNoMctsgErrorOrWarning(source, cultureName);
		AssertKeywordPassedAsWritten(source, cultureName, "D1.g.cs", keyword);
	}

	[Theory]
	[MemberData(nameof(NamedArguments))]
	public void AttachedProperty_NullOrDefaultCallbackString_CompilesCleanlyAndPassesTheKeywordAsWritten(string cultureName, string argument, string keyword)
	{
		var source = CreateAttachedSource(argument, keyword);

		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, "D1a.g.cs");
		AssertNoMctsgErrorOrWarning(source, cultureName);
		AssertKeywordPassedAsWritten(source, cultureName, "D1a.g.cs", keyword);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void DefaultValueCreatorNamedNull_StillUsesThePropertyInitializer(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace N;

			public partial class D1 : View
			{
				[BindableProperty(DefaultValueCreatorMethodName = "null")]
				public partial string P1 { get; set; } = "initial";
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var generated = result.Sources.Single(static pair => pair.Key.EndsWith("D1.g.cs", StringComparison.Ordinal)).Value;

		Assert.Contains("\"initial\"", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("@null", generated, StringComparison.Ordinal);
		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, "D1.g.cs");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void StaticMethodNamedLikeTheNullKeyword_ReferencedByNameof_StillResolvesToTheEscapedIdentifier(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace N;

			public partial class D1 : View
			{
				[BindableProperty(PropertyChangedMethodName = nameof(@null))]
				public partial string P1 { get; set; }

				static void @null(BindableObject bindable, object oldValue, object newValue)
				{
				}
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var generated = result.Sources.Single(static pair => pair.Key.EndsWith("D1.g.cs", StringComparison.Ordinal)).Value;

		Assert.Contains("@null", generated, StringComparison.Ordinal);
		AssertNoMctsgErrorOrWarning(source, cultureName);
		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, "D1.g.cs");
	}

	[Theory]
	[InlineData("", "this")]
	[InlineData("", "true")]
	[InlineData("tr-TR", "this")]
	[InlineData("tr-TR", "true")]
	[InlineData("az-Latn-AZ", "this")]
	[InlineData("az-Latn-AZ", "true")]
	[InlineData("", "delegate")]
	[InlineData("tr-TR", "delegate")]
	[InlineData("az-Latn-AZ", "delegate")]
	public void KeywordWithoutDelegateConversion_StillReportsMctsg010(string cultureName, string keyword)
	{
		var source = CreateRegularSource("PropertyChangedMethodName", keyword);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Contains(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG010");
	}

	static void AssertNoMctsgErrorOrWarning(string source, string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var problems = result.AllDiagnostics
			.Where(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) && diagnostic.Severity >= DiagnosticSeverity.Warning)
			.Select(static diagnostic => diagnostic.Text)
			.ToList();

		Assert.True(problems.Count is 0, string.Join(Environment.NewLine, problems));
	}

	static void AssertKeywordPassedAsWritten(string source, string cultureName, string fileSuffix, string keyword)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var generated = result.Sources.Single(pair => pair.Key.EndsWith(fileSuffix, StringComparison.Ordinal)).Value;

		Assert.DoesNotContain("@null", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("@default", generated, StringComparison.Ordinal);

		if (keyword is "default")
		{
			Assert.True(generated.Contains(", default", StringComparison.Ordinal) || generated.Contains("default)", StringComparison.Ordinal), generated);
		}
	}
}