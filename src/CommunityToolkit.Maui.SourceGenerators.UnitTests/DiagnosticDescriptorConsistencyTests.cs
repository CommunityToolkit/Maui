using System.Globalization;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class DiagnosticDescriptorConsistencyTests
{
	const string releaseTrackingFileName = "AnalyzerReleases.Unshipped.md";
	const string sourceGeneratorsDirectoryName = "CommunityToolkit.Maui.SourceGenerators";

	static readonly DiagnosticDescriptor[] descriptors = typeof(BindablePropertyGeneratorDiagnostics)
		.GetFields(BindingFlags.Public | BindingFlags.Static)
		.Where(static field => field.FieldType == typeof(DiagnosticDescriptor))
		.Select(static field => (DiagnosticDescriptor)field.GetValue(null)!)
		.ToArray();

	public static TheoryData<string> DescriptorIds { get; } = [.. descriptors.Select(static descriptor => descriptor.Id)];

	[Fact]
	public void EveryDescriptorFieldIsDiscovered()
	{
		Assert.NotEmpty(descriptors);
		Assert.Equal(descriptors.Length, descriptors.Select(static descriptor => descriptor.Id).Distinct(StringComparer.Ordinal).Count());
	}

	// Written out per ID on purpose: a computed expectation would repeat a mistake in the code that builds the link.
	public static TheoryData<string, string> ExpectedHelpLinks { get; } = new()
	{
		{ "MCTSG005", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg005" },
		{ "MCTSG006", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg006" },
		{ "MCTSG007", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg007" },
		{ "MCTSG008", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg008" },
		{ "MCTSG009", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg009" },
		{ "MCTSG010", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg010" },
		{ "MCTSG011", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg011" },
		{ "MCTSG012", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg012" },
		{ "MCTSG013", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg013" },
		{ "MCTSG014", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg014" },
		{ "MCTSG015", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg015" },
		{ "MCTSG016", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg016" },
		{ "MCTSG017", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg017" },
		{ "MCTSG018", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg018" },
		{ "MCTSG019", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg019" },
		{ "MCTSG020", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg020" },
		{ "MCTSG021", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg021" },
		{ "MCTSG022", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg022" },
		{ "MCTSG023", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg023" },
		{ "MCTSG024", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg024" },
		{ "MCTSG025", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg025" },
		{ "MCTSG026", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg026" },
		{ "MCTSG027", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg027" },
		{ "MCTSG028", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg028" },
		{ "MCTSG029", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg029" },
		{ "MCTSG030", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg030" },
		{ "MCTSG031", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg031" },
		{ "MCTSG032", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg032" },
		{ "MCTSG033", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg033" },
		{ "MCTSG034", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg034" },
		{ "MCTSG035", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg035" },
		{ "MCTSG036", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg036" },
		{ "MCTSG037", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg037" },
		{ "MCTSG038", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg038" },
		{ "MCTSG039", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg039" },
		{ "MCTSG040", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg040" },
		{ "MCTSG041", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg041" },
		{ "MCTSG042", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg042" },
		{ "MCTSG043", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg043" },
		{ "MCTSG044", "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#mctsg044" },
	};

	[Fact]
	public void HelpLinkTable_ListsEveryDescriptorExactlyOnce()
	{
		Assert.Equal(descriptors.Select(static descriptor => descriptor.Id).Order(StringComparer.Ordinal), ExpectedHelpLinks.Select(static row => (string)((ITheoryDataRow)row).GetData()[0]!).Order(StringComparer.Ordinal));
	}

	[Theory]
	[MemberData(nameof(ExpectedHelpLinks))]
	public void Descriptor_LinksToItsAnchorOnTheDiagnosticsPage(string id, string expectedHelpLink)
	{
		var descriptor = descriptors.Single(descriptor => descriptor.Id == id);

		Assert.Equal(expectedHelpLink, descriptor.HelpLinkUri);
	}

	[Theory]
	[MemberData(nameof(DescriptorIds))]
	public void Descriptor_HasAOneLineDescriptionThatEndsWithAPeriod(string id)
	{
		var description = descriptors.Single(descriptor => descriptor.Id == id).Description.ToString(CultureInfo.InvariantCulture);

		Assert.False(string.IsNullOrWhiteSpace(description), $"{id} has no description.");
		Assert.DoesNotContain('\n', description);
		Assert.DoesNotContain('\r', description);
		Assert.EndsWith(".", description, StringComparison.Ordinal);
	}

	[Theory]
	[MemberData(nameof(DescriptorIds))]
	public void Descriptor_MessageHasNoTrailingPeriodAndSaysHowToFixInAClause(string id)
	{
		var message = descriptors.Single(descriptor => descriptor.Id == id).MessageFormat.ToString(CultureInfo.InvariantCulture);

		Assert.False(message.EndsWith('.'), $"{id}: a message has no trailing period (RS1032).");
		Assert.Contains("; ", message, StringComparison.Ordinal);
		Assert.DoesNotContain('\n', message);
	}

	[Theory]
	[MemberData(nameof(DescriptorIds))]
	public void Descriptor_TitleHasNoPeriod(string id)
	{
		var title = descriptors.Single(descriptor => descriptor.Id == id).Title.ToString(CultureInfo.InvariantCulture);

		Assert.False(title.EndsWith('.'), $"{id}: a title has no trailing period (RS1031).");
		Assert.False(string.IsNullOrWhiteSpace(title));
	}

	[Fact]
	public void EveryDescriptorIsEnabledByDefault()
	{
		Assert.All(descriptors, static descriptor => Assert.True(descriptor.IsEnabledByDefault, descriptor.Id));
	}

	[Fact]
	public void DescriptorDictionary_HoldsExactlyTheDeclaredDescriptors()
	{
		Assert.Equal(descriptors.Select(static descriptor => descriptor.Id).Order(StringComparer.Ordinal), BindablePropertyGeneratorDiagnostics.DescriptorsById.Keys.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void TheTwoAnalyzers_TogetherSupportEveryDescriptorExactlyOnce()
	{
		var declarationDescriptors = new BindablePropertyDeclarationAnalyzer().SupportedDiagnostics;
		var callbackDescriptors = new BindablePropertyCallbackAnalyzer().SupportedDiagnostics;
		var declarationIds = declarationDescriptors.Select(static descriptor => descriptor.Id).ToArray();
		var callbackIds = callbackDescriptors.Select(static descriptor => descriptor.Id).ToArray();

		Assert.Empty(declarationIds.Intersect(callbackIds, StringComparer.Ordinal));
		Assert.Equal(descriptors.Select(static descriptor => descriptor.Id).Order(StringComparer.Ordinal), declarationIds.Concat(callbackIds).Order(StringComparer.Ordinal));
		Assert.All(declarationDescriptors.Concat(callbackDescriptors), static descriptor => Assert.Same(BindablePropertyGeneratorDiagnostics.DescriptorsById[descriptor.Id], descriptor));
	}

	[Theory]
	[MemberData(nameof(DescriptorIds))]
	public void Descriptor_IsInTheDictionaryUnderItsOwnId(string id)
	{
		var descriptor = descriptors.Single(descriptor => descriptor.Id == id);

		Assert.True(BindablePropertyGeneratorDiagnostics.DescriptorsById.TryGetValue(id, out var registered), $"{id} has no entry in the descriptor dictionary, so reporting it would throw.");
		Assert.Same(descriptor, registered);
	}

	[Theory]
	[MemberData(nameof(DescriptorIds))]
	public void Descriptor_HasAReleaseTrackingRowWithTheSameSeverityAndCategory(string id)
	{
		var descriptor = descriptors.Single(descriptor => descriptor.Id == id);
		var rows = ReadReleaseTrackingRows();

		var row = Assert.Single(rows, row => row.Id == id);
		Assert.Equal(descriptor.Category, row.Category);
		Assert.Equal(descriptor.DefaultSeverity.ToString(), row.Severity);
	}

	[Fact]
	public void ReleaseTracking_HasNoRowWithoutADescriptor()
	{
		var descriptorIds = descriptors.Select(static descriptor => descriptor.Id).ToHashSet(StringComparer.Ordinal);

		Assert.All(ReadReleaseTrackingRows().Where(static row => row.Category is "BindablePropertyGenerator"), row => Assert.Contains(row.Id, descriptorIds));
	}

	[Theory]
	[MemberData(nameof(DescriptorIds))]
	public void Descriptor_IsAssertedByAtLeastOneOtherTestInThisProject(string id)
	{
		var quotedId = $"\"{id}\"";
		var thisFile = $"{nameof(DiagnosticDescriptorConsistencyTests)}.cs";

		var filesThatAssertTheId = Directory.EnumerateFiles(FindTestProjectDirectory(), "*.cs", SearchOption.AllDirectories)
			.Where(static path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
			.Where(path => !string.Equals(Path.GetFileName(path), thisFile, StringComparison.Ordinal))
			.Where(path => File.ReadAllText(path).Contains(quotedId, StringComparison.Ordinal))
			.ToList();

		Assert.True(filesThatAssertTheId.Count > 0, $"No other test in this project mentions {id}.");
	}

	// CI builds map source paths to /_/, so the project directory is stored in assembly metadata instead of read from [CallerFilePath].
	static string FindTestProjectDirectory() => typeof(DiagnosticDescriptorConsistencyTests).Assembly
		.GetCustomAttributes<AssemblyMetadataAttribute>()
		.Single(static attribute => string.Equals(attribute.Key, "TestProjectDirectory", StringComparison.Ordinal))
		.Value!;

	static List<(string Id, string Category, string Severity)> ReadReleaseTrackingRows()
	{
		var path = Path.Combine(Path.GetDirectoryName(FindTestProjectDirectory().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))!, sourceGeneratorsDirectoryName, releaseTrackingFileName);

		return File.ReadAllLines(path)
			.Select(static line => line.Split('|', StringSplitOptions.TrimEntries))
			.Where(static columns => columns.Length >= 3 && columns[0].StartsWith("MCTSG", StringComparison.Ordinal))
			.Select(static columns => (columns[0], columns[1], columns[2]))
			.ToList();
	}
}