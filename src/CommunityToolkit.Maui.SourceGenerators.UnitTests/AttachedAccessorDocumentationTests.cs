using System.Xml.Linq;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class AttachedAccessorDocumentationTests
{
	const string source =
		"""
		using CommunityToolkit.Maui;

		namespace Probe;

		[AttachedBindableProperty<int>("Rank")]
		[AttachedBindableProperty<string>("İtem", SetterAccessibility = AccessModifier.Private)]
		public partial class Host { }
		""";

	[Theory]
	[InlineData("", "Rank")]
	[InlineData("tr-TR", "Rank")]
	[InlineData("az-Latn-AZ", "Rank")]
	[InlineData("", "İtem")]
	[InlineData("tr-TR", "İtem")]
	[InlineData("az-Latn-AZ", "İtem")]
	public void GeneratedGetAndSetAccessors_DocumentEveryParameterAndTheReturnValue(string cultureName, string propertyName)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var generated = Assert.Single(result.Sources, static generatedFile => generatedFile.Key.Contains("Host", StringComparison.Ordinal)).Value;

		var getterDocumentation = ReadDocumentationAbove(generated, $"Get{propertyName}(");
		var setterDocumentation = ReadDocumentationAbove(generated, $"Set{propertyName}(");

		Assert.Equal(["bindable"], getterDocumentation.Descendants("param").Select(static element => (string?)element.Attribute("name")));
		Assert.Single(getterDocumentation.Descendants("returns"));
		Assert.Equal(["bindable", "value"], setterDocumentation.Descendants("param").Select(static element => (string?)element.Attribute("name")));
		Assert.Empty(setterDocumentation.Descendants("returns"));
	}

	public static TheoryData<string, string> ProseLinesThatLookLikeCode { get; } = new()
	{
		{ "BindablePropertyXmlDocumentation", "[0, 1]." },
		{ "BindablePropertyXmlDocumentation", "[0, 1)." },
		{ "GetterMethodXmlDocumentation", "#1 is the highest rank." },
		{ "GetterMethodXmlDocumentation", "#512BD4 is the default." },
		{ "SetterMethodXmlDocumentation", "[0, 1]." },
	};

	[Theory]
	[CultureMemberData(nameof(ProseLinesThatLookLikeCode))]
	public void ProseLineStartingWithBracketOrHash_GetsDocumentationPrefixInsteadOfBeingPastedAsCode(string cultureName, string optionName, string proseLine)
	{
		var source = $$"""
			using CommunityToolkit.Maui;

			namespace Probe;

			[AttachedBindableProperty<int>("A", {{optionName}} = "/// <summary>Doc</summary>\n{{proseLine}}")]
			public static partial class Host { }
			""";

		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var generated = Assert.Single(result.Sources, static generatedFile => generatedFile.Key.Contains("Host", StringComparison.Ordinal)).Value;
		Assert.Contains($"/// {proseLine}", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Contains("MCTSG040", StringComparison.Ordinal));
	}

	public static TheoryData<string, string, string> DirectiveDocumentation { get; } = new()
	{
		{ "BindablePropertyXmlDocumentation", "#if DEBUG\n/// <remarks>Debug only.</remarks>\n#endif", "#if DEBUG" },
		{ "GetterMethodXmlDocumentation", "# if DEBUG\n/// <remarks>Debug only.</remarks>\n# endif", "#if DEBUG" },
		{ "SetterMethodXmlDocumentation", "#pragma warning disable CS0618\n[System.Obsolete(\"x\")]\n#pragma warning restore CS0618", "#pragma warning disable CS0618" },
	};

	[Theory]
	[CultureMemberData(nameof(DirectiveDocumentation))]
	public void PreprocessorDirectiveLine_StaysAsWrittenInsteadOfBecomingDocumentation(string cultureName, string optionName, string documentation, string expectedDirectiveLine)
	{
		var escapedDocumentation = documentation.Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
		var source = $$"""
			using CommunityToolkit.Maui;

			namespace Probe;

			[AttachedBindableProperty<int>("A", {{optionName}} = "/// <summary>Doc</summary>\n{{escapedDocumentation}}")]
			public static partial class Host { }
			""";

		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var generated = Assert.Single(result.Sources, static generatedFile => generatedFile.Key.Contains("Host", StringComparison.Ordinal)).Value;
		Assert.Contains(expectedDirectiveLine, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("/// #", generated, StringComparison.Ordinal);
	}

	static XElement ReadDocumentationAbove(string generated, string memberText)
	{
		var lines = generated.ReplaceLineEndings("\n").Split('\n');
		var memberLine = Array.FindIndex(lines, line => line.Contains(memberText, StringComparison.Ordinal) && line.Contains("static", StringComparison.Ordinal));
		Assert.True(memberLine > 0, $"{memberText} is not in the generated code.");

		var documentationLines = new List<string>();
		for (var index = memberLine - 1; index >= 0 && lines[index].TrimStart().StartsWith("///", StringComparison.Ordinal); index--)
		{
			documentationLines.Insert(0, lines[index].TrimStart()[3..]);
		}

		return XElement.Parse($"<doc>{string.Concat(documentationLines)}</doc>");
	}
}