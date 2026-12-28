using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class InlineCallbackDiagnosticTests
{
	const string diagnosticId = "MCTSG044";

	// Each property is on its own line, so the line of a diagnostic names the property it belongs to.
	const string source =
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;
		using MyApp.Styles;

		namespace Probe
		{
			[AttachedBindableProperty<int>("Rank", PropertyChangedMethodName = "(b, o, n) => Missing(n)")]
			public partial class Card : ContentView
			{
				[BindableProperty(PropertyChangedMethodName = "(b, o, n) => ((Card)b).Refersh()")] public partial string MistypedMember { get; set; }
				[BindableProperty(PropertyChangedMethodName = "(b, o, n) => { if (n is Status status) Aply(status); }")] public partial string TypoBehindDeclaredVariable { get; set; }
				[BindableProperty(PropertyChangedMethodName = "(b, o) => { }")] public partial string WrongParameterCount { get; set; }
				[BindableProperty(PropertyChangedMethodName = "(b, o, n) => FileLocalHelpers.Run()")] public partial string FileLocalType { get; set; }
				[BindableProperty(PropertyChangedMethodName = "(b, o, n) => Aply(n)", CoerceValueMethodName = "(b, v) => Coerse(v)")] public partial string TwoWrongCallbacks { get; set; }
				[BindableProperty(PropertyChangedMethodName = "MissingMethod", CoerceValueMethodName = "(b, v) => Coerse(v)")] public partial string WrongNameAndWrongCode { get; set; }
				[BindableProperty(PropertyChangedMethodName = "(b, o, n) => Apply(Status.Active)")] public partial string CorrectCode { get; set; }
				[BindableProperty(PropertyChangedMethodName = nameof(OnChanged))] public partial string MethodNamedWithNameof { get; set; }
				[BindableProperty(PropertyChangedMethodName = "(b, o, n) => { Apply(n);")] public partial string UnclosedLambda { get; set; }
				[BindableProperty(PropertyChangedMethodName = "delegate(BindableObject b, object o, object n) { Apply(n);")] public partial string UnclosedAnonymousMethod { get; set; }
				[BindableProperty(PropertyChangedMethodName = "(b, o, n) => Apply(n);")] public partial string LambdaWithASemicolon { get; set; }
				[BindableProperty(PropertyChangedMethodName = "b, o, n => Apply(n)")] public partial string LambdaWithoutParentheses { get; set; }
				[BindableProperty(PropertyChangedMethodName = "Gauge.OnChanged")] public partial Gauge Gauge { get; set; }
				[BindableProperty(PropertyChangedMethodName = "OnChanged(")] public partial string NameThatDoesNotParse { get; set; }
				[BindableProperty(PropertyChangedMethodName = "OnChangedByInstance<int>")] public partial string GenericInstanceMethodName { get; set; }

				void Refresh() { }
				static void Apply(object? value) { }
				static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }
				void OnChangedByInstance<T>(BindableObject bindable, object oldValue, object newValue) { }
			}
		}

		namespace MyApp.Styles
		{
			public enum Status { None, Active }

			public class Gauge
			{
				[System.Obsolete("Gone", true)]
				public static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }
			}
		}

		file static class FileLocalHelpers { public static void Run() { } }
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void CodeThatDoesNotCompile_IsReportedOnItsArgumentWithTheCompilersReason(string cultureName)
	{
		// Arrange
		(string Declaration, string ArgumentName, string Reason)[] expected =
		[
			("public partial class Card", "PropertyChangedMethodName", "'Missing'"),
			("MistypedMember", "PropertyChangedMethodName", "'Refersh'"),
			("TypoBehindDeclaredVariable", "PropertyChangedMethodName", "'Aply'"),
			("WrongParameterCount", "PropertyChangedMethodName", "does not take 2 arguments"),
			("FileLocalType", "PropertyChangedMethodName", "'FileLocalHelpers'"),
			("TwoWrongCallbacks", "CoerceValueMethodName", "'Coerse'"),
			("TwoWrongCallbacks", "PropertyChangedMethodName", "'Aply'"),
			("WrongNameAndWrongCode", "CoerceValueMethodName", "'Coerse'"),
			("UnclosedLambda", "PropertyChangedMethodName", "} expected"),
			("UnclosedAnonymousMethod", "PropertyChangedMethodName", "} expected"),
			("LambdaWithASemicolon", "PropertyChangedMethodName", "';'"),
			("LambdaWithoutParentheses", "PropertyChangedMethodName", "','"),
			("Gauge", "PropertyChangedMethodName", "'Gauge.OnChanged(BindableObject, object, object)' is obsolete"),
		];
		var lines = source.ReplaceLineEndings("\n").Split('\n');

		// Act
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		// Assert
		var reported = result.AllDiagnostics
			.Where(static diagnostic => diagnostic.Id is diagnosticId)
			.Select(diagnostic => (Line: lines[diagnostic.LineSpan.Start.Line], Argument: lines[diagnostic.LineSpan.Start.Line][diagnostic.LineSpan.Start.Character..], diagnostic.Message))
			// The attached attribute stands on the line above the class that it belongs to.
			.Select(static diagnostic => (Declaration: diagnostic.Line.Contains("AttachedBindableProperty", StringComparison.Ordinal) ? "public partial class Card" : diagnostic.Line.Split("public partial ")[1].Split(' ')[1], ArgumentName: diagnostic.Argument.Split(' ')[0], diagnostic.Message))
			.OrderBy(static diagnostic => diagnostic.Declaration, StringComparer.Ordinal)
			.ThenBy(static diagnostic => diagnostic.ArgumentName, StringComparer.Ordinal)
			.ToList();
		var sortedExpected = expected.OrderBy(static row => row.Declaration, StringComparer.Ordinal).ThenBy(static row => row.ArgumentName, StringComparer.Ordinal).ToList();

		Assert.Equal(sortedExpected.Select(static row => $"{row.Declaration} {row.ArgumentName}"), reported.Select(static diagnostic => $"{diagnostic.Declaration} {diagnostic.ArgumentName}"));
		Assert.All(sortedExpected.Zip(reported), static pair => Assert.Contains(pair.First.Reason, pair.Second.Message, StringComparison.Ordinal));
		Assert.Equal(2, result.AllDiagnostics.Count(static diagnostic => diagnostic.Id is "MCTSG010"));
		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG011");
	}

	[Fact]
	public async Task CorrectedCodeWhoseGeneratedFileIsNotUpdatedYet_IsNotReported()
	{
		// Arrange
		const string wrongCode = "(b, o, n) => ((Card)b).Refersh()";
		const string correctedCode = "(b, o, n) => ((Card)b).Refresh()";
		const string wrongSource =
			$$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			public partial class Card : ContentView
			{
				[BindableProperty(PropertyChangedMethodName = "{{wrongCode}}")]
				public partial string Caption { get; set; }

				void Refresh() { }
			}
			""";
		var cancellationToken = TestContext.Current.CancellationToken;
		var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
		var wrongTree = CSharpSyntaxTree.ParseText(wrongSource, parseOptions, cancellationToken: cancellationToken);
		var compilation = CSharpCompilation.Create("StaleGeneratedFile", [wrongTree], GeneratorCultureTests.GetReferences(), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		CSharpGeneratorDriver.Create([new BindablePropertyAttributeSourceGenerator().AsSourceGenerator()], parseOptions: parseOptions)
			.RunGeneratorsAndUpdateCompilation(compilation, out var compilationOfTheLastSave, out _, cancellationToken);

		// Act
		var correctedTree = CSharpSyntaxTree.ParseText(wrongSource.Replace(wrongCode, correctedCode, StringComparison.Ordinal), parseOptions, cancellationToken: cancellationToken);
		var diagnosticsOfTheLastSave = await AnalyzeCallbacks(compilationOfTheLastSave, cancellationToken);
		var diagnosticsAfterTheCorrection = await AnalyzeCallbacks(compilationOfTheLastSave.ReplaceSyntaxTree(wrongTree, correctedTree), cancellationToken);

		// Assert
		Assert.Equal(diagnosticId, Assert.Single(diagnosticsOfTheLastSave).Id);
		Assert.Empty(diagnosticsAfterTheCorrection);
	}

	static Task<ImmutableArray<Diagnostic>> AnalyzeCallbacks(Compilation compilation, CancellationToken cancellationToken) =>
		compilation.WithAnalyzers([new BindablePropertyCallbackAnalyzer()]).GetAnalyzerDiagnosticsAsync(cancellationToken);
}