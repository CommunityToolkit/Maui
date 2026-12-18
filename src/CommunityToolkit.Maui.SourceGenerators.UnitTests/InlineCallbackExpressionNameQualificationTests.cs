using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

// The generated file repeats none of the user's non-global using directives, so a callback string that names an imported type inside a lambda or an object creation must be qualified or reported on the argument, never left to fail inside the .g.cs.
public class InlineCallbackExpressionNameQualificationTests
{
	const string callbackArgumentMarker = "PropertyChangedMethodName =";
	const string analyzerCrashedId = "AD0001";
	const string generatorCrashedId = "CS8785";

	delegate string CallbackSourceFactory(string expression, string usings);

	static readonly CallbackSourceFactory[] sourceFactories = [CreateBindablePropertySource, CreateAttachedSource];

	public static TheoryData<string, string> CallbackStringsThatNeedFileScopedUsings { get; } = new()
	{
		{ "\"(b, o, n) => Console.WriteLine()\"", "using System;" },
		{ "\"(b, o, n) => ElsewhereCallbacks.Callback(b, o, n)\"", "using Probe.Elsewhere;" },
		{ "\"new BindableProperty.BindingPropertyChangedDelegate(Callback)\"", string.Empty },
		{ "\"(b, o, n) => WriteLine()\"", "using static System.Console;" },
		{ "\"(b, o, n) => Empty<int>()\"", "using static System.Array;" },
		{ "\"(b, o, n) => Empty<int>().ToString()\"", "using static System.Array;" },
		{ "\"(b, o, n) => Repeat(o, 1)\"", "using static System.Linq.Enumerable;" },
	};

	// 17.0.0 built and ran these as written, and the generated file still resolves them, so they get no diagnostic.
	public static TheoryData<string, string> CallbackStringsTheGeneratedFileCanResolve { get; } = new()
	{
		{ "\"(b, o, n) => System.Console.WriteLine()\"", "using System;" },
		{ "\"(b, o, n) => Probe.Elsewhere.ElsewhereCallbacks.Callback(b, o, n)\"", "using Probe.Elsewhere;" },
		{ "\"new Microsoft.Maui.Controls.BindableProperty.BindingPropertyChangedDelegate(Callback)\"", string.Empty },
		{ "\"(b, o, n) => Callback(b, o, n)\"", string.Empty },
		{ "\"(Console, o, n) => Console.ToString()\"", "using System;" },
	};

	[Theory]
	[CultureMemberData(nameof(CallbackStringsThatNeedFileScopedUsings))]
	public void InlineCallbackStringNamingTypeFromFileScopedUsing_CompilesOrIsReportedOnTheArgument(string cultureName, string expression, string usings)
	{
		foreach (var createSource in sourceFactories)
		{
			var source = createSource(expression, usings);
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
			var report = FormatReport(result);

			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is generatorCrashedId or analyzerCrashedId), $"[{cultureName}] {expression}: a generator or analyzer crashed:{Environment.NewLine}{report}");

			var errorsInGeneratedFiles = result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && IsGeneratedFile(diagnostic.FilePath)).ToList();
			Assert.True(errorsInGeneratedFiles.Count is 0, $"[{cultureName}] {expression}: the generated files have errors and no MCTSG diagnostic explains them:{Environment.NewLine}{report}");

			var compiles = !result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
			var argumentLine = GetFirstLineContaining(source, callbackArgumentMarker);
			var isReportedOnTheArgument = result.AllDiagnostics.Any(diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)
				&& diagnostic.Severity >= DiagnosticSeverity.Warning
				&& diagnostic.FilePath == GeneratedCodeCompilation.DefaultSourceFilePath
				&& diagnostic.LineSpan.Start.Line == argumentLine);
			Assert.True(compiles || isReportedOnTheArgument, $"[{cultureName}] {expression}: the code does not compile and no MCTSG diagnostic is on the callback argument:{Environment.NewLine}{report}");

			if (!isReportedOnTheArgument)
			{
				var hostSource = result.Sources.Single(pair => pair.Key.EndsWith("Probe.Host.g.cs", StringComparison.Ordinal)).Value;
				Assert.True(hostSource.Contains("BindableProperty.Create(", StringComparison.Ordinal) || hostSource.Contains("BindableProperty.CreateAttached(", StringComparison.Ordinal), $"[{cultureName}] {expression}: nothing is reported and the host has no created property:{Environment.NewLine}{hostSource}");
			}
		}
	}

	[Theory]
	[CultureMemberData(nameof(CallbackStringsTheGeneratedFileCanResolve))]
	public void InlineCallbackStringTheGeneratedFileCanResolve_StaysSilentAndCompiles(string cultureName, string expression, string usings)
	{
		foreach (var createSource in sourceFactories)
		{
			var result = GeneratedCodeCompilation.Run(createSource(expression, usings), cultureName, TestContext.Current.CancellationToken);
			var report = FormatReport(result);

			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) || diagnostic.Id is generatorCrashedId or analyzerCrashedId), $"[{cultureName}] {expression}: unexpected toolkit diagnostic:{Environment.NewLine}{report}");
			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"[{cultureName}] {expression}: the code does not compile:{Environment.NewLine}{report}");
		}
	}

	static string CreateBindablePropertySource(string expression, string usings)
	{
		var host = $$"""
			public partial class Host : View
			{
			    [BindableProperty(PropertyChangedMethodName = {{expression}})]
			    public partial string Text { get; set; }

			    static void Callback(BindableObject bindable, object oldValue, object newValue) { }
			}
			""";

		return CreateFile(host, usings);
	}

	static string CreateAttachedSource(string expression, string usings)
	{
		var host = $$"""
			[AttachedBindableProperty<string>("Rank", PropertyChangedMethodName = {{expression}})]
			public partial class Host : View
			{
			    static void Callback(BindableObject bindable, object oldValue, object newValue) { }
			}
			""";

		return CreateFile(host, usings);
	}

	static string CreateFile(string host, string usings) => $$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;
		{{usings}}

		namespace Probe.Elsewhere
		{
		    public static class ElsewhereCallbacks
		    {
		        public static void Callback(BindableObject bindable, object oldValue, object newValue) { }
		    }
		}

		namespace Probe
		{
		    {{host}}
		}
		""";

	static bool IsGeneratedFile(string filePath) => filePath.Contains("CommunityToolkit.Maui.SourceGenerators", StringComparison.Ordinal);

	static int GetFirstLineContaining(string source, string marker)
	{
		var lines = source.ReplaceLineEndings("\n").Split('\n');
		var index = Array.FindIndex(lines, line => line.Contains(marker, StringComparison.Ordinal));
		Assert.True(index >= 0, $"The marker \"{marker}\" is not in the source.");
		return index;
	}

	static string FormatReport(GeneratedCodeResult result) =>
		string.Join(Environment.NewLine, result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Info).Select(static diagnostic => $"{diagnostic.Severity} {diagnostic.FilePath}({diagnostic.LineSpan.Start.Line + 1}) {diagnostic.Text}"));
}