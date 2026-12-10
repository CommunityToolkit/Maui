using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// MCTSG043 reports a creator or an initializer that hands every object the same static instance of a mutable type.
/// A flagged source marks the expected span with « and ».
/// </summary>
public class SharedStaticDefaultValueAnalyzerTests
{
	const string ruleId = "MCTSG043";

	const string header =
		/* language=C#-test */
		//lang=csharp
		"""
		using System;
		using System.Collections.Generic;
		using System.Collections.Immutable;
		using CommunityToolkit.Maui;
		using Microsoft.Maui;
		using Microsoft.Maui.Controls;
		using Microsoft.Maui.Graphics;

		namespace Shared;

		""";

	static string CreateBindableHost(string members, string otherTypes = "", string baseType = "View") =>
		$"{header}\npublic partial class Host : {baseType}\n{{\n{members}\n}}\n{otherTypes}";

	static string CreateCreatorHost(string creatorAndStatics, string propertyType = "IList<View>", string creatorName = "CreateViews", string otherTypes = "") =>
		CreateBindableHost($"\t[BindableProperty(«DefaultValueCreatorMethodName = nameof({creatorName})»)]\n\tpublic partial {propertyType} Views {{ get; set; }}\n\n{creatorAndStatics}", otherTypes);

	static string CreateAttachedCreatorHost(string creatorAndStatics, string propertyType = "IList<View>", string creatorName = "CreateViews", string otherTypes = "") =>
		$"{header}\n[AttachedBindableProperty<{propertyType}>(\"Views\", «DefaultValueCreatorMethodName = nameof({creatorName})»)]\npublic static partial class Host\n{{\n{creatorAndStatics}\n}}\n{otherTypes}";

	static string CreateInitializerHost(string staticMembers, string initializer, string propertyType = "IList<View>", string otherTypes = "") =>
		CreateBindableHost($"{staticMembers}\n\t[BindableProperty]\n\tpublic partial {propertyType} Views {{ get; set; }} = {initializer};", otherTypes);

	const string sharedListField = "\tstatic readonly IList<View> SharedViews = new List<View>();\n";

