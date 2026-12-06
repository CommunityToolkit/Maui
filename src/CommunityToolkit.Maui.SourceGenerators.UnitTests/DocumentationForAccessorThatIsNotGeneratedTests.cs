using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// MCTSG042 reports documentation for a Get or Set method that GetterAccessibility or SetterAccessibility = None leaves unwritten.
/// A declared accessor is MCTSG033's, so a setting never gets both.
/// </summary>
public class DocumentationForAccessorThatIsNotGeneratedTests
{
	const string getterDocumentation = "GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\"";
	const string setterDocumentation = "SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\"";

	static string CreateHost(string attribute, string members = "") =>
		$"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n{attribute}\npublic static partial class Host\n{{\n{members}}}\n";

	static string CreateAttribute(string settings) => $"[AttachedBindableProperty<int>(\"Level\", {settings})]";

	// 'Item' starts with an I, which Turkish and Azerbaijani case-map differently, so a method name built with the current culture would show.
	public static TheoryData<string, string, string> RowsThatReportMctsg042 => new()
	{
		{ CreateHost(CreateAttribute($"GetterAccessibility = AccessModifier.None, {getterDocumentation}")), "GetterMethodXmlDocumentation", "GetLevel" },
		{ CreateHost(CreateAttribute($"SetterAccessibility = AccessModifier.None, {setterDocumentation}")), "SetterMethodXmlDocumentation", "SetLevel" },
		{ CreateHost(CreateAttribute($"{getterDocumentation}, GetterAccessibility = AccessModifier.None")), "GetterMethodXmlDocumentation", "GetLevel" },
		{ CreateHost("[AttachedBindableProperty<int>(\"Item\", GetterAccessibility = AccessModifier.None, GetterMethodXmlDocumentation = \"\")]"), "GetterMethodXmlDocumentation", "GetItem" },
	};

