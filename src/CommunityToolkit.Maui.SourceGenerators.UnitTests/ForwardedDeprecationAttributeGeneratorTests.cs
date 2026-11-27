using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class ForwardedDeprecationAttributeGeneratorTests
{
	const string userSourcePath = "LegacyHost.cs";
	const string hostMetadataName = "DeprecationRepro.LegacyHost";
	const string obsoleteAttributeName = "System.ObsoleteAttribute";
	const string experimentalAttributeName = "System.Diagnostics.CodeAnalysis.ExperimentalAttribute";

	const string deprecatedPropertiesSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using System;
		using System.Diagnostics.CodeAnalysis;
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace DeprecationRepro;

		public partial class LegacyHost : BindableObject
		{
			[BindableProperty]
			public partial int Current { get; set; }

			[Obsolete("Use Current")]
			[BindableProperty]
			public partial int Old { get; set; }

			[Obsolete("Use Current")]
			[BindableProperty]
			public partial int OldReadOnly { get; private set; }

			[Obsolete("Use Current", true, DiagnosticId = "USR0619", UrlFormat = "https://example.invalid/{0}")]
			[BindableProperty]
			public partial int Removed { get; set; }

			[Obsolete("Use Current", true)]
			[BindableProperty]
			public partial int RemovedReadOnlyWithHelper { get; private set; } = MakeDefault(2);

			[Experimental("USR0001")]
			[BindableProperty]
			public partial int Preview { get; set; }

			static int MakeDefault(int size) => size * 2;
		}

		public static class ObsoleteConsumer
		{
			public static int ReadOld(LegacyHost host) => host.Old;

			public static BindableProperty GetOldField() => LegacyHost.OldProperty;

			public static BindableProperty GetOldReadOnlyField() => LegacyHost.OldReadOnlyProperty;

			public static BindableProperty GetRemovedField() => LegacyHost.RemovedProperty;
		}

		public static class ExperimentalConsumer
		{
			public static int ReadPreview(LegacyHost host) => host.Preview;

			public static BindableProperty GetPreviewField() => LegacyHost.PreviewProperty;
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedBindablePropertyField_IsObsolete_WhenItsPropertyIsObsolete(string cultureName)
	{
		var outputCompilation = RunBindablePropertyGenerator(cultureName);

		var obsolete = GetSingleAttributeOfGeneratedField(outputCompilation, "OldProperty", obsoleteAttributeName);

		Assert.Equal("Use Current", obsolete.ConstructorArguments[0].Value);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedReadOnlyBindablePropertyField_IsObsolete_WhenItsPropertyIsObsolete(string cultureName)
	{
		var outputCompilation = RunBindablePropertyGenerator(cultureName);

		var obsolete = GetSingleAttributeOfGeneratedField(outputCompilation, "OldReadOnlyProperty", obsoleteAttributeName);

		Assert.Equal("Use Current", obsolete.ConstructorArguments[0].Value);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedBindablePropertyField_KeepsEveryObsoleteArgument_WhenItsPropertyIsObsoleteAsError(string cultureName)
	{
		var outputCompilation = RunBindablePropertyGenerator(cultureName);

		var obsolete = GetSingleAttributeOfGeneratedField(outputCompilation, "RemovedProperty", obsoleteAttributeName);

		Assert.Equal(2, obsolete.ConstructorArguments.Length);
		Assert.Equal("Use Current", obsolete.ConstructorArguments[0].Value);
		Assert.True(obsolete.ConstructorArguments[1].Value is true, "RemovedProperty must stay obsolete as an error, like its property");
		Assert.Equal("USR0619", GetNamedArgumentValue(obsolete, "DiagnosticId"));
		Assert.Equal("https://example.invalid/{0}", GetNamedArgumentValue(obsolete, "UrlFormat"));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedBindablePropertyField_IsExperimental_WhenItsPropertyIsExperimental(string cultureName)
	{
		var outputCompilation = RunBindablePropertyGenerator(cultureName);

		var experimental = GetSingleAttributeOfGeneratedField(outputCompilation, "PreviewProperty", experimentalAttributeName);

		Assert.Equal("USR0001", experimental.ConstructorArguments[0].Value);
	}

	[Fact]
	public void ReferencingGeneratedFieldOfObsoleteProperty_ReportsObsoleteWarningAtCallSite()
	{
		var userSourceDiagnostics = GetUserSourceDiagnostics(RunBindablePropertyGenerator(""));
		var reportedDiagnostics = DescribeDiagnostics(userSourceDiagnostics);

		// Proves the harness sees call-site warnings, so a missing warning below is the generator's doing.
		Assert.True(IsReportedFor(userSourceDiagnostics, "CS0618", "LegacyHost.Old'"), reportedDiagnostics);

		Assert.True(IsReportedFor(userSourceDiagnostics, "CS0618", "LegacyHost.OldProperty'"), reportedDiagnostics);
		Assert.True(IsReportedFor(userSourceDiagnostics, "CS0618", "LegacyHost.OldReadOnlyProperty'"), reportedDiagnostics);
	}

	[Fact]
	public void ReferencingGeneratedFieldOfObsoleteAsErrorProperty_ReportsObsoleteErrorAtCallSite()
	{
		var userSourceDiagnostics = GetUserSourceDiagnostics(RunBindablePropertyGenerator(""));
		var reportedDiagnostics = DescribeDiagnostics(userSourceDiagnostics);

		Assert.True(IsReportedFor(userSourceDiagnostics, "USR0619", "LegacyHost.RemovedProperty'"), reportedDiagnostics);
		Assert.Equal(DiagnosticSeverity.Error, userSourceDiagnostics.First(static diagnostic => string.Equals(diagnostic.Id, "USR0619", StringComparison.Ordinal)).Severity);
	}

	[Fact]
	public void ReferencingGeneratedFieldOfExperimentalProperty_ReportsExperimentalDiagnosticAtCallSite()
	{
		var userSourceDiagnostics = GetUserSourceDiagnostics(RunBindablePropertyGenerator(""));
		var reportedDiagnostics = DescribeDiagnostics(userSourceDiagnostics);

		// Proves the harness sees call-site diagnostics, so a missing one below is the generator's doing.
		Assert.True(IsReportedFor(userSourceDiagnostics, "USR0001", "LegacyHost.Preview'"), reportedDiagnostics);

		Assert.True(IsReportedFor(userSourceDiagnostics, "USR0001", "LegacyHost.PreviewProperty'"), reportedDiagnostics);
	}

	static Compilation RunBindablePropertyGenerator(string cultureName)
	{
		var originalCulture = CultureInfo.CurrentCulture;
		var originalUiCulture = CultureInfo.CurrentUICulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo(cultureName);
			CultureInfo.CurrentUICulture = new CultureInfo(cultureName);

			var cancellationToken = TestContext.Current.CancellationToken;
			var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
			var compilation = CSharpCompilation.Create(
				"DeprecationReproAssembly",
				[CSharpSyntaxTree.ParseText(deprecatedPropertiesSource, parseOptions, path: userSourcePath, cancellationToken: cancellationToken)],
				GeneratorCultureTests.GetReferences(),
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)
					.WithSpecificDiagnosticOptions(new Dictionary<string, ReportDiagnostic>
					{
						{ BindablePropertyDiagnostic.BindablePropertyAttributeExperimentalDiagnosticId, ReportDiagnostic.Suppress }
					}));

			var driver = CSharpGeneratorDriver.Create([new BindablePropertyAttributeSourceGenerator().AsSourceGenerator()], parseOptions: parseOptions);
			driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics, cancellationToken);

			Assert.True(generatorDiagnostics.IsEmpty, string.Join(Environment.NewLine, generatorDiagnostics.Select(static diagnostic => diagnostic.ToString())));
			AssertGeneratedFilesHaveNoErrors(outputCompilation, cancellationToken);

			return outputCompilation;
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUiCulture;
		}
	}

	// A fix that forwards the attributes must not make the generated property bodies, which read these fields, fail to compile.
	static void AssertGeneratedFilesHaveNoErrors(Compilation outputCompilation, CancellationToken cancellationToken)
	{
		var generatedFileErrors = outputCompilation.GetDiagnostics(cancellationToken)
			.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error)
			.Where(static diagnostic => diagnostic.Location.SourceTree is SyntaxTree tree && !string.Equals(tree.FilePath, userSourcePath, StringComparison.Ordinal))
			.Select(static diagnostic => diagnostic.ToString())
			.ToList();

		Assert.True(generatedFileErrors.Count is 0, string.Join(Environment.NewLine, generatedFileErrors));
	}

	static AttributeData GetSingleAttributeOfGeneratedField(Compilation outputCompilation, string fieldName, string attributeFullName)
	{
		var hostType = outputCompilation.GetTypeByMetadataName(hostMetadataName);
		Assert.NotNull(hostType);

		var generatedField = Assert.Single(hostType.GetMembers(fieldName).OfType<IFieldSymbol>());
		var fieldAttributes = generatedField.GetAttributes();
		var matchingAttributes = fieldAttributes
			.Where(attribute => string.Equals(attribute.AttributeClass?.ToDisplayString(), attributeFullName, StringComparison.Ordinal))
			.ToList();

		var fieldAttributeNames = string.Join(", ", fieldAttributes.Select(static attribute => attribute.AttributeClass?.ToDisplayString()));
		Assert.True(matchingAttributes.Count is 1, $"{fieldName} should carry one {attributeFullName}, like its property, but carries [{fieldAttributeNames}]");

		return matchingAttributes[0];
	}

	static object? GetNamedArgumentValue(AttributeData attribute, string argumentName) =>
		attribute.NamedArguments
			.Where(argument => string.Equals(argument.Key, argumentName, StringComparison.Ordinal))
			.Select(static argument => argument.Value.Value)
			.SingleOrDefault();

	static IReadOnlyList<Diagnostic> GetUserSourceDiagnostics(Compilation outputCompilation) =>
	[
		.. outputCompilation.GetDiagnostics(TestContext.Current.CancellationToken)
			.Where(static diagnostic => string.Equals(diagnostic.Location.SourceTree?.FilePath, userSourcePath, StringComparison.Ordinal))
	];

	// The closing quote keeps "LegacyHost.Old" from also matching the messages for "LegacyHost.OldProperty" and "LegacyHost.OldReadOnly".
	static bool IsReportedFor(IReadOnlyList<Diagnostic> diagnostics, string diagnosticId, string symbolNameWithClosingQuote) =>
		diagnostics.Any(diagnostic => string.Equals(diagnostic.Id, diagnosticId, StringComparison.Ordinal)
			&& diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains(symbolNameWithClosingQuote, StringComparison.Ordinal));

	static string DescribeDiagnostics(IReadOnlyList<Diagnostic> diagnostics) =>
		"Call-site diagnostics: " + Environment.NewLine + string.Join(Environment.NewLine, diagnostics.Select(static diagnostic => diagnostic.ToString()));
}