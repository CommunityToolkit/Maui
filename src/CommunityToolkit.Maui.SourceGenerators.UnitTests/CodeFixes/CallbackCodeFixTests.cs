using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Testing;
using Xunit;
using static CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes.CodeFixTestHelper;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

public class CallbackCodeFixTests
{
	const string changedParameters = "BindableObject bindable, object oldValue, object newValue";
	const string valueParameters = "BindableObject bindable, object value";

	static string Regular(string argument, string members = "", string propertyType = "string", string declaration = "public partial class Host : View", string followingTypes = "") =>
		$"{HostHeader}{declaration}\n{{\n\t[BindableProperty({argument})]\n\tpublic partial {propertyType} Text {{ get; set; }}\n{members}}}\n{followingTypes}";

	static string Attached(string argument, string members = "", string followingTypes = "", string declaration = "public static partial class Host") =>
		$"{HostHeader}[AttachedBindableProperty<int>(\"Count\", {argument})]\n{declaration}\n{{\n{members}}}\n{followingTypes}";

	// The generators write the developer's mistake into their output, such as a call to a callback that is not static, so the source has compiler errors that no markup can reach.
	static Task VerifyCallbackFixAsync(string cultureName, string source, string fixedSource, string equivalenceKey, string? expectedTitle, IReadOnlyList<(string Path, string Source, string FixedSource)>? otherDocuments = null) =>
		VerifyFixAsync<CallbackCodeFixProvider>(cultureName, source, fixedSource, equivalenceKey, expectedTitle, otherDocuments: otherDocuments, hasGeneratedCodeErrors: true);

	static Task VerifyCallbackNoFixAsync(string cultureName, string source, string? equivalenceKey = null) =>
		VerifyNoFixAsync<CallbackCodeFixProvider>(cultureName, source, equivalenceKey: equivalenceKey, hasGeneratedCodeErrors: true);

	static string Marked(string id, string argument) => $"{{|{id}:{argument}|}}";

	public static TheoryData<string, string, string, string> GenerateMethodRows => new()
	{
		{
			"changed, regular property",
			Regular(Marked("MCTSG010", "PropertyChangedMethodName = \"OnTextChangd\"")),
			Regular("PropertyChangedMethodName = nameof(OnTextChangd)", $"\n\tprivate static void OnTextChangd({changedParameters})\n\t{{\n\t}}\n"),
			"Generate method 'OnTextChangd'"
		},
		{
			"changing, regular property",
			Regular(Marked("MCTSG010", "PropertyChangingMethodName = \"OnTextChanging\"")),
			Regular("PropertyChangingMethodName = nameof(OnTextChanging)", $"\n\tprivate static void OnTextChanging({changedParameters})\n\t{{\n\t}}\n"),
			"Generate method 'OnTextChanging'"
		},
		{
			"validate keeps accepting every value",
			Regular(Marked("MCTSG010", "ValidateValueMethodName = \"IsValid\"")),
			Regular("ValidateValueMethodName = nameof(IsValid)", $"\n\tprivate static bool IsValid({valueParameters}) => true;\n"),
			"Generate method 'IsValid'"
		},
		{
			"coerce keeps the value",
			Regular(Marked("MCTSG010", "CoerceValueMethodName = \"Coerce\"")),
			Regular("CoerceValueMethodName = nameof(Coerce)", $"\n\tprivate static object Coerce({valueParameters}) => value;\n"),
			"Generate method 'Coerce'"
		},
		{
			"creator of a reference type returns null",
			Regular(Marked("MCTSG010", "DefaultValueCreatorMethodName = \"CreateDefault\"")),
			Regular("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tprivate static object CreateDefault(BindableObject bindable) => null!;\n"),
			"Generate method 'CreateDefault'"
		},
		{
			"creator of a value type returns its default",
			Regular(Marked("MCTSG010", "DefaultValueCreatorMethodName = \"CreateDefault\""), propertyType: "int"),
			Regular("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tprivate static object CreateDefault(BindableObject bindable) => default(int);\n", propertyType: "int"),
			"Generate method 'CreateDefault'"
		},
		{
			"creator of a nullable value type suppresses the maybe-null state",
			Regular(Marked("MCTSG010", "DefaultValueCreatorMethodName = \"CreateDefault\""), propertyType: "int?"),
			Regular("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tprivate static object CreateDefault(BindableObject bindable) => default(int?)!;\n", propertyType: "int?"),
			"Generate method 'CreateDefault'"
		},
		{
			"changed, attached host",
			Attached(Marked("MCTSG010", "PropertyChangedMethodName = \"OnCountChanged\"")),
			Attached("PropertyChangedMethodName = nameof(OnCountChanged)", $"    private static void OnCountChanged({changedParameters})\n    {{\n    }}\n"),
			"Generate method 'OnCountChanged'"
		},
		{
			"creator, attached host takes the attribute's type argument",
			Attached(Marked("MCTSG010", "DefaultValueCreatorMethodName = \"CreateDefault\"")),
			Attached("DefaultValueCreatorMethodName = nameof(CreateDefault)", "    private static object CreateDefault(BindableObject bindable) => default(int);\n"),
			"Generate method 'CreateDefault'"
		},
		{
			"name with an I and a lowercase i",
			Regular(Marked("MCTSG010", "PropertyChangedMethodName = \"OnIconChanged\"")),
			Regular("PropertyChangedMethodName = nameof(OnIconChanged)", $"\n\tprivate static void OnIconChanged({changedParameters})\n\t{{\n\t}}\n"),
			"Generate method 'OnIconChanged'"
		},
		{
			"another member follows",
			Regular(Marked("MCTSG010", "PropertyChangedMethodName = \"OnTextChangd\""), "\n\t// keep this comment\n\tint count;\n"),
			Regular("PropertyChangedMethodName = nameof(OnTextChangd)", $"\n\t// keep this comment\n\tint count;\n\n\tprivate static void OnTextChangd({changedParameters})\n\t{{\n\t}}\n"),
			"Generate method 'OnTextChangd'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(GenerateMethodRows))]
	public Task GenerateMethod_AddsAStaticMethodAndCallsItWithNameof(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG010:GenerateMethod", title);

	public static TheoryData<string, string> GenerateMethodNoFixRows => new()
	{
		{ "dotted name", Regular(Marked("MCTSG010", "CoerceValueMethodName = \"Missing.Coerce\""), followingTypes: "\npublic static class Missing\n{\n}\n") },
		{ "text that is not a name", Regular(Marked("MCTSG010", "ValidateValueMethodName = \"Not valid(\"")) },
		{ "expression", Regular(Marked("MCTSG010", "PropertyChangedMethodName = \"(bindable, oldValue, newValue) => Missing<int>(newValue)\"")) },
		{ "constant expression, not a literal", Regular(Marked("MCTSG010", "PropertyChangedMethodName = \"OnText\" + \"Changd\"")) },
		{ "constant, not a literal", Regular(Marked("MCTSG010", "PropertyChangedMethodName = Names.Missing"), followingTypes: "\npublic static class Names\n{\n\tpublic const string Missing = \"Missing\";\n}\n") },
		{ "type without braces", $"{HostHeader}[AttachedBindableProperty<int>(\"Count\", {Marked("MCTSG010", "PropertyChangedMethodName = \"OnCountChanged\"")})]\npublic static partial class Host;\n" },
	};

