using System.Composition;
using System.Reflection;
using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

/// <summary>
/// Every MCTSG rule either has a code fix or says why it has none, so a new rule has to choose.
/// </summary>
public class CodeFixProviderCatalogTests
{
	const string providerNamespace = "CommunityToolkit.Maui.Analyzers.BindableProperty";

	static readonly Dictionary<string, string> idsWithoutCodeFix = new(StringComparer.Ordinal)
	{
		["MCTSG007"] = "unreachable today; add a fix if C# gains a new accessibility",
		["MCTSG015"] = "the developer must choose a new name",
		["MCTSG016"] = "the fix is the LangVersion project setting, which a code fix cannot change reliably, and removing the initializer would change the default value",
		["MCTSG021"] = "no implementation can be generated for an indexer, and removing only the attribute leaves CS9248",
		["MCTSG024"] = "the developer must choose the type arguments",
		["MCTSG035"] = "the developer must choose a new name",
		["MCTSG038"] = "the developer must choose another type",
		["MCTSG040"] = "the value can be any constant string expression, so no edit is safe",
	};

	// Batch P3C-7 must empty this list and delete it.
	static readonly HashSet<string> plannedInLaterBatch = new(StringComparer.Ordinal)
	{
		"MCTSG005", "MCTSG006", "MCTSG027", "MCTSG037",
		"MCTSG008", "MCTSG009", "MCTSG013", "MCTSG014", "MCTSG026", "MCTSG036",
		"MCTSG030", "MCTSG031", "MCTSG032", "MCTSG033", "MCTSG034", "MCTSG041",
		"MCTSG010", "MCTSG011", "MCTSG012", "MCTSG025", "MCTSG039",
		"MCTSG019", "MCTSG023", "MCTSG028", "MCTSG029",
	};

	static readonly Type[] providerTypes = [.. typeof(BindablePropertyDeclarationCodeFixProvider).Assembly.GetTypes()
		.Where(static type => typeof(CodeFixProvider).IsAssignableFrom(type) && !type.IsAbstract && type.Namespace is providerNamespace)
		.OrderBy(static type => type.FullName, StringComparer.Ordinal)];

	public static TheoryData<Type> ProviderTypes => [.. providerTypes];

	static IEnumerable<string> GetFixedIds() => providerTypes.SelectMany(static type => CreateProvider(type).FixableDiagnosticIds);

	static CodeFixProvider CreateProvider(Type providerType) =>
		(CodeFixProvider)(Activator.CreateInstance(providerType) ?? throw new InvalidOperationException($"{providerType} cannot be created."));

	[Fact]
	public void Providers_ExistForTheBindablePropertyRules()
	{
		Assert.NotEmpty(providerTypes);
	}

	[Theory]
	[MemberData(nameof(ProviderTypes))]
	public void Provider_IsExportedForCSharp(Type providerType)
	{
		var export = providerType.GetCustomAttribute<ExportCodeFixProviderAttribute>();

		Assert.NotNull(export);
		Assert.Contains(LanguageNames.CSharp, export.Languages);
		Assert.Equal(providerType.Name, export.Name);
	}

	[Theory]
	[MemberData(nameof(ProviderTypes))]
	public void Provider_IsShared(Type providerType)
	{
		Assert.NotNull(providerType.GetCustomAttribute<SharedAttribute>());
	}

	[Theory]
	[MemberData(nameof(ProviderTypes))]
	public void Provider_HasAFixAllProvider(Type providerType)
	{
		Assert.NotNull(CreateProvider(providerType).GetFixAllProvider());
	}

	[Theory]
	[MemberData(nameof(ProviderTypes))]
	public void Provider_FixesOnlyKnownDescriptorIds(Type providerType)
	{
		var fixableIds = CreateProvider(providerType).FixableDiagnosticIds;

		Assert.NotEmpty(fixableIds);
		Assert.All(fixableIds, static id => Assert.True(BindablePropertyGeneratorDiagnostics.DescriptorsById.ContainsKey(id), $"{id} is not a descriptor ID."));
	}

	[Fact]
	public void EveryDescriptorId_HasOneProviderOrAReason()
	{
		var fixedIds = GetFixedIds().ToHashSet(StringComparer.Ordinal);

		var undecided = BindablePropertyGeneratorDiagnostics.DescriptorsById.Keys
			.Where(id => !fixedIds.Contains(id) && !idsWithoutCodeFix.ContainsKey(id) && !plannedInLaterBatch.Contains(id))
			.OrderBy(static id => id, StringComparer.Ordinal)
			.ToList();

		Assert.True(undecided.Count is 0, $"Add a code fix, or list a reason in {nameof(idsWithoutCodeFix)}, for: {string.Join(", ", undecided)}");
	}

	[Fact]
	public void EveryDescriptorId_HasAtMostOneProvider()
	{
		var duplicatedIds = GetFixedIds().GroupBy(static id => id, StringComparer.Ordinal).Where(static group => group.Count() > 1).Select(static group => group.Key).ToList();

		Assert.Empty(duplicatedIds);
	}

	[Fact]
	public void IdsWithoutCodeFix_AreDescriptorIdsWithAReasonAndNoProvider()
	{
		var fixedIds = GetFixedIds().ToHashSet(StringComparer.Ordinal);

		Assert.All(idsWithoutCodeFix, entry =>
		{
			Assert.True(BindablePropertyGeneratorDiagnostics.DescriptorsById.ContainsKey(entry.Key), $"{entry.Key} is not a descriptor ID.");
			Assert.False(string.IsNullOrWhiteSpace(entry.Value), $"{entry.Key} needs a reason.");
			Assert.DoesNotContain(entry.Key, fixedIds);
		});
	}

	[Fact]
	public void PlannedInLaterBatch_ListsOnlyDescriptorIdsThatHaveNoProviderYet()
	{
		var fixedIds = GetFixedIds().ToHashSet(StringComparer.Ordinal);

		Assert.All(plannedInLaterBatch, id =>
		{
			Assert.True(BindablePropertyGeneratorDiagnostics.DescriptorsById.ContainsKey(id), $"{id} is not a descriptor ID.");
			Assert.DoesNotContain(id, fixedIds);
			Assert.DoesNotContain(id, idsWithoutCodeFix.Keys);
		});
	}
}