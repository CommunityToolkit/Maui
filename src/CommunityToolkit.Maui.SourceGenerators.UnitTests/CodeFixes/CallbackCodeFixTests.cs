using System.Collections.Immutable;
using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Testing;
using Xunit;
using static CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes.CodeFixTestHelper;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

public class CallbackCodeFixTests
{
	const string changedParameters = "BindableObject bindable, object oldValue, object newValue";
	const string valueParameters = "BindableObject bindable, object value";
	const string changedParametersWithObjectNames = "BindableObject bindable, object oldValueObject, object newValueObject";
	const string observableCollectionType = "System.Collections.ObjectModel.ObservableCollection<string>";
	const string changedTitle = "Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate";

	static string CreateRegularHost(string argument, string members = "", string propertyType = "string", string declaration = "public partial class Host : View", string followingTypes = "") =>
		$"{HostHeader}{declaration}\n{{\n\t[BindableProperty({argument})]\n\tpublic partial {propertyType} Text {{ get; set; }}\n{members}}}\n{followingTypes}";

	static string CreateHostWithMauiUsings(string argument, string members) =>
		$"{HostHeader.Replace("namespace Shared;", "using Microsoft.Maui;\nusing Microsoft.Maui.Graphics;\n\nnamespace Shared;", StringComparison.Ordinal)}public partial class Host : View\n{{\n\t[BindableProperty({argument})]\n\tpublic partial string Text {{ get; set; }}\n{members}}}\n";

	static string CreateAttachedHost(string argument, string members = "", string followingTypes = "", string declaration = "public static partial class Host") =>
		$"{HostHeader}[AttachedBindableProperty<int>(\"Count\", {argument})]\n{declaration}\n{{\n{members}}}\n{followingTypes}";

	// The generators write the developer's mistake into their output, such as a call to a callback that is not static, so the source has compiler errors that no markup can reach.
	static Task VerifyCallbackFixAsync(string cultureName, string source, string fixedSource, string equivalenceKey, string? expectedTitle, IReadOnlyList<(string Path, string Source, string FixedSource)>? otherDocuments = null) =>
		VerifyFixAsync<CallbackCodeFixProvider>(cultureName, source, fixedSource, equivalenceKey, expectedTitle, otherDocuments: otherDocuments, hasGeneratedCodeErrors: true);

	static Task VerifyCallbackNoFixAsync(string cultureName, string source, string? equivalenceKey = null) =>
		VerifyNoFixAsync<CallbackCodeFixProvider>(cultureName, source, equivalenceKey: equivalenceKey, hasGeneratedCodeErrors: true);

	static string MarkDiagnostic(string id, string argument) => $"{{|{id}:{argument}|}}";