	[Theory]
	[CultureMemberData(nameof(GenerateMethodNoFixRows))]
	public Task GenerateMethod_OffersNoFix(string cultureName, string _, string source) =>
		VerifyCallbackNoFixAsync(cultureName, source, equivalenceKey: "MCTSG010:GenerateMethod");

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task GenerateMethod_FixAll_AddsEveryMethod(string cultureName)
	{
		var source = Regular($"{Marked("MCTSG010", "PropertyChangedMethodName = \"OnTextChangd\"")}, {Marked("MCTSG010", "PropertyChangingMethodName = \"OnTextChanging\"")}");
		var fixedSource = Regular(
			"PropertyChangedMethodName = nameof(OnTextChangd), PropertyChangingMethodName = nameof(OnTextChanging)",
			$"\n\tprivate static void OnTextChangd({changedParameters})\n\t{{\n\t}}\n\n\tprivate static void OnTextChanging({changedParameters})\n\t{{\n\t}}\n");

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG010:GenerateMethod", expectedTitle: null);
	}

	static string TwoRegularProperties(string firstArgument, string secondArgument, string members = "") =>
		$"{HostHeader}public partial class Host : View\n{{\n\t[BindableProperty({firstArgument})]\n\tpublic partial double Width {{ get; set; }}\n\n\t[BindableProperty({secondArgument})]\n\tpublic partial double Height {{ get; set; }}\n{members}}}\n";

	static string PartialHostPart(string declaration, string argument, string propertyName, string members = "") =>
		$"{HostHeader}{declaration}\n{{\n\t[BindableProperty({argument})]\n\tpublic partial double {propertyName} {{ get; set; }}\n{members}}}\n";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task GenerateMethod_FixAll_AddsOneMethodForPropertiesThatNameTheSameMethod(string cultureName)
	{
		var source = TwoRegularProperties(Marked("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""), Marked("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""));
		var method = $"\n\tprivate static void OnSizeChanged({changedParameters})\n\t{{\n\t}}\n";
		var fixedSource = TwoRegularProperties("PropertyChangedMethodName = nameof(OnSizeChanged)", "PropertyChangedMethodName = \"OnSizeChanged\"", method);
		var batchFixedSource = TwoRegularProperties("PropertyChangedMethodName = nameof(OnSizeChanged)", "PropertyChangedMethodName = nameof(OnSizeChanged)", method);

		return VerifyFixAsync<CallbackCodeFixProvider>(cultureName, source, fixedSource, "MCTSG010:GenerateMethod", expectedTitle: null, batchFixedSource: batchFixedSource, hasGeneratedCodeErrors: true);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public async Task GenerateMethod_FixAllInProject_AddsOneMethodToAPartialTypeSplitOverTwoDocuments(string cultureName)
	{
		const string firstPath = "/0/Test0.cs";
		const string secondPath = "/0/Test1.cs";
		const string declaration = "public partial class Host : View";
		const string otherDeclaration = "public partial class Host";
		var method = $"\n\tprivate static void OnSizeChanged({changedParameters})\n\t{{\n\t}}\n";
		var firstSource = PartialHostPart(declaration, Marked("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""), "Width");
		var secondSource = PartialHostPart(otherDeclaration, Marked("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""), "Height");
		var firstFixedSource = PartialHostPart(declaration, "PropertyChangedMethodName = nameof(OnSizeChanged)", "Width", method);
		var secondUnfixedSource = PartialHostPart(otherDeclaration, "PropertyChangedMethodName = \"OnSizeChanged\"", "Height");
		var secondBatchFixedSource = PartialHostPart(otherDeclaration, "PropertyChangedMethodName = nameof(OnSizeChanged)", "Height");

		var test = new BindablePropertyCodeFixTest<CallbackCodeFixProvider>(cultureName)
		{
			CodeActionEquivalenceKey = "MCTSG010:GenerateMethod",
			CompilerDiagnostics = CompilerDiagnostics.None,
			CodeFixTestBehaviors = CodeFixTestBehaviors.SkipFixAllInDocumentCheck,
		};
		test.TestState.Sources.Add((firstPath, firstSource));
		test.TestState.Sources.Add((secondPath, secondSource));
		test.FixedState.Sources.Add((firstPath, firstFixedSource));
		test.FixedState.Sources.Add((secondPath, secondUnfixedSource));
		test.BatchFixedState.Sources.Add((firstPath, firstFixedSource));
		test.BatchFixedState.Sources.Add((secondPath, secondBatchFixedSource));
		await test.RunInCultureAsync(TestContext.Current.CancellationToken);

		var methodCount = new[] { firstFixedSource, secondBatchFixedSource }.Sum(static source => source.Split("OnSizeChanged(" + changedParameters + ")", StringSplitOptions.None).Length - 1);
		Assert.Equal(1, methodCount);
	}

	static string Arg(string id, string name, string value) => Marked(id, $"{name} = {value}");

	const string changedName = "PropertyChangedMethodName";
	const string instanceChangedSignature = $"void OnTextChanged({changedParameters})";
	const string captionProperty = "\tpublic string Caption { get; set; } = \"\";\n";

	public static TheoryData<string, string, string, string> MakeStaticRows => new()
	{
		{
			"block body that uses no instance",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature} {{ }}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic {instanceChangedSignature} {{ }}\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"private keyword kept in front",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\tprivate {instanceChangedSignature} {{ }}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n\tprivate static {instanceChangedSignature} {{ }}\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"expression body, string name stays a string",
			Regular(Arg("MCTSG011", changedName, "\"OnTextChanged\""), $"\n\t{instanceChangedSignature} => System.Console.WriteLine(newValue);\n"),
			Regular($"{changedName} = \"OnTextChanged\"", $"\n\tstatic {instanceChangedSignature} => System.Console.WriteLine(newValue);\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"attribute on the method is kept",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t[System.Obsolete]\n\t{instanceChangedSignature} {{ }}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n\t[System.Obsolete]\n\tstatic {instanceChangedSignature} {{ }}\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"validate callback",
			Regular(Arg("MCTSG011", "ValidateValueMethodName", "nameof(IsValid)"), $"\n\tbool IsValid({valueParameters}) => true;\n"),
			Regular("ValidateValueMethodName = nameof(IsValid)", $"\n\tstatic bool IsValid({valueParameters}) => true;\n"),
			"Make 'IsValid' static"
		},
		{
			"coerce callback",
			Regular(Arg("MCTSG011", "CoerceValueMethodName", "nameof(Coerce)"), $"\n\tobject Coerce({valueParameters}) => value;\n"),
			Regular("CoerceValueMethodName = nameof(Coerce)", $"\n\tstatic object Coerce({valueParameters}) => value;\n"),
			"Make 'Coerce' static"
		},
		{
			"creator callback",
			Regular(Arg("MCTSG011", "DefaultValueCreatorMethodName", "nameof(CreateDefault)"), "\n\tobject CreateDefault(BindableObject bindable) => new object();\n"),
			Regular("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tstatic object CreateDefault(BindableObject bindable) => new object();\n"),
			"Make 'CreateDefault' static"
		},
		{
			"attached host",
			Attached(Arg("MCTSG011", changedName, "nameof(OnCountChanged)"), $"\tvoid OnCountChanged({changedParameters}) {{ }}\n", declaration: "public partial class Host : View"),
			Attached($"{changedName} = nameof(OnCountChanged)", $"\tstatic void OnCountChanged({changedParameters}) {{ }}\n", declaration: "public partial class Host : View"),
			"Make 'OnCountChanged' static"
		},
		{
			"callback of a base class",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n\tprotected {instanceChangedSignature} {{ }}\n}}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n\tprotected static {instanceChangedSignature} {{ }}\n}}\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"dotted callback of another type",
			Regular(Arg("MCTSG011", changedName, "\"Callbacks.OnChanged\""), followingTypes: $"\npublic class Callbacks\n{{\n\tpublic void OnChanged({changedParameters}) {{ }}\n}}\n"),
			Regular($"{changedName} = \"Callbacks.OnChanged\"", followingTypes: $"\npublic class Callbacks\n{{\n\tpublic static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' static"
		},
	};

	[Theory]
	[CultureMemberData(nameof(MakeStaticRows))]
	public Task MakeStatic_AddsTheStaticModifier(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG011:MakeStatic", title);

	public static TheoryData<string, string, string, string> MakeStaticAndUseBindableRows => new()
	{
		{
			"block body",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature}\n\t{{\n\t\tCaption = (string)newValue;\n\t}}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Caption = (string)newValue;\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"this is replaced",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature}\n\t{{\n\t\tthis.Caption = (string)newValue;\n\t}}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Caption = (string)newValue;\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"expression body becomes a block",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature} => Caption = (string)newValue;\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Caption = (string)newValue;\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"expression body that returns a value",
			Regular(Arg("MCTSG011", "CoerceValueMethodName", "nameof(Coerce)"), $"\n{captionProperty}\n\tobject Coerce({valueParameters}) => Caption;\n"),
			Regular("CoerceValueMethodName = nameof(Coerce)", $"\n{captionProperty}\n\tstatic object Coerce({valueParameters})\n\t{{\n\t\tvar host = (Host)bindable;\n\t\treturn host.Caption;\n\t}}\n"),
			"Make 'Coerce' static and read the instance from 'bindable'"
		},
		{
			"host that starts with I gets a lowercase i in every culture",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature} => Caption = (string)newValue;\n", declaration: "public partial class IconView : View"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar iconView = (IconView)bindable;\n\t\ticonView.Caption = (string)newValue;\n\t}}\n", declaration: "public partial class IconView : View"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"local name that is taken",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature}\n\t{{\n\t\tvar host = 1;\n\t\tCaption = host.ToString();\n\t}}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host2 = (Host)bindable;\n\t\tvar host = 1;\n\t\thost2.Caption = host.ToString();\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"instance method and this as an argument",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\tvoid Refresh() {{ }}\n\n\tstatic void Register(object item) {{ }}\n\n\t{instanceChangedSignature}\n\t{{\n\t\tRefresh();\n\t\tRegister(this);\n\t}}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n\tvoid Refresh() {{ }}\n\n\tstatic void Register(object item) {{ }}\n\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Refresh();\n\t\tRegister(host);\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"static members and nameof stay as written",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\tstatic int total;\n\n\t{instanceChangedSignature}\n\t{{\n\t\ttotal++;\n\t\tCaption = nameof(Caption);\n\t}}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic int total;\n\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\ttotal++;\n\t\thost.Caption = nameof(Caption);\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"first parameter has another name",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\tvoid OnTextChanged(BindableObject target, object oldValue, object newValue)\n\t{{\n\t\tCaption = (string)newValue;\n\t}}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic void OnTextChanged(BindableObject target, object oldValue, object newValue)\n\t{{\n\t\tvar host = (Host)target;\n\t\thost.Caption = (string)newValue;\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'target'"
		},
		{
			"callback of a base class casts to the base class",
			Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n{captionProperty}\n\tprotected {instanceChangedSignature} => Caption = (string)newValue;\n}}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n{captionProperty}\n\tprotected static {instanceChangedSignature}\n\t{{\n\t\tvar baseView = (BaseView)bindable;\n\t\tbaseView.Caption = (string)newValue;\n\t}}\n}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(MakeStaticAndUseBindableRows))]
	public Task MakeStaticAndUseBindable_ReadsTheInstanceFromTheBindableParameter(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG011:MakeStaticAndUseBindable", title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task MakeStatic_EditsTheDocumentThatDeclaresTheCallback(string cultureName)
	{
		var source = Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), declaration: "public partial class Host : BaseView");
		var fixedSource = Regular($"{changedName} = nameof(OnTextChanged)", declaration: "public partial class Host : BaseView");
		var baseSource = $"{HostHeader}public class BaseView : View\n{{\n\tprotected {instanceChangedSignature} {{ }}\n}}\n";
		var baseFixedSource = $"{HostHeader}public class BaseView : View\n{{\n\tprotected static {instanceChangedSignature} {{ }}\n}}\n";

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG011:MakeStatic", "Make 'OnTextChanged' static", otherDocuments: [("Base.cs", baseSource, baseFixedSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task MakeStatic_FixAll_FixesEveryCallback(string cultureName)
	{
		var source = Regular($"{Arg("MCTSG011", changedName, "nameof(OnTextChanged)")}, {Arg("MCTSG011", "PropertyChangingMethodName", "nameof(OnTextChanging)")}", $"\n\t{instanceChangedSignature} {{ }}\n\n\tvoid OnTextChanging({changedParameters}) {{ }}\n");
		var fixedSource = Regular($"{changedName} = nameof(OnTextChanged), PropertyChangingMethodName = nameof(OnTextChanging)", $"\n\tstatic {instanceChangedSignature} {{ }}\n\n\tstatic void OnTextChanging({changedParameters}) {{ }}\n");

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG011:MakeStatic", expectedTitle: null);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task MakeStaticAndUseBindable_FixAll_FixesEveryCallback(string cultureName)
	{
		var source = Regular($"{Arg("MCTSG011", changedName, "nameof(OnTextChanged)")}, {Arg("MCTSG011", "PropertyChangingMethodName", "nameof(OnTextChanging)")}", $"\n{captionProperty}\n\t{instanceChangedSignature} => Caption = (string)newValue;\n\n\tvoid OnTextChanging({changedParameters}) => Caption = (string)oldValue;\n");
		var fixedSource = Regular($"{changedName} = nameof(OnTextChanged), PropertyChangingMethodName = nameof(OnTextChanging)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Caption = (string)newValue;\n\t}}\n\n\tstatic void OnTextChanging({changedParameters})\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Caption = (string)oldValue;\n\t}}\n");

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG011:MakeStaticAndUseBindable", expectedTitle: null);
	}

	public static TheoryData<string, string> MakeStaticNoFixRows => new()
	{
		{ "base is used", Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature}\n\t{{\n\t\tbase.OnBindingContextChanged();\n\t}}\n") },
		{ "instance of an attached host is used", Attached(Arg("MCTSG011", changedName, "nameof(OnCountChanged)"), $"{captionProperty}\n\tvoid OnCountChanged({changedParameters})\n\t{{\n\t\tCaption = \"x\";\n\t}}\n", declaration: "public partial class Host : View") },
		{ "virtual method", Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\tprotected virtual {instanceChangedSignature} {{ }}\n") },
		{ "called through an instance", Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature} {{ }}\n\n\tvoid Run()\n\t{{\n\t\tthis.OnTextChanged(this, null!, null!);\n\t}}\n") },
		{ "signature does not convert", Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), "\n\tvoid OnTextChanged(string text) { }\n") },
		{ "generic method", Regular(Arg("MCTSG011", changedName, "\"OnTextChanged<int>\""), $"\n\tvoid OnTextChanged<T>({changedParameters}) {{ }}\n") },
		{ "instance field", Regular(Arg("MCTSG011", changedName, "nameof(onChanged)"), "\n\tpublic BindableProperty.BindingPropertyChangedDelegate onChanged = (bindable, oldValue, newValue) => { };\n") },
		{ "callback of a base class that the host's attribute cannot cast to", Attached(Arg("MCTSG011", changedName, "\"Callbacks.OnChanged\""), "", followingTypes: $"\npublic class Callbacks\n{{\n\tpublic string Caption {{ get; set; }} = \"\";\n\n\tpublic void OnChanged({changedParameters}) => Caption = \"x\";\n}}\n") },
		{ "dotted callback of another type that uses its instance", Regular(Arg("MCTSG011", changedName, "\"Callbacks.OnChanged\""), followingTypes: $"\npublic class Callbacks\n{{\n\tpublic string Caption {{ get; set; }} = \"\";\n\n\tpublic void OnChanged({changedParameters}) => Caption = \"x\";\n}}\n") },
	};

	[Theory]
	[CultureMemberData(nameof(MakeStaticNoFixRows))]
	public Task MakeStatic_OffersNoFix(string cultureName, string _, string source) =>
		VerifyCallbackNoFixAsync(cultureName, source);

	public static TheoryData<string, string, string, string> UseDelegateSignatureRows => new()
	{
		{
			"typed values get casts at their uses",
			Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParameters})\n\t{{\n\t\tvar length = ((string)oldValue).Length + ((string)newValue).Length;\n\t}}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"typed bindable becomes BindableObject",
			Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(Host bindable, object oldValue, object newValue)\n\t{\n\t\tbindable.Scale = 2;\n\t}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParameters})\n\t{{\n\t\t((Host)bindable).Scale = 2;\n\t}}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"a cast that is already there is kept",
			Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue) => System.Console.WriteLine((string)newValue);\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParameters}) => System.Console.WriteLine((string)newValue);\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"a nullable parameter keeps its nullability in the cast",
			Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string? oldValue, string? newValue)\n\t{\n\t\tvar isNew = oldValue is null && newValue is not null;\n\t}\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParameters})\n\t{{\n\t\tvar isNew = ((string?)oldValue) is null && ((string?)newValue) is not null;\n\t}}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"missing bindable parameter is added",
			Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(object oldValue, object newValue) { }\n"),
			Regular($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParameters}) {{ }}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"missing bindable parameter of a creator without parameters",
			Regular(Arg("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateDefault)"), "\n\tstatic object CreateDefault() => new object();\n"),
			Regular("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tstatic object CreateDefault(BindableObject bindable) => new object();\n"),
			"Change 'CreateDefault' to the signature of CreateDefaultValueDelegate"
		},
		{
			"return type that is not object becomes object",
			Regular(Arg("MCTSG012", "CoerceValueMethodName", "nameof(Coerce)"), "\n\tstatic int Coerce(BindableObject bindable, object value) => 1;\n"),
			Regular("CoerceValueMethodName = nameof(Coerce)", $"\n\tstatic object Coerce({valueParameters}) => 1;\n"),
			"Change 'Coerce' to the signature of CoerceValueDelegate"
		},
		{
			"typed value of a validate callback",
			Regular(Arg("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string value) => value.Length > 0;\n"),
			Regular("ValidateValueMethodName = nameof(IsValid)", $"\n\tstatic bool IsValid({valueParameters}) => ((string)value).Length > 0;\n"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"string name, attached host",
			Attached(Arg("MCTSG012", changedName, "\"OnCountChanged\""), "\tstatic void OnCountChanged(BindableObject bindable, int oldValue, int newValue)\n\t{\n\t\tvar sum = oldValue + newValue;\n\t}\n"),
			Attached($"{changedName} = \"OnCountChanged\"", $"\tstatic void OnCountChanged({changedParameters})\n\t{{\n\t\tvar sum = ((int)oldValue) + ((int)newValue);\n\t}}\n"),
			"Change 'OnCountChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"callback of another type",
			Regular(Arg("MCTSG012", changedName, "\"Callbacks.OnChanged\""), followingTypes: "\npublic static class Callbacks\n{\n\tpublic static void OnChanged(BindableObject bindable, string oldValue, string newValue) { }\n}\n"),
			Regular($"{changedName} = \"Callbacks.OnChanged\"", followingTypes: $"\npublic static class Callbacks\n{{\n\tpublic static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Change 'OnChanged' to the signature of BindingPropertyChangedDelegate"
		},
	};

	[Theory]
	[CultureMemberData(nameof(UseDelegateSignatureRows))]
	public Task UseDelegateSignature_ChangesTheSignatureAndCastsTheValues(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG012:UseDelegateSignature", title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UseDelegateSignature_FixAll_FixesEveryCallback(string cultureName)
	{
		var source = Regular($"{Arg("MCTSG012", changedName, "nameof(OnTextChanged)")}, {Arg("MCTSG012", "PropertyChangingMethodName", "nameof(OnTextChanging)")}", "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue) { }\n\n\tstatic void OnTextChanging(object oldValue, object newValue) { }\n");
		var fixedSource = Regular($"{changedName} = nameof(OnTextChanged), PropertyChangingMethodName = nameof(OnTextChanging)", $"\n\tstatic void OnTextChanged({changedParameters}) {{ }}\n\n\tstatic void OnTextChanging({changedParameters}) {{ }}\n");

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG012:UseDelegateSignature", expectedTitle: null);
	}

	public static TheoryData<string, string> UseDelegateSignatureNoFixRows => new()
	{
		{ "void instead of bool", Regular(Arg("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), $"\n\tstatic void IsValid({valueParameters}) {{ }}\n") },
		{ "bool instead of void", Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), $"\n\tstatic bool OnTextChanged({changedParameters}) => true;\n") },
		{ "extra parameter", Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), $"\n\tstatic void OnTextChanged({changedParameters}, int extra) {{ }}\n") },
		{ "two parameters missing", Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(object newValue) { }\n") },
		{ "parameter that is assigned", Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\toldValue = newValue;\n\t}\n") },
		{ "ref parameter", Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, ref string oldValue, string newValue) { }\n") },
		{ "another method calls it", Regular(Arg("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue) { }\n\n\tstatic void Run() => OnTextChanged(null!, \"a\", \"b\");\n") },
		{ "instance method", Regular(Arg("MCTSG011", changedName, "nameof(OnTextChanged)"), "\n\tvoid OnTextChanged(string text) { }\n") },
	};

	[Theory]
	[CultureMemberData(nameof(UseDelegateSignatureNoFixRows))]
	public Task UseDelegateSignature_OffersNoFix(string cultureName, string _, string source) =>
		VerifyCallbackNoFixAsync(cultureName, source, equivalenceKey: "MCTSG012:UseDelegateSignature");

	public static TheoryData<string, string, string, string> AddImplementationRows => new()
	{
		{
			"partial void",
			Regular(Arg("MCTSG025", changedName, "nameof(OnChanged)"), $"\n\tstatic partial void OnChanged({changedParameters});\n"),
			Regular($"{changedName} = nameof(OnChanged)", $"\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanged({changedParameters})\n\t{{\n\t}}\n"),
			"Implement 'OnChanged'"
		},
		{
			"partial validate with an accessibility modifier",
			Regular(Arg("MCTSG025", "ValidateValueMethodName", "nameof(IsValid)"), $"\n\tprivate static partial bool IsValid({valueParameters});\n"),
			Regular("ValidateValueMethodName = nameof(IsValid)", $"\n\tprivate static partial bool IsValid({valueParameters});\n\n\tprivate static partial bool IsValid({valueParameters}) => true;\n"),
			"Implement 'IsValid'"
		},
		{
			"partial coerce returns the value",
			Regular(Arg("MCTSG025", "CoerceValueMethodName", "nameof(Coerce)"), $"\n\tprivate static partial object Coerce({valueParameters});\n"),
			Regular("CoerceValueMethodName = nameof(Coerce)", $"\n\tprivate static partial object Coerce({valueParameters});\n\n\tprivate static partial object Coerce({valueParameters}) => value;\n"),
			"Implement 'Coerce'"
		},
		{
			"partial creator returns the default of the property type",
			Regular(Arg("MCTSG025", "DefaultValueCreatorMethodName", "nameof(CreateDefault)"), "\n\tprivate static partial object CreateDefault(BindableObject bindable);\n", propertyType: "int"),
			Regular("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tprivate static partial object CreateDefault(BindableObject bindable);\n\n\tprivate static partial object CreateDefault(BindableObject bindable) => default(int);\n", propertyType: "int"),
			"Implement 'CreateDefault'"
		},
		{
			"attached host, string name",
			Attached(Arg("MCTSG025", changedName, "\"OnCountChanged\""), $"\tstatic partial void OnCountChanged({changedParameters});\n"),
			Attached($"{changedName} = \"OnCountChanged\"", $"\tstatic partial void OnCountChanged({changedParameters});\n\n\tstatic partial void OnCountChanged({changedParameters})\n\t{{\n\t}}\n"),
			"Implement 'OnCountChanged'"
		},
		{
			"comment above the definition is not copied",
			Regular(Arg("MCTSG025", changedName, "nameof(OnChanged)"), $"\n\t/// <summary>Called after a change.</summary>\n\t[System.Obsolete]\n\tstatic partial void OnChanged({changedParameters});\n"),
			Regular($"{changedName} = nameof(OnChanged)", $"\n\t/// <summary>Called after a change.</summary>\n\t[System.Obsolete]\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanged({changedParameters})\n\t{{\n\t}}\n"),
			"Implement 'OnChanged'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(AddImplementationRows))]
	public Task AddImplementation_ImplementsThePartialMethod(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG025:AddImplementation", title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddImplementation_FixAll_ImplementsEveryMethod(string cultureName)
	{
		var source = Regular($"{Arg("MCTSG025", changedName, "nameof(OnChanged)")}, {Arg("MCTSG025", "PropertyChangingMethodName", "nameof(OnChanging)")}", $"\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanging({changedParameters});\n");
		var fixedSource = Regular($"{changedName} = nameof(OnChanged), PropertyChangingMethodName = nameof(OnChanging)", $"\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanged({changedParameters})\n\t{{\n\t}}\n\n\tstatic partial void OnChanging({changedParameters});\n\n\tstatic partial void OnChanging({changedParameters})\n\t{{\n\t}}\n");

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG025:AddImplementation", expectedTitle: null);
	}

	public static TheoryData<string, string> AddImplementationNoFixRows => new()
	{
		{ "conditional method", Regular(Arg("MCTSG025", changedName, "nameof(OnChanged)"), $"\n\t[System.Diagnostics.Conditional(\"DEBUG\")]\n\tstatic void OnChanged({changedParameters}) {{ }}\n") },
	};

	[Theory]
	[CultureMemberData(nameof(AddImplementationNoFixRows))]
	public Task AddImplementation_OffersNoFix(string cultureName, string _, string source) =>
		VerifyCallbackNoFixAsync(cultureName, source, equivalenceKey: "MCTSG025:AddImplementation");

	public static TheoryData<string, string, string, string> MakeInternalRows => new()
	{
		{
			"private method of another type, no modifier",
			Regular(Arg("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: $"\npublic static class Helpers\n{{\n\tstatic void OnChanged({changedParameters}) {{ }}\n}}\n"),
			Regular($"{changedName} = \"Helpers.OnChanged\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' internal"
		},
		{
			"private keyword",
			Regular(Arg("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: $"\npublic static class Helpers\n{{\n\tprivate static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			Regular($"{changedName} = \"Helpers.OnChanged\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' internal"
		},
		{
			"protected method",
			Regular(Arg("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: $"\npublic class Helpers\n{{\n\tprotected static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			Regular($"{changedName} = \"Helpers.OnChanged\"", followingTypes: $"\npublic class Helpers\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' internal"
		},
		{
			"private static callback of a base class",
			Regular(Arg("MCTSG039", changedName, "\"OnChanged\""), declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n\tprivate static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			Regular($"{changedName} = \"OnChanged\"", declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' internal"
		},
		{
			"private static delegate field of a base class",
			Regular(Arg("MCTSG039", changedName, "\"onChanged\""), declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tprivate static readonly BindableProperty.BindingPropertyChangedDelegate onChanged = (bindable, oldValue, newValue) => { };\n}\n"),
			Regular($"{changedName} = \"onChanged\"", declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tinternal static readonly BindableProperty.BindingPropertyChangedDelegate onChanged = (bindable, oldValue, newValue) => { };\n}\n"),
			"Make 'onChanged' internal"
		},
		{
			"private static delegate property of a base class",
			Regular(Arg("MCTSG039", changedName, "\"OnChangedHandler\""), declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tprivate static BindableProperty.BindingPropertyChangedDelegate OnChangedHandler => (bindable, oldValue, newValue) => { };\n}\n"),
			Regular($"{changedName} = \"OnChangedHandler\"", declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tinternal static BindableProperty.BindingPropertyChangedDelegate OnChangedHandler => (bindable, oldValue, newValue) => { };\n}\n"),
			"Make 'OnChangedHandler' internal"
		},
		{
			"changing callback",
			Regular(Arg("MCTSG039", "PropertyChangingMethodName", "\"Helpers.OnChanging\""), followingTypes: $"\npublic static class Helpers\n{{\n\tstatic void OnChanging({changedParameters}) {{ }}\n}}\n"),
			Regular("PropertyChangingMethodName = \"Helpers.OnChanging\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static void OnChanging({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanging' internal"
		},
		{
			"validate callback",
			Regular(Arg("MCTSG039", "ValidateValueMethodName", "\"Helpers.IsValid\""), followingTypes: $"\npublic static class Helpers\n{{\n\tstatic bool IsValid({valueParameters}) => true;\n}}\n"),
			Regular("ValidateValueMethodName = \"Helpers.IsValid\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static bool IsValid({valueParameters}) => true;\n}}\n"),
			"Make 'IsValid' internal"
		},
		{
			"coerce callback",
			Regular(Arg("MCTSG039", "CoerceValueMethodName", "\"Helpers.Coerce\""), followingTypes: $"\npublic static class Helpers\n{{\n\tstatic object Coerce({valueParameters}) => value;\n}}\n"),
			Regular("CoerceValueMethodName = \"Helpers.Coerce\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static object Coerce({valueParameters}) => value;\n}}\n"),
			"Make 'Coerce' internal"
		},
		{
			"creator callback",
			Regular(Arg("MCTSG039", "DefaultValueCreatorMethodName", "\"Helpers.CreateDefault\""), followingTypes: "\npublic static class Helpers\n{\n\tstatic object CreateDefault(BindableObject bindable) => new object();\n}\n"),
			Regular("DefaultValueCreatorMethodName = \"Helpers.CreateDefault\"", followingTypes: "\npublic static class Helpers\n{\n\tinternal static object CreateDefault(BindableObject bindable) => new object();\n}\n"),
			"Make 'CreateDefault' internal"
		},
		{
			"attached host",
			Attached(Arg("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: $"\npublic static class Helpers\n{{\n\tstatic void OnChanged({changedParameters}) {{ }}\n}}\n"),
			Attached($"{changedName} = \"Helpers.OnChanged\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' internal"
		},
	};

	[Theory]
	[CultureMemberData(nameof(MakeInternalRows))]
	public Task MakeInternal_MakesTheCallbackInternal(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG039:MakeInternal", title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task MakeInternal_FixAll_FixesEveryCallbackInEveryDocument(string cultureName)
	{
		var source = Regular(Arg("MCTSG039", changedName, "\"Helpers.OnChanged\""));
		var fixedSource = Regular($"{changedName} = \"Helpers.OnChanged\"");
		var helpersSource = $"{HostHeader}public static class Helpers\n{{\n\tstatic void OnChanged({changedParameters}) {{ }}\n}}\n";
		var helpersFixedSource = $"{HostHeader}public static class Helpers\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n";
		var otherSource = Attached(Arg("MCTSG039", "CoerceValueMethodName", "\"Others.Coerce\""), declaration: "public static partial class Other").Replace("\"Count\"", "\"Level\"", StringComparison.Ordinal) + $"\npublic static class Others\n{{\n\tstatic object Coerce({valueParameters}) => value;\n}}\n";
		var otherFixedSource = Attached("CoerceValueMethodName = \"Others.Coerce\"", declaration: "public static partial class Other").Replace("\"Count\"", "\"Level\"", StringComparison.Ordinal) + $"\npublic static class Others\n{{\n\tinternal static object Coerce({valueParameters}) => value;\n}}\n";

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG039:MakeInternal", expectedTitle: null, otherDocuments: [("Helpers.cs", helpersSource, helpersFixedSource), ("Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string, string> MakeInternalNoFixRows => new()
	{
		{ "callback of a type from another assembly", Regular(Arg("MCTSG039", "ValidateValueMethodName", "\"System.Delegate.CombineImpl\"")) },
		{ "instance method", Regular(Arg("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: $"\npublic class Helpers\n{{\n\tvoid OnChanged({changedParameters}) {{ }}\n}}\n") },
		{ "delegate field that shares its declaration with another field", Regular(Arg("MCTSG039", changedName, "\"first\""), declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tprivate static readonly BindableProperty.BindingPropertyChangedDelegate first = (bindable, oldValue, newValue) => { }, second = (bindable, oldValue, newValue) => { };\n}\n") },
		{ "signature does not convert", Regular(Arg("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: "\npublic static class Helpers\n{\n\tstatic void OnChanged(string text) { }\n}\n") },
	};

	[Theory]
	[CultureMemberData(nameof(MakeInternalNoFixRows))]
	public Task MakeInternal_OffersNoFix(string cultureName, string _, string source) =>
		VerifyCallbackNoFixAsync(cultureName, source, equivalenceKey: "MCTSG039:MakeInternal");
}