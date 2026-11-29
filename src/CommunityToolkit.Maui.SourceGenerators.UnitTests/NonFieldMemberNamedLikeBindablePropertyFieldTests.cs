using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

// The declared-field option asks users to write the {Name}Property member themselves, and MCTSG030 already reports a field of the wrong shape.
// A static property or expression-bodied member of that name is the same mistake in another shape, so it must be reported on the user's code too, not as CS0102/CS0229 inside the generated file.
public class NonFieldMemberNamedLikeBindablePropertyFieldTests
{
	const string header =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		""";

	public static TheoryData<string, string> HostsWithANonFieldMemberNamedLikeTheBindablePropertyField => new()
	{
		{ "regular, static get-only property", header + "public partial class Host : BindableObject\n{\n\tpublic static BindableProperty CaptionProperty { get; }\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "regular, expression-bodied static property", header + "public partial class Host : BindableObject\n{\n\tpublic static BindableProperty CaptionProperty => null!;\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "regular read-only, static get-only property", header + "public partial class Host : BindableObject\n{\n\tpublic static BindableProperty ScoreProperty { get; } = null!;\n\n\t[BindableProperty]\n\tpublic partial int Score { get; private set; }\n}\n" },
		{ "attached, expression-bodied static property", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tpublic static BindableProperty LevelProperty => null!;\n}\n" },
		{ "attached static host, static get-only property", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static BindableProperty LevelProperty { get; } = null!;\n}\n" },
		{ "attached constructor, static get-only property", header + "public partial class Host : BindableObject\n{\n\tpublic static BindableProperty LevelProperty { get; } = null!;\n\n\t[AttachedBindableProperty<int>(\"Level\")]\n\tpublic Host() { }\n}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(HostsWithANonFieldMemberNamedLikeTheBindablePropertyField))]
	public void NonFieldMemberNamedLikeTheBindablePropertyField_IsReportedOnTheUsersCodeWithoutCompilerErrorsInGeneratedCode(string cultureName, string _, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Contains(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) && diagnostic.Severity >= DiagnosticSeverity.Warning && diagnostic.FilePath == GeneratedCodeCompilation.DefaultSourceFilePath);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS0102" or "CS0229");
		Assert.All(result.Findings, static finding => Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, finding.FilePath));
	}
}