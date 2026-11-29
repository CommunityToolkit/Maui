using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

// BindableProperty stores every value as object, so a type that cannot be boxed or cast from object can never be generated.
// void is left out: the compiler already rejects a void property in the user's own code (CS0547).
public class BindablePropertyTypeMustBeStorableAsObjectTests
{
	const string analyzerCrashedId = "AD0001";
	const string generatorCrashedId = "CS8785";

	static readonly Dictionary<string, PropertyCase> casesByPropertyName = new(StringComparer.Ordinal)
	{
		["PointerValue"] = new("", "public unsafe partial int* PointerValue { get; set; }", "public unsafe partial int* PointerValue { get => null; set { } }"),
		["FunctionPointerValue"] = new("unsafe ", "public partial delegate*<int, int> FunctionPointerValue { get; set; }", "public partial delegate*<int, int> FunctionPointerValue { get => null; set { } }"),
		["RefValue"] = new("", "public partial ref int RefValue { get; }", "static int refValueStorage; public partial ref int RefValue { get => ref refValueStorage; }"),
		["SpanValue"] = new("", "public partial System.Span<int> SpanValue { get; set; }", "public partial System.Span<int> SpanValue { get => default; set { } }"),
		["RefReadOnlyValue"] = new("", "public partial ref readonly int RefReadOnlyValue { get; }", "static int refReadOnlyValueStorage; public partial ref readonly int RefReadOnlyValue { get => ref refReadOnlyValueStorage; }"),
	};

	public static TheoryData<string> PropertyNames => [.. casesByPropertyName.Keys];

	[Theory]
	[CultureMemberData(nameof(PropertyNames))]
	public void BindablePropertyWhoseTypeCannotBeStoredAsObject_IsReportedOnTheDeclarationAndGeneratesNoBrokenCode(string cultureName, string propertyName)
	{
		var propertyCase = casesByPropertyName[propertyName];
		var source = CreateHostSource(propertyCase.HostModifiers, $"[BindableProperty]\n\t{propertyCase.Declaration}");
		var expectedLine = GetFirstLineContaining(source, $"{propertyName} {{");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, allowUnsafe: true);
		var report = FormatReport(result);

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is generatorCrashedId or analyzerCrashedId), $"[{cultureName}] A generator or analyzer crashed:{Environment.NewLine}{report}");

		var toolkitDiagnostics = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)).ToList();
		Assert.True(toolkitDiagnostics.Count is 1, $"[{cultureName}] Expected one MCTSG diagnostic for '{propertyName}', got {toolkitDiagnostics.Count}:{Environment.NewLine}{report}");

		var toolkitDiagnostic = toolkitDiagnostics[0];
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, toolkitDiagnostic.FilePath);
		Assert.True(toolkitDiagnostic.LineSpan.Start.Line == expectedLine, $"[{cultureName}] {toolkitDiagnostic.Id} is on line {toolkitDiagnostic.LineSpan.Start.Line}, expected line {expectedLine}:{Environment.NewLine}{report}");
		// origin/main never built these properties, so D5b allows Error; Warning is accepted too because the property cannot build either way.
		Assert.True(toolkitDiagnostic.Severity >= DiagnosticSeverity.Warning, $"[{cultureName}] {toolkitDiagnostic.Id} is {toolkitDiagnostic.Severity}:{Environment.NewLine}{report}");
		Assert.True(toolkitDiagnostic.Text.Contains($"'{propertyName}'", StringComparison.Ordinal), $"[{cultureName}] {toolkitDiagnostic.Id} does not name '{propertyName}':{Environment.NewLine}{report}");

		var errorsInGeneratedFiles = result.AllDiagnostics
			.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && diagnostic.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath)
			.ToList();
		Assert.True(errorsInGeneratedFiles.Count is 0, $"[{cultureName}] The generated files have errors:{Environment.NewLine}{report}");
	}

	// Control: proves each declaration is valid C#, so a failure above comes from the generator and not from the input.
	[Theory]
	[CultureMemberData(nameof(PropertyNames))]
	public void PropertyWhoseTypeCannotBeStoredAsObject_CompilesWithAHandWrittenImplementation(string cultureName, string propertyName)
	{
		var propertyCase = casesByPropertyName[propertyName];
		var source = CreateHostSource(propertyCase.HostModifiers, $"{propertyCase.Declaration}\n\t{propertyCase.HandWrittenImplementation}");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, allowUnsafe: true);

		var errors = result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error).ToList();
		Assert.True(errors.Count is 0, $"[{cultureName}] '{propertyName}' is not valid C# even with a hand-written implementation:{Environment.NewLine}{FormatReport(result)}");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOfAGenericTypeThatAllowsRefStructs_IsReportedOnTheDeclaration(string cultureName)
	{
		const string source =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Probe;

			public partial class Host<T> : View where T : allows ref struct
			{
				[BindableProperty]
				public partial T Value { get; set; }
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG038" && diagnostic.FilePath == GeneratedCodeCompilation.DefaultSourceFilePath);
		Assert.DoesNotContain(result.Findings, static finding => finding.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath && finding.Severity is DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("", "int")]
	[InlineData("tr-TR", "string")]
	[InlineData("az-Latn-AZ", "System.Collections.Generic.List<int>")]
	public void BindablePropertyOfAnOrdinaryType_IsNotReported(string cultureName, string typeName)
	{
		var source = CreateHostSource(string.Empty, $"[BindableProperty]\n\tpublic partial {typeName}? Value {{ get; set; }}");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG038");
	}

	static string CreateHostSource(string hostModifiers, string members) =>
		/* language=C#-test */
		//lang=csharp
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public {{hostModifiers}}partial class Host : View
		{
			{{members}}
		}
		""";

	static int GetFirstLineContaining(string source, string marker)
	{
		var lines = source.ReplaceLineEndings("\n").Split('\n');
		var index = Array.FindIndex(lines, line => line.Contains(marker, StringComparison.Ordinal));
		Assert.True(index >= 0, $"The marker \"{marker}\" is not in the source.");
		return index;
	}

	static string FormatReport(GeneratedCodeResult result) =>
		string.Join(Environment.NewLine, result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Info).Select(static diagnostic => $"{diagnostic.Severity} {diagnostic.Text}"));

	sealed record PropertyCase(string HostModifiers, string Declaration, string HandWrittenImplementation);
}