using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CommunityToolkit.Maui.SourceGenerators.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// Runs all three generators over a source and reports everything that is wrong with the result: errors anywhere, warnings in generated files and generator diagnostics.
/// Strict mode removes the generated files' pragmas first, so the report shows every warning the shipped pragmas hide.
/// </summary>
static partial class GeneratedCodeCompilation
{
	public static readonly string[] CultureNames = ["", "tr-TR", "az-Latn-AZ"];

	// Generated code names the user's members, which may be deprecated, hidden or `field`-named; these are the only warnings the generators knowingly cause.
	static readonly string[] knownGeneratedCodeWarningIds = ["CS0108", "CS0109", "CS9258"];
	static readonly string[] deprecationWarningIds = ["CS0612", "CS0618"];

	public const string DefaultSourceFilePath = "UserSource.cs";

	public static GeneratedCodeResult Run(string source, string cultureName, CancellationToken cancellationToken, IReadOnlyList<MetadataReference>? extraReferences = null, bool isStrict = false, LanguageVersion languageVersion = LanguageVersion.Preview, bool allowUnsafe = false, IReadOnlyList<IIncrementalGenerator>? extraGenerators = null, string? globalAnalyzerConfigText = null) =>
		Run([new UserSourceFile(DefaultSourceFilePath, source)], cultureName, cancellationToken, extraReferences, isStrict, languageVersion, allowUnsafe, extraGenerators, globalAnalyzerConfigText);

	/// <summary>
	/// Runs the generators over several source files, for example partial classes declared across files.
	/// </summary>
	public static GeneratedCodeResult Run(IReadOnlyList<UserSourceFile> sourceFiles, string cultureName, CancellationToken cancellationToken, IReadOnlyList<MetadataReference>? extraReferences = null, bool isStrict = false, LanguageVersion languageVersion = LanguageVersion.Preview, bool allowUnsafe = false, IReadOnlyList<IIncrementalGenerator>? extraGenerators = null, string? globalAnalyzerConfigText = null)
	{
		var originalCulture = CultureInfo.CurrentCulture;
		var originalUiCulture = CultureInfo.CurrentUICulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo(cultureName);
			CultureInfo.CurrentUICulture = new CultureInfo(cultureName);

			var parseOptions = new CSharpParseOptions(languageVersion, DocumentationMode.Diagnose);
			var compilation = CSharpCompilation.Create(
				"GeneratedCodeAssembly",
				sourceFiles.Select(file => CSharpSyntaxTree.ParseText(SourceText.From(file.Text, Encoding.UTF8), parseOptions, file.Path, cancellationToken)),
				[.. GeneratorCultureTests.GetReferences(), .. extraReferences ?? []],
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, warningLevel: 9999, allowUnsafe: allowUnsafe)
					.WithSyntaxTreeOptionsProvider(globalAnalyzerConfigText is null ? null : new AnalyzerConfigSyntaxTreeOptionsProvider(AnalyzerConfigSet.Create(System.Collections.Immutable.ImmutableArray.Create(AnalyzerConfig.Parse($"is_global = true\n{globalAnalyzerConfigText}", "/.globalconfig"))))));

