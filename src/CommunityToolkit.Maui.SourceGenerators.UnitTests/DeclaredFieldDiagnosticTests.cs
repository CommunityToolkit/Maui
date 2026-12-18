using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// The span and severity of each MCTSG030 to MCTSG034 rule are in <see cref="DeclarationAnalyzerTests"/>; these tests prove what else must hold around them.
/// </summary>
public class DeclaredFieldDiagnosticTests
{
	static readonly string[] declaredFieldRuleIds = ["MCTSG030", "MCTSG031", "MCTSG032", "MCTSG033", "MCTSG034"];

	const string header =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		""";

	public static TheoryData<string, string> HostsWithoutDeclaredFields => new()
	{
		{ "regular", header + "public partial class Host : BindableObject\n{\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n\n\t[BindableProperty]\n\tpublic partial int Score { get; private set; }\n}\n" },
		{ "attached", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n}\n" },
		{ "attached read-only", header + "[AttachedBindableProperty<int>(\"Level\", SetterAccessibility = AccessModifier.Private)]\npublic partial class Host : BindableObject\n{\n}\n" },
		{ "attached constructor", header + "public partial class Host : BindableObject\n{\n\t[AttachedBindableProperty<int>(\"Level\")]\n\tpublic Host() { }\n}\n" },
		{ "mixed with a static constructor", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tstatic Host() { }\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(HostsWithoutDeclaredFields))]
	public void HostWithoutADeclaredField_ReportsNoDeclaredFieldRuleBecauseTheAnalyzerSeesOnlyGeneratedFields(string cultureName, string _, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => declaredFieldRuleIds.Contains(diagnostic.Id));
		Assert.Empty(result.Diagnostics);
	}

	public static TheoryData<string, string> WrongShapes => new()
	{
		{ "regular, wrong type", header + "public partial class Host : BindableObject\n{\n\tpublic static readonly int CaptionProperty;\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "regular, not readonly", header + "public partial class Host : BindableObject\n{\n\tpublic static BindableProperty CaptionProperty;\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "regular, foreign initializer", header + "public partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty CaptionProperty = null!;\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "regular, user static constructor", header + "public partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty CaptionProperty;\n\tstatic Host() { }\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n}\n" },
		{ "attached, wrong type", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly int LevelProperty;\n}\n" },
		{ "attached, foreign initializer", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty LevelProperty = null!;\n}\n" },
		{ "attached, user static constructor", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tstatic Host() { }\n}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(WrongShapes))]
	public void WrongShape_IsSkippedByTheGeneratorWithoutCompilerNoiseInGeneratedCode(string cultureName, string _, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Contains(result.AllDiagnostics, static diagnostic => declaredFieldRuleIds.Contains(diagnostic.Id));
		Assert.All(result.AllDiagnostics, static diagnostic => Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void MixedHostWhoseAttachedGetterIsWrong_DoesNotLetTheRegularConstructorAssignTheSkippedField(string cultureName)
	{
		const string source =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Declared;

			[AttachedBindableProperty<int>("Level")]
			public partial class MixedHost : BindableObject
			{
				public static readonly BindableProperty LevelProperty;
				public static partial string GetLevel(BindableObject bindable);

				public static readonly BindableProperty CaptionProperty;

				[BindableProperty]
				public partial string Caption { get; set; }
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Contains(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG031");
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS0103");
		Assert.DoesNotContain(result.Sources.Values, static text => text.Contains("CreateLevelProperty", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void MixedHostWhoseRegularPropertyIsSkipped_LetsTheAttachedGeneratorWriteItsOwnConstructor(string cultureName)
	{
		const string source =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Declared;

			[AttachedBindableProperty<int>("Level")]
			public partial class MixedHost : BindableObject
			{
				public static readonly BindableProperty LevelProperty;
				public static partial int GetLevel(BindableObject bindable);

				public static readonly BindableProperty CaptionProperty;

				[BindableProperty]
				public static partial string Caption { get; set; }
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Contains(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG017");
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS0103" or "CS0111");
		Assert.Contains("LevelProperty = global::Microsoft.Maui.Controls.BindableProperty.CreateAttached(", result.GetSource("AttachedBindablePropertyAttributeSourceGenerator/Declared.MixedHost.g.cs"), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttributeSettingIgnoredInfo_CanBeSuppressedWithPragmaAndEditorConfig(string cultureName)
	{
		const string source =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Declared;

			#pragma warning disable MCTSG033
			[AttachedBindableProperty<int>("Level", BindablePropertyAccessibility = AccessModifier.Internal)]
			#pragma warning restore MCTSG033
			public static partial class SilencedHost
			{
				public static readonly BindableProperty LevelProperty;
				public static partial int GetLevel(BindableObject bindable);
			}
			""";
		var unsilencedSource = source.ReplaceLineEndings("\n").Replace("#pragma warning disable MCTSG033\n", string.Empty, StringComparison.Ordinal).Replace("#pragma warning restore MCTSG033\n", string.Empty, StringComparison.Ordinal);

		var pragmaResult = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var reported = GeneratedCodeCompilation.Run(unsilencedSource, cultureName, TestContext.Current.CancellationToken);
		var configResult = GeneratedCodeCompilation.Run(unsilencedSource, cultureName, TestContext.Current.CancellationToken, globalAnalyzerConfigText: "dotnet_diagnostic.MCTSG033.severity = none");

