using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

// The declared-field docs tell users to write `= Create{Name}Property()`, so writing that factory by hand is a likely mistake.
// The generators write the same factory, so the clash must be reported on the user's code, not as CS0111/CS0121 inside the generated file.
public class ReservedFactoryNameTests
{
	const string header =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		""";

	public static TheoryData<string, string> HostsThatDeclareTheFactoryTheGeneratorWrites => new()
	{
		{ "regular", header + "public partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n\tstatic BindableProperty CreateCaptionProperty() => BindableProperty.Create(\"Caption\", typeof(string), typeof(Host), null);\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "regular read-only", header + "public partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty ScoreProperty = CreateScoreProperty();\n\n\tstatic BindableProperty CreateScoreProperty() => BindableProperty.Create(\"Score\", typeof(int), typeof(Host), 0);\n\n\t[BindableProperty]\n\tpublic partial int Score { get; private set; }\n}\n" },
		{ "regular, static property", header + "public partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n\tstatic BindableProperty CreateCaptionProperty { get; } = null!;\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "attached", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n\n\tstatic BindableProperty CreateLevelProperty() => BindableProperty.CreateAttached(\"Level\", typeof(int), typeof(Host), 0);\n}\n" },
		{ "attached static host", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n\n\tstatic BindableProperty CreateLevelProperty() => BindableProperty.CreateAttached(\"Level\", typeof(int), typeof(Host), 0);\n}\n" },
		{ "attached constructor", header + "public partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n\n\tstatic BindableProperty CreateLevelProperty() => BindableProperty.CreateAttached(\"Level\", typeof(int), typeof(Host), 0);\n\n\t[AttachedBindableProperty<int>(\"Level\")]\n\tpublic Host() { }\n}\n" },
	};

	public static TheoryData<string, string> HostsWhereTheFactoryNameCannotClash => new()
	{
		{ "regular, overload with a parameter", header + "public partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n\tstatic BindableProperty CreateCaptionProperty(int unused) => null!;\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "regular, generic overload", header + "public partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n\tstatic BindableProperty CreateCaptionProperty<T>() => null!;\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "regular, factory name used with no declared field", header + "public partial class Host : BindableObject\n{\n\tstatic BindableProperty CreateCaptionProperty() => BindableProperty.Create(\"Other\", typeof(string), typeof(Host), null);\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "attached, factory name used with no declared field", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tstatic BindableProperty CreateLevelProperty() => BindableProperty.CreateAttached(\"Other\", typeof(int), typeof(Host), 0);\n}\n" },
		{ "attached, overload with a parameter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n\n\tstatic BindableProperty CreateLevelProperty(int unused) => null!;\n}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(HostsThatDeclareTheFactoryTheGeneratorWrites))]
	public void UserMemberNamedLikeTheGeneratedFactory_IsReportedOnTheUsersCodeWithoutCompilerErrorsInGeneratedCode(string cultureName, string _, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var toolkitDiagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.Equal("MCTSG041", toolkitDiagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Error, toolkitDiagnostic.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, toolkitDiagnostic.FilePath);
		Assert.Contains(result.CommandLineBuildDiagnostics, static diagnostic => diagnostic.Id is "MCTSG041");
		Assert.Equal(GetExpectedDiagnosticLine(source), toolkitDiagnostic.LineSpan.Start.Line);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS0111" or "CS0121" or "CS0102" or "CS0229");
		Assert.All(result.Findings, static finding => Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, finding.FilePath));

		var reservedMemberName = toolkitDiagnostic.Text.Split('\'')[1];
		Assert.Contains("remove or rename it", toolkitDiagnostic.Text, StringComparison.Ordinal);
		Assert.Contains($"'{reservedMemberName}()'", toolkitDiagnostic.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("initialize the field", toolkitDiagnostic.Text, StringComparison.Ordinal);
	}

	[Theory]
	[CultureMemberData(nameof(HostsWhereTheFactoryNameCannotClash))]
	public void FactoryNameThatCannotClash_IsNotReported(string cultureName, string _, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	// The regular generator reports on the property below its attribute; the attached one reports on its own attribute.
	static int GetExpectedDiagnosticLine(string source)
	{
		var lines = source.ReplaceLineEndings("\n").Split('\n');
		var attributeIndex = Array.FindIndex(lines, static line => line.TrimStart().StartsWith("[BindableProperty]", StringComparison.Ordinal) || line.TrimStart().StartsWith("[AttachedBindableProperty", StringComparison.Ordinal));
		Assert.True(attributeIndex >= 0, "The source has no attribute line.");
		return lines[attributeIndex].Contains("[BindableProperty]", StringComparison.Ordinal) ? attributeIndex + 1 : attributeIndex;
	}
}