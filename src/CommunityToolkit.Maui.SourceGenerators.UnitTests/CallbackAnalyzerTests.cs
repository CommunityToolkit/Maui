using CommunityToolkit.Maui.SourceGenerators.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class CallbackAnalyzerTests
{
	const string callbackNotFoundId = "MCTSG010";
	const string callbackHasNoBodyId = "MCTSG025";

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

	static string CreatePropertyChangedArgumentPattern(string callbackName) => $@"BindingMode\)\w+, null, {System.Text.RegularExpressions.Regex.Escape(callbackName)}, null, null, ";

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

	public static TheoryData<string, string> CallbackFromGeneratorCases => new()
	{
		{ callbackFromGeneratorSource, CallbackWritingGenerator.StaticMethods },
		{ partialCallbackFromGeneratorSource, CallbackWritingGenerator.PartialImplementations },
	};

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