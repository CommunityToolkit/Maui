using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace CommunityToolkit.Maui.Analyzers.UnitTests;

public static partial class CSharpAnalyzerVerifier<TAnalyzer>
	where TAnalyzer : DiagnosticAnalyzer, new()
{
	/// <inheritdoc cref="AnalyzerVerifier{TAnalyzer, TTest, TVerifier}.Diagnostic()"/>
	public static DiagnosticResult Diagnostic()
		=> CSharpAnalyzerVerifier<TAnalyzer, DefaultVerifier>.Diagnostic();

	/// <inheritdoc cref="AnalyzerVerifier{TAnalyzer, TTest, TVerifier}.Diagnostic(string)"/>
	public static DiagnosticResult Diagnostic(string diagnosticId)
		=> CSharpAnalyzerVerifier<TAnalyzer, DefaultVerifier>.Diagnostic(diagnosticId);

	/// <inheritdoc cref="AnalyzerVerifier{TAnalyzer, TTest, TVerifier}.Diagnostic(DiagnosticDescriptor)"/>
	public static DiagnosticResult Diagnostic(DiagnosticDescriptor descriptor)
		=> CSharpAnalyzerVerifier<TAnalyzer, DefaultVerifier>.Diagnostic(descriptor);

	/// <inheritdoc cref="AnalyzerVerifier{TAnalyzer, TTest, TVerifier}.VerifyAnalyzerAsync(string, DiagnosticResult[])"/>
	public static async Task VerifyAnalyzerAsync(string source, Type[] assembliesUnderTest, params IReadOnlyList<DiagnosticResult> expected)
	{
		var test = new Test(assembliesUnderTest)
		{
			TestCode = source,
		};

		test.ExpectedDiagnostics.AddRange(expected);
		await test.RunAsync(TestContext.Current.CancellationToken);
	}

	/// <summary>Verifies a source file together with files that the build passes to analyzers, such as XAML.</summary>
	public static async Task VerifyAnalyzerAsync(string source, Type[] assembliesUnderTest, IReadOnlyList<(string FileName, string Content)> additionalFiles, params IReadOnlyList<DiagnosticResult> expected)
	{
		var test = new Test(assembliesUnderTest)
		{
			TestCode = source,
		};

		foreach (var (fileName, content) in additionalFiles)
		{
			test.TestState.AdditionalFiles.Add((fileName, content));
		}

		test.ExpectedDiagnostics.AddRange(expected);
		await test.RunAsync(TestContext.Current.CancellationToken);
	}
}