			var driver = CSharpGeneratorDriver.Create(
				[new BindablePropertyAttributeSourceGenerator().AsSourceGenerator(), new AttachedBindablePropertyAttributeSourceGenerator().AsSourceGenerator(), new TextColorToGenerator().AsSourceGenerator(), .. (extraGenerators ?? []).Select(static generator => generator.AsSourceGenerator())],
				parseOptions: parseOptions);
			driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics, cancellationToken);

			if (isStrict)
			{
				outputCompilation = RemovePragmasFromGeneratedTrees(outputCompilation, parseOptions, cancellationToken);
			}

			var generatedTrees = outputCompilation.SyntaxTrees.Where(static tree => IsGeneratedFile(tree.FilePath)).ToList();
			var generatedSources = generatedTrees.ToDictionary(static tree => GetGeneratorFolderAndFileName(tree.FilePath), tree => tree.GetText(cancellationToken).ToString(), StringComparer.Ordinal);
			var generatedPaths = generatedTrees.Select(static tree => tree.FilePath).ToHashSet(StringComparer.Ordinal);

			// Analyzers see the compilation after every generator has run, exactly like in a real build.
			var analyzerDiagnostics = outputCompilation
				.WithAnalyzers([new BindablePropertyCallbackAnalyzer(), new BindablePropertyDeclarationAnalyzer()])
				.GetAnalyzerDiagnosticsAsync(cancellationToken)
				.GetAwaiter()
				.GetResult();

			var compilationAndGeneratorDiagnostics = outputCompilation.GetDiagnostics(cancellationToken)
				.Concat(generatorDiagnostics)
				.Concat(analyzerDiagnostics)
				.ToList();

			var diagnostics = compilationAndGeneratorDiagnostics
				.Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)
				.Where(diagnostic => diagnostic.Severity is DiagnosticSeverity.Error || diagnostic.Location.SourceTree is null || generatedPaths.Contains(diagnostic.Location.SourceTree.FilePath))
				.Select(static diagnostic => CreateReportedDiagnostic(diagnostic))
				.ToList();

			var allDiagnostics = compilationAndGeneratorDiagnostics
				.Select(static diagnostic => CreateReportedDiagnostic(diagnostic))
				.ToList();

			// csc stops before it collects analyzer diagnostics when parsing or declaring types already failed.
			var hasParseOrDeclarationErrors = outputCompilation.GetParseDiagnostics(cancellationToken).Concat(outputCompilation.GetDeclarationDiagnostics(cancellationToken)).Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
			var commandLineBuildDiagnostics = hasParseOrDeclarationErrors
				? allDiagnostics.Where(diagnostic => !analyzerDiagnostics.Any(analyzerDiagnostic => analyzerDiagnostic.Id == diagnostic.Id && analyzerDiagnostic.ToString() == diagnostic.Text)).ToList()
				: allDiagnostics;

			return new GeneratedCodeResult(generatedSources, diagnostics, allDiagnostics, commandLineBuildDiagnostics);
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUiCulture;
		}
	}

	public static void AssertCompilesCleanly(string source, string cultureName, params string[] expectedFileNameFragments) =>
		AssertCompilesCleanly(source, cultureName, [], [], expectedFileNameFragments);

	public static void AssertCompilesCleanlyAllowingUnsafe(string source, string cultureName, params string[] expectedFileNameFragments) =>
		AssertCompilesCleanly(source, cultureName, [], [], allowUnsafe: true, expectedFileNameFragments);

	/// <summary>
	/// The shipped output must report nothing; the strict output may report only the known categories and the diagnostic IDs the source itself declares.
	/// </summary>
	public static void AssertCompilesCleanly(string source, string cultureName, IReadOnlyList<MetadataReference> extraReferences, IReadOnlyList<string> additionalExpectedIds, params string[] expectedFileNameFragments) =>
		AssertCompilesCleanly(source, cultureName, extraReferences, additionalExpectedIds, allowUnsafe: false, expectedFileNameFragments);

	static void AssertCompilesCleanly(string source, string cultureName, IReadOnlyList<MetadataReference> extraReferences, IReadOnlyList<string> additionalExpectedIds, bool allowUnsafe, params string[] expectedFileNameFragments)
	{
		var shipped = Run(source, cultureName, TestContext.Current.CancellationToken, extraReferences, allowUnsafe: allowUnsafe);

		Assert.True(shipped.Diagnostics.Count == 0, string.Join(Environment.NewLine, shipped.Diagnostics));
		AssertContainsFiles(shipped, expectedFileNameFragments);

		var strict = Run(source, cultureName, TestContext.Current.CancellationToken, extraReferences, isStrict: true, allowUnsafe: allowUnsafe);
		var expectedIds = GetExpectedStrictIds(source, additionalExpectedIds);
		var unexpected = strict.Findings.Where(finding => !expectedIds.Contains(finding.Id)).Select(static finding => finding.Text).ToList();

		Assert.True(unexpected.Count == 0, string.Join(Environment.NewLine, unexpected));
	}

	public static GeneratedCodeResult RunStrict(string source, string cultureName, IReadOnlyList<MetadataReference>? extraReferences = null) =>
		Run(source, cultureName, TestContext.Current.CancellationToken, extraReferences, isStrict: true);

	public static HashSet<string> GetExpectedStrictIds(string source, IEnumerable<string> additionalExpectedIds)
	{
		var declaredIds = ObsoleteDiagnosticIdRegex().Matches(source).Concat(ExperimentalIdRegex().Matches(source))
			.Select(static match => Regex.Unescape(match.Groups["id"].Value));

		var deprecationIds = source.Contains("Obsolete", StringComparison.Ordinal) ? deprecationWarningIds : [];
		return [.. knownGeneratedCodeWarningIds, .. deprecationIds, .. declaredIds, .. additionalExpectedIds];
	}

	static void AssertContainsFiles(GeneratedCodeResult result, IEnumerable<string> expectedFileNameFragments)
	{
		foreach (var fragment in expectedFileNameFragments)
		{
			Assert.True(result.Sources.Keys.Any(fileName => fileName.Contains(fragment, StringComparison.Ordinal)), $"No generated file contains \"{fragment}\". Generated: {string.Join(", ", result.Sources.Keys)}");
		}
	}

	static Compilation RemovePragmasFromGeneratedTrees(Compilation compilation, CSharpParseOptions parseOptions, CancellationToken cancellationToken)
	{
		foreach (var tree in compilation.SyntaxTrees.Where(static tree => IsGeneratedFile(tree.FilePath)).ToList())
		{
			var linesWithoutWarningPragmas = tree.GetText(cancellationToken).ToString()
				.Split('\n')
				.Where(static line => !line.StartsWith("#pragma warning", StringComparison.Ordinal));
			var strippedTree = CSharpSyntaxTree.ParseText(SourceText.From(string.Join('\n', linesWithoutWarningPragmas), Encoding.UTF8), parseOptions, tree.FilePath, cancellationToken);
			compilation = compilation.ReplaceSyntaxTree(tree, strippedTree);
		}

		return compilation;
	}

	[GeneratedRegex(@"DiagnosticId\s*=\s*""(?<id>(?:[^""\\]|\\.)*)""")]
	private static partial Regex ObsoleteDiagnosticIdRegex();

	[GeneratedRegex(@"Experimental\(\s*""(?<id>(?:[^""\\]|\\.)*)""\s*\)")]
	private static partial Regex ExperimentalIdRegex();

	static string GetFilePath(Diagnostic diagnostic) => diagnostic.Location.GetLineSpan().Path;

	static string GetGeneratorFolderAndFileName(string filePath) =>
		$"{Path.GetFileName(Path.GetDirectoryName(filePath))}/{Path.GetFileName(filePath)}";

	static ReportedDiagnostic CreateReportedDiagnostic(Diagnostic diagnostic) =>
		new(diagnostic.Id, diagnostic.ToString(), diagnostic.Severity, GetFilePath(diagnostic), diagnostic.Location.GetLineSpan().Span, diagnostic.GetMessage(CultureInfo.InvariantCulture), diagnostic.Descriptor.HelpLinkUri, diagnostic.Properties, [.. diagnostic.AdditionalLocations.Select(static location => location.GetLineSpan().Span)]);

	static bool IsGeneratedFile(string filePath) => filePath.Contains("CommunityToolkit.Maui.SourceGenerators", StringComparison.Ordinal);
}