		var info = Assert.Single(reported.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG033");
		Assert.Equal(DiagnosticSeverity.Info, info.Severity);
		Assert.DoesNotContain(pragmaResult.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG033");
		Assert.DoesNotContain(configResult.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG033");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ValidDeclarations_ReportNothingAndBuildCleanly(string cultureName)
	{
		const string source =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Declared;

			[AttachedBindableProperty<int>("Level")]
			[AttachedBindableProperty<int?>("Depth")]
			[AttachedBindableProperty<string>("Title", IsNullable = true)]
			public partial class ValidHost : BindableObject
			{
				public static readonly BindableProperty LevelProperty;
				public static partial int GetLevel(BindableObject bindable);
				public static partial void SetLevel(BindableObject bindable, int value);

				public static readonly BindableProperty DepthProperty = CreateDepthProperty();
				public static partial int? GetDepth(BindableObject bindable);

				public static readonly BindableProperty TitleProperty = CreateTitleProperty();
				public static partial string? GetTitle(BindableObject bindable);

				public static readonly BindableProperty CaptionProperty;

				[BindableProperty]
				public partial string Caption { get; set; }
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Empty(result.Diagnostics);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
	}

	public static TheoryData<string, string> LegalDeclaredAccessorShapes => new()
	{
		{ "no access modifier", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tstatic partial void SetLevel(BindableObject bindable, int value);\n\tpublic static partial int GetLevel(BindableObject bindable);\n}\n" },
		{ "extension getter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel(this BindableObject bindable);\n}\n" },
		{ "extension setter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tpublic static partial void SetLevel(this BindableObject bindable, int value);\n}\n" },
		{ "getter implemented by the user", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel(BindableObject bindable);\n\tpublic static partial int GetLevel(BindableObject bindable) => (int)bindable.GetValue(LevelProperty);\n}\n" },
		{ "unrelated overload next to a generated getter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tpublic static int GetLevel(Label label) => GetLevel((BindableObject)label);\n}\n" },
		{ "unrelated overload next to a partial getter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel(BindableObject bindable);\n\tpublic static int GetLevel(Label label) => GetLevel((BindableObject)label);\n}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(LegalDeclaredAccessorShapes))]
	public void LegalDeclaredAccessorShape_BuildsCleanlyWithoutAnyDiagnostic(string cultureName, string _, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Empty(result.Diagnostics);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
	}

	public static TheoryData<string, string> UnsupportedDeclaredAccessorShapes => new()
	{
		{ "generic getter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel<T>(BindableObject bindable);\n}\n" },
		{ "in parameter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel(in BindableObject bindable);\n}\n" },
		{ "ref return", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tpublic static partial ref int GetLevel(BindableObject bindable);\n}\n" },
		{ "ref value", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty LevelProperty;\n\tpublic static partial void SetLevel(BindableObject bindable, ref int value);\n}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(UnsupportedDeclaredAccessorShapes))]
	public void UnsupportedDeclaredAccessorShape_IsReportedOnTheUsersCodeWithoutCompilerNoiseInGeneratedCode(string cultureName, string _, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Contains(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG031");
		Assert.All(result.AllDiagnostics, static diagnostic => Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void SignatureMismatchOfANullableValueType_NamesTheNullableTypeTheGeneratorNeeds(string cultureName)
	{
		const string source =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Declared;

			[AttachedBindableProperty<int>("Level", IsNullable = true)]
			public static partial class Host
			{
				public static readonly BindableProperty LevelProperty;
				public static partial int GetLevel(BindableObject bindable);
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var mismatch = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG031");
		Assert.Contains("int? GetLevel(BindableObject bindable)", mismatch.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void UnrelatedOverloadOfAnAccessor_DoesNotChangeWhatTheGeneratorWrites(string cultureName)
	{
		const string overloadOnly =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Declared;

			[AttachedBindableProperty<int>("Level")]
			public partial class OverloadHost : BindableObject
			{
				public static readonly BindableProperty LevelProperty;
				public static int GetLevel(Label label) => GetLevel((BindableObject)label);
			}
			""";
		const string overloadNextToPartial =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Declared;

			[AttachedBindableProperty<int>("Level")]
			public partial class PartialHost : BindableObject
			{
				public static readonly BindableProperty LevelProperty;
				public static partial int GetLevel(BindableObject bindable);
				public static int GetLevel(Label label) => GetLevel((BindableObject)label);
			}
			""";

		var overloadOnlyResult = GeneratedCodeCompilation.Run(overloadOnly, cultureName, TestContext.Current.CancellationToken);
		var partialResult = GeneratedCodeCompilation.Run(overloadNextToPartial, cultureName, TestContext.Current.CancellationToken);

		Assert.Empty(overloadOnlyResult.Diagnostics);
		Assert.Contains("GetLevel(global::Microsoft.Maui.Controls.BindableObject bindable)", overloadOnlyResult.GetSource("AttachedBindablePropertyAttributeSourceGenerator/Declared.OverloadHost.g.cs"), StringComparison.Ordinal);
		Assert.Empty(partialResult.Diagnostics);
		Assert.Contains("static partial int GetLevel(", partialResult.GetSource("AttachedBindablePropertyAttributeSourceGenerator/Declared.PartialHost.g.cs"), StringComparison.Ordinal);
	}
}