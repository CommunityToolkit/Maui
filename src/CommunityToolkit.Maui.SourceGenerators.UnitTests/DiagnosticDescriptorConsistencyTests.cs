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