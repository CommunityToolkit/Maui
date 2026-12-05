using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// MCTSG022 also reports an [AttachedBindableProperty] that sets both DefaultValue and DefaultValueCreatorMethodName: BindableObject asks the creator first, so DefaultValue never reaches an object.
/// A source marks the expected span with « and ».
/// </summary>
public class AttachedDefaultValueIgnoredTests
{
	const string ruleId = "MCTSG022";

	const string header =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Shared;

		""";

	const string creatorMethod = "\tstatic object CreateLevel(BindableObject bindable) => 1;";

	static string CreateHost(string attribute, string members = creatorMethod) =>
		$"{header}\n{attribute}\npublic static partial class Host\n{{\n{members}\n}}\n";

	public static TheoryData<string, string> Reported => new()
	{
		{ "creator named with nameof", CreateHost("[«AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))»]") },
		{ "creator named before DefaultValue", CreateHost("[«AttachedBindableProperty<int>(\"Level\", DefaultValueCreatorMethodName = nameof(CreateLevel), DefaultValue = 5)»]") },
		{ "creator named with a string", CreateHost("[«AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = \"CreateLevel\")»]") },
		{ "creator named with a qualified nameof", CreateHost("[«AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(Defaults.CreateLevel))»]", string.Empty) + "\npublic static class Defaults\n{\n\tpublic static object CreateLevel(BindableObject bindable) => 1;\n}\n" },
		{ "array default value", CreateHost("[«AttachedBindableProperty<int[]>(\"Levels\", DefaultValue = new int[] { 1, 2 }, DefaultValueCreatorMethodName = nameof(CreateLevel))»]") },
		{ "text default value", CreateHost("[«AttachedBindableProperty<string>(\"Caption\", DefaultValue = \"Hi\", DefaultValueCreatorMethodName = nameof(CreateLevel))»]") },
		{ "among other settings", CreateHost("[«AttachedBindableProperty<int>(\"Level\", DefaultBindingMode = BindingMode.OneWay, DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel), GetterAccessibility = AccessModifier.Internal)»]") },
	};

	public static TheoryData<string, string> NotReported => new()
	{
		{ "only DefaultValue", CreateHost("[AttachedBindableProperty<int>(\"Level\", DefaultValue = 5)]", string.Empty) },
		{ "only the creator", CreateHost("[AttachedBindableProperty<int>(\"Level\", DefaultValueCreatorMethodName = nameof(CreateLevel))]") },
		{ "neither", CreateHost("[AttachedBindableProperty<int>(\"Level\")]", string.Empty) },
		{ "DefaultValue and a creator set to null", CreateHost("[AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = null)]", string.Empty) },
		{ "DefaultValue and a creator set to the text null", CreateHost("[AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = \"null\")]", string.Empty) },
	};

	[Theory]
	[CultureMemberData(nameof(Reported))]
	public void DefaultValueWithACreator_IsReportedAtTheAttributeAsInfo(string cultureName, string scenario, string markedSource)
	{
		var (source, expectedSpan) = ExtractMarkedSpan(markedSource);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId);
		Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
		Assert.Equal(expectedSpan, diagnostic.LineSpan);
		Assert.Equal("https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg022", diagnostic.HelpLinkUri);
		Assert.True(result.AllDiagnostics.All(static diagnostic => diagnostic.Severity is not DiagnosticSeverity.Error), scenario);
	}

	[Theory]
	[CultureMemberData(nameof(NotReported))]
	public void DefaultValueWithoutAUsedCreator_IsNotReported(string cultureName, string scenario, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId);
		Assert.NotNull(scenario);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void Message_NamesTheDefaultValueAsWrittenAndTheCreator(string cultureName)
	{
		var (source, _) = ExtractMarkedSpan(CreateHost("[«AttachedBindableProperty<int>(\"Level\", DefaultValue = 2 + 3, DefaultValueCreatorMethodName = nameof(CreateLevel))»]"));

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Equal("The DefaultValue '2 + 3' of 'Level' is ignored because DefaultValueCreatorMethodName is set to 'CreateLevel'; remove one of them", Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId).Message);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void TwoAttributesOnOneHost_EachGetTheirOwnDiagnostic(string cultureName)
	{
		var source = CreateHost("[AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))]\n[AttachedBindableProperty<int>(\"Rank\", DefaultValue = 6, DefaultValueCreatorMethodName = nameof(CreateLevel))]");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Equal(2, result.AllDiagnostics.Count(static diagnostic => diagnostic.Id is ruleId));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void Info_CanBeSilencedByEditorConfigSeverityNone(string cultureName)
	{
		var (source, _) = ExtractMarkedSpan(CreateHost("[«AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))»]"));

		var silenced = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, globalAnalyzerConfigText: $"dotnet_diagnostic.{ruleId}.severity = none");

		Assert.DoesNotContain(silenced.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId);
	}

	static (string Source, LinePositionSpan Span) ExtractMarkedSpan(string markedSource)
	{
		var start = markedSource.IndexOf('«', StringComparison.Ordinal);
		var end = markedSource.IndexOf('»', StringComparison.Ordinal);
		var source = markedSource.Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal);
		return (source, SourceText.From(source).Lines.GetLinePositionSpan(TextSpan.FromBounds(start, end - 1)));
	}
}
