using System.Text.RegularExpressions;
using CommunityToolkit.Maui.SourceGenerators.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class CallbackAnalyzerTests
{
	const string callbackNotFoundId = "MCTSG010";
	const string callbackNotStaticId = "MCTSG011";
	const string callbackHasNoBodyId = "MCTSG025";
	const string nonPartialRecordHostId = "MCTSG026";

	// The user's own overloads do not convert to the delegate; the matching static ones come from another generator, which the toolkit generators cannot see.
	const string overloadFromGeneratorSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Shared;

		public partial class BindableHost : View
		{
			[BindableProperty(PropertyChangedMethodName = nameof(OnTextChanged))]
			public partial string Text { get; set; }

			void OnTextChanged(BindableObject bindable, string oldValue, object newValue)
			{
			}
		}

		[AttachedBindableProperty<int>("Count", PropertyChangedMethodName = nameof(OnCountChanged))]
		public partial class AttachedHost : View
		{
			static void OnCountChanged(string text)
			{
			}
		}

		""";

	const string callbackFromGeneratorSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Shared;

		public partial class BindableHost : View
		{
			[BindableProperty(PropertyChangedMethodName = nameof(OnTextChanged))]
			public partial string Text { get; set; }
		}

		[AttachedBindableProperty<int>("Count", PropertyChangedMethodName = "OnCountChanged")]
		public partial class AttachedHost : View
		{
		}

		""";

	const string partialCallbackFromGeneratorSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Shared;

		public partial class BindableHost : View
		{
			[BindableProperty(PropertyChangedMethodName = nameof(OnTextChanged))]
			public partial string Text { get; set; }

			static partial void OnTextChanged(BindableObject bindable, object oldValue, object newValue);
		}

		[AttachedBindableProperty<int>("Count", PropertyChangedMethodName = "OnCountChanged")]
		public partial class AttachedHost : View
		{
			static partial void OnCountChanged(BindableObject bindable, object oldValue, object newValue);
		}

		""";

	const string qualifiedCallbackFromGeneratorSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Shared;

		public partial class BindableHost : View
		{
			[BindableProperty(PropertyChangedMethodName = "GeneratedCallbacks.OnTextChanged")]
			public partial string Text { get; set; }
		}

		[AttachedBindableProperty<int>("Count", PropertyChangedMethodName = "GeneratedCallbacks.OnCountChanged")]
		public partial class AttachedHost : View
		{
		}
		""";

	const string explicitGenericCallbackFromGeneratorSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Shared;

		public partial class BindableHost : View
		{
			[BindableProperty(PropertyChangedMethodName = "OnTextChanged<int>")]
			public partial string Text { get; set; }
		}

		[AttachedBindableProperty<int>("Count", PropertyChangedMethodName = "OnCountChanged<int>")]
		public partial class AttachedHost : View
		{
		}
		""";

	const string typoSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Shared;

		public partial class TypoHost : View
		{
			[BindableProperty(PropertyChangedMethodName = "OnTextChangd")]
			public partial string Text { get; set; }

			static void OnTextChanged(BindableObject bindable, object oldValue, object newValue)
			{
			}
		}

		""";

	[Theory]
	[CultureMemberData(nameof(CallbackFromGeneratorCases))]
	public void CallbackWrittenByAnotherGenerator_IsNotReportedAndCompiles(string cultureName, string source, string generatedCallbacks)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, extraGenerators: [new CallbackWritingGenerator(generatedCallbacks)]);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);

		Assert.Matches(CreatePropertyChangedArgumentPattern("OnTextChanged"), GetGeneratedSources(result, nameof(BindablePropertyAttributeSourceGenerator)));
		Assert.Matches(CreatePropertyChangedArgumentPattern("OnCountChanged"), GetGeneratedSources(result, nameof(AttachedBindablePropertyAttributeSourceGenerator)));
	}

	static string CreatePropertyChangedArgumentPattern(string callbackName) => $@"BindingMode\)\w+, null, {Regex.Escape(callbackName)}, null, null, ";

	static string GetGeneratedSources(GeneratedCodeResult result, string generatorName) =>
		string.Concat(result.Sources.Where(source => source.Key.Split('/')[0].EndsWith(generatorName, StringComparison.Ordinal)).Select(static source => source.Value));

	[Theory]
	[CultureMemberData(nameof(QualifiedCallbackFromGeneratorSources))]
	public void QualifiedCallbackWrittenByAnotherGenerator_IsNotReportedAndCompiles(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, extraGenerators: [new CallbackWritingGenerator(CallbackWritingGenerator.StaticClassMethods)]);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
		Assert.Matches(CreatePropertyChangedArgumentPattern("GeneratedCallbacks.OnTextChanged"), GetGeneratedSources(result, nameof(BindablePropertyAttributeSourceGenerator)));
		Assert.Matches(CreatePropertyChangedArgumentPattern("GeneratedCallbacks.OnCountChanged"), GetGeneratedSources(result, nameof(AttachedBindablePropertyAttributeSourceGenerator)));
	}

	public static TheoryData<string> QualifiedCallbackFromGeneratorSources => [qualifiedCallbackFromGeneratorSource];

	[Theory]
	[CultureMemberData(nameof(ExplicitGenericCallbackFromGeneratorSources))]
	public void ExplicitGenericCallbackWrittenByAnotherGenerator_IsNotReportedAndCompiles(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, extraGenerators: [new CallbackWritingGenerator(CallbackWritingGenerator.GenericStaticMethods)]);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) || diagnostic.Id is "AD0001");
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
		Assert.Matches(CreatePropertyChangedArgumentPattern("__GetTextPropertyChangedCallback()"), GetGeneratedSources(result, nameof(BindablePropertyAttributeSourceGenerator)));
		Assert.Contains("\tOnTextChanged<int>\n", GetGeneratedSources(result, nameof(BindablePropertyAttributeSourceGenerator)), StringComparison.Ordinal);
		Assert.Matches(CreatePropertyChangedArgumentPattern("__GetCountPropertyChangedCallback()"), GetGeneratedSources(result, nameof(AttachedBindablePropertyAttributeSourceGenerator)));
		Assert.Contains("\tOnCountChanged<int>\n", GetGeneratedSources(result, nameof(AttachedBindablePropertyAttributeSourceGenerator)), StringComparison.Ordinal);
	}

	public static TheoryData<string> ExplicitGenericCallbackFromGeneratorSources => [explicitGenericCallbackFromGeneratorSource];

	public static TheoryData<string, string> CallbackFromGeneratorCases => new()
	{
		{ callbackFromGeneratorSource, CallbackWritingGenerator.StaticMethods },
		{ partialCallbackFromGeneratorSource, CallbackWritingGenerator.PartialImplementations },
		{ overloadFromGeneratorSource, CallbackWritingGenerator.StaticMethods },
	};

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void OverloadsThatDoNotConvertWithoutAnotherGenerator_AreStillReported(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(overloadFromGeneratorSource, cultureName, TestContext.Current.CancellationToken);

		var notStatic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is callbackNotStaticId);
		Assert.Equal(GetLineContaining(overloadFromGeneratorSource, "nameof(OnTextChanged)"), notStatic.LineSpan.Start.Line);
		var signatureMismatch = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG012");
		Assert.Equal(GetLineContaining(overloadFromGeneratorSource, "nameof(OnCountChanged)"), signatureMismatch.LineSpan.Start.Line);
	}

	[Theory]
	[CultureMemberData(nameof(TypoSources))]
	public void RealTypo_IsReportedOnTheAttributeArgument(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is callbackNotFoundId);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath);
		Assert.Equal(GetLineContaining(source, "OnTextChangd"), diagnostic.LineSpan.Start.Line);
	}

	public static TheoryData<string> TypoSources => [typoSource];

	[Theory]
	[CultureMemberData(nameof(SuppressionSources))]
	public void ReportedRule_CanBeSuppressedWithPragmaAndSuppressMessage(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is callbackNotFoundId);
	}

	public static TheoryData<string> SuppressionSources =>
	[
		typoSource.Replace("\t[BindableProperty(", "#pragma warning disable MCTSG010\n\t[BindableProperty(", StringComparison.Ordinal).Replace("\tpublic partial string Text { get; set; }", "\tpublic partial string Text { get; set; }\n#pragma warning restore MCTSG010", StringComparison.Ordinal),
		typoSource.Replace("\t[BindableProperty(", "\t[System.Diagnostics.CodeAnalysis.SuppressMessage(\"BindablePropertyGenerator\", \"MCTSG010\")]\n\t[BindableProperty(", StringComparison.Ordinal),
	];

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void PartialCallbackWithoutImplementation_IsStillReported(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(partialCallbackFromGeneratorSource, cultureName, TestContext.Current.CancellationToken);

		Assert.Equal(2, result.AllDiagnostics.Count(static diagnostic => diagnostic.Id is callbackHasNoBodyId));
	}

	[Theory]
	[CultureMemberData(nameof(NonPartialRecordHostSources))]
	public void ClassLevelAttributeOnNonPartialRecord_ReportsOnlyTheSkipInfo(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is callbackNotFoundId or "MCTSG011");
		Assert.Contains(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG026" && diagnostic.Severity is DiagnosticSeverity.Info);
	}

	public static TheoryData<string> NonPartialRecordHostSources =>
	[
		CreateRecordHostSource("public record NonPartialHost;", "Typo"),
		CreateRecordHostSource("public record NonPartialHost;", "InstanceCallback"),
		CreateRecordHostSource("public partial record NonPartialHost;", "Typo", containerDeclaration: "public class Container"),
	];

	static string CreateRecordHostSource(string recordDeclaration, string callbackName, string? containerDeclaration = null)
	{
		var attributeLine = $"[AttachedBindableProperty<int>(\"Count\", PropertyChangedMethodName = \"{callbackName}\")]";
		var nested = containerDeclaration is null ? $"{attributeLine}\n{recordDeclaration}\n" : $"{containerDeclaration}\n{{\n{attributeLine}\n{recordDeclaration}\n}}\n";
		return $"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\nnamespace Shared;\n{nested}public partial class Other : View\n{{\n\tvoid InstanceCallback(BindableObject bindable, object oldValue, object newValue) {{ }}\n}}\n";
	}

	[Theory]
	[CultureMemberData(nameof(ConstructorLevelRecordSources))]
	public void ConstructorLevelAttributeOnNonPartialRecord_IsStillReported(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Contains(result.AllDiagnostics, static diagnostic => diagnostic.Id is callbackNotFoundId);
	}

	public static TheoryData<string> ConstructorLevelRecordSources =>
	[
		"using CommunityToolkit.Maui;\nnamespace Shared;\npublic record CtorHost\n{\n\t[AttachedBindableProperty<int>(\"Count\", PropertyChangedMethodName = \"Typo\")]\n\tpublic CtorHost() { }\n}\n",
	];

	[Theory]
	[CultureMemberData(nameof(PositionalRecordPropertySources))]
	public void PropertyTargetAttributeOnPositionalRecordParameter_IsNotReported(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is callbackNotFoundId);
	}

	public static TheoryData<string> PositionalRecordPropertySources =>
	[
		"using CommunityToolkit.Maui;\nnamespace Shared;\npublic partial record Host([property: BindableProperty(PropertyChangedMethodName = \"Typo\")] string Text);\n",
	];

	[Theory]
	[CultureMemberData(nameof(PrimaryConstructorSourcesTheGeneratorSkips))]
	public void MethodTargetAttributeOnAPrimaryConstructorTheGeneratorSkips_IsNotReported(string cultureName, string source, bool isNonPartialRecord)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is callbackNotFoundId or callbackNotStaticId);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
		Assert.Equal(isNonPartialRecord, result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is nonPartialRecordHostId && diagnostic.Severity is DiagnosticSeverity.Info));
	}

	// 17.0.0 generated nothing for these, because none of its generators matched a struct, record struct or record declaration, where a primary constructor's attributes sit. The generator still skips them, and a non-partial record's type-level attributes get MCTSG026 (Info).
	public static TheoryData<string, bool> PrimaryConstructorSourcesTheGeneratorSkips => new()
	{
		{ CreatePrimaryConstructorSource("public partial struct Host()\n{\n}", "\"Typo\""), false },
		{ CreatePrimaryConstructorSource("public partial record struct Host(int A);", "\"Typo\""), false },
		{ CreatePrimaryConstructorSource("public record Host(int A);", "\"Typo\""), true },
		{ CreatePrimaryConstructorSource("public record Host(int A)\n{\n\tvoid OnRankChanged(BindableObject bindable, object oldValue, object newValue) { }\n}", "nameof(OnRankChanged)"), true },
	};

	[Theory]
	[CultureMemberData(nameof(ConstructorSourcesTheGeneratorReads))]
	public void CallbackTypoOnAConstructorTheGeneratorReads_IsReportedOnTheArgument(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is callbackNotFoundId);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath);
		Assert.Equal(GetLineContaining(source, "\"Typo\""), diagnostic.LineSpan.Start.Line);
	}

	public static TheoryData<string> ConstructorSourcesTheGeneratorReads =>
	[
		CreatePrimaryConstructorSource("public partial class Host() : View\n{\n}", "\"Typo\""),
		CreatePrimaryConstructorSource("public partial record Host(int A);", "\"Typo\""),
		"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\nnamespace Shared;\npublic partial struct Host\n{\n\t[AttachedBindableProperty<int>(\"Rank\", PropertyChangedMethodName = \"Typo\")]\n\tpublic Host() { }\n}\n",
	];

	static string CreatePrimaryConstructorSource(string hostDeclaration, string callbackExpression) =>
		$"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\nnamespace Shared;\n[method: AttachedBindableProperty<int>(\"Rank\", PropertyChangedMethodName = {callbackExpression})]\n{hostDeclaration}\n";

	[Theory]
	[CultureMemberData(nameof(CallbackNamesNoGeneratorCanDeclareCases))]
	public void CallbackNameNoGeneratorCanDeclare_IsReportedAndLeftOutOfTheGeneratedCode(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is callbackNotFoundId);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath);
		Assert.Equal(GetLineContaining(source, "PropertyChangedMethodName ="), diagnostic.LineSpan.Start.Line);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && diagnostic.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath);
	}

	public static TheoryData<string> CallbackNamesNoGeneratorCanDeclareCases { get; } = CreateCallbackNamesNoGeneratorCanDeclareCases();

	static TheoryData<string> CreateCallbackNamesNoGeneratorCanDeclareCases()
	{
		// A method named like the first token must not make "a; b" pass as that method, because pasting the whole string still breaks the generated file.
		const string firstTokenMethod = "static void a(BindableObject bindable, object oldValue, object newValue) { }";
		var cases = new TheoryData<string>();
		foreach (var (callbackName, hostMembers) in new[] { ("", ""), ("On Changed", ""), ("1abc", ""), ("a; b", ""), ("a; b", firstTokenMethod), ("Callbacks.On Changed", "") })
		{
			cases.Add(CreateBindablePropertyHostSource(callbackName, hostMembers));
			cases.Add(CreateAttachedHostSource(callbackName, hostMembers));
		}

		return cases;
	}

	static string CreateBindablePropertyHostSource(string callbackName, string hostMembers) =>
		$"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\nnamespace Shared;\npublic partial class Host : View\n{{\n\t[BindableProperty(PropertyChangedMethodName = \"{callbackName}\")]\n\tpublic partial string Text {{ get; set; }}\n\t{hostMembers}\n}}\n";

	static string CreateAttachedHostSource(string callbackName, string hostMembers) =>
		$"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\nnamespace Shared;\n[AttachedBindableProperty<int>(\"Rank\", PropertyChangedMethodName = \"{callbackName}\")]\npublic partial class Host : View\n{{\n\t{hostMembers}\n}}\n";

	[Theory]
	[CultureMemberData(nameof(UserFilesThatLookGenerated))]
	public void CallbackRuleInAUserFileThatLooksGenerated_IsReportedOnceOnTheArgument(string cultureName, string filePath, string source, string expectedId)
	{
		var result = GeneratedCodeCompilation.Run([new UserSourceFile(filePath, source)], cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == expectedId);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal(filePath, diagnostic.FilePath);
		Assert.Equal(GetLineContaining(source, "PropertyChangedMethodName ="), diagnostic.LineSpan.Start.Line);
	}

	const string instanceCallbackMember = "void OnChanged(BindableObject bindable, object oldValue, object newValue) { }";
	const string conditionalCallbackMember = "[System.Diagnostics.Conditional(\"NEVER\")] static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }";

	// The generators read these files like any other user file, so their callback rules must not vanish.
	public static TheoryData<string, string, string> UserFilesThatLookGenerated => new()
	{
		{ "Host.g.cs", CreateBindablePropertyHostSource("Typo", string.Empty), callbackNotFoundId },
		{ "Host.designer.cs", CreateBindablePropertyHostSource("OnChanged", instanceCallbackMember), callbackNotStaticId },
		{ GeneratedCodeCompilation.DefaultSourceFilePath, "// <auto-generated/>\n" + CreateAttachedHostSource("OnChanged", instanceCallbackMember), callbackNotStaticId },
		{ "Host.generated.cs", CreateAttachedHostSource("OnChanged", conditionalCallbackMember), callbackHasNoBodyId },
	};

	static int GetLineContaining(string source, string marker) =>
		SourceText.From(source).Lines.First(line => line.ToString().Contains(marker, StringComparison.Ordinal)).LineNumber;

	sealed class CallbackWritingGenerator(string source) : IIncrementalGenerator
	{
		public const string StaticMethods =
			"""
			namespace Shared;

			public partial class BindableHost
			{
				static void OnTextChanged(Microsoft.Maui.Controls.BindableObject bindable, object oldValue, object newValue)
				{
				}
			}

			public partial class AttachedHost
			{
				static void OnCountChanged(Microsoft.Maui.Controls.BindableObject bindable, object oldValue, object newValue)
				{
				}
			}
			""";

		public const string StaticClassMethods =
			"""
			namespace Shared;

			public static class GeneratedCallbacks
			{
				public static void OnTextChanged(Microsoft.Maui.Controls.BindableObject bindable, object oldValue, object newValue)
				{
				}

				public static void OnCountChanged(Microsoft.Maui.Controls.BindableObject bindable, object oldValue, object newValue)
				{
				}
			}
			""";

		public const string GenericStaticMethods =
			"""
			namespace Shared;

			public partial class BindableHost
			{
				static void OnTextChanged<T>(Microsoft.Maui.Controls.BindableObject bindable, object oldValue, object newValue)
				{
				}
			}

			public partial class AttachedHost
			{
				static void OnCountChanged<T>(Microsoft.Maui.Controls.BindableObject bindable, object oldValue, object newValue)
				{
				}
			}
			""";

		public const string PartialImplementations =
			"""
			namespace Shared;

			public partial class BindableHost
			{
				static partial void OnTextChanged(Microsoft.Maui.Controls.BindableObject bindable, object oldValue, object newValue)
				{
				}
			}

			public partial class AttachedHost
			{
				static partial void OnCountChanged(Microsoft.Maui.Controls.BindableObject bindable, object oldValue, object newValue)
				{
				}
			}
			""";

		// Post-initialization output is visible to the other generators; a regular source output is not, which is the case the analyzer exists for.
		public void Initialize(IncrementalGeneratorInitializationContext context) =>
			context.RegisterSourceOutput(context.CompilationProvider, (productionContext, _) => productionContext.AddSource("Callbacks.g.cs", SourceText.From(source, System.Text.Encoding.UTF8)));
	}
}