	public static TheoryData<string, string, string, string> GenerateMethodRows => new()
	{
		{
			"changed, regular property",
			CreateRegularHost(MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnTextChangd\"")),
			CreateRegularHost("PropertyChangedMethodName = nameof(OnTextChangd)", $"\n\tprivate static void OnTextChangd({changedParameters})\n\t{{\n\t}}\n"),
			"Generate method 'OnTextChangd'"
		},
		{
			"changing, regular property",
			CreateRegularHost(MarkDiagnostic("MCTSG010", "PropertyChangingMethodName = \"OnTextChanging\"")),
			CreateRegularHost("PropertyChangingMethodName = nameof(OnTextChanging)", $"\n\tprivate static void OnTextChanging({changedParameters})\n\t{{\n\t}}\n"),
			"Generate method 'OnTextChanging'"
		},
		{
			"validate keeps accepting every value",
			CreateRegularHost(MarkDiagnostic("MCTSG010", "ValidateValueMethodName = \"IsValid\"")),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", $"\n\tprivate static bool IsValid({valueParameters}) => true;\n"),
			"Generate method 'IsValid'"
		},
		{
			"coerce keeps the value",
			CreateRegularHost(MarkDiagnostic("MCTSG010", "CoerceValueMethodName = \"Coerce\"")),
			CreateRegularHost("CoerceValueMethodName = nameof(Coerce)", $"\n\tprivate static object Coerce({valueParameters}) => value;\n"),
			"Generate method 'Coerce'"
		},
		{
			"creator of a reference type returns null",
			CreateRegularHost(MarkDiagnostic("MCTSG010", "DefaultValueCreatorMethodName = \"CreateDefault\"")),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tprivate static object CreateDefault(BindableObject bindable) => null!;\n"),
			"Generate method 'CreateDefault'"
		},
		{
			"creator of a value type returns its default",
			CreateRegularHost(MarkDiagnostic("MCTSG010", "DefaultValueCreatorMethodName = \"CreateDefault\""), propertyType: "int"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tprivate static object CreateDefault(BindableObject bindable) => default(int);\n", propertyType: "int"),
			"Generate method 'CreateDefault'"
		},
		{
			"creator of a nullable value type suppresses the maybe-null state",
			CreateRegularHost(MarkDiagnostic("MCTSG010", "DefaultValueCreatorMethodName = \"CreateDefault\""), propertyType: "int?"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tprivate static object CreateDefault(BindableObject bindable) => default(int?)!;\n", propertyType: "int?"),
			"Generate method 'CreateDefault'"
		},
		{
			"changed, attached host",
			CreateAttachedHost(MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnCountChanged\"")),
			CreateAttachedHost("PropertyChangedMethodName = nameof(OnCountChanged)", $"    private static void OnCountChanged({changedParameters})\n    {{\n    }}\n"),
			"Generate method 'OnCountChanged'"
		},
		{
			"creator, attached host takes the attribute's type argument",
			CreateAttachedHost(MarkDiagnostic("MCTSG010", "DefaultValueCreatorMethodName = \"CreateDefault\"")),
			CreateAttachedHost("DefaultValueCreatorMethodName = nameof(CreateDefault)", "    private static object CreateDefault(BindableObject bindable) => default(int);\n"),
			"Generate method 'CreateDefault'"
		},
		{
			"creator, nullable attached value type returns the nullable default",
			CreateAttachedHost($"IsNullable = true, {MarkDiagnostic("MCTSG010", "DefaultValueCreatorMethodName = \"CreateDefault\"")}"),
			CreateAttachedHost("IsNullable = true, DefaultValueCreatorMethodName = nameof(CreateDefault)", "    private static object CreateDefault(BindableObject bindable) => default(int?)!;\n"),
			"Generate method 'CreateDefault'"
		},
		{
			"name with an I and a lowercase i",
			CreateRegularHost(MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnIconChanged\"")),
			CreateRegularHost("PropertyChangedMethodName = nameof(OnIconChanged)", $"\n\tprivate static void OnIconChanged({changedParameters})\n\t{{\n\t}}\n"),
			"Generate method 'OnIconChanged'"
		},
		{
			"another member follows",
			CreateRegularHost(MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnTextChangd\""), "\n\t// keep this comment\n\tint count;\n"),
			CreateRegularHost("PropertyChangedMethodName = nameof(OnTextChangd)", $"\n\t// keep this comment\n\tint count;\n\n\tprivate static void OnTextChangd({changedParameters})\n\t{{\n\t}}\n"),
			"Generate method 'OnTextChangd'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(GenerateMethodRows))]
	public Task GenerateMethod_AddsAStaticMethodAndCallsItWithNameof(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG010:GenerateMethod", title);

	public static TheoryData<string, string> GenerateMethodNoFixRows => new()
	{
		{ "dotted name", CreateRegularHost(MarkDiagnostic("MCTSG010", "CoerceValueMethodName = \"Missing.Coerce\""), followingTypes: "\npublic static class Missing\n{\n}\n") },
		{ "text that is not a name", CreateRegularHost(MarkDiagnostic("MCTSG010", "ValidateValueMethodName = \"Not valid(\"")) },
		{ "expression", CreateRegularHost(MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"(bindable, oldValue, newValue) => Missing<int>(newValue)\"")) },
		{ "constant expression, not a literal", CreateRegularHost(MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnText\" + \"Changd\"")) },
		{ "constant, not a literal", CreateRegularHost(MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = Names.Missing"), followingTypes: "\npublic static class Names\n{\n\tpublic const string Missing = \"Missing\";\n}\n") },
		{ "type without braces", $"{HostHeader}[AttachedBindableProperty<int>(\"Count\", {MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnCountChanged\"")})]\npublic static partial class Host;\n" },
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
		var source = CreateRegularHost($"{MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnTextChangd\"")}, {MarkDiagnostic("MCTSG010", "PropertyChangingMethodName = \"OnTextChanging\"")}");
		var fixedSource = CreateRegularHost(
			"PropertyChangedMethodName = nameof(OnTextChangd), PropertyChangingMethodName = nameof(OnTextChanging)",
			$"\n\tprivate static void OnTextChangd({changedParameters})\n\t{{\n\t}}\n\n\tprivate static void OnTextChanging({changedParameters})\n\t{{\n\t}}\n");

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG010:GenerateMethod", expectedTitle: null);
	}

	static string CreateHostWithTwoProperties(string firstArgument, string secondArgument, string members = "") =>
		$"{HostHeader}public partial class Host : View\n{{\n\t[BindableProperty({firstArgument})]\n\tpublic partial double FirstSize {{ get; set; }}\n\n\t[BindableProperty({secondArgument})]\n\tpublic partial double SecondSize {{ get; set; }}\n{members}}}\n";

	static string CreatePartialHostPart(string declaration, string argument, string propertyName, string members = "") =>
		$"{HostHeader}{declaration}\n{{\n\t[BindableProperty({argument})]\n\tpublic partial double {propertyName} {{ get; set; }}\n{members}}}\n";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task GenerateMethod_FixAll_AddsOneMethodForPropertiesThatNameTheSameMethod(string cultureName)
	{
		var source = CreateHostWithTwoProperties(MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""), MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""));
		var method = $"\n\tprivate static void OnSizeChanged({changedParameters})\n\t{{\n\t}}\n";
		var fixedSource = CreateHostWithTwoProperties("PropertyChangedMethodName = nameof(OnSizeChanged)", "PropertyChangedMethodName = \"OnSizeChanged\"", method);
		var batchFixedSource = CreateHostWithTwoProperties("PropertyChangedMethodName = nameof(OnSizeChanged)", "PropertyChangedMethodName = nameof(OnSizeChanged)", method);

		AssertSourcesBuildCleanly(cultureName, [new UserSourceFile("Test0.cs", batchFixedSource)]);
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
		var firstSource = CreatePartialHostPart(declaration, MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""), "FirstSize");
		var secondSource = CreatePartialHostPart(otherDeclaration, MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""), "SecondSize");
		var firstFixedSource = CreatePartialHostPart(declaration, "PropertyChangedMethodName = nameof(OnSizeChanged)", "FirstSize", method);
		var secondUnfixedSource = CreatePartialHostPart(otherDeclaration, "PropertyChangedMethodName = \"OnSizeChanged\"", "SecondSize");
		var secondBatchFixedSource = CreatePartialHostPart(otherDeclaration, "PropertyChangedMethodName = nameof(OnSizeChanged)", "SecondSize");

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

		AssertSourcesBuildCleanly(cultureName, [new UserSourceFile(firstPath, firstFixedSource), new UserSourceFile(secondPath, secondBatchFixedSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public async Task GenerateMethod_FixAllInContainingMember_AddsTheMethodWithTheFixedProperty(string cultureName)
	{
		var source = CreateHostWithTwoProperties(MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""), MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""));
		var method = $"\n\tprivate static void OnSizeChanged({changedParameters})\n\t{{\n\t}}\n";
		var fixedSource = CreateHostWithTwoProperties("PropertyChangedMethodName = nameof(OnSizeChanged)", "PropertyChangedMethodName = \"OnSizeChanged\"", method);
		var containingMemberFixedSource = CreateHostWithTwoProperties("PropertyChangedMethodName = \"OnSizeChanged\"", "PropertyChangedMethodName = nameof(OnSizeChanged)", method);

		var test = new BindablePropertyCodeFixTest<ContainingScopeCodeFixProvider<ContainingMemberScope>>(cultureName)
		{
			TestCode = source,
			FixedCode = fixedSource,
			BatchFixedCode = containingMemberFixedSource,
			CodeActionEquivalenceKey = "MCTSG010:GenerateMethod",
			CompilerDiagnostics = CompilerDiagnostics.None,
			CodeFixTestBehaviors = CodeFixTestBehaviors.SkipFixAllInProjectCheck | CodeFixTestBehaviors.SkipFixAllInSolutionCheck,
		};
		test.FixedState.MarkupHandling = MarkupMode.Allow;
		test.BatchFixedState.MarkupHandling = MarkupMode.Allow;
		await test.RunInCultureAsync(TestContext.Current.CancellationToken);
		AssertSourcesBuildCleanly(cultureName, [new UserSourceFile("Test0.cs", containingMemberFixedSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public async Task GenerateMethod_FixAllInContainingType_AddsOneMethodToAPartialTypeSplitOverTwoDocuments(string cultureName)
	{
		const string firstPath = "/0/Test0.cs";
		const string secondPath = "/0/Test1.cs";
		const string declaration = "public partial class Host : View";
		const string otherDeclaration = "public partial class Host";
		var method = $"\n\tprivate static void OnSizeChanged({changedParameters})\n\t{{\n\t}}\n";
		var firstSource = CreatePartialHostPart(declaration, MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""), "FirstSize");
		var secondSource = CreatePartialHostPart(otherDeclaration, MarkDiagnostic("MCTSG010", "PropertyChangedMethodName = \"OnSizeChanged\""), "SecondSize");
		var firstFixedSource = CreatePartialHostPart(declaration, "PropertyChangedMethodName = nameof(OnSizeChanged)", "FirstSize", method);
		var secondUnfixedSource = CreatePartialHostPart(otherDeclaration, "PropertyChangedMethodName = \"OnSizeChanged\"", "SecondSize");
		var secondBatchFixedSource = CreatePartialHostPart(otherDeclaration, "PropertyChangedMethodName = nameof(OnSizeChanged)", "SecondSize");

		var test = new BindablePropertyCodeFixTest<ContainingScopeCodeFixProvider<ContainingTypeScope>>(cultureName)
		{
			CodeActionEquivalenceKey = "MCTSG010:GenerateMethod",
			CompilerDiagnostics = CompilerDiagnostics.None,
			CodeFixTestBehaviors = CodeFixTestBehaviors.SkipFixAllInProjectCheck | CodeFixTestBehaviors.SkipFixAllInSolutionCheck,
		};
		test.TestState.Sources.Add((firstPath, firstSource));
		test.TestState.Sources.Add((secondPath, secondSource));
		test.FixedState.Sources.Add((firstPath, firstFixedSource));
		test.FixedState.Sources.Add((secondPath, secondUnfixedSource));
		test.BatchFixedState.Sources.Add((firstPath, firstFixedSource));
		test.BatchFixedState.Sources.Add((secondPath, secondBatchFixedSource));
		test.FixedState.MarkupHandling = MarkupMode.Allow;
		test.BatchFixedState.MarkupHandling = MarkupMode.Allow;
		await test.RunInCultureAsync(TestContext.Current.CancellationToken);

		AssertSourcesBuildCleanly(cultureName, [new UserSourceFile(firstPath, firstFixedSource), new UserSourceFile(secondPath, secondBatchFixedSource)]);
	}

	public interface IContainingScope
	{
		static abstract FixAllScope Scope { get; }
	}

	public sealed class ContainingMemberScope : IContainingScope
	{
		public static FixAllScope Scope => FixAllScope.ContainingMember;
	}

	public sealed class ContainingTypeScope : IContainingScope
	{
		public static FixAllScope Scope => FixAllScope.ContainingType;
	}

	// The test harness only runs the document, project and solution scopes, so this provider asks the real one to fix a containing member or type.
	public sealed class ContainingScopeCodeFixProvider<TScope> : CodeFixProvider where TScope : IContainingScope
	{
		readonly CallbackCodeFixProvider inner = new();

		public override ImmutableArray<string> FixableDiagnosticIds => inner.FixableDiagnosticIds;

		public override Task RegisterCodeFixesAsync(CodeFixContext context) => inner.RegisterCodeFixesAsync(context);

		public override FixAllProvider GetFixAllProvider() => new ContainingScopeFixAllProvider(inner, TScope.Scope);
	}

	sealed class ContainingScopeFixAllProvider(CallbackCodeFixProvider inner, FixAllScope scope) : FixAllProvider
	{
		public override async Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
		{
			var document = fixAllContext.Document ?? throw new InvalidOperationException("The harness fixes one document at a time.");
			var documentDiagnostics = await fixAllContext.GetDocumentDiagnosticsAsync(document).ConfigureAwait(false);
			var lastDiagnostic = documentDiagnostics.OrderBy(static diagnostic => diagnostic.Location.SourceSpan.Start).Last();
			var scopeContext = new FixAllContext(document, lastDiagnostic.Location.SourceSpan, inner, scope, fixAllContext.CodeActionEquivalenceKey, fixAllContext.DiagnosticIds, new ForwardingDiagnosticProvider(fixAllContext), fixAllContext.CancellationToken);
			return await inner.GetFixAllProvider()!.GetFixAsync(scopeContext).ConfigureAwait(false);
		}
	}

	sealed class ForwardingDiagnosticProvider(FixAllContext original) : FixAllContext.DiagnosticProvider
	{
		static async Task<IEnumerable<Diagnostic>> ToEnumerableAsync(Task<ImmutableArray<Diagnostic>> diagnosticsTask) => await diagnosticsTask.ConfigureAwait(false);

		public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) => ToEnumerableAsync(original.GetAllDiagnosticsAsync(project));

		public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken) => ToEnumerableAsync(original.GetDocumentDiagnosticsAsync(document));

		public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) => ToEnumerableAsync(original.GetProjectDiagnosticsAsync(project));
	}

	static string CreateMarkedArgument(string id, string name, string value) => MarkDiagnostic(id, $"{name} = {value}");

	const string changedName = "PropertyChangedMethodName";
	const string instanceChangedSignature = $"void OnTextChanged({changedParameters})";
	const string colorProperty = "\tpublic Color Color { get; set; } = Colors.Red;\n";
	const string captionProperty = "\tpublic string Caption { get; set; } = \"\";\n";

	public static TheoryData<string, string, string, string> MakeStaticRows => new()
	{
		{
			"block body that uses no instance",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature} {{ }}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic {instanceChangedSignature} {{ }}\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"with expression on a value that is no instance member",
			CreateHostWithMauiUsings(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature}\n\t{{\n\t\tvar cleared = ((Thickness)newValue) with {{ Left = 0 }};\n\t}}\n"),
			CreateHostWithMauiUsings($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar cleared = ((Thickness)newValue) with {{ Left = 0 }};\n\t}}\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"private keyword kept in front",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\tprivate {instanceChangedSignature} {{ }}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tprivate static {instanceChangedSignature} {{ }}\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"expression body, string name stays a string",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "\"OnTextChanged\""), $"\n\t{instanceChangedSignature} => System.Console.WriteLine(newValue);\n"),
			CreateRegularHost($"{changedName} = \"OnTextChanged\"", $"\n\tstatic {instanceChangedSignature} => System.Console.WriteLine(newValue);\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"attribute on the method is kept",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t[System.Obsolete]\n\t{instanceChangedSignature} {{ }}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\t[System.Obsolete]\n\tstatic {instanceChangedSignature} {{ }}\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"validate callback",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", "ValidateValueMethodName", "nameof(IsValid)"), $"\n\tbool IsValid({valueParameters}) => true;\n"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", $"\n\tstatic bool IsValid({valueParameters}) => true;\n"),
			"Make 'IsValid' static"
		},
		{
			"coerce callback",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", "CoerceValueMethodName", "nameof(Coerce)"), $"\n\tobject Coerce({valueParameters}) => value;\n"),
			CreateRegularHost("CoerceValueMethodName = nameof(Coerce)", $"\n\tstatic object Coerce({valueParameters}) => value;\n"),
			"Make 'Coerce' static"
		},
		{
			"creator callback",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", "DefaultValueCreatorMethodName", "nameof(CreateDefault)"), "\n\tobject CreateDefault(BindableObject bindable) => new object();\n"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tstatic object CreateDefault(BindableObject bindable) => new object();\n"),
			"Make 'CreateDefault' static"
		},
		{
			"attached host",
			CreateAttachedHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnCountChanged)"), $"\tvoid OnCountChanged({changedParameters}) {{ }}\n", declaration: "public partial class Host : View"),
			CreateAttachedHost($"{changedName} = nameof(OnCountChanged)", $"\tstatic void OnCountChanged({changedParameters}) {{ }}\n", declaration: "public partial class Host : View"),
			"Make 'OnCountChanged' static"
		},
		{
			"callback of a base class",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n\tprotected {instanceChangedSignature} {{ }}\n}}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n\tprotected static {instanceChangedSignature} {{ }}\n}}\n"),
			"Make 'OnTextChanged' static"
		},
		{
			"dotted callback of another type",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "\"Callbacks.OnChanged\""), followingTypes: $"\npublic class Callbacks\n{{\n\tpublic void OnChanged({changedParameters}) {{ }}\n}}\n"),
			CreateRegularHost($"{changedName} = \"Callbacks.OnChanged\"", followingTypes: $"\npublic class Callbacks\n{{\n\tpublic static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' static"
		},
		{
			"enum member that shares its name with a property is not an instance use",
			CreateHostWithMauiUsings(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature}\n\t{{\n\t\tvar direction = FlowDirection.RightToLeft;\n\t}}\n"),
			CreateHostWithMauiUsings($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar direction = FlowDirection.RightToLeft;\n\t}}\n"),
			"Make 'OnTextChanged' static"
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
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature}\n\t{{\n\t\tCaption = (string)newValue;\n\t}}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Caption = (string)newValue;\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"this is replaced",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature}\n\t{{\n\t\tthis.Caption = (string)newValue;\n\t}}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Caption = (string)newValue;\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"block body on one line",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature} {{ Caption = (string)newValue; }}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature} {{ var host = (Host)bindable; host.Caption = (string)newValue; }}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"expression body in a block-scoped namespace indented with spaces",
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared\n{\n    public partial class Host : View\n    {\n        [BindableProperty({|MCTSG011:PropertyChangedMethodName = nameof(OnTextChanged)|})]\n        public partial string Text { get; set; }\n\n        public string Caption { get; set; } = \"\";\n\n        void OnTextChanged(BindableObject bindable, object oldValue, object newValue) => Caption = (string)newValue;\n    }\n}\n",
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared\n{\n    public partial class Host : View\n    {\n        [BindableProperty(PropertyChangedMethodName = nameof(OnTextChanged))]\n        public partial string Text { get; set; }\n\n        public string Caption { get; set; } = \"\";\n\n        static void OnTextChanged(BindableObject bindable, object oldValue, object newValue)\n        {\n            var host = (Host)bindable;\n            host.Caption = (string)newValue;\n        }\n    }\n}\n",
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"expression body becomes a block",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature} => Caption = (string)newValue;\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Caption = (string)newValue;\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"expression body that returns a value",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", "CoerceValueMethodName", "nameof(Coerce)"), $"\n{captionProperty}\n\tobject Coerce({valueParameters}) => Caption;\n"),
			CreateRegularHost("CoerceValueMethodName = nameof(Coerce)", $"\n{captionProperty}\n\tstatic object Coerce({valueParameters})\n\t{{\n\t\tvar host = (Host)bindable;\n\t\treturn host.Caption;\n\t}}\n"),
			"Make 'Coerce' static and read the instance from 'bindable'"
		},
		{
			"host that starts with I gets a lowercase i in every culture",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature} => Caption = (string)newValue;\n", declaration: "public partial class IconView : View"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar iconView = (IconView)bindable;\n\t\ticonView.Caption = (string)newValue;\n\t}}\n", declaration: "public partial class IconView : View"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"host named like a keyword gets a local with an @ prefix",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature} => Caption = (string)newValue;\n", declaration: "public partial class Switch : View"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar @switch = (Switch)bindable;\n\t\t@switch.Caption = (string)newValue;\n\t}}\n", declaration: "public partial class Switch : View"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"local name that is taken",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature}\n\t{{\n\t\tvar host = 1;\n\t\tCaption = host.ToString();\n\t}}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host2 = (Host)bindable;\n\t\tvar host = 1;\n\t\thost2.Caption = host.ToString();\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"instance method and this as an argument",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\tvoid Refresh() {{ }}\n\n\tstatic void Register(object item) {{ }}\n\n\t{instanceChangedSignature}\n\t{{\n\t\tRefresh();\n\t\tRegister(this);\n\t}}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tvoid Refresh() {{ }}\n\n\tstatic void Register(object item) {{ }}\n\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Refresh();\n\t\tRegister(host);\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"static members and nameof stay as written",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\tstatic int total;\n\n\t{instanceChangedSignature}\n\t{{\n\t\ttotal++;\n\t\tCaption = nameof(Caption);\n\t}}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic int total;\n\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\ttotal++;\n\t\thost.Caption = nameof(Caption);\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"first parameter has another name",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\tvoid OnTextChanged(BindableObject target, object oldValue, object newValue)\n\t{{\n\t\tCaption = (string)newValue;\n\t}}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n{captionProperty}\n\tstatic void OnTextChanged(BindableObject target, object oldValue, object newValue)\n\t{{\n\t\tvar host = (Host)target;\n\t\thost.Caption = (string)newValue;\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'target'"
		},
		{
			"callback of a base class casts to the base class",
			CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n{captionProperty}\n\tprotected {instanceChangedSignature} => Caption = (string)newValue;\n}}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n{captionProperty}\n\tprotected static {instanceChangedSignature}\n\t{{\n\t\tvar baseView = (BaseView)bindable;\n\t\tbaseView.Caption = (string)newValue;\n\t}}\n}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"with expression keeps the names of its initializer and qualifies the instance",
			CreateHostWithMauiUsings(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature}\n\t{{\n\t\tMargin = Margin with {{ Left = WidthRequest }};\n\t}}\n"),
			CreateHostWithMauiUsings($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Margin = host.Margin with {{ Left = host.WidthRequest }};\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"first name of an extended property pattern path stays as written",
			CreateHostWithMauiUsings(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature}\n\t{{\n\t\tif (newValue is Label {{ Margin.Left: > 0 }})\n\t\t{{\n\t\t\tScale = 2;\n\t\t}}\n\t}}\n"),
			CreateHostWithMauiUsings($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\tif (newValue is Label {{ Margin.Left: > 0 }})\n\t\t{{\n\t\t\thost.Scale = 2;\n\t\t}}\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"enum member that shares its name with a property stays as written",
			CreateHostWithMauiUsings(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature}\n\t{{\n\t\tFlowDirection = FlowDirection.RightToLeft;\n\t}}\n"),
			CreateHostWithMauiUsings($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.FlowDirection = FlowDirection.RightToLeft;\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"static method of a type that shares its name with a property stays as written",
			CreateHostWithMauiUsings(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{colorProperty}\n\t{instanceChangedSignature}\n\t{{\n\t\tColor = Color.FromArgb(\"#FF0000\");\n\t}}\n"),
			CreateHostWithMauiUsings($"{changedName} = nameof(OnTextChanged)", $"\n{colorProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Color = Color.FromArgb(\"#FF0000\");\n\t}}\n"),
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"instance method of a property that shares its name with its type is rewritten",
			CreateHostWithMauiUsings(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{colorProperty}\n\t{instanceChangedSignature}\n\t{{\n\t\tColor = Color.WithAlpha(0.5f);\n\t}}\n"),
			CreateHostWithMauiUsings($"{changedName} = nameof(OnTextChanged)", $"\n{colorProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Color = host.Color.WithAlpha(0.5f);\n\t}}\n"),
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
		var source = CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), declaration: "public partial class Host : BaseView");
		var fixedSource = CreateRegularHost($"{changedName} = nameof(OnTextChanged)", declaration: "public partial class Host : BaseView");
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
		var source = CreateRegularHost($"{CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)")}, {CreateMarkedArgument("MCTSG011", "PropertyChangingMethodName", "nameof(OnTextChanging)")}", $"\n\t{instanceChangedSignature} {{ }}\n\n\tvoid OnTextChanging({changedParameters}) {{ }}\n");
		var fixedSource = CreateRegularHost($"{changedName} = nameof(OnTextChanged), PropertyChangingMethodName = nameof(OnTextChanging)", $"\n\tstatic {instanceChangedSignature} {{ }}\n\n\tstatic void OnTextChanging({changedParameters}) {{ }}\n");

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG011:MakeStatic", expectedTitle: null);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task MakeStaticAndUseBindable_FixAll_FixesEveryCallback(string cultureName)
	{
		var source = CreateRegularHost($"{CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)")}, {CreateMarkedArgument("MCTSG011", "PropertyChangingMethodName", "nameof(OnTextChanging)")}", $"\n{captionProperty}\n\t{instanceChangedSignature} => Caption = (string)newValue;\n\n\tvoid OnTextChanging({changedParameters}) => Caption = (string)oldValue;\n");
		var fixedSource = CreateRegularHost($"{changedName} = nameof(OnTextChanged), PropertyChangingMethodName = nameof(OnTextChanging)", $"\n{captionProperty}\n\tstatic {instanceChangedSignature}\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Caption = (string)newValue;\n\t}}\n\n\tstatic void OnTextChanging({changedParameters})\n\t{{\n\t\tvar host = (Host)bindable;\n\t\thost.Caption = (string)oldValue;\n\t}}\n");

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG011:MakeStaticAndUseBindable", expectedTitle: null);
	}

	public static TheoryData<string, string> MakeStaticNoFixRows => new()
	{
		{ "base is used", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature}\n\t{{\n\t\tbase.OnBindingContextChanged();\n\t}}\n") },
		{ "instance of an attached host is used", CreateAttachedHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnCountChanged)"), $"{captionProperty}\n\tvoid OnCountChanged({changedParameters})\n\t{{\n\t\tCaption = \"x\";\n\t}}\n", declaration: "public partial class Host : View") },
		{ "virtual method", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\tprotected virtual {instanceChangedSignature} {{ }}\n") },
		{ "called through an instance", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature} {{ }}\n\n\tvoid Run()\n\t{{\n\t\tthis.OnTextChanged(this, null!, null!);\n\t}}\n") },
		{ "signature does not convert", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), "\n\tvoid OnTextChanged(string text) { }\n") },
		{ "generic method", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "\"OnTextChanged<int>\""), $"\n\tvoid OnTextChanged<T>({changedParameters}) {{ }}\n") },
		{ "instance field", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(onChanged)"), "\n\tpublic BindableProperty.BindingPropertyChangedDelegate onChanged = (bindable, oldValue, newValue) => { };\n") },
		{ "callback of a base class that the host's attribute cannot cast to", CreateAttachedHost(CreateMarkedArgument("MCTSG011", changedName, "\"Callbacks.OnChanged\""), "", followingTypes: $"\npublic class Callbacks\n{{\n\tpublic string Caption {{ get; set; }} = \"\";\n\n\tpublic void OnChanged({changedParameters}) => Caption = \"x\";\n}}\n") },
		{ "dotted callback of another type that uses its instance", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "\"Callbacks.OnChanged\""), followingTypes: $"\npublic class Callbacks\n{{\n\tpublic string Caption {{ get; set; }} = \"\";\n\n\tpublic void OnChanged({changedParameters}) => Caption = \"x\";\n}}\n") },
		{ "#if around the expression of an expression body that uses the instance", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature} =>\n#if ANDROID\n\t\tCaption = \"android\";\n#else\n\t\tCaption = (string)newValue;\n#endif\n") },
	};

	[Theory]
	[CultureMemberData(nameof(MakeStaticNoFixRows))]
	public Task MakeStatic_OffersNoFix(string cultureName, string _, string source) =>
		VerifyCallbackNoFixAsync(cultureName, source);

	public static TheoryData<string, string> MakeStaticAndUseBindableNoFixRows => new()
	{
		{ "block body that uses no instance", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n\t{instanceChangedSignature}\n\t{{\n\t\tSystem.Console.WriteLine(newValue);\n\t}}\n") },
		{ "instance member used only inside nameof", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), $"\n{captionProperty}\n\t{instanceChangedSignature} => System.Console.WriteLine(nameof(Caption));\n") },
	};

	[Theory]
	[CultureMemberData(nameof(MakeStaticAndUseBindableNoFixRows))]
	public Task MakeStaticAndUseBindable_OffersNoFixWhenTheBodyUsesNoInstance(string cultureName, string _, string source) =>
		VerifyCallbackNoFixAsync(cultureName, source, equivalenceKey: "MCTSG011:MakeStaticAndUseBindable");

	public static TheoryData<string, string, string, string> UseDelegateSignatureRows => new()
	{
		{
			"typed values are read into typed locals",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParametersWithObjectNames})\n\t{{\n\t\tvar oldValue = (string)oldValueObject;\n\t\tvar newValue = (string)newValueObject;\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"typed bindable becomes BindableObject",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(Host bindable, object oldValue, object newValue)\n\t{\n\t\tbindable.Scale = 2;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindableObject, object oldValue, object newValue)\n\t{\n\t\tvar bindable = (Host)bindableObject;\n\t\tbindable.Scale = 2;\n\t}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"a cast that is already there is kept",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue) => System.Console.WriteLine((string)newValue);\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParameters}) => System.Console.WriteLine((string)newValue);\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"a nullable parameter keeps its nullability in the local",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string? oldValue, string? newValue)\n\t{\n\t\tvar isNew = oldValue is null && newValue is not null;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParametersWithObjectNames})\n\t{{\n\t\tvar oldValue = (string?)oldValueObject;\n\t\tvar newValue = (string?)newValueObject;\n\t\tvar isNew = oldValue is null && newValue is not null;\n\t}}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"a null-forgiving use of a nullable parameter is a read",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string? oldValue, string? newValue) => System.Console.WriteLine(newValue!.Length);\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValueObject)\n\t{\n\t\tvar newValue = (string?)newValueObject;\n\t\tSystem.Console.WriteLine(newValue!.Length);\n\t}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"nullable annotations are left off where they are disabled, for parameters",
			"#nullable disable\n" + CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, int? oldValue, int? newValue)\n\t{\n\t\tvar hasValue = oldValue.HasValue;\n\t}\n", propertyType: "int"),
			"#nullable disable\n" + CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValueObject, object newValue)\n\t{\n\t\tvar oldValue = (int?)oldValueObject;\n\t\tvar hasValue = oldValue.HasValue;\n\t}\n", propertyType: "int"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"nullable annotations are left off where they are disabled, for the return type",
			"#nullable disable\n" + CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic int? CreateValue(BindableObject bindable) => 5;\n", propertyType: "int?"),
			"#nullable disable\n" + CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateValue)", "\n\tstatic object CreateValue(BindableObject bindable) => 5;\n", propertyType: "int?"),
			"Change 'CreateValue' to the signature of CreateDefaultValueDelegate"
		},
		{
			"missing bindable parameter is added",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(object oldValue, object newValue) { }\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParameters}) {{ }}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"missing bindable parameter of a creator without parameters",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateDefault)"), "\n\tstatic object CreateDefault() => new object();\n"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tstatic object CreateDefault(BindableObject bindable) => new object();\n"),
			"Change 'CreateDefault' to the signature of CreateDefaultValueDelegate"
		},
		{
			"return type that is not object becomes object",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "CoerceValueMethodName", "nameof(Coerce)"), "\n\tstatic int Coerce(BindableObject bindable, object value) => 1;\n", propertyType: "int"),
			CreateRegularHost("CoerceValueMethodName = nameof(Coerce)", $"\n\tstatic object Coerce({valueParameters}) => 1;\n", propertyType: "int"),
			"Change 'Coerce' to the signature of CoerceValueDelegate"
		},
		{
			"value type parameters become nullable value type parameters",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, int? oldValue, int? newValue)\n\t{\n\t\tvar hasValue = oldValue.HasValue;\n\t}\n", propertyType: "int"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValueObject, object newValue)\n\t{\n\t\tvar oldValue = (int?)oldValueObject;\n\t\tvar hasValue = oldValue.HasValue;\n\t}\n", propertyType: "int"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"nullable reference type property with non-nullable parameters",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tvar length = newValue.Length;\n\t}\n", propertyType: "string?"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValueObject)\n\t{\n\t\tvar newValue = (string)newValueObject;\n\t\tvar length = newValue.Length;\n\t}\n", propertyType: "string?"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"return value that is already the property type stays valid",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic double CreateValue(BindableObject bindable) => 1.0;\n", propertyType: "double"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateValue)", "\n\tstatic object CreateValue(BindableObject bindable) => 1.0;\n", propertyType: "double"),
			"Change 'CreateValue' to the signature of CreateDefaultValueDelegate"
		},
		{
			"return value of a struct constructor call stays valid",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic Microsoft.Maui.Thickness CreateValue(BindableObject bindable) => new Microsoft.Maui.Thickness(4);\n", propertyType: "Microsoft.Maui.Thickness"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateValue)", "\n\tstatic object CreateValue(BindableObject bindable) => new Microsoft.Maui.Thickness(4);\n", propertyType: "Microsoft.Maui.Thickness"),
			"Change 'CreateValue' to the signature of CreateDefaultValueDelegate"
		},
		{
			"nested lambda that returns another type does not count",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic double CreateValue(BindableObject bindable)\n\t{\n\t\tSystem.Func<double> half = () => { return 1; };\n\t\treturn half();\n\t}\n", propertyType: "double"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateValue)", "\n\tstatic object CreateValue(BindableObject bindable)\n\t{\n\t\tSystem.Func<double> half = () => { return 1; };\n\t\treturn half();\n\t}\n", propertyType: "double"),
			"Change 'CreateValue' to the signature of CreateDefaultValueDelegate"
		},
		{
			"local function that returns another type does not count",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic double CreateValue(BindableObject bindable)\n\t{\n\t\treturn Half();\n\t\tstatic double Half() { return 1; }\n\t}\n", propertyType: "double"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateValue)", "\n\tstatic object CreateValue(BindableObject bindable)\n\t{\n\t\treturn Half();\n\t\tstatic double Half() { return 1; }\n\t}\n", propertyType: "double"),
			"Change 'CreateValue' to the signature of CreateDefaultValueDelegate"
		},
		{
			"nullable creator that returns the underlying value",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic int? CreateValue(BindableObject bindable) => 5;\n", propertyType: "int?"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateValue)", "\n\tstatic object? CreateValue(BindableObject bindable) => 5;\n", propertyType: "int?"),
			"Change 'CreateValue' to the signature of CreateDefaultValueDelegate"
		},
		{
			"nullable coerce that returns a conditional with a null arm",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "CoerceValueMethodName", "nameof(CoerceCount)"), "\n\tstatic int? CoerceCount(BindableObject bindable, object value) => value is int count && count >= 0 ? count : null;\n", propertyType: "int?"),
			CreateRegularHost("CoerceValueMethodName = nameof(CoerceCount)", "\n\tstatic object? CoerceCount(BindableObject bindable, object value) => value is int count && count >= 0 ? count : null;\n", propertyType: "int?"),
			"Change 'CoerceCount' to the signature of CoerceValueDelegate"
		},
		{
			"nullable coerce that returns a switch with a null arm",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "CoerceValueMethodName", "nameof(CoerceCount)"), "\n\tstatic int? CoerceCount(BindableObject bindable, object value) => value switch { int count when count >= 0 => count, _ => null };\n", propertyType: "int?"),
			CreateRegularHost("CoerceValueMethodName = nameof(CoerceCount)", "\n\tstatic object? CoerceCount(BindableObject bindable, object value) => value switch { int count when count >= 0 => count, _ => null };\n", propertyType: "int?"),
			"Change 'CoerceCount' to the signature of CoerceValueDelegate"
		},
		{
			"nullable creator that returns null",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic int? CreateValue(BindableObject bindable) => null;\n", propertyType: "int?"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateValue)", "\n\tstatic object? CreateValue(BindableObject bindable) => null;\n", propertyType: "int?"),
			"Change 'CreateValue' to the signature of CreateDefaultValueDelegate"
		},
		{
			"unchanged return type with retyped parameters",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "CoerceValueMethodName", "nameof(Coerce)"), "\n\tstatic object Coerce(BindableObject bindable, string value) => value;\n"),
			CreateRegularHost("CoerceValueMethodName = nameof(Coerce)", "\n\tstatic object Coerce(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string)valueObject;\n\t\treturn value;\n\t}\n"),
			"Change 'Coerce' to the signature of CoerceValueDelegate"
		},
		{
			"base type parameters of a reference type property",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, View oldValue, View newValue)\n\t{\n\t\tvar scale = newValue.Scale;\n\t}\n", propertyType: "Label"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValueObject)\n\t{\n\t\tvar newValue = (View)newValueObject;\n\t\tvar scale = newValue.Scale;\n\t}\n", propertyType: "Label"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"coerce that returns the underlying type of a nullable property",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "CoerceValueMethodName", "nameof(Coerce)"), "\n\tstatic int Coerce(BindableObject bindable, object value) => 1;\n", propertyType: "int?"),
			CreateRegularHost("CoerceValueMethodName = nameof(Coerce)", $"\n\tstatic object Coerce({valueParameters}) => 1;\n", propertyType: "int?"),
			"Change 'Coerce' to the signature of CoerceValueDelegate"
		},
		{
			"interface parameters of a value type property",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, System.IComparable oldValue, System.IComparable newValue)\n\t{\n\t\tvar order = newValue.CompareTo(oldValue);\n\t}\n", propertyType: "int"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParametersWithObjectNames})\n\t{{\n\t\tvar oldValue = (System.IComparable)oldValueObject;\n\t\tvar newValue = (System.IComparable)newValueObject;\n\t\tvar order = newValue.CompareTo(oldValue);\n\t}}\n", propertyType: "int"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"typed value of a validate callback",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string value) => value.Length > 0;\n"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", "\n\tstatic bool IsValid(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string)valueObject;\n\t\treturn value.Length > 0;\n\t}\n"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"string name, attached host",
			CreateAttachedHost(CreateMarkedArgument("MCTSG012", changedName, "\"OnCountChanged\""), "\tstatic void OnCountChanged(BindableObject bindable, int oldValue, int newValue)\n\t{\n\t\tvar sum = oldValue + newValue;\n\t}\n"),
			CreateAttachedHost($"{changedName} = \"OnCountChanged\"", $"\tstatic void OnCountChanged({changedParametersWithObjectNames})\n\t{{\n\t\tvar oldValue = (int)oldValueObject;\n\t\tvar newValue = (int)newValueObject;\n\t\tvar sum = oldValue + newValue;\n\t}}\n"),
			"Change 'OnCountChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"callback of another type",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "\"Callbacks.OnChanged\""), followingTypes: "\npublic static class Callbacks\n{\n\tpublic static void OnChanged(BindableObject bindable, string oldValue, string newValue) { }\n}\n"),
			CreateRegularHost($"{changedName} = \"Callbacks.OnChanged\"", followingTypes: $"\npublic static class Callbacks\n{{\n\tpublic static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Change 'OnChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"callback of a base class",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tprotected static void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tvar length = newValue.Length;\n\t}\n}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tprotected static void OnTextChanged(BindableObject bindable, object oldValue, object newValueObject)\n\t{\n\t\tvar newValue = (string)newValueObject;\n\t\tvar length = newValue.Length;\n\t}\n}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"expression body of a multi-line switch expression keeps its layout inside the new block",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string? value) => value switch\n\t{\n\t\tnull => false,\n\t\t\"\" => false,\n\t\t_ => value.Length < 10,\n\t};\n", propertyType: "string?"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", "\n\tstatic bool IsValid(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string?)valueObject;\n\t\treturn value switch\n\t\t{\n\t\t\tnull => false,\n\t\t\t\"\" => false,\n\t\t\t_ => value.Length < 10,\n\t\t};\n\t}\n", propertyType: "string?"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"expression body with a multi-line lambda keeps its layout inside the new block",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string value) => System.Linq.Enumerable.All(value, character =>\n\t{\n\t\treturn char.IsLetter(character);\n\t});\n"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", "\n\tstatic bool IsValid(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string)valueObject;\n\t\treturn System.Linq.Enumerable.All(value, character =>\n\t\t{\n\t\t\treturn char.IsLetter(character);\n\t\t});\n\t}\n"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"expression body that is a method chain keeps its hanging indent",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string value) => value\n\t\t.Trim()\n\t\t.Length > 0;\n"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", "\n\tstatic bool IsValid(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string)valueObject;\n\t\treturn value\n\t\t\t.Trim()\n\t\t\t.Length > 0;\n\t}\n"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"a parameter read only in an inactive #if branch still gets its typed local",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tSystem.Console.WriteLine(oldValue);\n#if ANDROID\n\t\tSystem.Console.WriteLine(newValue.Length);\n#endif\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValueObject, object newValueObject)\n\t{\n\t\tvar oldValue = (string)oldValueObject;\n\t\tvar newValue = (string)newValueObject;\n\t\tSystem.Console.WriteLine(oldValue);\n#if ANDROID\n\t\tSystem.Console.WriteLine(newValue.Length);\n#endif\n\t}\n"),
			changedTitle
		},
		{
			"a name declared in an inactive #if branch is not reused for the new parameter",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldText, string newText)\n\t{\n\t\tSystem.Console.WriteLine(newText.Length);\n#if ANDROID\n\t\tvar newValue = newText.ToUpperInvariant();\n\t\tSystem.Console.WriteLine(newValue);\n#endif\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldText, object newTextObject)\n\t{\n\t\tvar newText = (string)newTextObject;\n\t\tSystem.Console.WriteLine(newText.Length);\n#if ANDROID\n\t\tvar newValue = newText.ToUpperInvariant();\n\t\tSystem.Console.WriteLine(newValue);\n#endif\n\t}\n"),
			changedTitle
		},
		{
			"expression body in a block-scoped namespace indented with spaces",
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared\n{\n    public partial class Host : View\n    {\n        [BindableProperty({|MCTSG012:ValidateValueMethodName = nameof(IsValid)|})]\n        public partial string Text { get; set; }\n\n        static bool IsValid(BindableObject bindable, string value) => value.Length > 0;\n    }\n}\n",
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared\n{\n    public partial class Host : View\n    {\n        [BindableProperty(ValidateValueMethodName = nameof(IsValid))]\n        public partial string Text { get; set; }\n\n        static bool IsValid(BindableObject bindable, object valueObject)\n        {\n            var value = (string)valueObject;\n            return value.Length > 0;\n        }\n    }\n}\n",
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"nullable collections keep the null checks of the developer's code",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnItemsChanged)"), $"\n\tstatic void OnItemsChanged(BindableObject bindable, {observableCollectionType}? oldValue, {observableCollectionType}? newValue)\n\t{{\n\t\tif (oldValue is not null)\n\t\t{{\n\t\t\toldValue.CollectionChanged -= OnCollectionChanged;\n\t\t}}\n\n\t\tif (newValue is not null)\n\t\t{{\n\t\t\tnewValue.CollectionChanged += OnCollectionChanged;\n\t\t}}\n\t}}\n\n\tstatic void OnCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) {{ }}\n", propertyType: $"{observableCollectionType}?"),
			CreateRegularHost($"{changedName} = nameof(OnItemsChanged)", $"\n\tstatic void OnItemsChanged({changedParametersWithObjectNames})\n\t{{\n\t\tvar oldValue = ({observableCollectionType}?)oldValueObject;\n\t\tvar newValue = ({observableCollectionType}?)newValueObject;\n\t\tif (oldValue is not null)\n\t\t{{\n\t\t\toldValue.CollectionChanged -= OnCollectionChanged;\n\t\t}}\n\n\t\tif (newValue is not null)\n\t\t{{\n\t\t\tnewValue.CollectionChanged += OnCollectionChanged;\n\t\t}}\n\t}}\n\n\tstatic void OnCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) {{ }}\n", propertyType: $"{observableCollectionType}?"),
			"Change 'OnItemsChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"an IsNullOrEmpty early return keeps the string non-null afterwards, and an unread parameter keeps its name",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string? oldValue, string? newValue)\n\t{\n\t\tif (string.IsNullOrEmpty(newValue))\n\t\t{\n\t\t\treturn;\n\t\t}\n\n\t\tvar length = newValue.Length;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValueObject)\n\t{\n\t\tvar newValue = (string?)newValueObject;\n\t\tif (string.IsNullOrEmpty(newValue))\n\t\t{\n\t\t\treturn;\n\t\t}\n\n\t\tvar length = newValue.Length;\n\t}\n"),
			changedTitle
		},
		{
			"nullable value types keep HasValue checks before Value",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, int? oldValue, int? newValue)\n\t{\n\t\tif (oldValue.HasValue && newValue.HasValue)\n\t\t{\n\t\t\tvar sum = oldValue.Value + newValue.Value;\n\t\t}\n\t}\n", propertyType: "int"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParametersWithObjectNames})\n\t{{\n\t\tvar oldValue = (int?)oldValueObject;\n\t\tvar newValue = (int?)newValueObject;\n\t\tif (oldValue.HasValue && newValue.HasValue)\n\t\t{{\n\t\t\tvar sum = oldValue.Value + newValue.Value;\n\t\t}}\n\t}}\n", propertyType: "int"),
			changedTitle
		},
		{
			"an expression body with a null check becomes a block that reads the value into a local",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string? value) => value is not null && value.Length > 0;\n"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", "\n\tstatic bool IsValid(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string?)valueObject;\n\t\treturn value is not null && value.Length > 0;\n\t}\n"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"a developer's parameter name that differs from the delegate's becomes the local and the delegate's name is used",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string text) => text.Length > 0;\n"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", "\n\tstatic bool IsValid(BindableObject bindable, object value)\n\t{\n\t\tvar text = (string)value;\n\t\treturn text.Length > 0;\n\t}\n"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"both developer names differ from the delegate's",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldText, string newText)\n\t{\n\t\tvar length = oldText.Length + newText.Length;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParameters})\n\t{{\n\t\tvar oldText = (string)oldValue;\n\t\tvar newText = (string)newValue;\n\t\tvar length = oldText.Length + newText.Length;\n\t}}\n"),
			changedTitle
		},
		{
			"a name that the method already uses gets a numbered object name",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tvar newValueObject = newValue.Length;\n\t\tvar total = oldValue.Length + newValueObject;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValueObject, object newValueObject2)\n\t{\n\t\tvar oldValue = (string)oldValueObject;\n\t\tvar newValue = (string)newValueObject2;\n\t\tvar newValueObject = newValue.Length;\n\t\tvar total = oldValue.Length + newValueObject;\n\t}\n"),
			changedTitle
		},
		{
			"nameof next to a real read keeps its text",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tvar name = nameof(newValue);\n\t\tvar length = newValue.Length;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValueObject)\n\t{\n\t\tvar newValue = (string)newValueObject;\n\t\tvar name = nameof(newValue);\n\t\tvar length = newValue.Length;\n\t}\n"),
			changedTitle
		},
		{
			"a parameter that is only named by nameof keeps its name and gets no local",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tvar name = nameof(newValue);\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParameters})\n\t{{\n\t\tvar name = nameof(newValue);\n\t}}\n"),
			changedTitle
		},
		{
			"documentation parameters follow the renamed parameters",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\t/// <summary>Uses <paramref name=\"newValue\"/>.</summary>\n\t/// <param name=\"bindable\">The host.</param>\n\t/// <param name=\"oldValue\">The old text.</param>\n\t/// <param name=\"newValue\">The new text.</param>\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tvar length = newValue.Length;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\t/// <summary>Uses <paramref name=\"newValueObject\"/>.</summary>\n\t/// <param name=\"bindable\">The host.</param>\n\t/// <param name=\"oldValue\">The old text.</param>\n\t/// <param name=\"newValueObject\">The new text.</param>\n\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValueObject)\n\t{\n\t\tvar newValue = (string)newValueObject;\n\t\tvar length = newValue.Length;\n\t}\n"),
			changedTitle
		},
		{
			"a missing bindable parameter and typed values do not clash",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(string oldValue, string newValue)\n\t{\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged(BindableObject bindable, object oldValueObject, object newValueObject)\n\t{{\n\t\tvar oldValue = (string)oldValueObject;\n\t\tvar newValue = (string)newValueObject;\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}}\n"),
			changedTitle
		},
		{
			"a block body on one line keeps its line",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue) { System.Console.WriteLine(newValue); }\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValueObject) { var newValue = (string)newValueObject; System.Console.WriteLine(newValue); }\n"),
			changedTitle
		},
		{
			"a parameter that is assigned acts on the local",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\toldValue = newValue;\n\t\tSystem.Console.WriteLine(oldValue);\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParametersWithObjectNames})\n\t{{\n\t\tvar oldValue = (string)oldValueObject;\n\t\tvar newValue = (string)newValueObject;\n\t\toldValue = newValue;\n\t\tSystem.Console.WriteLine(oldValue);\n\t}}\n"),
			changedTitle
		},
		{
			"a parameter that is incremented acts on the local",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnCountChanged)"), "\n\tstatic void OnCountChanged(BindableObject bindable, int oldValue, int newValue)\n\t{\n\t\tnewValue++;\n\t\tSystem.Console.WriteLine(newValue + oldValue);\n\t}\n", propertyType: "int"),
			CreateRegularHost($"{changedName} = nameof(OnCountChanged)", $"\n\tstatic void OnCountChanged({changedParametersWithObjectNames})\n\t{{\n\t\tvar oldValue = (int)oldValueObject;\n\t\tvar newValue = (int)newValueObject;\n\t\tnewValue++;\n\t\tSystem.Console.WriteLine(newValue + oldValue);\n\t}}\n", propertyType: "int"),
			"Change 'OnCountChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"a parameter that is passed by reference acts on the local",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tReset(ref newValue);\n\t\tSystem.Console.WriteLine(oldValue + newValue);\n\t}\n\n\tstatic void Reset(ref string text) => text = string.Empty;\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParametersWithObjectNames})\n\t{{\n\t\tvar oldValue = (string)oldValueObject;\n\t\tvar newValue = (string)newValueObject;\n\t\tReset(ref newValue);\n\t\tSystem.Console.WriteLine(oldValue + newValue);\n\t}}\n\n\tstatic void Reset(ref string text) => text = string.Empty;\n"),
			changedTitle
		},
		{
			"an inactive #if member above the callback does not block the added bindable parameter",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n#if ANDROID\n\tstatic void OnOtherChanged(BindableObject bindable, object oldValue, object newValue) { }\n#endif\n\tstatic void OnTextChanged(string oldValue, string newValue)\n\t{\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n#if ANDROID\n\tstatic void OnOtherChanged(BindableObject bindable, object oldValue, object newValue) { }\n#endif\n\tstatic void OnTextChanged(BindableObject bindable, object oldValueObject, object newValueObject)\n\t{\n\t\tvar oldValue = (string)oldValueObject;\n\t\tvar newValue = (string)newValueObject;\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}\n"),
			changedTitle
		},
		{
			"a comment after the arrow moves into the new block",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string value) =>\n\t\t// Empty text is fine while the user types.\n\t\tvalue.Length >= 0;\n"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", "\n\tstatic bool IsValid(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string)valueObject;\n\t\t// Empty text is fine while the user types.\n\t\treturn value.Length >= 0;\n\t}\n"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"a comment after the signature moves into the new block",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string value) // Empty text is fine while the user types.\n\t\t=> value.Length >= 0;\n"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", "\n\tstatic bool IsValid(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string)valueObject;\n\t\t// Empty text is fine while the user types.\n\t\treturn value.Length >= 0;\n\t}\n"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"the typed local goes above a #if block and a comment at the top of the body",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n#if ANDROID\n\t\tSystem.Console.WriteLine(newValue);\n#endif\n\t\t// keep this comment\n\t\tvar length = newValue.Length;\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValueObject)\n\t{\n\t\tvar newValue = (string)newValueObject;\n#if ANDROID\n\t\tSystem.Console.WriteLine(newValue);\n#endif\n\t\t// keep this comment\n\t\tvar length = newValue.Length;\n\t}\n"),
			changedTitle
		},
		{
			"the typed local goes above a #if and #else at the top of the body, so both branches see it",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n#if ANDROID\n\t\tSystem.Console.WriteLine(newValue.Length);\n#else\n\t\tSystem.Console.WriteLine(newValue.Trim());\n#endif\n\t}\n"),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", "\n\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValueObject)\n\t{\n\t\tvar newValue = (string)newValueObject;\n#if ANDROID\n\t\tSystem.Console.WriteLine(newValue.Length);\n#else\n\t\tSystem.Console.WriteLine(newValue.Trim());\n#endif\n\t}\n"),
			changedTitle
		},
		{
			"an attribute that names no parameter keeps the fix",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\t[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n\tstatic bool IsValid(BindableObject bindable, string value) => value.Length > 0;\n"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", "\n\t[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]\n\tstatic bool IsValid(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string)valueObject;\n\t\treturn value.Length > 0;\n\t}\n"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"an expression body in a CRLF file becomes a block with CRLF line endings",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string value) => value.Length > 0;\n").Replace("\n", "\r\n", StringComparison.Ordinal),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", "\n\tstatic bool IsValid(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string)valueObject;\n\t\treturn value.Length > 0;\n\t}\n").Replace("\n", "\r\n", StringComparison.Ordinal),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"typed locals in a CRLF file end their lines with CRLF",
			CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}\n").Replace("\n", "\r\n", StringComparison.Ordinal),
			CreateRegularHost($"{changedName} = nameof(OnTextChanged)", $"\n\tstatic void OnTextChanged({changedParametersWithObjectNames})\n\t{{\n\t\tvar oldValue = (string)oldValueObject;\n\t\tvar newValue = (string)newValueObject;\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}}\n").Replace("\n", "\r\n", StringComparison.Ordinal),
			changedTitle
		},
	};

	[Theory]
	[CultureMemberData(nameof(UseDelegateSignatureRows))]
	public Task UseDelegateSignature_ChangesTheSignatureAndReadsEachValueIntoATypedLocal(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG012:UseDelegateSignature", title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UseDelegateSignature_FixAll_FixesEveryCallback(string cultureName)
	{
		var source = CreateRegularHost($"{CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)")}, {CreateMarkedArgument("MCTSG012", "PropertyChangingMethodName", "nameof(OnTextChanging)")}", "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue) { }\n\n\tstatic void OnTextChanging(object oldValue, object newValue) { }\n");
		var fixedSource = CreateRegularHost($"{changedName} = nameof(OnTextChanged), PropertyChangingMethodName = nameof(OnTextChanging)", $"\n\tstatic void OnTextChanged({changedParameters}) {{ }}\n\n\tstatic void OnTextChanging({changedParameters}) {{ }}\n");

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG012:UseDelegateSignature", expectedTitle: null);
	}

	public static TheoryData<string, string> UseDelegateSignatureNoFixRows => new()
	{
		{ "void instead of bool", CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), $"\n\tstatic void IsValid({valueParameters}) {{ }}\n") },
		{ "bool instead of void", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), $"\n\tstatic bool OnTextChanged({changedParameters}) => true;\n") },
		{ "extra parameter", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), $"\n\tstatic void OnTextChanged({changedParameters}, int extra) {{ }}\n") },
		{ "two parameters missing", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(object newValue) { }\n") },
		{ "attribute that names a renamed parameter", CreateRegularHost(CreateMarkedArgument("MCTSG012", "CoerceValueMethodName", "nameof(Coerce)"), "\n\t[return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(value))]\n\tstatic string? Coerce(BindableObject bindable, string? value) => value;\n") },
		{ "parameter that is read only in an inactive #if branch of a block with no statements", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n#if ANDROID\n\t\tSystem.Console.WriteLine(newValue.Length);\n#endif\n\t}\n") },
		{ "ref parameter", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, ref string oldValue, string newValue) { }\n") },
		{ "another method calls it", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue) { }\n\n\tstatic void Run() => OnTextChanged(null!, \"a\", \"b\");\n") },
		{ "instance method", CreateRegularHost(CreateMarkedArgument("MCTSG011", changedName, "nameof(OnTextChanged)"), "\n\tvoid OnTextChanged(string text) { }\n") },
		{ "nullable value type property with value type parameters", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, int oldValue, int newValue) { }\n", propertyType: "int?") },
		{ "double property with int parameters", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, int oldValue, int newValue) { }\n", propertyType: "double") },
		{ "int property with long parameters", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, long oldValue, long newValue) { }\n", propertyType: "int") },
		{ "nullable attached property with value type parameters", CreateAttachedHost($"IsNullable = true, {CreateMarkedArgument("MCTSG012", changedName, "nameof(OnCountChanged)")}", "\tstatic void OnCountChanged(BindableObject bindable, int oldValue, int newValue) { }\n") },
		{ "coerce that returns a type the property does not hold", CreateRegularHost(CreateMarkedArgument("MCTSG012", "CoerceValueMethodName", "nameof(Coerce)"), "\n\tstatic int Coerce(BindableObject bindable, object value) => 1;\n") },
		{ "unnamed parameters", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string , string ) { }\n") },
		{ "derived type parameters of a reference type property", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, Label oldValue, Label newValue) { }\n", propertyType: "View") },
		{ "coerce that returns a nullable type for a non-nullable property", CreateRegularHost(CreateMarkedArgument("MCTSG012", "CoerceValueMethodName", "nameof(Coerce)"), "\n\tstatic int? Coerce(BindableObject bindable, object value) => 1;\n", propertyType: "int") },
		{ "double creator that returns an int literal", CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic double CreateValue(BindableObject bindable) => 1;\n", propertyType: "double") },
		{ "double creator with a block body that returns an int literal", CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic double CreateValue(BindableObject bindable)\n\t{\n\t\treturn 1;\n\t}\n", propertyType: "double") },
		{ "double creator that returns a conditional with int arms", CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic double CreateValue(BindableObject bindable) => bindable is null ? 1 : 2;\n", propertyType: "double") },
		{ "struct creator that returns a target-typed new with arguments", CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic Microsoft.Maui.Thickness CreateValue(BindableObject bindable) => new(4);\n", propertyType: "Microsoft.Maui.Thickness") },
		{ "struct creator that returns a target-typed new", CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic Microsoft.Maui.Thickness CreateValue(BindableObject bindable) => new();\n", propertyType: "Microsoft.Maui.Thickness") },
		{ "struct creator that returns the default literal", CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic Microsoft.Maui.Thickness CreateValue(BindableObject bindable) => default;\n", propertyType: "Microsoft.Maui.Thickness") },
		{ "double? creator that returns a conditional with an int arm and a null arm", CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic double? CreateValue(BindableObject bindable) => bindable is null ? null : 1;\n", propertyType: "double?") },
		{ "Thickness? creator that returns a conditional with a target-typed new arm and a null arm", CreateRegularHost(CreateMarkedArgument("MCTSG012", "DefaultValueCreatorMethodName", "nameof(CreateValue)"), "\n\tstatic Microsoft.Maui.Thickness? CreateValue(BindableObject bindable) => bindable is not null ? new(4) : null;\n", propertyType: "Microsoft.Maui.Thickness?") },
		{ "duplicate parameter names", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string oldValue) { }\n") },
		{ "parameter read only in an inactive body between the signature and the active body", CreateRegularHost(CreateMarkedArgument("MCTSG012", changedName, "nameof(OnTextChanged)"), "\n\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n#if ANDROID\n\t{\n\t\tSystem.Console.WriteLine(newValue.Length);\n\t}\n#else\n\t{\n\t}\n#endif\n") },
		{ "#if around the expression of an expression body", CreateRegularHost(CreateMarkedArgument("MCTSG012", "ValidateValueMethodName", "nameof(IsValid)"), "\n\tstatic bool IsValid(BindableObject bindable, string value) =>\n#if ANDROID\n\t\tvalue.Length > 1;\n#else\n\t\tvalue.Length > 0;\n#endif\n") },
		{ "attribute that names a renamed parameter with a string", CreateRegularHost(CreateMarkedArgument("MCTSG012", "CoerceValueMethodName", "nameof(Coerce)"), "\n\t[return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(\"value\")]\n\tstatic string? Coerce(BindableObject bindable, string? value) => value;\n") },
	};

	[Theory]
	[CultureMemberData(nameof(UseDelegateSignatureNoFixRows))]
	public Task UseDelegateSignature_OffersNoFix(string cultureName, string _, string source) =>
		VerifyCallbackNoFixAsync(cultureName, source, equivalenceKey: "MCTSG012:UseDelegateSignature");

	public static TheoryData<string, string, string, string> AddImplementationRows => new()
	{
		{
			"partial void",
			CreateRegularHost(CreateMarkedArgument("MCTSG025", changedName, "nameof(OnChanged)"), $"\n\tstatic partial void OnChanged({changedParameters});\n"),
			CreateRegularHost($"{changedName} = nameof(OnChanged)", $"\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanged({changedParameters})\n\t{{\n\t}}\n"),
			"Implement 'OnChanged'"
		},
		{
			"partial validate with an accessibility modifier",
			CreateRegularHost(CreateMarkedArgument("MCTSG025", "ValidateValueMethodName", "nameof(IsValid)"), $"\n\tprivate static partial bool IsValid({valueParameters});\n"),
			CreateRegularHost("ValidateValueMethodName = nameof(IsValid)", $"\n\tprivate static partial bool IsValid({valueParameters});\n\n\tprivate static partial bool IsValid({valueParameters}) => true;\n"),
			"Implement 'IsValid'"
		},
		{
			"partial coerce returns the value",
			CreateRegularHost(CreateMarkedArgument("MCTSG025", "CoerceValueMethodName", "nameof(Coerce)"), $"\n\tprivate static partial object Coerce({valueParameters});\n"),
			CreateRegularHost("CoerceValueMethodName = nameof(Coerce)", $"\n\tprivate static partial object Coerce({valueParameters});\n\n\tprivate static partial object Coerce({valueParameters}) => value;\n"),
			"Implement 'Coerce'"
		},
		{
			"partial creator returns the default of the property type",
			CreateRegularHost(CreateMarkedArgument("MCTSG025", "DefaultValueCreatorMethodName", "nameof(CreateDefault)"), "\n\tprivate static partial object CreateDefault(BindableObject bindable);\n", propertyType: "int"),
			CreateRegularHost("DefaultValueCreatorMethodName = nameof(CreateDefault)", "\n\tprivate static partial object CreateDefault(BindableObject bindable);\n\n\tprivate static partial object CreateDefault(BindableObject bindable) => default(int);\n", propertyType: "int"),
			"Implement 'CreateDefault'"
		},
		{
			"attached host, string name",
			CreateAttachedHost(CreateMarkedArgument("MCTSG025", changedName, "\"OnCountChanged\""), $"\tstatic partial void OnCountChanged({changedParameters});\n"),
			CreateAttachedHost($"{changedName} = \"OnCountChanged\"", $"\tstatic partial void OnCountChanged({changedParameters});\n\n\tstatic partial void OnCountChanged({changedParameters})\n\t{{\n\t}}\n"),
			"Implement 'OnCountChanged'"
		},
		{
			"comment above the definition is not copied",
			CreateRegularHost(CreateMarkedArgument("MCTSG025", changedName, "nameof(OnChanged)"), $"\n\t/// <summary>Called after a change.</summary>\n\t[System.Obsolete]\n\tstatic partial void OnChanged({changedParameters});\n"),
			CreateRegularHost($"{changedName} = nameof(OnChanged)", $"\n\t/// <summary>Called after a change.</summary>\n\t[System.Obsolete]\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanged({changedParameters})\n\t{{\n\t}}\n"),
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
		var source = CreateRegularHost($"{CreateMarkedArgument("MCTSG025", changedName, "nameof(OnChanged)")}, {CreateMarkedArgument("MCTSG025", "PropertyChangingMethodName", "nameof(OnChanging)")}", $"\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanging({changedParameters});\n");
		var fixedSource = CreateRegularHost($"{changedName} = nameof(OnChanged), PropertyChangingMethodName = nameof(OnChanging)", $"\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanged({changedParameters})\n\t{{\n\t}}\n\n\tstatic partial void OnChanging({changedParameters});\n\n\tstatic partial void OnChanging({changedParameters})\n\t{{\n\t}}\n");

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG025:AddImplementation", expectedTitle: null);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddImplementation_QualifiedNameofNamingAPartialMethodOfTheOuterType_ImplementsItInTheOuterType(string cultureName)
	{
		var source = $"{HostHeader}public partial class Outer\n{{\n\tstatic partial void OnChanged({changedParameters});\n\n\tpublic partial class Host : View\n\t{{\n\t\t[BindableProperty({CreateMarkedArgument("MCTSG025", changedName, "nameof(Outer.OnChanged)")})]\n\t\tpublic partial string Text {{ get; set; }}\n\t}}\n}}\n";
		var fixedSource = $"{HostHeader}public partial class Outer\n{{\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanged({changedParameters})\n\t{{\n\t}}\n\n\tpublic partial class Host : View\n\t{{\n\t\t[BindableProperty({changedName} = nameof(Outer.OnChanged))]\n\t\tpublic partial string Text {{ get; set; }}\n\t}}\n}}\n";

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG025:AddImplementation", "Implement 'OnChanged'");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddImplementation_QualifiedNameofNamingAPartialMethodOfTheHost_ImplementsItInTheHost(string cultureName)
	{
		var source = $"{HostHeader}public partial class Host : View\n{{\n\t[BindableProperty({CreateMarkedArgument("MCTSG025", changedName, "nameof(Host.OnChanged)")})]\n\tpublic partial string Text {{ get; set; }}\n\n\tstatic partial void OnChanged({changedParameters});\n}}\n";
		var fixedSource = $"{HostHeader}public partial class Host : View\n{{\n\t[BindableProperty({changedName} = nameof(Host.OnChanged))]\n\tpublic partial string Text {{ get; set; }}\n\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanged({changedParameters})\n\t{{\n\t}}\n}}\n";

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG025:AddImplementation", "Implement 'OnChanged'");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddImplementation_QualifiedNameofOfAnAttachedPropertyNamingAPartialMethodOfTheOuterType_ImplementsItInTheOuterType(string cultureName)
	{
		var source = $"{HostHeader}public partial class Outer\n{{\n\tstatic partial void OnChanged({changedParameters});\n\n\t[AttachedBindableProperty<int>(\"Count\", {CreateMarkedArgument("MCTSG025", changedName, "nameof(Outer.OnChanged)")})]\n\tpublic static partial class Host\n\t{{\n\t}}\n}}\n";
		var fixedSource = $"{HostHeader}public partial class Outer\n{{\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanged({changedParameters})\n\t{{\n\t}}\n\n\t[AttachedBindableProperty<int>(\"Count\", {changedName} = nameof(Outer.OnChanged))]\n\tpublic static partial class Host\n\t{{\n\t}}\n}}\n";

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG025:AddImplementation", "Implement 'OnChanged'");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddImplementation_QualifiedNameofOfAnAttachedPropertyNamingAPartialMethodOfTheHost_ImplementsItInTheHost(string cultureName)
	{
		var source = $"{HostHeader}[AttachedBindableProperty<int>(\"Count\", {CreateMarkedArgument("MCTSG025", changedName, "nameof(Host.OnChanged)")})]\npublic static partial class Host\n{{\n\tstatic partial void OnChanged({changedParameters});\n}}\n";
		var fixedSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Count\", {changedName} = nameof(Host.OnChanged))]\npublic static partial class Host\n{{\n\tstatic partial void OnChanged({changedParameters});\n\n\tstatic partial void OnChanged({changedParameters})\n\t{{\n\t}}\n}}\n";

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG025:AddImplementation", "Implement 'OnChanged'");
	}

	public static TheoryData<string, string> AddImplementationNoFixRows => new()
	{
		{ "conditional method", CreateRegularHost(CreateMarkedArgument("MCTSG025", changedName, "nameof(OnChanged)"), $"\n\t[System.Diagnostics.Conditional(\"DEBUG\")]\n\tstatic void OnChanged({changedParameters}) {{ }}\n") },
	};

	[Theory]
	[CultureMemberData(nameof(AddImplementationNoFixRows))]
	public Task AddImplementation_OffersNoFix(string cultureName, string _, string source) =>
		VerifyCallbackNoFixAsync(cultureName, source, equivalenceKey: "MCTSG025:AddImplementation");

	public static TheoryData<string, string, string, string> MakeInternalRows => new()
	{
		{
			"private method of another type, no modifier",
			CreateRegularHost(CreateMarkedArgument("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: $"\npublic static class Helpers\n{{\n\tstatic void OnChanged({changedParameters}) {{ }}\n}}\n"),
			CreateRegularHost($"{changedName} = \"Helpers.OnChanged\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' internal"
		},
		{
			"private keyword",
			CreateRegularHost(CreateMarkedArgument("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: $"\npublic static class Helpers\n{{\n\tprivate static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			CreateRegularHost($"{changedName} = \"Helpers.OnChanged\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' internal"
		},
		{
			"protected method",
			CreateRegularHost(CreateMarkedArgument("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: $"\npublic class Helpers\n{{\n\tprotected static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			CreateRegularHost($"{changedName} = \"Helpers.OnChanged\"", followingTypes: $"\npublic class Helpers\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' internal"
		},
		{
			"private static callback of a base class",
			CreateRegularHost(CreateMarkedArgument("MCTSG039", changedName, "\"OnChanged\""), declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n\tprivate static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			CreateRegularHost($"{changedName} = \"OnChanged\"", declaration: "public partial class Host : BaseView", followingTypes: $"\npublic class BaseView : View\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanged' internal"
		},
		{
			"private static delegate field of a base class",
			CreateRegularHost(CreateMarkedArgument("MCTSG039", changedName, "\"onChanged\""), declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tprivate static readonly BindableProperty.BindingPropertyChangedDelegate onChanged = (bindable, oldValue, newValue) => { };\n}\n"),
			CreateRegularHost($"{changedName} = \"onChanged\"", declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tinternal static readonly BindableProperty.BindingPropertyChangedDelegate onChanged = (bindable, oldValue, newValue) => { };\n}\n"),
			"Make 'onChanged' internal"
		},
		{
			"private static delegate property of a base class",
			CreateRegularHost(CreateMarkedArgument("MCTSG039", changedName, "\"OnChangedHandler\""), declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tprivate static BindableProperty.BindingPropertyChangedDelegate OnChangedHandler => (bindable, oldValue, newValue) => { };\n}\n"),
			CreateRegularHost($"{changedName} = \"OnChangedHandler\"", declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tinternal static BindableProperty.BindingPropertyChangedDelegate OnChangedHandler => (bindable, oldValue, newValue) => { };\n}\n"),
			"Make 'OnChangedHandler' internal"
		},
		{
			"changing callback",
			CreateRegularHost(CreateMarkedArgument("MCTSG039", "PropertyChangingMethodName", "\"Helpers.OnChanging\""), followingTypes: $"\npublic static class Helpers\n{{\n\tstatic void OnChanging({changedParameters}) {{ }}\n}}\n"),
			CreateRegularHost("PropertyChangingMethodName = \"Helpers.OnChanging\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static void OnChanging({changedParameters}) {{ }}\n}}\n"),
			"Make 'OnChanging' internal"
		},
		{
			"validate callback",
			CreateRegularHost(CreateMarkedArgument("MCTSG039", "ValidateValueMethodName", "\"Helpers.IsValid\""), followingTypes: $"\npublic static class Helpers\n{{\n\tstatic bool IsValid({valueParameters}) => true;\n}}\n"),
			CreateRegularHost("ValidateValueMethodName = \"Helpers.IsValid\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static bool IsValid({valueParameters}) => true;\n}}\n"),
			"Make 'IsValid' internal"
		},
		{
			"coerce callback",
			CreateRegularHost(CreateMarkedArgument("MCTSG039", "CoerceValueMethodName", "\"Helpers.Coerce\""), followingTypes: $"\npublic static class Helpers\n{{\n\tstatic object Coerce({valueParameters}) => value;\n}}\n"),
			CreateRegularHost("CoerceValueMethodName = \"Helpers.Coerce\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static object Coerce({valueParameters}) => value;\n}}\n"),
			"Make 'Coerce' internal"
		},
		{
			"creator callback",
			CreateRegularHost(CreateMarkedArgument("MCTSG039", "DefaultValueCreatorMethodName", "\"Helpers.CreateDefault\""), followingTypes: "\npublic static class Helpers\n{\n\tstatic object CreateDefault(BindableObject bindable) => new object();\n}\n"),
			CreateRegularHost("DefaultValueCreatorMethodName = \"Helpers.CreateDefault\"", followingTypes: "\npublic static class Helpers\n{\n\tinternal static object CreateDefault(BindableObject bindable) => new object();\n}\n"),
			"Make 'CreateDefault' internal"
		},
		{
			"attached host",
			CreateAttachedHost(CreateMarkedArgument("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: $"\npublic static class Helpers\n{{\n\tstatic void OnChanged({changedParameters}) {{ }}\n}}\n"),
			CreateAttachedHost($"{changedName} = \"Helpers.OnChanged\"", followingTypes: $"\npublic static class Helpers\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n"),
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
		var source = CreateRegularHost(CreateMarkedArgument("MCTSG039", changedName, "\"Helpers.OnChanged\""));
		var fixedSource = CreateRegularHost($"{changedName} = \"Helpers.OnChanged\"");
		var helpersSource = $"{HostHeader}public static class Helpers\n{{\n\tstatic void OnChanged({changedParameters}) {{ }}\n}}\n";
		var helpersFixedSource = $"{HostHeader}public static class Helpers\n{{\n\tinternal static void OnChanged({changedParameters}) {{ }}\n}}\n";
		var otherSource = CreateAttachedHost(CreateMarkedArgument("MCTSG039", "CoerceValueMethodName", "\"Others.Coerce\""), declaration: "public static partial class Other").Replace("\"Count\"", "\"Level\"", StringComparison.Ordinal) + $"\npublic static class Others\n{{\n\tstatic object Coerce({valueParameters}) => value;\n}}\n";
		var otherFixedSource = CreateAttachedHost("CoerceValueMethodName = \"Others.Coerce\"", declaration: "public static partial class Other").Replace("\"Count\"", "\"Level\"", StringComparison.Ordinal) + $"\npublic static class Others\n{{\n\tinternal static object Coerce({valueParameters}) => value;\n}}\n";

		return VerifyCallbackFixAsync(cultureName, source, fixedSource, "MCTSG039:MakeInternal", expectedTitle: null, otherDocuments: [("Helpers.cs", helpersSource, helpersFixedSource), ("Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string, string> MakeInternalNoFixRows => new()
	{
		{ "callback of a type from another assembly", CreateRegularHost(CreateMarkedArgument("MCTSG039", "ValidateValueMethodName", "\"System.Delegate.CombineImpl\"")) },
		{ "instance method", CreateRegularHost(CreateMarkedArgument("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: $"\npublic class Helpers\n{{\n\tvoid OnChanged({changedParameters}) {{ }}\n}}\n") },
		{ "delegate field that shares its declaration with another field", CreateRegularHost(CreateMarkedArgument("MCTSG039", changedName, "\"first\""), declaration: "public partial class Host : BaseView", followingTypes: "\npublic class BaseView : View\n{\n\tprivate static readonly BindableProperty.BindingPropertyChangedDelegate first = (bindable, oldValue, newValue) => { }, second = (bindable, oldValue, newValue) => { };\n}\n") },
		{ "signature does not convert", CreateRegularHost(CreateMarkedArgument("MCTSG039", changedName, "\"Helpers.OnChanged\""), followingTypes: "\npublic static class Helpers\n{\n\tstatic void OnChanged(string text) { }\n}\n") },
	};

	[Theory]
	[CultureMemberData(nameof(MakeInternalNoFixRows))]
	public Task MakeInternal_OffersNoFix(string cultureName, string _, string source) =>
		VerifyCallbackNoFixAsync(cultureName, source, equivalenceKey: "MCTSG039:MakeInternal");

	static string CreateIdeRegularHost(string argument, string callback) =>
		$"{HostHeader}public partial class Host : View\n{{\n\t[BindableProperty({argument})]\n\tpublic partial string Text {{ get; set; }}\n\n{callback}}}\n";

	static string CreateIdeAttachedHost(string callback) =>
		$"{HostHeader}[AttachedBindableProperty<int>(\"Count\", PropertyChangedMethodName = \"OnCountChanged\")]\npublic static partial class Host\n{{\n{callback}}}\n";

	public static TheoryData<string, string, string, string> IdeUseDelegateSignatureRows => new()
	{
		{
			"typed parameters",
			CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue)\n\t{\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}\n"),
			CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(BindableObject bindable, object oldValueObject, object newValueObject)\n\t{\n\t\tvar oldValue = (string)oldValueObject;\n\t\tvar newValue = (string)newValueObject;\n\t\tvar length = oldValue.Length + newValue.Length;\n\t}\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"missing bindable",
			CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(object oldValue, object newValue) { }\n"),
			CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValue) { }\n"),
			"Change 'OnTextChanged' to the signature of BindingPropertyChangedDelegate"
		},
		{
			"validate value with a typed value",
			CreateIdeRegularHost("ValidateValueMethodName = nameof(IsValid)", "\tstatic bool IsValid(BindableObject bindable, string value) => value.Length > 0;\n"),
			CreateIdeRegularHost("ValidateValueMethodName = nameof(IsValid)", "\tstatic bool IsValid(BindableObject bindable, object valueObject)\n\t{\n\t\tvar value = (string)valueObject;\n\t\treturn value.Length > 0;\n\t}\n"),
			"Change 'IsValid' to the signature of ValidateValueDelegate"
		},
		{
			"attached static host with a string name",
			CreateIdeAttachedHost("\tstatic void OnCountChanged(BindableObject bindable, int oldValue, int newValue)\n\t{\n\t\tvar sum = oldValue + newValue;\n\t}\n"),
			CreateIdeAttachedHost("\tstatic void OnCountChanged(BindableObject bindable, object oldValueObject, object newValueObject)\n\t{\n\t\tvar oldValue = (int)oldValueObject;\n\t\tvar newValue = (int)newValueObject;\n\t\tvar sum = oldValue + newValue;\n\t}\n"),
			"Change 'OnCountChanged' to the signature of BindingPropertyChangedDelegate"
		},
	};

	[Theory]
	[CultureMemberData(nameof(IdeUseDelegateSignatureRows))]
	public async Task UseDelegateSignature_InAnIdeCompilationWithGeneratorOutput_OffersTheFix(string cultureName, string name, string source, string fixedSource, string expectedTitle)
	{
		Assert.NotEmpty(name);
		await IdeCodeFixTestHelper.VerifyFixAsync<CallbackCodeFixProvider>(cultureName, source, fixedSource, "MCTSG012", "MCTSG012:UseDelegateSignature", expectedTitle: expectedTitle);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UseDelegateSignature_InAnIdeCompilationWithGeneratorOutput_WhenUserCodeCallsTheCallback_OffersNoFix(string cultureName)
	{
		var source = CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue) { }\n\n\tvoid Call() => OnTextChanged(this, \"a\", \"b\");\n");

		return IdeCodeFixTestHelper.VerifyNoFixAsync<CallbackCodeFixProvider>(cultureName, source, "MCTSG012", "MCTSG012:UseDelegateSignature");
	}

	public static TheoryData<string, string, string, string, string, string> IdeInstanceCallbackRows => new()
	{
		{
			"make static",
			CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tvoid OnTextChanged(BindableObject bindable, object oldValue, object newValue)\n\t{\n\t}\n"),
			CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValue)\n\t{\n\t}\n"),
			"MCTSG011",
			"MCTSG011:MakeStatic",
			"Make 'OnTextChanged' static"
		},
		{
			"make static and use bindable",
			CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tvoid OnTextChanged(BindableObject bindable, object oldValue, object newValue)\n\t{\n\t\tScale = 2;\n\t}\n"),
			CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValue)\n\t{\n\t\tvar host = (Host)bindable;\n\t\thost.Scale = 2;\n\t}\n"),
			"MCTSG011",
			"MCTSG011:MakeStaticAndUseBindable",
			"Make 'OnTextChanged' static and read the instance from 'bindable'"
		},
		{
			"implement a partial callback",
			CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic partial void OnTextChanged(BindableObject bindable, object oldValue, object newValue);\n"),
			CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic partial void OnTextChanged(BindableObject bindable, object oldValue, object newValue);\n\n\tstatic partial void OnTextChanged(BindableObject bindable, object oldValue, object newValue)\n\t{\n\t}\n"),
			"MCTSG025",
			"MCTSG025:AddImplementation",
			"Implement 'OnTextChanged'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(IdeInstanceCallbackRows))]
	public Task InstanceCallbackFix_InAnIdeCompilationWithGeneratorOutput_OffersTheFix(string cultureName, string name, string source, string fixedSource, string diagnosticId, string equivalenceKey, string expectedTitle)
	{
		Assert.NotEmpty(name);
		return IdeCodeFixTestHelper.VerifyFixAsync<CallbackCodeFixProvider>(cultureName, source, fixedSource, diagnosticId, equivalenceKey, expectedTitle: expectedTitle);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task MakeStatic_InAnIdeCompilationWithGeneratorOutput_WhenCodeCallsTheCallbackThroughAnInstance_OffersNoFix(string cultureName)
	{
		var source = CreateIdeRegularHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tvoid OnTextChanged(BindableObject bindable, object oldValue, object newValue) { }\n\n\tstatic void Call(Host host) => host.OnTextChanged(host, \"a\", \"b\");\n");

		return IdeCodeFixTestHelper.VerifyNoFixAsync<CallbackCodeFixProvider>(cultureName, source, "MCTSG011", "MCTSG011:MakeStatic");
	}
}