	[Theory]
	[CultureMemberData(nameof(RowsThatReportMctsg042))]
	public void NoneAccessorWithDocumentation_ReportsMctsg042WithTheSettingNameForTheCodeFix(string cultureName, string source, string expectedSettingName, string expectedMethodName)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG042");
		Assert.Contains($"writes no '{expectedMethodName}' method", diagnostic.Message, StringComparison.Ordinal);
		Assert.NotNull(diagnostic.Properties);
		Assert.Equal(expectedSettingName, diagnostic.Properties[DiagnosticPropertyNames.ArgumentName]);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG033");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void NoneGetterAndNoneSetterWithDocumentation_ReportsOneMctsg042ForEach(string cultureName)
	{
		var source = CreateHost(CreateAttribute($"GetterAccessibility = AccessModifier.None, {getterDocumentation}, SetterAccessibility = AccessModifier.None, {setterDocumentation}"));

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var messages = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id is "MCTSG042").Select(static diagnostic => diagnostic.Message).Order(StringComparer.Ordinal).ToArray();
		Assert.Equal(2, messages.Length);
		Assert.Contains("'GetterMethodXmlDocumentation'", messages[0], StringComparison.Ordinal);
		Assert.Contains("'GetLevel'", messages[0], StringComparison.Ordinal);
		Assert.Contains("'SetterMethodXmlDocumentation'", messages[1], StringComparison.Ordinal);
		Assert.Contains("'SetLevel'", messages[1], StringComparison.Ordinal);
	}

	public static TheoryData<string, string> RowsThatReportNothing => new()
	{
		{ "an accessor that is generated", CreateHost(CreateAttribute($"GetterAccessibility = AccessModifier.Internal, {getterDocumentation}")) },
		{ "a default accessor", CreateHost(CreateAttribute($"{setterDocumentation}")) },
		{ "the other accessor is None", CreateHost(CreateAttribute($"GetterAccessibility = AccessModifier.None, {setterDocumentation}")) },
		{ "None without documentation", CreateHost(CreateAttribute("GetterAccessibility = AccessModifier.None, SetterAccessibility = AccessModifier.None")) },
	};

	[Theory]
	[CultureMemberData(nameof(RowsThatReportNothing))]
	public void AccessorThatIsGeneratedOrHasNoDocumentation_ReportsNoMctsg042(string cultureName, string name, string source)
	{
		Assert.NotEmpty(name);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG042");
	}

	public static TheoryData<string, string, string> RowsOfDeclaredAccessors => new()
	{
		{ "a partial getter", CreateHost(CreateAttribute($"GetterAccessibility = AccessModifier.None, {getterDocumentation}"), "\tpublic static partial int GetLevel(BindableObject bindable);\n"), "GetterMethodXmlDocumentation" },
		{ "a getter written in full", CreateHost(CreateAttribute($"GetterAccessibility = AccessModifier.None, {getterDocumentation}"), "\tpublic static int GetLevel(BindableObject bindable) => (int)bindable.GetValue(LevelProperty);\n"), "GetterMethodXmlDocumentation" },
		{ "a partial setter", CreateHost(CreateAttribute($"SetterAccessibility = AccessModifier.None, {setterDocumentation}"), "\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"), "SetterMethodXmlDocumentation" },
		{ "a setter written in full", CreateHost(CreateAttribute($"SetterAccessibility = AccessModifier.None, {setterDocumentation}"), "\tpublic static void SetLevel(BindableObject bindable, int value) => bindable.SetValue(LevelProperty, value);\n"), "SetterMethodXmlDocumentation" },
	};

	[Theory]
	[CultureMemberData(nameof(RowsOfDeclaredAccessors))]
	public void DeclaredAccessor_ReportsMctsg033ForTheDocumentationAndNoMctsg042(string cultureName, string name, string source, string documentationSettingName)
	{
		Assert.NotEmpty(name);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG042");
		Assert.Contains(result.AllDiagnostics, diagnostic => diagnostic.Id is "MCTSG033" && diagnostic.Properties?[DiagnosticPropertyNames.SettingName] == documentationSettingName);
	}

	static string CreateTwoAttributeHost(string firstAttribute, string secondAttribute, string members) =>
		$"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n{firstAttribute}\n{secondAttribute}\npublic static partial class Host\n{{\n{members}}}\n";

	static string CreateRowAttribute(string settings) => $"[AttachedBindableProperty<int>(\"Row\", {settings})]";

	public static TheoryData<string, string, string, string> RowsOfOneDeclaredAccessorAndOneNoneAccessor => new()
	{
		{ "getters, declared first", CreateTwoAttributeHost(CreateAttribute(getterDocumentation), CreateRowAttribute($"GetterAccessibility = AccessModifier.None, {getterDocumentation}"), "\tpublic static partial int GetLevel(BindableObject bindable);\n"), "GetLevel", "GetRow" },
		{ "getters, declared last", CreateTwoAttributeHost(CreateRowAttribute($"GetterAccessibility = AccessModifier.None, {getterDocumentation}"), CreateAttribute(getterDocumentation), "\tpublic static partial int GetLevel(BindableObject bindable);\n"), "GetLevel", "GetRow" },
		{ "setters, declared first", CreateTwoAttributeHost(CreateAttribute(setterDocumentation), CreateRowAttribute($"SetterAccessibility = AccessModifier.None, {setterDocumentation}"), "\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"), "SetLevel", "SetRow" },
		{ "setters, declared last", CreateTwoAttributeHost(CreateRowAttribute($"SetterAccessibility = AccessModifier.None, {setterDocumentation}"), CreateAttribute(setterDocumentation), "\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"), "SetLevel", "SetRow" },
	};

	[Theory]
	[CultureMemberData(nameof(RowsOfOneDeclaredAccessorAndOneNoneAccessor))]
	public void DeclaredAccessorOfOneAttributeAndNoneAccessorOfAnother_ReportsEachOnceInEitherOrder(string cultureName, string name, string source, string declaredMethodName, string noneMethodName)
	{
		Assert.NotEmpty(name);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var mctsg042 = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG042");
		Assert.Contains($"writes no '{noneMethodName}' method", mctsg042.Message, StringComparison.Ordinal);
		var mctsg033 = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG033");
		Assert.Contains($"'{declaredMethodName}'", mctsg033.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void Mctsg042_CanBeSilencedByEditorConfigSeverityNone(string cultureName)
	{
		var source = CreateHost(CreateAttribute($"GetterAccessibility = AccessModifier.None, {getterDocumentation}"));

		var reported = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var silenced = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, globalAnalyzerConfigText: "dotnet_diagnostic.MCTSG042.severity = none");

		Assert.Contains(reported.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG042");
		Assert.DoesNotContain(silenced.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG042");
	}
}