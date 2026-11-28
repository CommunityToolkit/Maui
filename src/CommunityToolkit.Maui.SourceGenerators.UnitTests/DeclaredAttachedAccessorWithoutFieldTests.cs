using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// A partial or hand-written accessor needs no declared field: these inputs failed with compiler errors inside the generated file before.
/// </summary>
public class DeclaredAttachedAccessorWithoutFieldTests
{
	const string header =
		/* language=C#-test */
		//lang=csharp
		"""
		#nullable enable
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		""";

	public static TheoryData<string, string, string> HostsThatCompileCleanly => new()
	{
		{ "partial getter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static partial int GetLevel(BindableObject bindable);\n}\n", "Host" },
		{ "partial setter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static partial void SetLevel(BindableObject bindable, int value);\n}\n", "Host" },
		{ "partial getter and setter on an instance host", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tpublic static partial int GetLevel(BindableObject bindable);\n\tpublic static partial void SetLevel(BindableObject bindable, int value);\n}\n", "Host" },
		{ "partial read-only setter", header + "[AttachedBindableProperty<int>(\"Level\", SetterAccessibility = AccessModifier.Private)]\npublic partial class Host : BindableObject\n{\n\tpublic static partial int GetLevel(BindableObject bindable);\n}\n", "Host" },
		{ "user-written getter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static int GetLevel(BindableObject bindable) => (int)bindable.GetValue(LevelProperty);\n}\n", "Host" },
		{ "user-written setter", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static void SetLevel(BindableObject bindable, int value) => bindable.SetValue(LevelProperty, value);\n}\n", "Host" },
		{ "declared type differs only in the nullable annotation", header + "[AttachedBindableProperty<string>(\"Title\", IsNullable = true)]\npublic static partial class Host\n{\n\tpublic static partial string GetTitle(BindableObject bindable);\n\tpublic static partial void SetTitle(BindableObject bindable, string value);\n}\n", "Host" },
		{ "declared field and a nullable annotation that differs", header + "[AttachedBindableProperty<string>(\"Title\", IsNullable = true)]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty TitleProperty;\n\tpublic static partial string GetTitle(BindableObject bindable);\n}\n", "Host" },
		{ "getter written in full with another type when the attribute asks for no getter", header + "[AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.None)]\npublic static partial class Host\n{\n\tpublic static string GetLevel(BindableObject bindable) => string.Empty;\n}\n", "Host" },
		{ "setter overload written in full for another value type", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static void SetLevel(BindableObject bindable, string value) => SetLevel(bindable, value.Length);\n}\n", "Host" },
		{ "member that hides one of the base class", header + "public class Base : BindableObject\n{\n\tpublic static readonly BindableProperty LevelProperty = BindableProperty.CreateAttached(\"Level\", typeof(int), typeof(Base), 0);\n\tpublic static int GetLevel(BindableObject bindable) => (int)bindable.GetValue(LevelProperty);\n\tpublic static void SetLevel(BindableObject bindable, int value) => bindable.SetValue(LevelProperty, value);\n}\n\n[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : Base\n{\n\tpublic static readonly new BindableProperty LevelProperty;\n\tpublic static new partial int GetLevel(BindableObject bindable);\n\tpublic static new partial void SetLevel(BindableObject bindable, int value);\n}\n", "Host" },
	};

	[Theory]
	[CultureMemberData(nameof(HostsThatCompileCleanly))]
	public void AccessorWithoutADeclaredField_CompilesCleanly(string cultureName, string _, string source, string hostName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, hostName);
	}

	public static TheoryData<string, string> HostsWithAWrongAccessor => new()
	{
		{ "getter returns another type", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static partial string GetLevel(BindableObject bindable);\n}\n" },
		{ "setter takes another type", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static partial void SetLevel(BindableObject bindable, string value);\n}\n" },
		{ "getter written in full returns another type", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static string GetLevel(BindableObject bindable) => string.Empty;\n}\n" },
		{ "getter written in full returns the nullable value type", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static int? GetLevel(BindableObject bindable) => null;\n}\n" },
		{ "setter written in full returns a value", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static int SetLevel(BindableObject bindable, int value) => value;\n}\n" },
		{ "getter written in full is an instance method", header + "[AttachedBindableProperty<int>(\"Level\")]\npublic partial class Host : BindableObject\n{\n\tpublic int GetLevel(BindableObject bindable) => 0;\n}\n" },
		{ "read-only setter written in full is an instance method", header + "[AttachedBindableProperty<int>(\"Level\", SetterAccessibility = AccessModifier.Private)]\npublic partial class Host : BindableObject\n{\n\tvoid SetLevel(BindableObject bindable, int value) { }\n}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(HostsWithAWrongAccessor))]
	public void WrongAccessorWithoutADeclaredField_ReportsMCTSG031OnTheAttributeAndNothingInGeneratedCode(string cultureName, string _, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var rule = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG031");
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, rule.FilePath);
		Assert.Equal(source.Split('\n').ToList().FindIndex(static line => line.StartsWith("[AttachedBindableProperty", StringComparison.Ordinal)), rule.LineSpan.Start.Line);
		Assert.All(result.AllDiagnostics, static diagnostic => Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void UserWrittenGetterWithoutADeclaredField_IsNotGeneratedAgain(string cultureName)
	{
		var source = header + "[AttachedBindableProperty<int>(\"Level\")]\npublic static partial class Host\n{\n\tpublic static int GetLevel(BindableObject bindable) => (int)bindable.GetValue(LevelProperty);\n}\n";

		var generated = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken).GetSource("Host.g.cs");

		Assert.DoesNotContain("GetLevel(", generated, StringComparison.Ordinal);
		Assert.Contains("SetLevel(", generated, StringComparison.Ordinal);
	}

	public static TheoryData<string, string> SettingsThatAUserAccessorDoesNotIgnore => new()
	{
		{ "no user accessor, so the generated getter gets the documentation", header + "[AttachedBindableProperty<int>(\"Level\", GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\", SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\", GetterAccessibility = AccessModifier.Internal)]\npublic static partial class Host\n{\n}\n" },
		{ "None asks for no getter, which the getter written in full already gives", header + "[AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.None)]\npublic static partial class Host\n{\n\tpublic static int GetLevel(BindableObject bindable) => (int)bindable.GetValue(LevelProperty);\n}\n" },
		{ "an overload for another value type is not the generated setter", header + "[AttachedBindableProperty<int>(\"Level\", SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")]\npublic static partial class Host\n{\n\tpublic static void SetLevel(BindableObject bindable, string value) => SetLevel(bindable, value.Length);\n}\n" },
	};

	// The analyzer sees the generated accessors too, so it must not take them for the user's own.
	[Theory]
	[CultureMemberData(nameof(SettingsThatAUserAccessorDoesNotIgnore))]
	public void SettingThatTakesEffect_IsNotReportedAsIgnored(string cultureName, string _, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG033");
		Assert.Empty(result.Diagnostics);
	}
}