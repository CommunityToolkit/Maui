using System.Globalization;
using CommunityToolkit.Maui.SourceGenerators.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// The generated file repeats none of the user's non-global using directives, so a '[' line in an *XmlDocumentation setting must have its names qualified,
/// or be reported on the argument, never left to fail inside the .g.cs.
/// </summary>
public class AttachedDocumentationAttributeLineQualificationTests
{
	const string fileLocalMarkerSourceTemplate =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using System;

		namespace Probe
		{
		    file sealed class FileLocalMarkerAttribute : Attribute
		    {
		    }

		    [AttachedBindableProperty<int>("A",
		        OPTION = "/// <summary>Doc</summary>\n[FileLocalMarker]")]
		    public static partial class Host
		    {
		    }
		}
		""";

	const string analyzerCrashedId = "AD0001";
	const string generatorCrashedId = "CS8785";
	const string attachedAttributeMarker = "[AttachedBindableProperty<int>(\"A\"";
	const string hostMetadataName = "Probe.Host";

	static readonly (string OptionName, string GeneratedMemberName)[] documentationOptions =
	[
		("BindablePropertyXmlDocumentation", "AProperty"),
		("GetterMethodXmlDocumentation", "GetA"),
		("SetterMethodXmlDocumentation", "SetA"),
	];

	// The attribute lines are written as they appear inside the user's C# string literal.
	public static TheoryData<string, string, string> AttributeLinesThatNeedFileScopedUsings { get; } = new()
	{
		{ """[Obsolete(\"x\")]""", "using System;", "System.ObsoleteAttribute" },
		{ """[Obsolete(\n\"x\")]""", "using System;", "System.ObsoleteAttribute" },
		{ """[Obsolete(\"a\"),\n EditorBrowsable(EditorBrowsableState.Never)]""", "using System; using System.ComponentModel;", "System.ComponentModel.EditorBrowsableAttribute" },
		{ "[EditorBrowsable(EditorBrowsableState.Never)]", "using System.ComponentModel;", "System.ComponentModel.EditorBrowsableAttribute" },
		{ """[Obsolete(\n\"x\")]\n[EditorBrowsable(\nEditorBrowsableState.Never)]""", "using System; using System.ComponentModel;", "System.ComponentModel.EditorBrowsableAttribute" },
		{ "[Marker]", "using Probe.Markers;", "Probe.Markers.MarkerAttribute" },
		{ """[Old(\"x\")]""", "using Old = System.ObsoleteAttribute;", "System.ObsoleteAttribute" },
		{ "[Marker(nameof(MarkerAttribute.Text))]", "using Probe.Markers;", "Probe.Markers.MarkerAttribute" },
		{ """[Marker($\"{MarkerAttribute.Text}, {nameof(MarkerAttribute)}\")]""", "using Probe.Markers;", "Probe.Markers.MarkerAttribute" },
		{ "[Marker(typeof(List<>))]", "using Probe.Markers; using System.Collections.Generic;", "Probe.Markers.MarkerAttribute" },
		{ "[Marker(new[] { typeof(List<DayOfWeek>), typeof(DayOfWeek) })]", "using Probe.Markers; using System; using System.Collections.Generic;", "Probe.Markers.MarkerAttribute" },
		{ "[Marker(checked((int)DayOfWeek.Friday + 1))]", "using Probe.Markers; using System;", "Probe.Markers.MarkerAttribute" },
	};

	// 17.0.0 built these as written and applied the attribute, and the generated file still resolves them, so they get no diagnostic.
	public static TheoryData<string, string, string> AttributeLinesTheGeneratedFileCanResolve { get; } = new()
	{
		{ """[global::System.Obsolete(\"x\")]""", "using System;", "System.ObsoleteAttribute" },
		{ """[global::System.Obsolete(\n\"x\")]""", string.Empty, "System.ObsoleteAttribute" },
		{ "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]", "using System.ComponentModel;", "System.ComponentModel.EditorBrowsableAttribute" },
		{ """[global::System.Obsolete(\n\"x\")]\n[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]""", string.Empty, "System.ComponentModel.EditorBrowsableAttribute" },
		{ """[\nglobal::System.Obsolete(\"x\")]""", string.Empty, "System.ObsoleteAttribute" },
		{ "[global::Probe.Markers.Marker]", string.Empty, "Probe.Markers.MarkerAttribute" },
	};

