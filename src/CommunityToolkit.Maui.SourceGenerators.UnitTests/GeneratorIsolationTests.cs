using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class GeneratorIsolationTests
{
	const string testNamespace = "IsolationTests";
	const string validClassName = "GoodView";
	const string invalidClassName = "BadView";
	const string generatorCrashDiagnosticId = "CS8785";
	const string unsupportedPropertyAccessibilityId = "MCTSG005";
	const string explicitInterfaceImplementationId = "MCTSG006";
	const string invalidAttachedPropertyNameId = "MCTSG008";
	const string invalidAttachedAccessibilityId = "MCTSG009";

	[Theory]
	[InlineData("", "private partial")]
	[InlineData("tr-TR", "private partial")]
	[InlineData("az-Latn-AZ", "private partial")]
	[InlineData("", "protected partial")]
	[InlineData("tr-TR", "protected partial")]
	[InlineData("az-Latn-AZ", "protected partial")]
	[InlineData("", "private protected partial")]
	[InlineData("tr-TR", "private protected partial")]
	[InlineData("az-Latn-AZ", "private protected partial")]
	public void BindableProperty_WithUnsupportedAccessibility_IsReportedAndSkippedWhileOtherTypesGenerate(string cultureName, string unsupportedModifiers)
	{
		var source = CreateBindablePropertySource($$"""
			[BindableProperty]
			{{unsupportedModifiers}} int Foo { get; set; }
			""");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		AssertIsolated(source, result, unsupportedPropertyAccessibilityId, cultureName);
		AssertValidClassWasGenerated(result, "FooProperty", cultureName);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindableProperty_OnExplicitInterfaceImplementation_IsReportedAndSkippedWhileOtherTypesGenerate(string cultureName)
	{
		var source = CreateBindablePropertySource($$"""
			[BindableProperty]
			partial int IBadContract.Foo { get; set; }
			""", additionalDeclarations: "public interface IBadContract { int Foo { get; set; } }", invalidClassBase: ", IBadContract");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		AssertIsolated(source, result, explicitInterfaceImplementationId, cultureName);
		AssertValidClassWasGenerated(result, "FooProperty", cultureName);
	}

	[Theory]
	[InlineData("", "[BindableProperty][BindableProperty]")]
	[InlineData("tr-TR", "[BindableProperty][BindableProperty]")]
	[InlineData("az-Latn-AZ", "[BindableProperty][BindableProperty]")]
	[InlineData("", "[BindableProperty, BindableProperty]")]
	[InlineData("tr-TR", "[BindableProperty, BindableProperty]")]
	[InlineData("az-Latn-AZ", "[BindableProperty, BindableProperty]")]
	[InlineData("", "[BindableProperty(DefaultBindingMode = BindingMode.TwoWay)][BindableProperty(DefaultBindingMode = BindingMode.OneWay)]")]
	[InlineData("tr-TR", "[BindableProperty(DefaultBindingMode = BindingMode.TwoWay)][BindableProperty(DefaultBindingMode = BindingMode.OneWay)]")]
	[InlineData("az-Latn-AZ", "[BindableProperty(DefaultBindingMode = BindingMode.TwoWay)][BindableProperty(DefaultBindingMode = BindingMode.OneWay)]")]
	public void BindableProperty_Duplicated_DoesNotCrashAndStillGeneratesBothClasses(string cultureName, string duplicatedAttributes)
	{
		var source = CreateBindablePropertySource($$"""
			{{duplicatedAttributes}}
			public partial int Foo { get; set; }
			""");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is generatorCrashDiagnosticId);
		AssertValidClassWasGenerated(result, "FooProperty", cultureName);
		var badViewSource = AssertGenerated(result, invalidClassName, "FooProperty", cultureName);
		if (duplicatedAttributes.Contains("BindingMode.TwoWay", StringComparison.Ordinal))
		{
			Assert.Contains("(global::Microsoft.Maui.Controls.BindingMode)1", badViewSource, StringComparison.Ordinal);
			Assert.DoesNotContain("(global::Microsoft.Maui.Controls.BindingMode)0", badViewSource, StringComparison.Ordinal);
		}

		var errors = result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error).ToList();
		Assert.True(errors.Count > 0 && errors.All(static diagnostic => diagnostic.Id is "CS0579"), $"[{cultureName}] Expected only the compiler's duplicate attribute error CS0579: {string.Join(Environment.NewLine, errors.Select(static error => error.Text))}");
	}

	[Theory]
	[InlineData("", "\"foo\"")]
	[InlineData("tr-TR", "\"foo\"")]
	[InlineData("az-Latn-AZ", "\"foo\"")]
	[InlineData("", "\"\"")]
	[InlineData("tr-TR", "\"\"")]
	[InlineData("az-Latn-AZ", "\"\"")]
	[InlineData("", "null")]
	[InlineData("tr-TR", "null")]
	[InlineData("az-Latn-AZ", "null")]
	[InlineData("", "\"My Rank\"")]
	[InlineData("tr-TR", "\"My Rank\"")]
	[InlineData("az-Latn-AZ", "\"My Rank\"")]
	[InlineData("", "\"1Rank\"")]
	[InlineData("tr-TR", "\"1Rank\"")]
	[InlineData("az-Latn-AZ", "\"1Rank\"")]
	[InlineData("", "\"ıtem\"")]
	[InlineData("tr-TR", "\"ıtem\"")]
	[InlineData("az-Latn-AZ", "\"ıtem\"")]
	public void AttachedBindableProperty_WithInvalidName_IsReportedAndSkippedWhileOtherTypesGenerate(string cultureName, string invalidAttributeArguments)
	{
		var source = CreateAttachedBindablePropertySource(invalidAttributeArguments);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		AssertIsolated(source, result, invalidAttachedPropertyNameId, cultureName);
		AssertValidClassWasGenerated(result, "FooProperty", cultureName);
	}

	[Theory]
	[InlineData("", "\"Bar\", SetterAccessibility = (AccessModifier)42")]
	[InlineData("tr-TR", "\"Bar\", SetterAccessibility = (AccessModifier)42")]
	[InlineData("az-Latn-AZ", "\"Bar\", SetterAccessibility = (AccessModifier)42")]
	[InlineData("", "\"Bar\", GetterAccessibility = (AccessModifier)42")]
	[InlineData("tr-TR", "\"Bar\", GetterAccessibility = (AccessModifier)42")]
	[InlineData("az-Latn-AZ", "\"Bar\", GetterAccessibility = (AccessModifier)42")]
	[InlineData("", "\"Bar\", BindablePropertyAccessibility = AccessModifier.None")]
	[InlineData("tr-TR", "\"Bar\", BindablePropertyAccessibility = AccessModifier.None")]
	[InlineData("az-Latn-AZ", "\"Bar\", BindablePropertyAccessibility = AccessModifier.None")]
	[InlineData("", "\"Bar\", BindablePropertyAccessibility = (AccessModifier)42")]
	[InlineData("tr-TR", "\"Bar\", BindablePropertyAccessibility = (AccessModifier)42")]
	[InlineData("az-Latn-AZ", "\"Bar\", BindablePropertyAccessibility = (AccessModifier)42")]
	[InlineData("", "\"Bar\", BindablePropertyAccessibility = (AccessModifier)(-1)")]
	[InlineData("tr-TR", "\"Bar\", BindablePropertyAccessibility = (AccessModifier)(-1)")]
	[InlineData("az-Latn-AZ", "\"Bar\", BindablePropertyAccessibility = (AccessModifier)(-1)")]
	public void AttachedBindableProperty_WithInvalidAccessibility_IsReportedAndSkippedWhileOtherTypesGenerate(string cultureName, string invalidAttributeArguments)
	{
		var source = CreateAttachedBindablePropertySource(invalidAttributeArguments);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		AssertIsolated(source, result, invalidAttachedAccessibilityId, cultureName);
		AssertValidClassWasGenerated(result, "FooProperty", cultureName);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedBindableProperty_WithTurkishCapitalName_Generates(string cultureName)
	{
		var source = CreateAttachedBindablePropertySource("\"İtem\"");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) || diagnostic.Id is generatorCrashDiagnosticId);
		AssertGenerated(result, invalidClassName, "İtemProperty", cultureName);
	}

	[Theory]
	[InlineData("", "[AttachedBindableProperty<int>]")]
	[InlineData("tr-TR", "[AttachedBindableProperty<int>]")]
	[InlineData("az-Latn-AZ", "[AttachedBindableProperty<int>]")]
	[InlineData("", "[AttachedBindableProperty<int>()]")]
	[InlineData("tr-TR", "[AttachedBindableProperty<int>()]")]
	[InlineData("az-Latn-AZ", "[AttachedBindableProperty<int>()]")]
	[InlineData("", "[AttachedBindableProperty<int>(\"Bar\", IsNullable = true, IsNullable = false)]")]
	[InlineData("tr-TR", "[AttachedBindableProperty<int>(\"Bar\", IsNullable = true, IsNullable = false)]")]
	[InlineData("az-Latn-AZ", "[AttachedBindableProperty<int>(\"Bar\", IsNullable = true, IsNullable = false)]")]
	public void AttachedBindableProperty_OnClassWithCompilerRejectedAttribute_DoesNotCrashAndStillGeneratesOtherTypes(string cultureName, string invalidAttribute)
	{
		var source = $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace {{testNamespace}};

			[AttachedBindableProperty<int>("Foo")]
			public partial class {{validClassName}} : View
			{
			}

			{{invalidAttribute}}
			public partial class {{invalidClassName}} : View
			{
			}
			""";

		AssertCompilerRejectedAttributeIsIsolated(cultureName, source);
	}

	[Theory]
	[InlineData("", "[AttachedBindableProperty<int>]")]
	[InlineData("tr-TR", "[AttachedBindableProperty<int>]")]
	[InlineData("az-Latn-AZ", "[AttachedBindableProperty<int>]")]
	[InlineData("", "[AttachedBindableProperty<int>()]")]
	[InlineData("tr-TR", "[AttachedBindableProperty<int>()]")]
	[InlineData("az-Latn-AZ", "[AttachedBindableProperty<int>()]")]
	[InlineData("", "[AttachedBindableProperty<int>(\"Bar\", IsNullable = true, IsNullable = false)]")]
	[InlineData("tr-TR", "[AttachedBindableProperty<int>(\"Bar\", IsNullable = true, IsNullable = false)]")]
	[InlineData("az-Latn-AZ", "[AttachedBindableProperty<int>(\"Bar\", IsNullable = true, IsNullable = false)]")]
	public void AttachedBindableProperty_OnConstructorWithCompilerRejectedAttribute_DoesNotCrashAndStillGeneratesOtherTypes(string cultureName, string invalidAttribute)
	{
		var source = $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace {{testNamespace}};

			public partial class {{validClassName}} : View
			{
			    [AttachedBindableProperty<int>("Foo")]
			    public {{validClassName}}() { }
			}

			public partial class {{invalidClassName}} : View
			{
			    {{invalidAttribute}}
			    public {{invalidClassName}}() { }
			}
			""";

		AssertCompilerRejectedAttributeIsIsolated(cultureName, source);
	}

	[Theory]
	[InlineData("", "[BindableProperty(DefaultBindingMode = BindingMode.OneWay, DefaultBindingMode = BindingMode.TwoWay)]")]
	[InlineData("tr-TR", "[BindableProperty(DefaultBindingMode = BindingMode.OneWay, DefaultBindingMode = BindingMode.TwoWay)]")]
	[InlineData("az-Latn-AZ", "[BindableProperty(DefaultBindingMode = BindingMode.OneWay, DefaultBindingMode = BindingMode.TwoWay)]")]
	public void BindableProperty_WithDuplicateNamedArgument_DoesNotCrashAndStillGeneratesOtherTypes(string cultureName, string invalidAttribute)
	{
		var source = CreateBindablePropertySource($$"""
			{{invalidAttribute}}
			public partial int Foo { get; set; }
			""");

		AssertCompilerRejectedAttributeIsIsolated(cultureName, source);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedBindableProperty_OnConstructorWithInvalidName_IsReportedAndSkippedWhileOtherTypesGenerate(string cultureName)
	{
		var source =
			/* language=C#-test */
			//lang=csharp
			$$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace {{testNamespace}};

			public partial class {{validClassName}} : View
			{
			    [AttachedBindableProperty<int>("Foo")]
			    public {{validClassName}}() { }
			}

			public partial class {{invalidClassName}} : View
			{
			    [AttachedBindableProperty<int>("foo")]
			    public {{invalidClassName}}() { }
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		AssertIsolated(source, result, invalidAttachedPropertyNameId, cultureName);
		AssertValidClassWasGenerated(result, "FooProperty", cultureName);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedBindableProperty_OneInvalidAttributeOnAType_KeepsTheTypesOtherAttributes(string cultureName)
	{
		const string source =
			/* language=C#-test */
			//lang=csharp
			$$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace {{testNamespace}};

			[AttachedBindableProperty<int>("Good")]
			[AttachedBindableProperty<int>("bad")]
			public partial class {{validClassName}} : View
			{
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is generatorCrashDiagnosticId);
		AssertGenerated(result, validClassName, "GoodProperty", cultureName);
		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is invalidAttachedPropertyNameId);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindableProperty_OnPartialClassDeclaredAcrossFiles_GeneratesOneFileAndReportsInTheRightFile(string cultureName)
	{
		const string firstFilePath = "First.cs";
		const string secondFilePath = "Second.cs";
		var sourceFiles = new List<UserSourceFile>
		{
			new(firstFilePath, $$"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace {{testNamespace}};

				public partial class {{validClassName}} : View
				{
				    [BindableProperty]
				    public partial int Foo { get; set; }
				}
				"""),
			new(secondFilePath, $$"""
				using CommunityToolkit.Maui;
				using Microsoft.Maui.Controls;

				namespace {{testNamespace}};

				public partial class {{validClassName}}
				{
				    [BindableProperty]
				    public partial string Bar { get; set; }

				    [BindableProperty]
				    private partial string Hidden { get; set; }
				}
				""")
		};

		var result = GeneratedCodeCompilation.Run(sourceFiles, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is generatorCrashDiagnosticId);
		var generatedSource = AssertGenerated(result, validClassName, "FooProperty", cultureName);
		Assert.Contains("BarProperty", generatedSource, StringComparison.Ordinal);
		Assert.DoesNotContain("HiddenProperty", generatedSource, StringComparison.Ordinal);

		var toolkitDiagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.Equal(unsupportedPropertyAccessibilityId, toolkitDiagnostic.Id);
		Assert.Equal(secondFilePath, toolkitDiagnostic.FilePath);
	}

	static void AssertCompilerRejectedAttributeIsIsolated(string cultureName, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var allDiagnostics = string.Join(Environment.NewLine, result.AllDiagnostics.Select(static diagnostic => diagnostic.Text));

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is generatorCrashDiagnosticId), $"[{cultureName}] A generator crashed:{Environment.NewLine}{allDiagnostics}");
		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)), $"[{cultureName}] Unexpected toolkit diagnostic:{Environment.NewLine}{allDiagnostics}");
		Assert.True(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"[{cultureName}] The compiler reported no error for the invalid attribute.");
		AssertValidClassWasGenerated(result, "FooProperty", cultureName);
	}

	static string CreateBindablePropertySource(string invalidClassMembers, string additionalDeclarations = "", string invalidClassBase = "") =>
		/* language=C#-test */
		//lang=csharp
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace {{testNamespace}};

		{{additionalDeclarations}}

		public partial class {{validClassName}} : View
		{
		    [BindableProperty]
		    public partial int Foo { get; set; }
		}

		public partial class {{invalidClassName}} : View{{invalidClassBase}}
		{
		    {{invalidClassMembers}}
		}
		""";

	static string CreateAttachedBindablePropertySource(string invalidAttributeArguments) =>
		/* language=C#-test */
		//lang=csharp
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace {{testNamespace}};

		[AttachedBindableProperty<int>("Foo")]
		public partial class {{validClassName}} : View
		{
		}

		[AttachedBindableProperty<int>({{invalidAttributeArguments}})]
		public partial class {{invalidClassName}} : View
		{
		}
		""";

	static void AssertIsolated(string source, GeneratedCodeResult result, string expectedDiagnosticId, string cultureName)
	{
		var allDiagnostics = string.Join(Environment.NewLine, result.AllDiagnostics.Select(static diagnostic => diagnostic.Text));

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is generatorCrashDiagnosticId), $"[{cultureName}] A generator crashed instead of reporting the mistake:{Environment.NewLine}{allDiagnostics}");

		var toolkitDiagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.Equal(expectedDiagnosticId, toolkitDiagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Error, toolkitDiagnostic.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, toolkitDiagnostic.FilePath);
		Assert.True(IsInsideClass(source, invalidClassName, toolkitDiagnostic.LineSpan), $"[{cultureName}] The diagnostic is not on {invalidClassName}'s declaration: {toolkitDiagnostic.Text}");

		var errorsOnValidClass = result.AllDiagnostics
			.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && diagnostic.FilePath == GeneratedCodeCompilation.DefaultSourceFilePath)
			.Where(diagnostic => IsInsideClass(source, validClassName, diagnostic.LineSpan))
			.ToList();
		Assert.True(errorsOnValidClass.Count == 0, $"[{cultureName}] {validClassName} has errors caused by {invalidClassName}:{Environment.NewLine}{allDiagnostics}");
	}

	static bool IsInsideClass(string source, string className, LinePositionSpan lineSpan)
	{
		var classLineSpan = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview), cancellationToken: TestContext.Current.CancellationToken)
			.GetRoot(TestContext.Current.CancellationToken)
			.DescendantNodes()
			.OfType<ClassDeclarationSyntax>()
			.Single(classDeclaration => classDeclaration.Identifier.ValueText.Equals(className, StringComparison.Ordinal))
			.GetLocation()
			.GetLineSpan()
			.Span;

		return lineSpan.Start >= classLineSpan.Start && lineSpan.End <= classLineSpan.End;
	}

	static string AssertGenerated(GeneratedCodeResult result, string className, string expectedMemberName, string cultureName)
	{
		var expectedFileName = $"{testNamespace}.{className}.g.cs";
		Assert.True(result.HasFile(expectedFileName), $"[{cultureName}] {expectedFileName} was not generated. Generated: {string.Join(", ", result.Sources.Keys)}");

		var generatedSource = result.GetSource(expectedFileName);
		Assert.Contains(expectedMemberName, generatedSource, StringComparison.Ordinal);
		return generatedSource;
	}

	static void AssertValidClassWasGenerated(GeneratedCodeResult result, string expectedMemberName, string cultureName) =>
		AssertGenerated(result, validClassName, expectedMemberName, cultureName);
}