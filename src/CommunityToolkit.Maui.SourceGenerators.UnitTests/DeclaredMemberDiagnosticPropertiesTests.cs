using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// The declared-member code fixes find the member they edit through the additional location of the diagnostic, and read the setting and member names from its properties, instead of parsing message text.
/// </summary>
public class DeclaredMemberDiagnosticPropertiesTests
{
	const string hostHeader = "using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n";

	static string CreateRegularHost(string members) =>
		$"{hostHeader}public partial class Host : View\n{{\n{members}\n\t[BindableProperty]\n\tpublic partial string Caption {{ get; set; }}\n}}\n";

	static string CreateIconHost(string members) =>
		$"{hostHeader}public partial class Host : View\n{{\n{members}\n\t[BindableProperty]\n\tpublic partial string Icon {{ get; set; }}\n}}\n";

	static string CreateAttachedHost(string attribute, string members) =>
		$"{hostHeader}{attribute}\npublic static partial class Host\n{{\n{members}}}\n";

	public static TheoryData<string, string, string> AdditionalLocationRows => new()
	{
		{ "MCTSG030", CreateRegularHost("\tpublic static BindableProperty CaptionProperty;\n"), "CaptionProperty" },
		{ "MCTSG030", CreateRegularHost("\tpublic static readonly int CaptionProperty;\n"), "CaptionProperty" },
		{ "MCTSG030", CreateRegularHost("\tpublic static BindableProperty CaptionProperty { get; } = null!;\n"), "CaptionProperty" },
		{ "MCTSG030", CreateIconHost("\tpublic BindableProperty IconProperty;\n"), "IconProperty" },
		{ "MCTSG030", CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\")]", "\tpublic static BindableProperty LevelProperty;\n"), "LevelProperty" },
		{ "MCTSG031", CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\")]", "\tpublic static partial string GetLevel(BindableObject bindable);\n"), "GetLevel" },
		{ "MCTSG031", CreateAttachedHost("[AttachedBindableProperty<int>(\"Icon\")]", "\tpublic static partial void SetIcon(BindableObject bindable, string value);\n"), "SetIcon" },
		{ "MCTSG031", CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\")]", "\tpublic static string GetLevel(BindableObject bindable) => \"\";\n"), "GetLevel" },
		{ "MCTSG032", CreateRegularHost("\tpublic static readonly BindableProperty CaptionProperty = null!;\n"), "CaptionProperty" },
		{ "MCTSG032", CreateIconHost("\tpublic static readonly BindableProperty IconProperty = null!;\n"), "IconProperty" },
		{ "MCTSG032", CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\")]", "\tpublic static readonly BindableProperty LevelProperty = null!;\n"), "LevelProperty" },
		{ "MCTSG033", CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", BindablePropertyAccessibility = AccessModifier.Internal)]", "\tpublic static readonly BindableProperty LevelProperty;\n"), "LevelProperty" },
		{ "MCTSG033", CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.Internal)]", "\tpublic static partial int GetLevel(BindableObject bindable);\n"), "GetLevel" },
		{ "MCTSG033", CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")]", "\tpublic static void SetLevel(BindableObject bindable, int value) { }\n"), "SetLevel" },
		{ "MCTSG034", CreateRegularHost("\tpublic static readonly BindableProperty CaptionProperty;\n\tstatic Host() { }\n"), "CaptionProperty" },
		{ "MCTSG034", CreateIconHost("\tpublic static readonly BindableProperty IconProperty;\n\tstatic Host() { }\n"), "IconProperty" },
		{ "MCTSG041", CreateRegularHost("\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\tstatic BindableProperty CreateCaptionProperty() => null!;\n"), "CreateCaptionProperty" },
		{ "MCTSG041", CreateRegularHost("\tpublic static readonly BindableProperty CaptionProperty;\n\tstatic int CreateCaptionProperty => 1;\n"), "CreateCaptionProperty" },
		{ "MCTSG041", CreateIconHost("\tpublic static readonly BindableProperty IconProperty;\n\tstatic BindableProperty CreateIconProperty() => null!;\n"), "CreateIconProperty" },
	};

	[Theory]
	[CultureMemberData(nameof(AdditionalLocationRows))]
	public void DeclaredMemberRule_PointsAtTheMemberThatTheFixEdits(string cultureName, string id, string source, string expectedMemberName)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == id);
		Assert.NotNull(diagnostic.AdditionalLocationSpans);
		var memberLocation = Assert.Single(diagnostic.AdditionalLocationSpans);
		Assert.Equal(memberLocation.Start.Line, memberLocation.End.Line);
		Assert.Equal(expectedMemberName, source.Split('\n')[memberLocation.Start.Line][memberLocation.Start.Character..memberLocation.End.Character]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void DeclaredMemberInAnotherDocument_IsFoundThroughTheAdditionalLocation(string cultureName)
	{
		var hostSource = new UserSourceFile("/Host.cs", CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\")]", string.Empty));
		var fieldSource = new UserSourceFile("/Field.cs", $"{hostHeader}public static partial class Host\n{{\n\tpublic static BindableProperty LevelProperty;\n}}\n");

		var result = GeneratedCodeCompilation.Run([hostSource, fieldSource], cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG030");
		Assert.NotNull(diagnostic.AdditionalLocationSpans);
		var fieldLocation = Assert.Single(diagnostic.AdditionalLocationSpans);
		Assert.Equal(7, fieldLocation.Start.Line);
		Assert.Equal("LevelProperty", fieldSource.Text.Split('\n')[fieldLocation.Start.Line][fieldLocation.Start.Character..fieldLocation.End.Character]);
	}

	public static TheoryData<string, string, string, string> IgnoredSettingRows => new()
	{
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", BindablePropertyAccessibility = AccessModifier.Internal)]", "\tpublic static readonly BindableProperty LevelProperty;\n"), "BindablePropertyAccessibility", "LevelProperty", "MCTSG033" },
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", BindablePropertyXmlDocumentation = \"/// <summary>Level.</summary>\")]", "\tpublic static readonly BindableProperty LevelProperty;\n"), "BindablePropertyXmlDocumentation", "LevelProperty", "MCTSG033" },
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.Internal)]", "\tpublic static partial int GetLevel(BindableObject bindable);\n"), "GetterAccessibility", "GetLevel", "MCTSG033" },
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Icon\", GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\")]", "\tpublic static int GetIcon(BindableObject bindable) => 0;\n"), "GetterMethodXmlDocumentation", "GetIcon", "MCTSG033" },
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")]", "\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"), "SetterMethodXmlDocumentation", "SetLevel", "MCTSG033" },
	};

	[Theory]
	[CultureMemberData(nameof(IgnoredSettingRows))]
	public void IgnoredSetting_NamesTheSettingAndTheDeclaredMember(string cultureName, string source, string expectedSettingName, string expectedMemberName, string id)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == id);
		Assert.NotNull(diagnostic.Properties);
		Assert.Equal(expectedSettingName, diagnostic.Properties[DiagnosticPropertyNames.SettingName]);
		Assert.Equal(expectedMemberName, diagnostic.Properties[DiagnosticPropertyNames.MemberName]);
	}

	public static TheoryData<string, string> ExpectedAccessorTypeRows => new()
	{
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\")]", "\tpublic static partial string GetLevel(BindableObject bindable);\n"), "int" },
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", IsNullable = true)]", "\tpublic static partial int GetLevel(BindableObject bindable);\n"), "int?" },
		{ CreateAttachedHost("[AttachedBindableProperty<int?>(\"Level\")]", "\tpublic static partial int GetLevel(BindableObject bindable);\n"), "int?" },
		{ CreateAttachedHost("[AttachedBindableProperty<string>(\"Icon\")]", "\tpublic static partial void SetIcon(BindableObject bindable, int value);\n"), "string" },
		{ CreateAttachedHost("[AttachedBindableProperty<string>(\"Icon\", IsNullable = true)]", "\tpublic static partial void SetIcon(BindableObject bindable, int value);\n"), "string" },
		{ CreateAttachedHost("[AttachedBindableProperty<System.Collections.Generic.List<int>>(\"Items\")]", "\tpublic static partial void SetItems(BindableObject bindable, int value);\n"), "System.Collections.Generic.List<int>" },
	};

	[Theory]
	[CultureMemberData(nameof(ExpectedAccessorTypeRows))]
	public void AccessorSignatureMismatch_NamesTheTypeTheGeneratorWrites(string cultureName, string source, string expectedType)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG031");
		Assert.NotNull(diagnostic.Properties);
		Assert.Equal(expectedType, diagnostic.Properties[DiagnosticPropertyNames.ExpectedType]);
	}

	[Theory]
	[CultureMemberData(nameof(BothAccessorsMismatchedRows))]
	public void AccessorSignatureMismatch_ReportsEveryMismatchedAccessor(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostics = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id is "MCTSG031").ToList();
		Assert.Equal(2, diagnostics.Count);
		var sourceLines = source.Split('\n');
		var accessorNames = new List<string>();
		foreach (var diagnostic in diagnostics)
		{
			Assert.NotNull(diagnostic.Properties);
			Assert.Equal("int", diagnostic.Properties[DiagnosticPropertyNames.ExpectedType]);
			Assert.NotNull(diagnostic.AdditionalLocationSpans);
			var location = Assert.Single(diagnostic.AdditionalLocationSpans);
			accessorNames.Add(sourceLines[location.Start.Line][location.Start.Character..location.End.Character]);
		}

		accessorNames.Sort(StringComparer.Ordinal);
		Assert.Equal(["GetLevel", "SetLevel"], accessorNames);
	}

	public static TheoryData<string> BothAccessorsMismatchedRows => new()
	{
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\")]", "\tpublic static partial string GetLevel(BindableObject bindable);\n\tpublic static partial void SetLevel(BindableObject bindable, string value);\n") },
	};
}