	[Theory]
	[CultureMemberData(nameof(AttributeLinesThatNeedFileScopedUsings))]
	public void AttributeLineNamingTypeFromFileScopedUsing_IsQualifiedAndAppliedToTheGeneratedMember(string cultureName, string attributeLine, string usings, string attributeClassName)
	{
		foreach (var (optionName, generatedMemberName) in documentationOptions)
		{
			var source = CreateSource(optionName, attributeLine, usings);
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
			var report = FormatReport(result);
			var rowName = $"[{cultureName}] {optionName} = {attributeLine} with '{usings}'";

			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is generatorCrashedId or analyzerCrashedId), $"{rowName}: a generator or analyzer crashed:{Environment.NewLine}{report}");

			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)), $"{rowName}: unexpected toolkit diagnostic:{Environment.NewLine}{report}");
			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"{rowName}: the code does not compile:{Environment.NewLine}{report}");

			var appliedAttributeClassNames = GetAttributeClassNamesOnGeneratedMember(source, cultureName, generatedMemberName);
			Assert.True(appliedAttributeClassNames.Contains(attributeClassName, StringComparer.Ordinal), $"{rowName}: {generatedMemberName} does not carry {attributeClassName}. Attributes found: {string.Join(", ", appliedAttributeClassNames)}");
		}
	}

	// C# attribute lookup ignores a visible type that is not an attribute and binds the suffixed name instead, so the line must be qualified to that attribute.
	public static TheoryData<string, string, string, string> AttributeLinesWithAVisibleNonAttributeOfTheSameName { get; } = new()
	{
		{ """[Category(\"x\")]""", "using System.ComponentModel;", "public sealed class Category { }", "System.ComponentModel.CategoryAttribute" },
		{ "[Marker]", "using Probe.Markers;", "public sealed class Marker { }", "Probe.Markers.MarkerAttribute" },
		{ """[Obsolete(\"x\")]""", "using System;", "public sealed class Obsolete { }", "System.ObsoleteAttribute" },
	};

	[Theory]
	[CultureMemberData(nameof(AttributeLinesWithAVisibleNonAttributeOfTheSameName))]
	public void AttributeLineWhoseNameAlsoMatchesAVisibleNonAttributeType_IsQualifiedToTheAttribute(string cultureName, string attributeLine, string usings, string nonAttributeDeclaration, string attributeClassName)
	{
		foreach (var (optionName, generatedMemberName) in documentationOptions)
		{
			var source = CreateSource(optionName, attributeLine, usings)
				.ReplaceLineEndings("\n")
				.Replace("namespace Probe\n{\n", $"namespace Probe\n{{\n    {nonAttributeDeclaration}\n", StringComparison.Ordinal);
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
			var report = FormatReport(result);
			var rowName = $"[{cultureName}] {optionName} = {attributeLine} next to '{nonAttributeDeclaration}'";

			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is generatorCrashedId or analyzerCrashedId), $"{rowName}: a generator or analyzer crashed:{Environment.NewLine}{report}");
			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)), $"{rowName}: unexpected toolkit diagnostic:{Environment.NewLine}{report}");
			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"{rowName}: the code does not compile:{Environment.NewLine}{report}");

			var appliedAttributeClassNames = GetAttributeClassNamesOnGeneratedMember(source, cultureName, generatedMemberName);
			Assert.True(appliedAttributeClassNames.Contains(attributeClassName, StringComparer.Ordinal), $"{rowName}: {generatedMemberName} does not carry {attributeClassName}. Attributes found: {string.Join(", ", appliedAttributeClassNames)}");
		}
	}

	[Theory]
	[CultureMemberData(nameof(AttributeLinesTheGeneratedFileCanResolve))]
	public void AttributeLineTheGeneratedFileCanResolve_StaysSilentCompilesAndIsApplied(string cultureName, string attributeLine, string usings, string attributeClassName)
	{
		foreach (var (optionName, generatedMemberName) in documentationOptions)
		{
			var source = CreateSource(optionName, attributeLine, usings);
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
			var report = FormatReport(result);
			var rowName = $"[{cultureName}] {optionName} = {attributeLine}";

			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) || diagnostic.Id is generatorCrashedId or analyzerCrashedId), $"{rowName}: unexpected toolkit diagnostic:{Environment.NewLine}{report}");
			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"{rowName}: the code does not compile:{Environment.NewLine}{report}");

			var appliedAttributeClassNames = GetAttributeClassNamesOnGeneratedMember(source, cultureName, generatedMemberName);
			Assert.True(appliedAttributeClassNames.Contains(attributeClassName, StringComparer.Ordinal), $"{rowName}: {generatedMemberName} does not carry {attributeClassName}. Attributes found: {string.Join(", ", appliedAttributeClassNames)}");
		}
	}

	[Theory]
	[CultureMemberData(nameof(DocumentationOptionNames))]
	public void AttributeLineNamingFileLocalType_IsReportedOnTheArgumentAndLeftOutOfTheGeneratedFile(string cultureName, string optionName)
	{
		var source = fileLocalMarkerSourceTemplate.Replace("OPTION", optionName, StringComparison.Ordinal);
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is generatorCrashedId or analyzerCrashedId), FormatReport(result));
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && IsGeneratedFile(diagnostic.FilePath));

		var reported = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG040");
		Assert.Equal(DiagnosticSeverity.Error, reported.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, reported.FilePath);
		Assert.Equal(GetFirstLineContaining(source, $"{optionName} ="), reported.LineSpan.Start.Line);
		Assert.Contains("FileLocalMarker", reported.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("FileLocalMarker", result.GetSource("Host.g.cs"), StringComparison.Ordinal);
	}

	[Theory]
	[CultureMemberData(nameof(DocumentationOptionNames))]
	public void MultilineAttributeLineNamingFileLocalTypeOnContinuationLine_IsReportedOnTheArgument(string cultureName, string optionName)
	{
		var source = fileLocalMarkerSourceTemplate
			.Replace("[FileLocalMarker]", """[System.Obsolete(\"a\"),\n FileLocalMarker]""", StringComparison.Ordinal)
			.Replace("OPTION", optionName, StringComparison.Ordinal);
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is generatorCrashedId or analyzerCrashedId), FormatReport(result));
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && IsGeneratedFile(diagnostic.FilePath));

		var reported = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG040");
		Assert.Equal(DiagnosticSeverity.Error, reported.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, reported.FilePath);
		Assert.Equal(GetFirstLineContaining(source, $"{optionName} ="), reported.LineSpan.Start.Line);
		Assert.Contains("FileLocalMarker", reported.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("FileLocalMarker", result.GetSource("Host.g.cs"), StringComparison.Ordinal);
	}

	[Theory]
	[CultureMemberData(nameof(DocumentationOptionNames))]
	public void AttributeLineNamingAnAliasNoOtherFileCanUse_IsReportedOnTheArgumentAndLeftOutOfTheGeneratedFile(string cultureName, string optionName)
	{
		// Arrange
		var vendorLibrary = CSharpCompilation.Create(
			"VendorLibrary",
			[CSharpSyntaxTree.ParseText("namespace Vendor.Markers; public sealed class MarkerAttribute : System.Attribute { }", cancellationToken: TestContext.Current.CancellationToken)],
			GeneratorCultureTests.GetReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).ToMetadataReference(["Vendor"]);
		var fileLocalSource = $$"""
			using CommunityToolkit.Maui;
			using Marker = Probe.HiddenAttribute;

			namespace Probe;

			file sealed class HiddenAttribute : System.Attribute { }

			[AttachedBindableProperty<int>("A", {{optionName}} = "[Marker]")]
			public static partial class Host { }
			""";
		var externAliasSource = $$"""
			extern alias Vendor;
			using CommunityToolkit.Maui;

			namespace Probe;

			[AttachedBindableProperty<int>("A", {{optionName}} = "[Vendor::Vendor.Markers.Marker]")]
			public static partial class Host { }
			""";

		foreach (var source in new[] { fileLocalSource, externAliasSource })
		{
			// Act
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, extraReferences: [vendorLibrary]);

			// Assert
			var error = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
			Assert.Equal("MCTSG040", error.Id);
			Assert.Equal(GetFirstLineContaining(source, $"{optionName} ="), error.LineSpan.Start.Line);
		}
	}

	[Theory]
	[CultureMemberData(nameof(DocumentationOptionNames))]
	public void AttributeLineNamingAnAttributeOfAFileScopedAndAGlobalUsing_KeepsTheOneOfTheGlobalUsing(string cultureName, string optionName)
	{
		// Arrange
		var generatedMemberName = documentationOptions.Single(option => option.OptionName == optionName).GeneratedMemberName;
		var source = $$"""
			global using Probe.Shared;
			using CommunityToolkit.Maui;
			using Probe.Another;

			namespace Probe.Shared { public sealed class MarkerAttribute : System.Attribute { } }

			namespace Probe.Another { public sealed class MarkerAttribute : System.Attribute { } }

			namespace Probe
			{
				[AttachedBindableProperty<int>("A", {{optionName}} = "[Marker]")]
				public static partial class Host { }
			}
			""";

		// Act
		var attributeClassNames = GetAttributeClassNamesOnGeneratedMember(source, cultureName, generatedMemberName);

		// Assert
		Assert.Contains("Probe.Shared.MarkerAttribute", attributeClassNames);
		Assert.DoesNotContain("Probe.Another.MarkerAttribute", attributeClassNames);
	}

	[Theory]
	[CultureMemberData(nameof(DocumentationOptionNames))]
	public void AttributeLineThatIsNotAValidAttributeList_DoesNotCrashAndStaysAsWritten(string cultureName, string optionName)
	{
		var source = CreateSource(optionName, "[Obsolete(", "using System;");
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is generatorCrashedId or analyzerCrashedId), FormatReport(result));
		Assert.Contains("[Obsolete(", result.GetSource("Host.g.cs"), StringComparison.Ordinal);
	}

	[Theory]
	[CultureMemberData(nameof(DocumentationOptionNames))]
	public void MultilineAttributeListFollowedByAnotherList_IsEmittedOnceAndKeepsTheSecondList(string cultureName, string optionName)
	{
		// Roslyn normalizes the whitespace inside the emitted list, so the list that spanned two lines comes out on one.
		const string firstListFollowedBySecondList = "[global::System.Obsolete(\"x\")]\n[global::System.ComponentModel.EditorBrowsable(";
		var source = CreateSource(optionName, """[global::System.Obsolete(\n\"x\")]\n[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]""", string.Empty);
		var generatedSource = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken).GetSource("Host.g.cs").ReplaceLineEndings("\n");
		generatedSource = string.Join("\n", generatedSource.Split('\n').Select(static line => line.Trim()));

		Assert.Equal(1, CountOccurrences(generatedSource, firstListFollowedBySecondList));
		Assert.Equal(1, CountOccurrences(generatedSource, "[global::System.Obsolete("));
		Assert.DoesNotContain("/// \"x\")]", generatedSource, StringComparison.Ordinal);
	}

	public static TheoryData<string> DocumentationOptionNames { get; } = [.. documentationOptions.Select(static option => option.OptionName)];

	static string CreateSource(string optionName, string attributeLine, string usings) => $$"""
		using CommunityToolkit.Maui;
		{{usings}}

		namespace Probe.Markers
		{
		    [global::System.AttributeUsage(global::System.AttributeTargets.All)]
		    public sealed class MarkerAttribute(object? value = null) : global::System.Attribute
		    {
		        public const string Text = "text";
		        public object? Value => value;
		    }
		}

		namespace Probe
		{
		    [AttachedBindableProperty<int>("A",
		        {{optionName}} = "/// <summary>Doc</summary>\n{{attributeLine}}")]
		    public static partial class Host
		    {
		    }
		}
		""";

	static IReadOnlyList<string> GetAttributeClassNamesOnGeneratedMember(string source, string cultureName, string generatedMemberName)
	{
		var originalCulture = CultureInfo.CurrentCulture;
		var originalUiCulture = CultureInfo.CurrentUICulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo(cultureName);
			CultureInfo.CurrentUICulture = new CultureInfo(cultureName);

			var cancellationToken = TestContext.Current.CancellationToken;
			var parseOptions = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Diagnose);
			var compilation = CSharpCompilation.Create(
				"AttachedDocumentationAttributeLineQualificationTests",
				[CSharpSyntaxTree.ParseText(source, parseOptions, GeneratedCodeCompilation.DefaultSourceFilePath, cancellationToken: cancellationToken)],
				GeneratorCultureTests.GetReferences(),
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

			CSharpGeneratorDriver.Create([new AttachedBindablePropertyAttributeSourceGenerator().AsSourceGenerator()], parseOptions: parseOptions)
				.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out _, cancellationToken);

			var host = outputCompilation.GetTypeByMetadataName(hostMetadataName);
			Assert.NotNull(host);

			var generatedMembers = host.GetMembers(generatedMemberName);
			Assert.False(generatedMembers.IsEmpty, $"{hostMetadataName} has no generated member {generatedMemberName}.");

			return [.. generatedMembers
				.SelectMany(static member => member.GetAttributes())
				.Select(static attribute => attribute.AttributeClass?.ToDisplayString() ?? string.Empty)];
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUiCulture;
		}
	}

	static int CountOccurrences(string text, string value)
	{
		var count = 0;
		for (var index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
		{
			count++;
		}

		return count;
	}

	static int GetFirstLineContaining(string source, string marker)
	{
		var lines = source.ReplaceLineEndings("\n").Split('\n');
		var index = Array.FindIndex(lines, line => line.Contains(marker, StringComparison.Ordinal));
		Assert.True(index >= 0, $"The marker \"{marker}\" is not in the source.");
		return index;
	}

	static bool IsGeneratedFile(string filePath) => filePath.Contains("CommunityToolkit.Maui.SourceGenerators", StringComparison.Ordinal);

	static string FormatReport(GeneratedCodeResult result) =>
		string.Join(Environment.NewLine, result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Info).Select(static diagnostic => $"{diagnostic.Severity} {diagnostic.FilePath}({diagnostic.LineSpan.Start.Line + 1}) {diagnostic.Text}"));
}