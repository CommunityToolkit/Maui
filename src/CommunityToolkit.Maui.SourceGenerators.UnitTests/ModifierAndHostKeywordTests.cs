using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class ModifierAndHostKeywordTests : BaseTest
{
	const string sourcePrefix =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public class VirtualBase : View
		{
			public virtual string A { get; set; } = "";
		}

		""";

	public static TheoryData<string, string> ModifierCases { get; } = CreateModifierCases();

	[Theory]
	[MemberData(nameof(ModifierCases))]
	public void BindablePropertyWithModifier_GeneratesCodeThatCompilesCleanly(string cultureName, string declaration)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(sourcePrefix + declaration, cultureName, "Probe.");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyWithModifiers_CopiesModifiersAndInitAccessorIntoGeneratedPartial(string cultureName)
	{
		const string source = sourcePrefix +
			"""
			public partial class Shapes : VirtualBase
			{
				[BindableProperty]
				public override partial string A { get; set; } = "o";

				[BindableProperty]
				public new virtual partial int B { get; set; }

				[BindableProperty]
				public required partial string C { get; init; }

				[BindableProperty]
				public partial int D { private get; set; }
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var generated = Assert.Single(result.Sources, static source => source.Key.Contains("Shapes", StringComparison.Ordinal)).Value;
		Assert.Contains("public override partial string A", generated, StringComparison.Ordinal);
		Assert.Contains("public new virtual partial int B", generated, StringComparison.Ordinal);
		Assert.Contains("public required partial string C", generated, StringComparison.Ordinal);
		Assert.Contains("init => SetValue(", generated, StringComparison.Ordinal);
		Assert.Contains("private get =>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[MemberData(nameof(HostCases))]
	public void AttachedBindablePropertyOnHost_EmitsTheHostsRealKeywordAndCompilesCleanly(string cultureName, string source, string expectedHeader)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, "Probe.");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		Assert.Contains(result.Sources.Values, generated => generated.Contains(expectedHeader, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyWithUnsafeModifier_CopiesTheModifierAndCompilesCleanly(string cultureName)
	{
		const string source = sourcePrefix + "public partial class UnsafeView : View { [BindableProperty] public unsafe partial int A { get; set; } }";

		GeneratedCodeCompilation.AssertCompilesCleanlyAllowingUnsafe(source, cultureName, "Probe.");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void OverrideOfABaseBindableProperty_ReportsOnlyTheHidingErrorWithoutTheShippedPragma(string cultureName)
	{
		const string source = sourcePrefix +
			"""
			public partial class BaseView : View { [BindableProperty] public virtual partial string A { get; set; } = ""; }
			public partial class DerivedView : BaseView { [BindableProperty] public override partial string A { get; set; } = ""; }
			""";

		var shipped = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		Assert.Equal("MCTSG027", Assert.Single(shipped.Findings).Id);

		var strict = GeneratedCodeCompilation.RunStrict(source, cultureName);
		Assert.Contains(strict.Findings, static finding => finding.Id is "CS0108");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedBindablePropertyOnNonPartialRecord_GeneratesNothingAndReportsAnInfoOnTheHost(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;

			namespace Probe;

			[AttachedBindableProperty<int>("Foo")]
			public record NonPartialRecord;
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Empty(result.Findings);
		Assert.DoesNotContain(result.Sources.Values, static generated => generated.Contains("NonPartialRecord", StringComparison.Ordinal));
		var info = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG026");
		Assert.Equal(DiagnosticSeverity.Info, info.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, info.FilePath);
		Assert.Equal(5, info.LineSpan.Start.Line);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedBindablePropertyOnConstructorOfNonPartialRecord_GeneratesTheHostSoTheCompilerReportsCS0260OnTheDeclaration(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;

			namespace Probe;

			public record NonPartialRecord
			{
				[AttachedBindableProperty<int>("Foo")]
				public NonPartialRecord() { }
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG026");
		Assert.Contains(result.Findings, static finding => finding.Id is "CS0260");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedBindablePropertyOnClassAndConstructorsOfNonPartialRecord_ReportsExactlyOneInfo(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;

			namespace Probe;

			[AttachedBindableProperty<int>("Foo")]
			public record NonPartialRecord
			{
				[AttachedBindableProperty<int>("Bar")]
				public NonPartialRecord() { }

				[AttachedBindableProperty<int>("Baz")]
				public NonPartialRecord(int value) { }
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var info = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG026");
		Assert.Contains("attributes on the record itself generate nothing", info.Text, StringComparison.Ordinal);
		Assert.Contains(result.Findings, static finding => finding.Id is "CS0260");
		Assert.Contains(result.Sources.Values, static generated => generated.Contains("BarProperty", StringComparison.Ordinal));
		Assert.DoesNotContain(result.Sources.Values, static generated => generated.Contains("FooProperty", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOverridingABindableProperty_ReportsAnErrorOnThePropertyIdentifierOfTheOverride(string cultureName)
	{
		const string overrideDeclaration = "public partial class DerivedView : BaseView { [BindableProperty] public override partial string A { get; set; } = \"\"; }";
		const string source = sourcePrefix +
			"""
			public partial class BaseView : View { [BindableProperty] public virtual partial string A { get; set; } = ""; }
			""" + "\n" + overrideDeclaration;

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var error = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG027");
		Assert.Equal(DiagnosticSeverity.Error, error.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, error.FilePath);

		var overrideLine = source.ReplaceLineEndings("\n").Split('\n').ToList().FindIndex(static line => line.Contains("DerivedView", StringComparison.Ordinal));
		var identifierColumn = overrideDeclaration.IndexOf("string A", StringComparison.Ordinal) + "string ".Length;
		Assert.Equal(overrideLine, error.LineSpan.Start.Line);
		Assert.Equal(identifierColumn, error.LineSpan.Start.Character);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOverridingABindableProperty_MessageAsksToRemoveBothTheAttributeAndPartial(string cultureName)
	{
		const string source = sourcePrefix +
			"""
			public partial class BaseView : View { [BindableProperty] public virtual partial string A { get; set; } = ""; }
			public partial class DerivedView : BaseView { [BindableProperty] public override partial string A { get; set; } = ""; }
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var error = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG027");
		Assert.Contains("remove both [BindableProperty] and 'partial'", error.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOverridingAPlainVirtualProperty_ReportsNoWarning(string cultureName)
	{
		const string source = sourcePrefix + "public partial class DerivedView : VirtualBase { [BindableProperty] public override partial string A { get; set; } = \"\"; }";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG027");
	}

	public static TheoryData<string, string> FileLocalHostCases { get; } = CreateFileLocalHostCases();

	[Theory]
	[MemberData(nameof(FileLocalHostCases))]
	public void BindablePropertyOnFileLocalHost_ReportsOneErrorOnTheUserCodeAndKeepsGeneratingTheRest(string cultureName, string hostDeclaration)
	{
		var source = sourcePrefix + hostDeclaration + "\npublic partial class GoodView : View { [BindableProperty] public partial int B { get; set; } }";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var error = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG029");
		Assert.Equal(DiagnosticSeverity.Error, error.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, error.FilePath);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && diagnostic.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath);
		Assert.DoesNotContain(result.Sources.Keys, static fileName => fileName.Contains("Host", StringComparison.Ordinal));
		Assert.Contains(result.Sources.Keys, static fileName => fileName.Contains("GoodView", StringComparison.Ordinal));
	}

	public static TheoryData<string, string, string> NonPartialContainerCases { get; } = CreateNonPartialContainerCases();

	[Theory]
	[MemberData(nameof(NonPartialContainerCases))]
	public void AttachedBindablePropertyOnPartialRecordNestedInNonPartialTypes_GeneratesNothingAndReportsAnInfo(string cultureName, string source, string _)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Empty(result.Findings);
		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG026");
		Assert.DoesNotContain(result.Sources.Keys, static fileName => fileName.Contains("Host", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedBindablePropertyOnPartialRecordNestedInPartialTypes_StillGenerates(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;

			namespace Probe;

			public partial class Outer
			{
				public partial class Middle
				{
					[AttachedBindableProperty<int>("Foo")]
					public partial record Host;
				}
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Empty(result.Findings);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG026");
		Assert.Contains(result.Sources.Keys, static fileName => fileName.Contains("Host", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOverridingAHandWrittenBindablePropertyField_ReportsTheHidingWarning(string cultureName)
	{
		const string source = sourcePrefix +
			"""
			public class HandWrittenBase : View
			{
				public static readonly BindableProperty AProperty = BindableProperty.Create(nameof(A), typeof(string), typeof(HandWrittenBase), "");
				public virtual string A { get => (string)GetValue(AProperty); set => SetValue(AProperty, value); }
			}
			public partial class DerivedView : HandWrittenBase { [BindableProperty] public override partial string A { get; set; } = ""; }
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG027");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOverridingAPropertyOfACompiledBaseWithABindablePropertyField_ReportsTheHidingWarning(string cultureName)
	{
		const string baseSource =
			"""
			using Microsoft.Maui.Controls;

			namespace Probe;

			public class CompiledBase : View
			{
				public static readonly BindableProperty AProperty = BindableProperty.Create(nameof(A), typeof(string), typeof(CompiledBase), "");
				public virtual string A { get => (string)GetValue(AProperty); set => SetValue(AProperty, value); }
			}
			""";
		const string derivedSource =
			"""
			using CommunityToolkit.Maui;

			namespace Probe;

			public partial class DerivedView : CompiledBase { [BindableProperty] public override partial string A { get; set; } = ""; }
			""";

		var baseReference = CompileToMetadataReference(baseSource);
		var result = GeneratedCodeCompilation.Run(derivedSource, cultureName, TestContext.Current.CancellationToken, [baseReference]);

		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG027");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOverridingAPropertyWhoseBaseHasNoBindablePropertyField_ReportsNoWarning(string cultureName)
	{
		const string source = sourcePrefix +
			"""
			public class PlainBase : View
			{
				public static readonly string Unrelated = "";
				public virtual string A { get; set; } = "";
			}
			public partial class DerivedView : PlainBase { [BindableProperty] public override partial string A { get; set; } = ""; }
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG027");
	}

	[Theory]
	[InlineData("", "public static string AProperty => \"\";")]
	[InlineData("tr-TR", "public static string AProperty => \"\";")]
	[InlineData("az-Latn-AZ", "public static string AProperty => \"\";")]
	[InlineData("", "public BindableProperty? AProperty;")]
	[InlineData("tr-TR", "public BindableProperty? AProperty;")]
	[InlineData("az-Latn-AZ", "public BindableProperty? AProperty;")]
	public void BindablePropertyOverridingAPropertyWhoseBaseHasNoStaticBindablePropertyFieldNamedLikeTheKey_ReportsNoWarning(string cultureName, string baseMember)
	{
		var source = sourcePrefix +
			$$"""
			public class LookAlikeBase : View
			{
				{{baseMember}}
				public virtual string A { get; set; } = "";
			}
			public partial class DerivedView : LookAlikeBase { [BindableProperty] public override partial string A { get; set; } = ""; }
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG027");
	}

	internal static MetadataReference CompileToMetadataReference(string source)
	{
		var compilation = CSharpCompilation.Create(
			"CompiledBaseAssembly",
			[CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview), cancellationToken: TestContext.Current.CancellationToken)],
			GeneratorCultureTests.GetReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		using var stream = new MemoryStream();
		var emitResult = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));

		return MetadataReference.CreateFromImage(stream.ToArray());
	}

	static TheoryData<string, string> CreateFileLocalHostCases()
	{
		var cases = new TheoryData<string, string>();
		var hostDeclarations = new[]
		{
			"file partial class FileHost : View { [BindableProperty] public partial int A { get; set; } }",
			"file partial class FileOuter { public partial class Host : View { [BindableProperty] public partial int A { get; set; } } }",
		};

		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			foreach (var hostDeclaration in hostDeclarations)
			{
				cases.Add(cultureName, hostDeclaration);
			}
		}

		return cases;
	}

	static TheoryData<string, string, string> CreateNonPartialContainerCases()
	{
		var cases = new TheoryData<string, string, string>();
		var sources = new[]
		{
			("OneLevel", "public class Outer { [AttachedBindableProperty<int>(\"Foo\")] public partial record Host; }"),
			("TwoLevels", "public partial class Outer { public class Middle { [AttachedBindableProperty<int>(\"Foo\")] public partial record Host; } }"),
		};

		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			foreach (var (name, declaration) in sources)
			{
				cases.Add(cultureName, $"using CommunityToolkit.Maui;\n\nnamespace Probe;\n\n{declaration}", name);
			}
		}

		return cases;
	}

	public static TheoryData<string, string, string> HostCases { get; } = CreateHostCases();

	static TheoryData<string, string> CreateModifierCases()
	{
		var declarations = new[]
		{
			"public partial class VirtualView : View { [BindableProperty] public virtual partial string A { get; set; } = \"a\"; }",
			"public partial class OverrideView : VirtualBase { [BindableProperty] public override partial string A { get; set; } = \"b\"; }",
			"public partial class SealedOverrideView : VirtualBase { [BindableProperty] public sealed override partial string A { get; set; } = \"c\"; }",
			"public partial class RequiredView : View { [BindableProperty] public required partial string A { get; set; } }",
			"public partial class InitView : View { [BindableProperty] public partial int Foo { get; init; } }",
			"public partial class RequiredInitView : View { [BindableProperty] public required partial string Foo { get; init; } }",
			"public partial class NewVirtualView : VirtualBase { [BindableProperty] public new virtual partial string A { get; set; } = \"d\"; }",
			"public partial class PrivateGetView : View { [BindableProperty] public partial int Foo { private get; set; } }",
			"public partial class InternalGetView : View { [BindableProperty] public partial int Foo { internal get; set; } }"
		};

		var data = new TheoryData<string, string>();
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			foreach (var declaration in declarations)
			{
				data.Add(cultureName, declaration);
			}
		}

		return data;
	}

	static TheoryData<string, string, string> CreateHostCases()
	{
		var hosts = new (string Source, string ExpectedHeader)[]
		{
			("[AttachedBindableProperty<int>(\"Foo\")] public partial record Host { }", "partial record Host"),
			("[AttachedBindableProperty<int>(\"Foo\")] public partial record class Host { }", "partial record Host"),
			("public partial record Host { [AttachedBindableProperty<int>(\"Foo\")] public Host() { } }", "partial record Host"),
			("public partial record struct Host { [AttachedBindableProperty<int>(\"Foo\")] public Host(int value) : this() { } }", "partial record struct Host"),
			("public partial struct Host { [AttachedBindableProperty<int>(\"Foo\")] public Host(int value) { } }", "partial struct Host"),
			("public partial record PrimaryHost(int X) { [AttachedBindableProperty<int>(\"Foo\")] public PrimaryHost() : this(0) { } }", "partial record PrimaryHost"),
			("[AttachedBindableProperty<int>(\"Foo\")] public partial record GenericHost<T> { }", "partial record GenericHost"),
			("[AttachedBindableProperty<int>(\"Foo\", PropertyChangedMethodName = nameof(OnChanged))] public partial record CallbackRecordHost { static void OnChanged(BindableObject bindable, object oldValue, object newValue) { } }", "partial record CallbackRecordHost"),
			("public partial struct CallbackStructHost { [AttachedBindableProperty<int>(\"Foo\", PropertyChangedMethodName = nameof(OnChanged))] public CallbackStructHost(int value) { } static void OnChanged(BindableObject bindable, object oldValue, object newValue) { } }", "partial struct CallbackStructHost"),
			("public partial class Outer { public partial record Host { [AttachedBindableProperty<int>(\"Foo\")] public Host() { } } }", "partial record Host")
		};

		var data = new TheoryData<string, string, string>();
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			foreach (var (source, expectedHeader) in hosts)
			{
				data.Add(cultureName, $$"""
					using CommunityToolkit.Maui;
					using Microsoft.Maui.Controls;

					namespace Probe;

					{{source}}

					public static class Caller
					{
						public static BindableProperty Property => {{GetHostAccessPath(source)}}.FooProperty;
					}
					""", expectedHeader);
			}
		}

		return data;
	}

	static string GetHostAccessPath(string source) => source switch
	{
		_ when source.StartsWith("public partial class Outer", StringComparison.Ordinal) => "Outer.Host",
		_ when source.Contains("PrimaryHost", StringComparison.Ordinal) => "PrimaryHost",
		_ when source.Contains("GenericHost", StringComparison.Ordinal) => "GenericHost<int>",
		_ when source.Contains("CallbackRecordHost", StringComparison.Ordinal) => "CallbackRecordHost",
		_ when source.Contains("CallbackStructHost", StringComparison.Ordinal) => "CallbackStructHost",
		_ => "Host"
	};
}