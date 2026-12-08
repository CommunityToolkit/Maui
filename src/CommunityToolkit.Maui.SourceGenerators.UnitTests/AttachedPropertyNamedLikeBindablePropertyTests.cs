using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// Both generators write {Name}Property, so an attached property cannot share its name with a [BindableProperty] property of the same class.
/// Without a declared field this failed with CS0102 inside the generated files; with one, the attached property silently replaced the regular one.
/// </summary>
public partial class AttachedPropertyNamedLikeBindablePropertyTests
{
	const string header =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		""";

	const string regularProperty = "\t[BindableProperty(PropertyChangedMethodName = nameof(OnLevelChanged))]\n\tpublic partial int Level { get; set; }\n\n\tstatic void OnLevelChanged(BindableObject bindable, object oldValue, object newValue) { }\n";

	public static TheoryData<string, string> HostsWithBothProperties => new()
	{
		{ "no declared field", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n" + regularProperty + "}\n" },
		{ "declared field without an initializer", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\n" + regularProperty + "}\n" },
		{ "declared field with the factory", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n\n" + regularProperty + "}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(HostsWithBothProperties))]
	public void AttachedPropertyWithTheNameOfABindableProperty_ReportsMCTSG035OnTheAttributeAndKeepsTheRegularProperty(string cultureName, string _, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var rule = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG035");
		Assert.Equal(DiagnosticSeverity.Error, rule.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, rule.FilePath);
		Assert.Equal(source.Split('\n').ToList().FindIndex(static line => line.StartsWith("[AttachedBindableProperty", StringComparison.Ordinal)), rule.LineSpan.Start.Line);
		Assert.All(result.AllDiagnostics, static diagnostic => Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath));
		Assert.All(result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), static diagnostic => Assert.Equal("MCTSG035", diagnostic.Id));

		var allGenerated = string.Concat(result.Sources.Values);
		Assert.DoesNotContain("CreateAttached", allGenerated, StringComparison.Ordinal);
		Assert.Contains("OnLevelChanged", allGenerated, StringComparison.Ordinal);
		Assert.Single(LevelPropertyAssignmentRegex().Matches(source + allGenerated));
	}

	[GeneratedRegex(@"\bLevelProperty\s*=(?![=>])")]
	private static partial Regex LevelPropertyAssignmentRegex();
}