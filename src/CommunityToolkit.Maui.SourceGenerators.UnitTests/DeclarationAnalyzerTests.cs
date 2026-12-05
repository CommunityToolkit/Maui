using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// The declaration rules are reported by an analyzer, so each one carries the real span of the user's code.
/// A source marks the expected span with « and ».
/// </summary>
public class DeclarationAnalyzerTests
{
	const string hostHeader =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Shared;

		""";

	static string CreateBindableHost(string members, string baseTypes = "View") =>
		$"{hostHeader}\npublic partial class Host : {baseTypes}\n{{\n{members}\n}}\n";

	static string CreateAttachedHost(string attributes, string declaration = "public partial class Host : View") =>
		$"{hostHeader}\n{attributes}\n{declaration}\n{{\n}}\n";

	static string CreateAttachedHostWithMembers(string attributes, string members, string declaration = "public static partial class Host") =>
		$"{hostHeader}\n{attributes}\n{declaration}\n{{\n\t{members}\n}}\n";

	static string CreateDeclaredFieldHost(string members) =>
		CreateBindableHost($"\t{members}\n\t[BindableProperty]\n\tpublic partial string «Caption» {{ get; set; }}", "BindableObject");

	public static TheoryData<string, DiagnosticSeverity, string> Rules => new()
	{
		{ "MCTSG005", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tprotected partial string «Text» { get; set; }") },
		{ "MCTSG006", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpartial string IHasText.«Text» { get; set; }", "View, IHasText") + "\npublic interface IHasText\n{\n\tstring Text { get; set; }\n}\n" },
		{ "MCTSG008", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(\"count\")»]") },
		{ "MCTSG009", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(\"Count\", GetterAccessibility = (AccessModifier)99)»]") },
		{ "MCTSG013", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.Protected)»]", "public static partial class Host") },
		{ "MCTSG014", DiagnosticSeverity.Error, CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]\n[«AttachedBindableProperty<string>(\"Rank\")»]") },
		{ "MCTSG015", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic partial string Item { get; private set; }\n\n\t[BindableProperty]\n\tpublic partial string «item» { get; private set; }") },
		{ "MCTSG017", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic static partial int «Number» { get; set; }") },
		{ "MCTSG018", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic int «Number» { get; set; }") },
		{ "MCTSG019", DiagnosticSeverity.Info, CreateAttachedHost("[«AttachedBindableProperty<int>(\"Count\")»]", "file partial class Host : View") },
		{ "MCTSG020", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic partial int «Number» { set; }") },
		{ "MCTSG021", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic partial int «this»[int index] { get; set; }") },
		{ "MCTSG022", DiagnosticSeverity.Info, CreateBindableHost(creatorIgnoredMembers) },
		{ "MCTSG022", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))»]", "static object CreateLevel(BindableObject bindable) => 1;") },
		{ "MCTSG026", DiagnosticSeverity.Info, CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "public record «Host»;") },
		{ "MCTSG027", DiagnosticSeverity.Error, overrideSource },
		{ "MCTSG028", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<Secret>(\"Value\")»]") + "\nfile class Secret\n{\n}\n" },
		{ "MCTSG029", DiagnosticSeverity.Error, $"{hostHeader}\nfile partial class Host : View\n{{\n\t[BindableProperty]\n\tpublic partial string «Text» {{ get; set; }}\n}}\n" },
		{ "MCTSG030", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static readonly int CaptionProperty;") },
		{ "MCTSG030", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static BindableProperty CaptionProperty;") },
		{ "MCTSG030", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public readonly BindableProperty CaptionProperty;") },
		{ "MCTSG030", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly int LevelProperty;") },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial string GetLevel(BindableObject bindable);") },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial void SetLevel(BindableObject bindable, string value);") },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", IsNullable = true)»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel(BindableObject bindable);") },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel<T>(BindableObject bindable);") },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel(in BindableObject bindable);") },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial void SetLevel(BindableObject bindable, in int value);") },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial ref int GetLevel(BindableObject bindable);") },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static string GetLevel(BindableObject bindable) => string.Empty;") },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static int SetLevel(BindableObject bindable, int value) => value;") },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public int GetLevel(BindableObject bindable) => 0;", "public partial class Host : BindableObject") },
		{ "MCTSG032", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty = null!;") },
		{ "MCTSG032", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty = BindableProperty.Create(\"Caption\", typeof(string), typeof(Host));") },
		{ "MCTSG032", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty = CreateCaptionProperty(1);") },
		{ "MCTSG032", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty = null!;") },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", BindablePropertyAccessibility = AccessModifier.Internal)»]", "public static readonly BindableProperty LevelProperty;") },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", BindablePropertyXmlDocumentation = \"/// <summary>Level.</summary>\")»]", "public static readonly BindableProperty LevelProperty;") },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.Internal)»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel(BindableObject bindable);") },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial void SetLevel(BindableObject bindable, int value);") },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\")»]", "public static int GetLevel(BindableObject bindable) => (int)bindable.GetValue(LevelProperty);") },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.Internal)»]", "public static int GetLevel(BindableObject bindable) => (int)bindable.GetValue(LevelProperty);") },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")»]", "public static void SetLevel(BindableObject bindable, int value) => bindable.SetValue(LevelProperty, value);") },
		{ "MCTSG034", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty;\n\tstatic Host() { }") },
		{ "MCTSG034", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty;\n\tstatic Host() { }") },
		{ "MCTSG035", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "[BindableProperty]\n\tpublic partial int Level { get; set; }", "public partial class Host : BindableObject") },
		{ "MCTSG035", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty;\n\t[BindableProperty]\n\tpublic partial int Level { get; set; }", "public partial class Host : BindableObject") },
		{ "MCTSG036", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<Hidden>(\"Value\")»]") + "\ninternal enum Hidden\n{\n\tA\n}\n" },
		{ "MCTSG042", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.None, GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\")»]", "// no members") },
		{ "MCTSG042", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", SetterAccessibility = AccessModifier.None, SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")»]", "// no members") },
	};

	const string creatorIgnoredMembers =
		/* language=C#-test */
		//lang=csharp
		"""
			[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber))]
			public partial int «Number» { get; set; } = 5;

			static object CreateNumber(BindableObject bindable) => 1;
		""";

	static readonly string overrideSource =
		/* language=C#-test */
		//lang=csharp
		$$"""
		{{hostHeader}}
		public partial class Base : View
		{
			[BindableProperty]
			public virtual partial string Text { get; set; }
		}

		public partial class Derived : Base
		{
			[BindableProperty]
			public override partial string «Text» { get; set; }
		}
		""";

	// The generator reads a primary constructor's [method: ...] attributes with its class or record declaration, so the rules apply to them too.
	public static TheoryData<string, DiagnosticSeverity, string> PrimaryConstructorRules => new()
	{
		{ "MCTSG008", DiagnosticSeverity.Error, CreateAttachedHost("[method: «AttachedBindableProperty<int>(\"count\")»]", "public partial class Host() : View") },
		{ "MCTSG014", DiagnosticSeverity.Error, CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]\n[method: «AttachedBindableProperty<string>(\"Rank\")»]", "public partial class Host() : View") },
		{ "MCTSG026", DiagnosticSeverity.Info, CreateAttachedHost("[method: AttachedBindableProperty<int>(\"Count\")]", "public record «Host»()") },
	};

	[Theory]
	[CultureMemberData(nameof(PrimaryConstructorRules))]
	public void RuleOnAPrimaryConstructor_IsReportedByTheAnalyzerOnTheSpanOfTheUserCode(string cultureName, string ruleId, DiagnosticSeverity expectedSeverity, string markedSource) =>
		Rule_IsReportedByTheAnalyzerOnTheSpanOfTheUserCode(cultureName, ruleId, expectedSeverity, markedSource);

	[Theory]
	[CultureMemberData(nameof(Rules))]
	public void Rule_IsReportedByTheAnalyzerOnTheSpanOfTheUserCode(string cultureName, string ruleId, DiagnosticSeverity expectedSeverity, string markedSource)
	{
		var (source, expectedSpan) = ExtractMarkedSpan(markedSource);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == ruleId);
		Assert.Equal(expectedSeverity, diagnostic.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath);
		Assert.Equal(expectedSpan, diagnostic.LineSpan);
	}

	// The generators read these files like any other user file, so their rules must not vanish.
	public static TheoryData<string, string, string> UserFilesThatLookGenerated => new()
	{
		{ "Host.g.cs", "MCTSG018", CreateBindableHost("\t[BindableProperty]\n\tpublic int «Number» { get; set; }") },
		{ "Host.g.cs", "MCTSG030", CreateDeclaredFieldHost("public static readonly int CaptionProperty;") },
		{ "Host.designer.cs", "MCTSG008", CreateAttachedHost("[«AttachedBindableProperty<int>(\"count\")»]") },
		{ GeneratedCodeCompilation.DefaultSourceFilePath, "MCTSG014", "// <auto-generated/>\n" + CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]\n[«AttachedBindableProperty<string>(\"Rank\")»]") },
	};

	[Theory]
	[CultureMemberData(nameof(UserFilesThatLookGenerated))]
	public void RuleInAUserFileThatLooksGenerated_IsReportedOnTheSpanOfTheUserCode(string cultureName, string filePath, string ruleId, string markedSource)
	{
		var (source, expectedSpan) = ExtractMarkedSpan(markedSource);

		var result = GeneratedCodeCompilation.Run([new UserSourceFile(filePath, source)], cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == ruleId);
		Assert.Equal(filePath, diagnostic.FilePath);
		Assert.Equal(expectedSpan, diagnostic.LineSpan);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void InitializerNeedingCSharp14_IsReportedByTheAnalyzerOnTheSpanOfTheUserCode(string cultureName)
	{
		var (source, expectedSpan) = ExtractMarkedSpan(CreateBindableHost("\t[BindableProperty]\n\tpublic partial int «Number» { get; set; } = 5;"));

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, languageVersion: LanguageVersion.CSharp13);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG016");
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal(expectedSpan, diagnostic.LineSpan);
	}

	[Theory]
	[CultureMemberData(nameof(Rules))]
	public void Rule_ReportsExactlyOnceAndNeverCrashesTheGenerator(string cultureName, string ruleId, DiagnosticSeverity expectedSeverity, string markedSource)
	{
		var (source, _) = ExtractMarkedSpan(markedSource);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Equal(expectedSeverity, Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == ruleId).Severity);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS8785");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void InfoRule_CanBeSilencedByEditorConfigSeverityNone(string cultureName)
	{
		var (source, _) = ExtractMarkedSpan(CreateBindableHost(creatorIgnoredMembers));

		var reported = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var silenced = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, globalAnalyzerConfigText: "dotnet_diagnostic.MCTSG022.severity = none");

		Assert.Contains(reported.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG022");
		Assert.DoesNotContain(silenced.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG022");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void InfoRule_CanBeSilencedWithPragma(string cultureName)
	{
		var (source, _) = ExtractMarkedSpan(CreateBindableHost(creatorIgnoredMembers));
		var sourceWithPragma = source.Replace("\t[BindableProperty(", "#pragma warning disable MCTSG022\n\t[BindableProperty(", StringComparison.Ordinal);

		var result = GeneratedCodeCompilation.Run(sourceWithPragma, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG022");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ErrorRule_CanBeSuppressedWithSuppressMessage(string cultureName)
	{
		var (source, _) = ExtractMarkedSpan(CreateBindableHost("\t[System.Diagnostics.CodeAnalysis.SuppressMessage(\"BindablePropertyGenerator\", \"MCTSG018\")]\n\t[BindableProperty]\n\tpublic int «Number» { get; set; }"));

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG018");
	}

	// C# cannot declare a setter with an unsupported accessibility on a property that compiles, so no source row can trigger this rule; only its descriptor can be checked.
	[Fact]
	public void UnsupportedSetterAccessibility_IsDeclaredByTheDeclarationAnalyzerAsAnError()
	{
		var descriptor = new BindablePropertyDeclarationAnalyzer().SupportedDiagnostics.Single(static descriptor => descriptor.Id is "MCTSG007");

		Assert.Equal(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
		Assert.Same(BindablePropertyGeneratorDiagnostics.UnsupportedSetterAccessibility, descriptor);
	}

	static (string Source, LinePositionSpan Span) ExtractMarkedSpan(string markedSource)
	{
		var start = markedSource.IndexOf('«', StringComparison.Ordinal);
		var end = markedSource.IndexOf('»', StringComparison.Ordinal);
		var source = markedSource.Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal);
		var lines = SourceText.From(source).Lines;
		return (source, lines.GetLinePositionSpan(TextSpan.FromBounds(start, end - 1)));
	}
}