// Parses the text exactly like a global .editorconfig, so the tests prove that dotnet_diagnostic severities reach the analyzers' rules.
sealed class AnalyzerConfigSyntaxTreeOptionsProvider(AnalyzerConfigSet analyzerConfigSet) : SyntaxTreeOptionsProvider
{
	public override GeneratedKind IsGenerated(SyntaxTree tree, CancellationToken cancellationToken) => GeneratedKind.Unknown;

	public override bool TryGetDiagnosticValue(SyntaxTree tree, string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity) =>
		analyzerConfigSet.GetOptionsForSourcePath(tree.FilePath).TreeOptions.TryGetValue(diagnosticId, out severity);

	public override bool TryGetGlobalDiagnosticValue(string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity) =>
		analyzerConfigSet.GlobalConfigOptions.TreeOptions.TryGetValue(diagnosticId, out severity);

	public override bool Equals(object? obj) => ReferenceEquals(this, obj);

	public override int GetHashCode() => analyzerConfigSet.GetHashCode();
}

sealed record UserSourceFile(string Path, string Text);

sealed record ReportedDiagnostic(string Id, string Text, DiagnosticSeverity Severity = DiagnosticSeverity.Warning, string FilePath = "", LinePositionSpan LineSpan = default, string Message = "", string HelpLinkUri = "", IReadOnlyDictionary<string, string?>? Properties = null, IReadOnlyList<LinePositionSpan>? AdditionalLocationSpans = null);

/// <param name="Sources">The generated files, keyed by generator folder and file name.</param>
/// <param name="Findings">Errors anywhere, plus warnings and worse in generated files and from generators; warnings in the user's files are dropped.</param>
/// <param name="AllDiagnostics">Every diagnostic of the compilation and the generators, including user-file warnings and info.</param>
/// <param name="CommandLineBuildDiagnostics">What `dotnet build` prints: the same as <paramref name="AllDiagnostics"/>, without the analyzers' diagnostics when parsing or declaring types already failed.</param>
sealed record GeneratedCodeResult(IReadOnlyDictionary<string, string> Sources, IReadOnlyList<ReportedDiagnostic> Findings, IReadOnlyList<ReportedDiagnostic> AllDiagnostics, IReadOnlyList<ReportedDiagnostic> CommandLineBuildDiagnostics)
{
	public IReadOnlyList<string> Diagnostics => [.. Findings.Select(static finding => finding.Text)];

	public bool HasFile(string fileName) => Sources.Keys.Any(key => key.EndsWith("/" + fileName, StringComparison.Ordinal));

	public string GetSource(string fileNameEnd) =>
		Sources.Single(pair => pair.Key.EndsWith(fileNameEnd, StringComparison.Ordinal)).Value;
}