using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// `dotnet build` shows no analyzer diagnostics once a declaration error exists, so a skipped [BindableProperty] must not leave its partial property without an implementation (CS9248).
/// </summary>
public class CommandLineBuildDiagnosticsTests
{
	const string sourceHeader =
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public static class OtherCallbacks
		{
			[System.Diagnostics.Conditional("DEBUG")]
			public static void Callback(BindableObject bindable, object oldValue, object newValue) { }
		}

		""";

	public static TheoryData<string, string, string> SkippedProperties => new()
	{
		{ "protected", "MCTSG005", "[BindableProperty] protected partial string Title { get; set; }" },
		{ "private", "MCTSG005", "[BindableProperty] private partial string Title { get; set; }" },
		{ "private protected", "MCTSG005", "[BindableProperty] private protected partial string Title { get; set; }" },
		{ "static", "MCTSG017", "[BindableProperty] public static partial string Title { get; set; }" },
		{ "set-only", "MCTSG020", "[BindableProperty] public partial string Title { set; }" },
		{ "init-only protected setter", "MCTSG005", "[BindableProperty] protected partial int Count { get; init; }" },
		{ "callback without a body", "MCTSG025", "[BindableProperty(PropertyChangedMethodName = \"OtherCallbacks.Callback\")] public partial string Title { get; set; }" },
		{ "nullable protected", "MCTSG005", "[BindableProperty] protected partial string? Title { get; set; }" },
		{ "protected with an initializer", "MCTSG005", "[BindableProperty] protected partial int Count { get; set; } = 5;" },
		{ "init-only protected with an initializer", "MCTSG005", "[BindableProperty] protected partial int Count { get; init; } = 5;" },
	};

	[Theory]
	[CultureMemberData(nameof(SkippedProperties))]
	public void SkippedPartialProperty_ShowsItsDiagnosticOnTheCommandLineWithoutCS9248(string cultureName, string description, string expectedId, string propertyDeclaration)
	{
		var source = sourceHeader + $"public partial class Host : View\n{{\n\t{propertyDeclaration}\n}}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var reported = result.CommandLineBuildDiagnostics.Where(diagnostic => diagnostic.Id == expectedId).ToList();
		Assert.True(reported.Count is 1, $"{description}: expected one {expectedId} on the command line, found: {string.Join(Environment.NewLine, result.CommandLineBuildDiagnostics.Select(static diagnostic => diagnostic.Text))}");
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, reported[0].FilePath);
		Assert.Equal(sourceHeader.Split('\n').Length + 1, reported[0].LineSpan.Start.Line);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS9248" or "CS8795");
		Assert.DoesNotContain(result.Findings, static finding => finding.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath && finding.Severity is DiagnosticSeverity.Error);
	}

	[Theory]
	[CultureMemberData(nameof(SkippedProperties))]
	public void SkippedPartialProperty_DoesNotHideAnotherHostsAnalyzerDiagnostic(string cultureName, string description, string expectedId, string propertyDeclaration)
	{
		var source = sourceHeader + $"public partial class Host : View\n{{\n\t{propertyDeclaration}\n}}\n\n[AttachedBindableProperty<int>(\"count\")]\npublic partial class AttachedHost : View\n{{\n}}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.CommandLineBuildDiagnostics.Any(static diagnostic => diagnostic.Id is "MCTSG008"), $"{description}: MCTSG008 is hidden: {string.Join(Environment.NewLine, result.CommandLineBuildDiagnostics.Select(static diagnostic => diagnostic.Text))}");
		Assert.Contains(result.CommandLineBuildDiagnostics, diagnostic => diagnostic.Id == expectedId);
	}

	[Theory]
	[CultureMemberData(nameof(SkippedProperties))]
	public void SkippedPartialProperty_StaysSkippedWhenAnotherPropertyOfTheHostIsGenerated(string cultureName, string description, string expectedId, string propertyDeclaration)
	{
		var source = sourceHeader + $"public partial class Host : View\n{{\n\t{propertyDeclaration}\n\n\t[BindableProperty] public partial int Other {{ get; set; }}\n}}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.CommandLineBuildDiagnostics.Any(diagnostic => diagnostic.Id == expectedId), description);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS9248" or "CS8795");
		Assert.DoesNotContain(result.Findings, static finding => finding.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath && finding.Severity is DiagnosticSeverity.Error);
		Assert.Contains("OtherProperty", result.GetSource("Probe.Host.g.cs"), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void SkippedPartialPropertyWithAnInitializerUnderCSharp13_ShowsItsDiagnosticWithoutErrorsInGeneratedFiles(string cultureName)
	{
		var source = sourceHeader + "public partial class Host : View\n{\n\t[BindableProperty] protected partial int Count { get; set; } = 5;\n}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, languageVersion: LanguageVersion.CSharp13);

		Assert.Contains(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG005");
		Assert.DoesNotContain(result.Findings, static finding => finding.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath && finding.Severity is DiagnosticSeverity.Error);
	}

	public static TheoryData<string, string, string> SkippedAttachedAccessors => new()
	{
		{ "getter with the wrong type", "MCTSG031", "public static partial string GetRating(BindableObject bindable);" },
		{ "setter with the wrong type", "MCTSG031", "public static partial void SetRating(BindableObject bindable, string value);" },
		{ "getter and setter with the wrong type", "MCTSG031", "public static partial string GetRating(BindableObject bindable);\n\tpublic static partial void SetRating(BindableObject bindable, string value);" },
		{ "extension getter with the wrong type", "MCTSG031", "public static partial string GetRating(this BindableObject bindable);" },
	};

	[Theory]
	[CultureMemberData(nameof(SkippedAttachedAccessors))]
	public void SkippedAttachedAccessor_ShowsItsDiagnosticOnTheCommandLineWithoutCS8795(string cultureName, string description, string expectedId, string accessors)
	{
		var source = sourceHeader + $"[AttachedBindableProperty<int>(\"Rating\")]\npublic static partial class Stars\n{{\n\t{accessors}\n}}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.CommandLineBuildDiagnostics.Any(diagnostic => diagnostic.Id == expectedId && diagnostic.FilePath == GeneratedCodeCompilation.DefaultSourceFilePath), $"{description}: {string.Join(Environment.NewLine, result.CommandLineBuildDiagnostics.Select(static diagnostic => diagnostic.Text))}");
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS8795" or "CS9248");
		Assert.DoesNotContain(result.Findings, static finding => finding.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath && finding.Severity is DiagnosticSeverity.Error);
	}
}