	public static TheoryData<string, string> FlaggedCreators => new()
	{
		{ "expression body returns a static field", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;") },
		{ "block body returns a static field", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable)\n\t{\n\t\treturn ‹SharedViews›;\n\t}") },
		{ "static auto-property", CreateCreatorHost("\tstatic IList<View> SharedViews { get; } = new List<View>();\n\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;") },
		{ "static auto-property with a setter", CreateCreatorHost("\tstatic IList<View> SharedViews { get; set; } = new List<View>();\n\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;") },
		{ "static field that is not read-only", CreateCreatorHost("\tstatic IList<View> SharedViews = new List<View>();\n\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;") },
		{ "object return type", CreateCreatorHost(sharedListField + "\tstatic object CreateViews(BindableObject bindable) => ‹SharedViews›;") },
		{ "static of another class", CreateCreatorHost("\tstatic IList<View> CreateViews(BindableObject bindable) => ‹Defaults.Views›;", otherTypes: "\npublic static class Defaults\n{\n\tpublic static IList<View> Views { get; } = new List<View>();\n}\n") },
		{ "static array", CreateCreatorHost("\tstatic readonly View[] SharedViews = [];\n\tstatic View[] CreateViews(BindableObject bindable) => ‹SharedViews›;", "View[]") },
		{ "static dictionary", CreateCreatorHost("\tstatic readonly Dictionary<string, int> SharedMap = [];\n\tstatic Dictionary<string, int> CreateViews(BindableObject bindable) => ‹SharedMap›;", "Dictionary<string, int>") },
		{ "one branch of a conditional", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => bindable is not null ? ‹SharedViews› : [];") },
		{ "other branch of a conditional", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => bindable is null ? [] : ‹SharedViews›;") },
		{ "null-coalescing operand", CreateCreatorHost(sharedListField + "\tIList<View>? Own { get; set; }\n\tstatic IList<View> CreateViews(BindableObject bindable) => ((Host)bindable).Own ?? ‹SharedViews›;") },
		{ "first null-coalescing operand", CreateCreatorHost("\tstatic IList<View>? Maybe;\n\tstatic IList<View> CreateViews(BindableObject bindable) => ‹Maybe› ?? [];") },
		{ "switch expression arm", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => bindable switch\n\t{\n\t\tHost => ‹SharedViews›,\n\t\t_ => []\n\t};") },
		{ "parentheses and a cast", CreateCreatorHost(sharedListField + "\tstatic object CreateViews(BindableObject bindable) => (IList<View>)(‹SharedViews›);") },
		{ "null-forgiving operator", CreateCreatorHost("\tstatic IList<View>? Maybe;\n\tstatic IList<View> CreateViews(BindableObject bindable) => ‹Maybe›!;") },
		{ "one of several returns", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable)\n\t{\n\t\tif (bindable is null)\n\t\t{\n\t\t\treturn ‹SharedViews›;\n\t\t}\n\n\t\treturn [];\n\t}") },
		{ "Style-typed static", CreateCreatorHost("\tstatic readonly Style SharedStyle = new(typeof(Label));\n\tstatic Style CreateStyle(BindableObject bindable) => ‹SharedStyle›;", "Style", "CreateStyle") },
		{ "Brush-typed static", CreateCreatorHost("\tstatic readonly Brush SharedBrush = new SolidColorBrush(Colors.Red);\n\tstatic Brush CreateBrush(BindableObject bindable) => ‹SharedBrush›;", "Brush", "CreateBrush") },
		{ "qualified nameof", CreateCreatorHost("", creatorName: "Defaults.CreateViews", otherTypes: "\npublic static class Defaults\n{\n\tstatic readonly IList<View> SharedViews = new List<View>();\n\n\tpublic static IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;\n}\n") },
		{ "creator in a base class", CreateBindableHost("\t[BindableProperty(«DefaultValueCreatorMethodName = nameof(CreateViews)»)]\n\tpublic partial IList<View> Views { get; set; }", "\npublic partial class BaseHost : View\n{\n\tstatic readonly IList<View> SharedViews = new List<View>();\n\n\tinternal static IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;\n}\n").Replace("public partial class Host : View", "public partial class Host : BaseHost", StringComparison.Ordinal) },
		{ "creator in another partial declaration", CreateCreatorHost("", otherTypes: "\npublic partial class Host\n{\n\tstatic readonly IList<View> SharedViews = new List<View>();\n\n\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;\n}\n") },
		{ "nested type with a method of the same name", CreateCreatorHost("\tclass Nested\n\t{\n\t\tinternal static IList<View> CreateViews(BindableObject bindable) => new List<View>();\n\t}\n\n" + sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;") },
		{ "anonymous method in a delegate field", CreateCreatorHost(sharedListField + "\tstatic readonly BindableProperty.CreateDefaultValueDelegate CreateViews = delegate (BindableObject bindable)\n\t{\n\t\treturn ‹SharedViews›;\n\t};") },
		{ "lambda in a delegate field", CreateCreatorHost(sharedListField + "\tstatic readonly BindableProperty.CreateDefaultValueDelegate CreateViews = _ => ‹SharedViews›;") },
		{ "method group in a delegate field", CreateCreatorHost(sharedListField + "\tstatic IList<View> Create(BindableObject bindable) => ‹SharedViews›;\n\tstatic readonly BindableProperty.CreateDefaultValueDelegate CreateViews = Create;") },
		{ "expression-bodied delegate property", CreateCreatorHost(sharedListField + "\tstatic BindableProperty.CreateDefaultValueDelegate CreateViews => _ => ‹SharedViews›;") },
		{ "creator named by a string", CreateBindableHost("\t[BindableProperty(«DefaultValueCreatorMethodName = \"CreateViews\"»)]\n\tpublic partial IList<View> Views { get; set; }\n\n" + sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;") },
		{ "creator named through a dotted string", CreateBindableHost("\t[BindableProperty(«DefaultValueCreatorMethodName = \"Defaults.CreateViews\"»)]\n\tpublic partial IList<View> Views { get; set; }", "\npublic static class Defaults\n{\n\tstatic readonly IList<View> SharedViews = new List<View>();\n\n\tpublic static IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;\n}\n") },
		{ "attached property, expression body", CreateAttachedCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;") },
		{ "attached property, qualified nameof", CreateAttachedCreatorHost("", creatorName: "Defaults.CreateViews", otherTypes: "\npublic static class Defaults\n{\n\tstatic readonly IList<View> SharedViews = new List<View>();\n\n\tpublic static IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;\n}\n") },
		{ "attached property, delegate field", CreateAttachedCreatorHost(sharedListField + "\tstatic readonly BindableProperty.CreateDefaultValueDelegate CreateViews = _ => ‹SharedViews›;") },
		{ "attached property, Style-typed static", CreateAttachedCreatorHost("\tstatic readonly Style SharedStyle = new(typeof(Label));\n\tstatic Style CreateStyle(BindableObject bindable) => ‹SharedStyle›;", "Style", "CreateStyle") },
	};

	public static TheoryData<string, string> FlaggedInitializers => new()
	{
		{ "static read-only field", CreateInitializerHost(sharedListField, "«SharedViews»") },
		{ "static field of another class", CreateInitializerHost("", "«Defaults.Views»", otherTypes: "\npublic static class Defaults\n{\n\tpublic static readonly IList<View> Views = new List<View>();\n}\n") },
		{ "static get-only property", CreateInitializerHost("\tstatic IList<View> SharedViews { get; } = new List<View>();\n", "«SharedViews»") },
		{ "static field that is not read-only", CreateInitializerHost("\tstatic IList<View> SharedViews = new List<View>();\n", "«SharedViews»") },
		{ "parentheses and a cast", CreateInitializerHost(sharedListField, "(IList<View>)(«SharedViews»)") },
		{ "Style-typed static", CreateInitializerHost("\tstatic readonly Style SharedStyle = new(typeof(Label));\n", "«SharedStyle»", "Style") },
	};

	public static TheoryData<string, string> NotFlagged => new()
	{
		{ "creator returns a new list", CreateCreatorHost("\tstatic IList<View> CreateViews(BindableObject bindable) => new List<View>();") },
		{ "creator returns a collection expression", CreateCreatorHost("\tstatic IList<View> CreateViews(BindableObject bindable) => [];") },
		{ "creator returns an instance member", CreateCreatorHost("\tIList<View> Defaults { get; } = new List<View>();\n\tstatic IList<View> CreateViews(BindableObject bindable) => ((Host)bindable).Defaults;") },
		{ "creator returns a static through a local variable", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable)\n\t{\n\t\tvar local = SharedViews;\n\t\treturn local;\n\t}") },
		{ "creator returns the result of a helper call", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => Copy(SharedViews);\n\tstatic IList<View> Copy(IList<View> source) => [.. source];") },
		{ "static property with its own getter", CreateCreatorHost("\tstatic IList<View> Fresh => new List<View>();\n\tstatic IList<View> CreateViews(BindableObject bindable) => Fresh;") },
		{ "static returned only inside a lambda", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable)\n\t{\n\t\tFunc<IList<View>> unused = () => SharedViews;\n\t\treturn [];\n\t}") },
		{ "static returned only inside an anonymous method", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable)\n\t{\n\t\tFunc<IList<View>> unused = delegate { return SharedViews; };\n\t\treturn [];\n\t}") },
		{ "static returned only inside a local function", CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable)\n\t{\n\t\tIList<View> Unused() => SharedViews;\n\t\treturn [];\n\t}") },
		{ "value-type chain through a static", CreateCreatorHost("\tstatic object CreateMargin(BindableObject bindable) => Options.DefaultSettings.Margin;", "Thickness", "CreateMargin", "\npublic static class Options\n{\n\tpublic static Settings DefaultSettings { get; } = new();\n}\n\npublic class Settings\n{\n\tpublic Thickness Margin { get; } = new(4);\n}\n") },
		{ "static value type", CreateCreatorHost("\tstatic readonly Thickness SharedMargin = new(4);\n\tstatic object CreateMargin(BindableObject bindable) => SharedMargin;", "Thickness", "CreateMargin") },
		{ "static TimeSpan", CreateCreatorHost("\tstatic readonly TimeSpan SharedDuration = TimeSpan.FromSeconds(1);\n\tstatic object CreateDuration(BindableObject bindable) => SharedDuration;", "TimeSpan", "CreateDuration") },
		{ "static nullable value type", CreateCreatorHost("\tstatic readonly int? SharedNumber = 1;\n\tstatic object CreateNumber(BindableObject bindable) => SharedNumber;", "int?", "CreateNumber") },
		{ "static read-only string", CreateCreatorHost("\tstatic readonly string DefaultText = \"Default\";\n\tstatic string CreateText(BindableObject bindable) => DefaultText;", "string", "CreateText") },
		{ "string.Empty", CreateCreatorHost("\tstatic string CreateText(BindableObject bindable) => string.Empty;", "string", "CreateText") },
		{ "Colors.Transparent", CreateCreatorHost("\tstatic Color CreateColor(BindableObject bindable) => Colors.Transparent;", "Color", "CreateColor") },
		{ "static Color", CreateCreatorHost("\tstatic readonly Color Accent = Colors.Red;\n\tstatic Color CreateColor(BindableObject bindable) => Accent;", "Color", "CreateColor") },
		{ "ImmutableList.Empty", CreateCreatorHost("\tstatic IList<View> CreateViews(BindableObject bindable) => ImmutableList<View>.Empty;") },
		{ "static ImmutableList", CreateCreatorHost("\tstatic readonly ImmutableList<View> SharedViews = ImmutableList<View>.Empty;\n\tstatic ImmutableList<View> CreateViews(BindableObject bindable) => SharedViews;", "ImmutableList<View>") },
		{ "static IEnumerable", CreateCreatorHost("\tstatic readonly IEnumerable<View> SharedViews = new List<View>();\n\tstatic IEnumerable<View> CreateViews(BindableObject bindable) => SharedViews;", "IEnumerable<View>") },
		{ "static IReadOnlyList", CreateCreatorHost("\tstatic readonly IReadOnlyList<View> SharedViews = new List<View>();\n\tstatic IReadOnlyList<View> CreateViews(BindableObject bindable) => SharedViews;", "IReadOnlyList<View>") },
		{ "static object", CreateCreatorHost("\tstatic readonly object SharedValue = new List<View>();\n\tstatic object CreateViews(BindableObject bindable) => SharedValue;", "object") },
		{ "static Uri", CreateCreatorHost("\tstatic readonly Uri SharedUri = new(\"https://example.com\");\n\tstatic Uri CreateUri(BindableObject bindable) => SharedUri;", "Uri", "CreateUri") },
		{ "static Easing", CreateCreatorHost("\tstatic Easing CreateEasing(BindableObject bindable) => Easing.CubicInOut;", "Easing", "CreateEasing") },
		{ "static read-only field set to null", CreateCreatorHost("\tstatic readonly IList<View>? Nothing = null;\n\tstatic IList<View>? CreateViews(BindableObject bindable) => Nothing;", "IList<View>?") },
		{ "static get-only property set to null", CreateCreatorHost("\tstatic IList<View>? Nothing { get; } = null;\n\tstatic IList<View>? CreateViews(BindableObject bindable) => Nothing;", "IList<View>?") },
		{ "nested type returns a static and the outer creator returns a new list", CreateCreatorHost("\tclass Nested\n\t{\n\t\tstatic readonly IList<View> SharedViews = new List<View>();\n\n\t\tinternal static IList<View> CreateViews(BindableObject bindable) => SharedViews;\n\t}\n\n\tstatic IList<View> CreateViews(BindableObject bindable) => new List<View>();") },
		{ "static Type", CreateCreatorHost("\tstatic readonly Type SharedType = typeof(Host);\n\tstatic Type CreateType(BindableObject bindable) => SharedType;", "Type", "CreateType") },
		{ "static delegate", CreateCreatorHost("\tstatic readonly Func<int> SharedFunc = () => 1;\n\tstatic object CreateFunc(BindableObject bindable) => SharedFunc;", "Func<int>", "CreateFunc") },
		{ "const", CreateCreatorHost("\tconst string DefaultText = \"Default\";\n\tstatic string CreateText(BindableObject bindable) => DefaultText;", "string", "CreateText") },
		{ "delegate field returns a new list", CreateCreatorHost("\tstatic readonly BindableProperty.CreateDefaultValueDelegate CreateViews = _ => new List<View>();") },
		{ "attached property, new list", CreateAttachedCreatorHost("\tstatic IList<View> CreateViews(BindableObject bindable) => new List<View>();") },
		{ "attached property, static through a local variable", CreateAttachedCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable)\n\t{\n\t\tvar local = SharedViews;\n\t\treturn local;\n\t}") },
		{ "attached property, no creator", CreateAttachedCreatorHost(sharedListField).Replace(", «DefaultValueCreatorMethodName = nameof(CreateViews)»", string.Empty, StringComparison.Ordinal) },
		{ "initializer is a new list", CreateInitializerHost(sharedListField, "new List<View>()") },
		{ "initializer is a collection expression", CreateInitializerHost(sharedListField, "[]") },
		{ "initializer is a static string", CreateInitializerHost("\tstatic readonly string DefaultText = \"Default\";\n", "DefaultText", "string") },
		{ "initializer is a static TimeSpan", CreateInitializerHost("\tstatic readonly TimeSpan SharedDuration = TimeSpan.FromSeconds(1);\n", "SharedDuration", "TimeSpan") },
		{ "initializer is a static Color", CreateInitializerHost("\tstatic readonly Color Accent = Colors.Red;\n", "Accent", "Color") },
		{ "initializer is Easing.Linear", CreateInitializerHost("", "Easing.Linear", "Easing") },
		{ "initializer is a static get-only property set to null", CreateInitializerHost("\tstatic IList<View>? Nothing { get; } = null;\n", "Nothing", "IList<View>?") },
		{ "initializer is a static IReadOnlyList", CreateInitializerHost("\tstatic readonly IReadOnlyList<View> SharedViews = new List<View>();\n", "SharedViews", "IReadOnlyList<View>") },
		{ "initializer is a static object", CreateInitializerHost("\tstatic readonly object SharedValue = new List<View>();\n", "SharedValue", "object") },
		{ "initializer is a static property with its own getter", CreateInitializerHost("\tstatic IList<View> Fresh => new List<View>();\n", "Fresh") },
		{ "initializer is ignored because a creator is set", CreateBindableHost("\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateViews))]\n\tpublic partial IList<View> Views { get; set; } = SharedViews;\n\n" + sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => [];") },
		{ "no default value at all", CreateBindableHost("\t[BindableProperty]\n\tpublic partial IList<View> Views { get; set; }") },
	};

	public static TheoryData<string, string> PortedFlagged { get; } = [.. SharedStaticDefaultValuePortedScenarios.Flagged.Select(static scenario => (scenario.Name, scenario.MarkedSource))];

	public static TheoryData<string, string> PortedNotFlagged { get; } = [.. SharedStaticDefaultValuePortedScenarios.NotFlagged.Select(static scenario => (scenario.Name, scenario.MarkedSource))];

	[Theory]
	[CultureMemberData(nameof(FlaggedCreators))]
	public void CreatorReturningASharedStaticInstance_IsReportedAtTheCreatorArgument(string cultureName, string scenario, string markedSource) =>
		AssertReportedOnce(cultureName, scenario, markedSource);

	[Theory]
	[CultureMemberData(nameof(FlaggedInitializers))]
	public void InitializerThatIsASharedStaticInstance_IsReportedAtTheInitializer(string cultureName, string scenario, string markedSource) =>
		AssertReportedOnce(cultureName, scenario, markedSource);

	[Theory]
	[CultureMemberData(nameof(PortedFlagged))]
	public void PortedFrom3096_CreatorReturningASharedStaticInstance_IsReported(string cultureName, string scenario, string markedSource) =>
		AssertReportedOnce(cultureName, scenario, markedSource);

	[Theory]
	[CultureMemberData(nameof(NotFlagged))]
	public void DefaultValueThatIsNotASharedStaticInstance_IsNotReported(string cultureName, string scenario, string source) =>
		AssertNotReported(cultureName, scenario, source);

	[Theory]
	[CultureMemberData(nameof(PortedNotFlagged))]
	public void PortedFrom3096_DefaultValueThatIsNotASharedStaticInstance_IsNotReported(string cultureName, string scenario, string source) =>
		AssertNotReported(cultureName, scenario, source);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void TwoPropertiesSharingOneBadCreator_EachGetTheirOwnDiagnostic(string cultureName)
	{
		var markedSource = CreateBindableHost("\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateViews))]\n\tpublic partial IList<View> Views { get; set; }\n\n\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateViews))]\n\tpublic partial IList<View> OtherViews { get; set; }\n\n" + sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;");
		var (source, _, additionalSpan) = ExtractMarkedSpans(markedSource);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostics = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id is ruleId).ToList();
		Assert.Equal(2, diagnostics.Count);
		Assert.All(diagnostics, diagnostic => Assert.Equal([additionalSpan!.Value], diagnostic.AdditionalLocationSpans));
		Assert.Contains(diagnostics, static diagnostic => diagnostic.Message.StartsWith("The default value of 'Views' ", StringComparison.Ordinal));
		Assert.Contains(diagnostics, static diagnostic => diagnostic.Message.StartsWith("The default value of 'OtherViews' ", StringComparison.Ordinal));
		Assert.NotEqual(diagnostics[0].LineSpan, diagnostics[1].LineSpan);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void CreatorWithTwoReturnsOfDifferentStatics_ReportsEachReturn(string cultureName)
	{
		var source = CreateCreatorHost("\tstatic readonly IList<View> First = new List<View>();\n\tstatic readonly IList<View> Second = new List<View>();\n\tstatic IList<View> CreateViews(BindableObject bindable)\n\t{\n\t\tif (bindable is null)\n\t\t{\n\t\t\treturn First;\n\t\t}\n\n\t\treturn Second;\n\t}").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostics = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id is ruleId).ToList();
		Assert.Equal(2, diagnostics.Count);
		Assert.Contains(diagnostics, static diagnostic => diagnostic.Message.Contains("'Host.First'", StringComparison.Ordinal));
		Assert.Contains(diagnostics, static diagnostic => diagnostic.Message.Contains("'Host.Second'", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void CreatorInAnotherFile_IsReportedInTheFileOfTheAttributeAndPointsAtTheReturnedExpression(string cultureName)
	{
		var (hostSource, hostSpan, _) = ExtractMarkedSpans(CreateBindableHost("\t[BindableProperty(«DefaultValueCreatorMethodName = nameof(Defaults.CreateViews)»)]\n\tpublic partial IList<View> Views { get; set; }"));
		var (defaultsSource, _, defaultsSpan) = ExtractMarkedSpans($"{header}\npublic static class Defaults\n{{\n\tstatic readonly IList<View> SharedViews = new List<View>();\n\n\tpublic static IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;\n}}\n");

		var result = GeneratedCodeCompilation.Run([new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, hostSource), new UserSourceFile("Defaults.cs", defaultsSource)], cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath);
		Assert.Equal(hostSpan, (LinePositionSpan?)diagnostic.LineSpan);
		Assert.Equal([defaultsSpan!.Value], diagnostic.AdditionalLocationSpans);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void Warning_CanBeSilencedByEditorConfigSeverityNone(string cultureName)
	{
		var (source, _, _) = ExtractMarkedSpans(CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;"));

		var reported = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var silenced = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, globalAnalyzerConfigText: $"dotnet_diagnostic.{ruleId}.severity = none");

		Assert.Contains(reported.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId);
		Assert.DoesNotContain(silenced.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void Warning_CanBeSilencedWithPragmaAtTheAttribute(string cultureName)
	{
		var (source, _, _) = ExtractMarkedSpans(CreateCreatorHost(sharedListField + "\tstatic IList<View> CreateViews(BindableObject bindable) => ‹SharedViews›;"));
		var sourceWithPragma = source.Replace("\t[BindableProperty(", "#pragma warning disable MCTSG043\n\t[BindableProperty(", StringComparison.Ordinal);

		var result = GeneratedCodeCompilation.Run(sourceWithPragma, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId);
	}

	static void AssertReportedOnce(string cultureName, string scenario, string markedSource)
	{
		var (source, expectedSpan, expectedAdditionalSpan) = ExtractMarkedSpans(markedSource);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId);
		Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
		Assert.Equal(expectedSpan, (LinePositionSpan?)diagnostic.LineSpan);
		Assert.Equal(expectedAdditionalSpan is LinePositionSpan additionalSpan ? [additionalSpan] : [], diagnostic.AdditionalLocationSpans ?? []);
		Assert.True(result.AllDiagnostics.All(static diagnostic => diagnostic.Severity is not DiagnosticSeverity.Error), $"{scenario}: {string.Join(Environment.NewLine, result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error).Select(static diagnostic => diagnostic.Text))}");
	}

	static void AssertNotReported(string cultureName, string scenario, string markedSource)
	{
		var (source, _, _) = ExtractMarkedSpans(markedSource);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId);
		Assert.True(result.AllDiagnostics.All(static diagnostic => diagnostic.Severity is not DiagnosticSeverity.Error), $"{scenario}: {string.Join(Environment.NewLine, result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error).Select(static diagnostic => diagnostic.Text))}");
	}

	/// <summary>
	/// « and » mark the span of the diagnostic. ‹ and › mark its additional location, the returned expression. A source without a » has no primary span of interest.
	/// </summary>
	static (string Source, LinePositionSpan? Span, LinePositionSpan? AdditionalSpan) ExtractMarkedSpans(string markedSource)
	{
		var span = FindMarkedSpan(markedSource, '«', '»');
		var additionalSpan = FindMarkedSpan(markedSource, '‹', '›');
		var source = markedSource.Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal).Replace("‹", string.Empty, StringComparison.Ordinal).Replace("›", string.Empty, StringComparison.Ordinal);
		var lines = SourceText.From(source).Lines;
		return (source, span is TextSpan primary ? ToLineSpan(lines, markedSource, primary) : null, additionalSpan is TextSpan additional ? ToLineSpan(lines, markedSource, additional) : null);
	}

	static LinePositionSpan ToLineSpan(TextLineCollection lines, string markedSource, TextSpan markedSpan)
	{
		var removedBeforeStart = CountMarkersBefore(markedSource, markedSpan.Start);
		var removedBeforeEnd = CountMarkersBefore(markedSource, markedSpan.End);
		return lines.GetLinePositionSpan(TextSpan.FromBounds(markedSpan.Start - removedBeforeStart, markedSpan.End - removedBeforeEnd));
	}

	static int CountMarkersBefore(string markedSource, int position) => markedSource.Take(position).Count(static character => character is '«' or '»' or '‹' or '›');

	static TextSpan? FindMarkedSpan(string markedSource, char open, char close)
	{
		var start = markedSource.IndexOf(open, StringComparison.Ordinal);
		var end = markedSource.IndexOf(close, StringComparison.Ordinal);
		return start < 0 ? null : TextSpan.FromBounds(start + 1, end);
	}
}