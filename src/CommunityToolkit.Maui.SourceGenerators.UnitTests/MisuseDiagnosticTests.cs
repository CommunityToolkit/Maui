using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class MisuseDiagnosticTests
{
	const string callbackNotFoundId = "MCTSG010";
	const string callbackNotStaticId = "MCTSG011";
	const string callbackSignatureId = "MCTSG012";
	const string protectedAccessibilityOnStaticHostId = "MCTSG013";
	const string duplicateAttachedNameId = "MCTSG014";
	const string readOnlyKeyNameCollisionId = "MCTSG015";
	const string initializerNeedsCSharp14Id = "MCTSG016";
	const string staticPropertyId = "MCTSG017";
	const string nonPartialPropertyId = "MCTSG018";
	const string fileLocalAttachedHostId = "MCTSG019";
	const string setOnlyPropertyId = "MCTSG020";
	const string indexerId = "MCTSG021";
	const string initializerIgnoredId = "MCTSG022";
	const string fileLocalCallbackTypeId = "MCTSG023";
	const string unboundGenericCallbackTypeId = "MCTSG024";
	const string callbackHasNoBodyId = "MCTSG025";

	static readonly Dictionary<string, (string ReturnType, string Parameters)> callbackShapes = new(StringComparer.Ordinal)
	{
		["ValidateValueMethodName"] = ("bool", "BindableObject bindable, object value"),
		["PropertyChangedMethodName"] = ("void", "BindableObject bindable, object oldValue, object newValue"),
		["PropertyChangingMethodName"] = ("void", "BindableObject bindable, object oldValue, object newValue"),
		["CoerceValueMethodName"] = ("object", "BindableObject bindable, object value"),
		["DefaultValueCreatorMethodName"] = ("object", "BindableObject bindable"),
	};

	public static TheoryData<string> CallbackArgumentNames => [.. callbackShapes.Keys];

	[Theory]
	[MemberData(nameof(CallbackArgumentNames))]
	public void InstanceCallback_IsReportedAsNotStatic(string argumentName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(argumentName, "nameof(Callback)", CreateCallbackMethod(argumentName, isStatic: false), string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackNotStaticId, DiagnosticSeverity.Error, $"{argumentName} =");
		}
	}

	[Theory]
	[MemberData(nameof(CallbackArgumentNames))]
	public void MissingCallback_IsReportedAsNotFound(string argumentName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(argumentName, "\"Misspelled\"", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackNotFoundId, DiagnosticSeverity.Error, $"{argumentName} =");
		}
	}

	[Theory]
	[MemberData(nameof(CallbackArgumentNames))]
	public void CallbackWithIncompatibleSignature_IsReported(string argumentName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(argumentName, "nameof(Callback)", "static void Callback(string text) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackSignatureId, DiagnosticSeverity.Error, $"{argumentName} =");
		}
	}

	[Fact]
	public void CallbackReturningTheWrongType_IsReported()
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("ValidateValueMethodName", "nameof(Callback)", "static string Callback(BindableObject bindable, object value) => string.Empty;", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackSignatureId, DiagnosticSeverity.Error, "ValidateValueMethodName =");
		}
	}

	[Theory]
	[MemberData(nameof(CallbackArgumentNames))]
	public void InstanceOverloadChosenByTheDelegate_IsReportedAsNotStatic(string argumentName)
	{
		var wrongShapeStaticOverload = "static void Callback(string text) { }";
		var instanceOverload = CreateCallbackMethod(argumentName, isStatic: false);

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(argumentName, "nameof(Callback)", $"{wrongShapeStaticOverload} {instanceOverload}", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackNotStaticId, DiagnosticSeverity.Error, $"{argumentName} =");
		}
	}

	public static TheoryData<bool, string> TwoGlobalUsingStaticTypesCases { get; } = CreateTwoGlobalUsingStaticTypesCases();

	[Theory]
	[MemberData(nameof(TwoGlobalUsingStaticTypesCases))]
	public void CallbackNamedInTwoGlobalUsingStaticTypes_IsCalledThroughTheTypeCSharpPicks(bool isWrongShapeFirst, string expression)
	{
		const string wrongShapeType = "public static class WrongShape { public static void Callback(string text) { } }";
		const string rightShapeType = "public static class RightShape { public static void Callback(BindableObject bindable, object oldValue, object newValue) { } }";
		var importedTypes = $"namespace Callbacks {{ {(isWrongShapeFirst ? wrongShapeType + rightShapeType : rightShapeType + wrongShapeType)} }}";
		var globalUsings = isWrongShapeFirst
			? "global using static Misuse.Callbacks.WrongShape;\nglobal using static Misuse.Callbacks.RightShape;"
			: "global using static Misuse.Callbacks.RightShape;\nglobal using static Misuse.Callbacks.WrongShape;";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, importedTypes, string.Empty);

			AssertSilentAndCompiles([new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, source), new UserSourceFile("GlobalUsings.cs", globalUsings)]);
		}
	}

	public static TheoryData<string, string> NonIdentifierCallbackStringCases => new()
	{
		{ "\"Callback \"", "static void Callback(BindableObject bindable, object oldValue, object newValue) { }" },
		{ "\"Callback<int>\"", "static void Callback<T>(BindableObject bindable, object oldValue, object newValue) { }" },
	};

	[Theory]
	[MemberData(nameof(NonIdentifierCallbackStringCases))]
	public void CallbackStringThatIsAnExpressionConvertingToTheDelegate_StaysSilentAndCompiles(string expression, string hostMembers)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, hostMembers, string.Empty, string.Empty, string.Empty, string.Empty);

			AssertSilentAndCompiles(source);
		}
	}

	[Fact]
	public void CallbackStringThatIsAnExpressionNotConvertingToTheDelegate_IsStillReported()
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Misspelled \"", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackNotFoundId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void PartialIndexerWithAUserWrittenImplementation_StaysSilentAndCompiles(string cultureName)
	{
		const string source = """
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse;

			public partial class Host : View
			{
			    [BindableProperty]
			    public partial int this[int index] { get; set; }

			    public partial int this[int index]
			    {
			        get => index;
			        set { }
			    }
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
	}

	public static TheoryData<string> UsingStaticCallbackExpressions => ["nameof(Callback)", "\"Callback\""];

	[Theory]
	[MemberData(nameof(UsingStaticCallbackExpressions))]
	public void CallbackFromUsingStaticImport_IsCalledThroughItsDeclaringType(string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, importedCallbacksType, "using static Misuse.Callbacks.ImportedCallbacks;");

			AssertSilentAndCompiles(source);
			AssertGeneratedCodeContains(source, "global::Misuse.Callbacks.ImportedCallbacks.Callback");
		}
	}

	[Theory]
	[MemberData(nameof(UsingStaticCallbackExpressions))]
	public void CallbackFromGlobalUsingStaticImport_StaysSilentAndCompiles(string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, importedCallbacksType, string.Empty);

			AssertSilentAndCompiles([new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, source), new UserSourceFile("GlobalUsings.cs", globalUsingStaticImport)]);
		}
	}

	[Theory]
	[MemberData(nameof(UsingStaticCallbackExpressions))]
	public void CallbackFromGlobalUsingStaticImportOnStaticAttachedHost_StaysSilentAndCompiles(string expression)
	{
		var source = $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse
			{
			    {{importedCallbacksType}}

			    [AttachedBindableProperty<string>("Rank", PropertyChangedMethodName = {{expression}})]
			    public static partial class Host;
			}
			""";

		AssertSilentAndCompiles([new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, source), new UserSourceFile("GlobalUsings.cs", globalUsingStaticImport)]);
	}

	[Fact]
	public void ExplicitGenericCallbackFromUsingStaticImport_IsCalledThroughItsDeclaringType()
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Callback<int>\"", string.Empty, string.Empty, string.Empty, genericCallbacksType, "using static Misuse.Callbacks.GenericCallbacks;");

			AssertSilentAndCompiles(source);
			AssertGeneratedCodeContains(source, "global::Misuse.Callbacks.GenericCallbacks.Callback<int>");
		}
	}

	[Fact]
	public void ExplicitGenericCallbackFromFileLocalUsingStaticImport_IsReportedAsFileLocal()
	{
		const string fileLocalGenericCallbacksType = "file static class FileLocalCallbacks { public static void Callback<T>(BindableObject bindable, object oldValue, object newValue) { } }";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Callback<int>\"", string.Empty, string.Empty, string.Empty, fileLocalGenericCallbacksType, "using static Misuse.FileLocalCallbacks;");

			AssertReported(source, fileLocalCallbackTypeId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
			AssertReportedMessageContains(source, fileLocalCallbackTypeId, "'FileLocalCallbacks'");
		}
	}

	public static TheoryData<string> PaddedUsingStaticCallbackExpressions => ["\" Callback\"", "\"Callback \"", "\"\\tCallback\\n\""];

	[Theory]
	[MemberData(nameof(PaddedUsingStaticCallbackExpressions))]
	public void CallbackNameWithSurroundingWhitespaceFromUsingStaticImport_IsCalledThroughItsDeclaringType(string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, importedCallbacksType, "using static Misuse.Callbacks.ImportedCallbacks;");

			AssertSilentAndCompiles(source);
			AssertGeneratedCodeContains(source, "global::Misuse.Callbacks.ImportedCallbacks.Callback");
		}
	}

	const string paddedFieldCallbackType = """
		namespace Callbacks
		{
		    public static class Fields
		    {
		        public static readonly BindableProperty.BindingPropertyChangedDelegate OnChangedField = static (bindable, oldValue, newValue) => { };
		    }
		}
		""";

	public static TheoryData<string> PaddedUsingStaticFieldCallbackExpressions => ["\" OnChangedField\"", "\"OnChangedField \"", "\"\\tOnChangedField\\n\""];

	[Theory]
	[MemberData(nameof(PaddedUsingStaticFieldCallbackExpressions))]
	public void CallbackFieldNameWithSurroundingWhitespaceFromUsingStaticImport_IsCalledThroughItsDeclaringType(string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, paddedFieldCallbackType, "using static Misuse.Callbacks.Fields;");

			AssertSilentAndCompiles(source);
			AssertGeneratedCodeContains(source, "global::Misuse.Callbacks.Fields.OnChangedField");
		}
	}

	const string elsewhereCallbacksType = """
		namespace Elsewhere
		{
		    public static class ElsewhereCallbacks
		    {
		        public static void Callback(BindableObject bindable, object oldValue, object newValue) { }
		    }

		    public static class Holder
		    {
		        public static Instances Instance { get; } = new();
		    }

		    public sealed class Instances
		    {
		        public void Callback(BindableObject bindable, object oldValue, object newValue) { }
		    }
		}
		""";

	public static TheoryData<string, string, string> DottedCallbackStringsFromFileScopedUsings { get; } = new()
	{
		{ "\"ElsewhereCallbacks.Callback\"", "using Misuse.Elsewhere;", "global::Misuse.Elsewhere.ElsewhereCallbacks.Callback" },
		{ "\"Cb.Callback\"", "using Cb = Misuse.Elsewhere.ElsewhereCallbacks;", "global::Misuse.Elsewhere.ElsewhereCallbacks.Callback" },
		{ "\"Instance.Callback\"", "using static Misuse.Elsewhere.Holder;", "global::Misuse.Elsewhere.Holder.Instance.Callback" },
	};

	[Theory]
	[MemberData(nameof(DottedCallbackStringsFromFileScopedUsings))]
	public void DottedCallbackStringWhoseFirstNameComesFromFileScopedUsing_IsQualified(string expression, string usings, string expectedText)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, elsewhereCallbacksType, usings);

			AssertSilentAndCompiles(source);
			AssertGeneratedCodeContains(source, expectedText);
		}
	}

	public static TheoryData<string, string, string> DottedCallbackStringsTheGeneratedFileSees { get; } = new()
	{
		{ "\"ElsewhereCallbacks.Callback\"", "global using Misuse.Elsewhere;", "ElsewhereCallbacks.Callback" },
		{ "\"Cb.Callback\"", "global using Cb = Misuse.Elsewhere.ElsewhereCallbacks;", "Cb.Callback" },
		{ "\"Instance.Callback\"", "global using static Misuse.Elsewhere.Holder;", "Instance.Callback" },
		{ "\"Elsewhere.ElsewhereCallbacks.Callback\"", string.Empty, "Elsewhere.ElsewhereCallbacks.Callback" },
		{ "\"global::Misuse.Elsewhere.ElsewhereCallbacks.Callback\"", string.Empty, "global::Misuse.Elsewhere.ElsewhereCallbacks.Callback" },
	};

	[Theory]
	[MemberData(nameof(DottedCallbackStringsTheGeneratedFileSees))]
	public void DottedCallbackStringTheGeneratedFileCanResolve_StaysSilentAndKeepsItsText(string expression, string globalUsings, string expectedText)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, elsewhereCallbacksType, string.Empty);
			var sourceFiles = new List<UserSourceFile> { new(GeneratedCodeCompilation.DefaultSourceFilePath, source) };
			if (globalUsings.Length > 0)
			{
				sourceFiles.Add(new UserSourceFile("GlobalUsings.cs", globalUsings));
			}

			AssertSilentAndCompiles(sourceFiles);
			AssertGeneratedCodeContains(sourceFiles, expectedText);
			AssertGeneratedCodeDoesNotContain(sourceFiles, expectedText.StartsWith("global::", StringComparison.Ordinal) ? "global::global::" : "global::Misuse.Elsewhere");
		}
	}

	[Fact]
	public void ExplicitGenericCallbackWithTypeArgumentFromFileScopedUsing_QualifiesTheTypeArgument()
	{
		const string types = """
			namespace Models
			{
			    public class Item { }
			}

			namespace Callbacks
			{
			    public static class GenericCallbacks
			    {
			        public static void Callback<T>(BindableObject bindable, object oldValue, object newValue) { }
			    }
			}
			""";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Callback<Item>\"", string.Empty, string.Empty, string.Empty, types, "using Misuse.Models;\nusing static Misuse.Callbacks.GenericCallbacks;");

			AssertSilentAndCompiles(source);
			AssertGeneratedCodeContains(source, "global::Misuse.Callbacks.GenericCallbacks.Callback<global::Misuse.Models.Item>");
		}
	}

	[Fact]
	public void ExplicitGenericCallbackFromGlobalUsingStaticImportOnFileLocalAttachedHost_ReportsOnlyTheHostInfo()
	{
		const string source = """
			global using static Misuse.Callbacks.GenericCallbacks;
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse;

			namespace Callbacks
			{
			    public static class GenericCallbacks
			    {
			        public static void OnChanged<T>(BindableObject bindable, object oldValue, object newValue) { }
			    }
			}

			[AttachedBindableProperty<int>("Rank", PropertyChangedMethodName = "OnChanged<int>")]
			file partial class FileLocalHost : View;
			""";

		AssertReported(source, fileLocalAttachedHostId, DiagnosticSeverity.Info, "AttachedBindableProperty<int>");
	}

	[Fact]
	public void SimpleNameCallbackInBaseOfFileLocalAttachedHost_NamesTheFileLocalHostInTheMessage()
	{
		const string source = """
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse;

			public class BaseHost : View
			{
			    protected static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }
			}

			[AttachedBindableProperty<int>("Rank", PropertyChangedMethodName = nameof(OnChanged))]
			file partial class FileLocalHost : BaseHost;
			""";

		AssertReportedMessageContains(source, fileLocalCallbackTypeId, "the file-local type 'FileLocalHost'");
		AssertReportedMessageDoesNotContain(source, fileLocalCallbackTypeId, "declared in the file-local type");
	}

	const string otherCallbacksWithWrongShapeType = "public static class OtherCallbacks { public static void WrongShape(string text) { } public static void Callback(BindableObject bindable, object oldValue, object newValue) { } }";

	const string fileLocalCallbacksType = "file static class FileLocalCallbacks { public static void Callback(BindableObject bindable, object oldValue, object newValue) { } }";

	public static TheoryData<string, string, string> DottedCallbackStringsThatDoNotBuild { get; } = new()
	{
		{ "\"OtherCallbacks.Misspelled\"", callbackNotFoundId, otherCallbacksWithWrongShapeType },
		{ "\"MissingType.Callback\"", callbackNotFoundId, otherCallbacksWithWrongShapeType },
		{ "\"OtherCallbacks.WrongShape\"", callbackSignatureId, otherCallbacksWithWrongShapeType },
		{ "\"FileLocalCallbacks.Callback\"", fileLocalCallbackTypeId, fileLocalCallbacksType },
		{ "\"OtherCallbacks.InstanceCallback\"", callbackNotStaticId, "public class OtherCallbacks { public void InstanceCallback(BindableObject bindable, object oldValue, object newValue) { } }" },
		{ "\"OtherCallbacks.Callback\"", callbackNotStaticId, "public class OtherCallbacks { public static void Callback(string text) { } public void Callback(BindableObject bindable, object oldValue, object newValue) { } }" },
		{ "\"OtherCallbacks.Callback\"", callbackHasNoBodyId, "public static class OtherCallbacks { [System.Diagnostics.Conditional(\"DEBUG\")] public static void Callback(BindableObject bindable, object oldValue, object newValue) { } }" },
		{ "\"OtherCallbacks.Hidden\"", callbackNotFoundId, "public static class OtherCallbacks { static void Hidden(BindableObject bindable, object oldValue, object newValue) { } }" },
	};

	[Theory]
	[MemberData(nameof(DottedCallbackStringsThatDoNotBuild))]
	public void DottedCallbackStringThatDoesNotBuild_IsReportedOnTheAttribute(string expression, string expectedId, string otherTypes)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, otherTypes, string.Empty);

			AssertReported(source, expectedId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Fact]
	public void DottedCallbackStringNamingAnInstanceMethodThroughTheHostType_IsReportedAsNotStatic()
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Host.OnInstance\"", "void OnInstance(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackNotStaticId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
			AssertReportedMessageContains(source, callbackNotStaticId, "static method of 'Host'");
		}
	}

	public static TheoryData<string, string> DottedCallbackStringsThatBuild { get; } = new()
	{
		{ "\"OtherCallbacks.Callback\"", "public static class OtherCallbacks { public static void Callback(BindableObject bindable, object oldValue, object newValue) { } }" },
		{ "\"OtherCallbacks.Callback<int>\"", "public static class OtherCallbacks { public static void Callback<T>(BindableObject bindable, object oldValue, object newValue) { } }" },
		{ "\"Singleton.Instance.Callback\"", "public static class Singleton { public static Instances Instance { get; } = new(); } public sealed class Instances { public void Callback(BindableObject bindable, object oldValue, object newValue) { } }" },
	};

	[Theory]
	[MemberData(nameof(DottedCallbackStringsThatBuild))]
	public void DottedCallbackStringThatBuilds_StaysSilentAndKeepsItsText(string expression, string otherTypes)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, otherTypes, string.Empty);

			AssertSilentAndCompiles(source);
			AssertGeneratedCodeContains(source, $", {expression.Trim('"')},");
			AssertGeneratedCodeDoesNotContain([new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, source)], "global::Misuse.OtherCallbacks");
			AssertGeneratedCodeDoesNotContain([new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, source)], "global::Misuse.Singleton");
		}
	}

	const string callbackFactoryHostMember = "static BindableProperty.BindingPropertyChangedDelegate Make(string name) => static (b, o, n) => { };";

	public static TheoryData<string> CallbackStringsWithNameofThatBuild { get; } = new()
	{
		{ "\"Make(nameof(Host))\"" },
		{ "\"Host.Make(nameof(Host))\"" },
		{ "\"Make(nameof(BaseHost))\"" },
	};

	[Theory]
	[MemberData(nameof(CallbackStringsWithNameofThatBuild))]
	public void CallbackStringContainingNameofThatBuilds_StaysSilentAndKeepsItsText(string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, callbackFactoryHostMember, string.Empty, string.Empty, string.Empty, string.Empty);

			AssertSilentAndCompiles(source);
			AssertGeneratedCodeContains(source, expression.Trim('"'));
		}
	}

	public static TheoryData<string> CallbackStringsWithNameofThatDoNotBuild { get; } = new()
	{
		{ "\"nameof(Host).Length\"" },
		{ "\"nameof(Host.Make)\"" },
		{ "\"nameof(OnChanged)\"" },
	};

	[Theory]
	[MemberData(nameof(CallbackStringsWithNameofThatDoNotBuild))]
	public void CallbackStringContainingNameofThatDoesNotBuild_DoesNotCrashTheGenerator(string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, callbackFactoryHostMember, string.Empty, string.Empty, string.Empty, string.Empty);

			foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
			{
				var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

				Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS8785");
			}
		}
	}

	const string libraryCallbackBody = "public static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }";

	public static TheoryData<string, string, string, string> DottedCallbackStringsOfReferencedLibraryTypes { get; } = new()
	{
		{ "hostNamespace", "namespace Misuse { public static class LibCallbacks { " + libraryCallbackBody + " } }", "LibCallbacks.OnChanged", string.Empty },
		{ "parentNamespace", "namespace Misuse { public static class ParentLibCallbacks { " + libraryCallbackBody + " } }", "ParentLibCallbacks.OnChanged", string.Empty },
		{ "globalNamespace", "public static class GlobalLibCallbacks { " + libraryCallbackBody + " }", "GlobalLibCallbacks.OnChanged", string.Empty },
		{ "globalUsingOfNamespaceInSourceAndLibrary", "namespace Probe.Lib { public static class ImportedLibCallbacks { " + libraryCallbackBody + " } }", "ImportedLibCallbacks.OnChanged", "global using Probe.Lib;" },
	};

	[Theory]
	[MemberData(nameof(DottedCallbackStringsOfReferencedLibraryTypes))]
	public void DottedCallbackStringOfALibraryTypeTheGeneratedFileCanResolve_StaysSilentAndKeepsItsText(string scenario, string librarySource, string callbackText, string globalUsings)
	{
		var library = ModifierAndHostKeywordTests.CompileToMetadataReference($"using Microsoft.Maui.Controls;\n{librarySource}");

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", $"\"{callbackText}\"", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
			if (scenario is "parentNamespace")
			{
				source = source.ReplaceLineEndings("\n").Replace("namespace Misuse\n", "namespace Misuse.Inner\n", StringComparison.Ordinal);
			}

			var sourceFiles = new List<UserSourceFile> { new(GeneratedCodeCompilation.DefaultSourceFilePath, source) };
			if (globalUsings.Length > 0)
			{
				sourceFiles.Add(new UserSourceFile("GlobalUsings.cs", globalUsings));
				sourceFiles.Add(new UserSourceFile("SourceNamespace.cs", "namespace Probe.Lib { public static class SourceOnly { } }"));
			}

			AssertSilentAndCompiles(sourceFiles, [library]);
			AssertGeneratedCodeContains(sourceFiles, $", {callbackText},", [library]);
			AssertGeneratedCodeDoesNotContain(sourceFiles, $"global::Misuse.{callbackText.Split('.')[0]}", [library]);
			AssertGeneratedCodeDoesNotContain(sourceFiles, $"global::{callbackText.Split('.')[0]}", [library]);
			AssertGeneratedCodeDoesNotContain(sourceFiles, $"global::Probe.Lib.{callbackText.Split('.')[0]}", [library]);
		}
	}

	[Fact]
	public void DottedCallbackStringWhoseFirstNameIsAmbiguousAtTheAttributeButNotInTheGeneratedFile_StaysSilentAndKeepsItsText()
	{
		const string callbackTypes = """
			namespace Probe.A
			{
			    public static class Callbacks { public static void OnChanged(BindableObject bindable, object oldValue, object newValue) { } }
			}

			namespace Probe.B
			{
			    public static class Callbacks { public static void OnChanged(BindableObject bindable, object oldValue, object newValue) { } }
			}
			""";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Callbacks.OnChanged\"", string.Empty, string.Empty, string.Empty, string.Empty, "using Probe.A;");
			var sourceFiles = new List<UserSourceFile>
			{
				new(GeneratedCodeCompilation.DefaultSourceFilePath, source),
				new("GlobalUsings.cs", "global using Probe.B;"),
				new("CallbackTypes.cs", $"using Microsoft.Maui.Controls;\n{callbackTypes}"),
			};

			AssertSilentAndCompiles(sourceFiles);
			AssertGeneratedCodeContains(sourceFiles, ", Callbacks.OnChanged,");
		}
	}

	[Fact]
	public void QualifiedNameofCallbackWhenTheHostDeclaresAMethodWithTheSameName_CallsTheQualifiedMethod()
	{
		const string hostMembers = "static void Callback(BindableObject bindable, object oldValue, object newValue) { }";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(OtherCallbacks.Callback)", hostMembers, string.Empty, string.Empty, otherCallbacksInNestedNamespaceType, "using Misuse.Callbacks;");

			AssertSilentAndCompiles(source);
			AssertGeneratedCodeContains(source, "global::Misuse.Callbacks.OtherCallbacks.Callback");
		}
	}

	[Fact]
	public void SimpleNameCallbackOnFileLocalAttachedHost_IsReported()
	{
		var source = CreateAttachedSource("[AttachedBindableProperty<int>(\"Rank\", PropertyChangedMethodName = nameof(OnChanged))]", "file partial class FileLocalHost : View", "static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }");

		AssertReported(source, fileLocalCallbackTypeId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
	}

	[Fact]
	public void ExplicitGenericInstanceCallback_IsReportedAsNotStatic()
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Callback<int>\"", "void Callback<T>(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackNotStaticId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Fact]
	public void ExplicitGenericConditionalCallback_IsReportedAsHavingNoBody()
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Callback<int>\"", "[System.Diagnostics.Conditional(\"DEBUG\")] static void Callback<T>(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackHasNoBodyId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Fact]
	public void ExplicitGenericCallbackOnFileLocalAttachedHost_IsReported()
	{
		var source = CreateAttachedSource("[AttachedBindableProperty<int>(\"Rank\", PropertyChangedMethodName = \"OnChanged<int>\")]", "file partial class FileLocalHost : View", "static void OnChanged<T>(BindableObject bindable, object oldValue, object newValue) { }");

		AssertReported(source, fileLocalCallbackTypeId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
	}

	[Fact]
	public void SimpleNameCallbackInBaseOfFileLocalAttachedHost_IsReported()
	{
		var source = $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse;

			public class BaseHost : View
			{
			    protected static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }
			}

			[AttachedBindableProperty<int>("Rank", PropertyChangedMethodName = nameof(OnChanged))]
			file partial class FileLocalHost : BaseHost;
			""";

		AssertReported(source, fileLocalCallbackTypeId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
	}

	[Fact]
	public void QualifiedCallbackOnFileLocalAttachedHost_StaysSilentWhenTheTypeIsNotFileLocal()
	{
		var source = $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse;

			public static class SharedCallbacks
			{
			    public static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }
			}

			[AttachedBindableProperty<int>("Rank", PropertyChangedMethodName = nameof(SharedCallbacks.OnChanged))]
			file partial class FileLocalHost : View;
			""";

		AssertReported(source, fileLocalAttachedHostId, DiagnosticSeverity.Info, "AttachedBindableProperty<int>");
	}

	[Theory]
	[MemberData(nameof(CallbackArgumentNames))]
	public void CallbackThroughAnUnboundGenericType_IsReported(string argumentName)
	{
		var (returnType, parameters) = callbackShapes[argumentName];
		var otherTypes = $$"""
			public static class Other<T>
			{
			    public static {{returnType}} Callback({{parameters}}) { {{(returnType is "void" ? string.Empty : "throw new System.NotImplementedException();")}} }
			}
			""";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(argumentName, "nameof(Other<>.Callback)", string.Empty, string.Empty, string.Empty, otherTypes, string.Empty);

			AssertReported(source, unboundGenericCallbackTypeId, DiagnosticSeverity.Error, $"{argumentName} =");
		}
	}

	[Fact]
	public void CallbackThroughAConstructedGenericType_StaysSilentAndCompiles()
	{
		const string otherTypes = """
			public static class Other<T>
			{
			    public static void Callback(BindableObject bindable, object oldValue, object newValue) { }
			}
			""";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Other<int>.Callback)", string.Empty, string.Empty, string.Empty, otherTypes, string.Empty);

			AssertSilentAndCompiles(source);
		}
	}

	[Fact]
	public void PartialCallbackWithoutImplementation_IsReported()
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Callback)", "static partial void Callback(BindableObject bindable, object oldValue, object newValue);", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackHasNoBodyId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Fact]
	public void ConditionalCallback_IsReported()
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Callback)", "[System.Diagnostics.Conditional(\"NEVER_DEFINED\")] static void Callback(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(source, callbackHasNoBodyId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Fact]
	public void PartialCallbackWithImplementation_StaysSilentAndCompiles()
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Callback)", "static partial void Callback(BindableObject bindable, object oldValue, object newValue); static partial void Callback(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertSilentAndCompiles(source);
		}
	}

	[Fact]
	public void QualifiedCallbackInFileLocalType_IsReported()
	{
		const string fileLocalCallbacks = """
			file static class FileCallbacks
			{
			    public static void Callback(BindableObject bindable, object oldValue, object newValue) { }
			}
			""";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(FileCallbacks.Callback)", string.Empty, string.Empty, string.Empty, fileLocalCallbacks, string.Empty);

			AssertReported(source, fileLocalCallbackTypeId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Fact]
	public void BodylessStaticPartialHostWithCallbackInAnotherPart_StaysSilentAndCompiles()
	{
		var source = """
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse;

			[AttachedBindableProperty<string>("Rank", PropertyChangedMethodName = nameof(Callback))]
			public static partial class Host;

			public static partial class Host
			{
			    static void Callback(BindableObject bindable, object oldValue, object newValue) { }
			}
			""";

		AssertSilentAndCompiles(source);
	}

	[Fact]
	public void BodylessHostWithCallbackInBaseClass_StaysSilentAndCompiles()
	{
		var source = """
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse;

			public class BaseHost : View
			{
			    protected static void Callback(BindableObject bindable, object oldValue, object newValue) { }
			}

			[AttachedBindableProperty<string>("Rank", PropertyChangedMethodName = nameof(Callback))]
			public partial class Host : BaseHost;
			""";

		AssertSilentAndCompiles(source);
	}

	public static TheoryData<string> SilentCallbackScenarioNames => [.. silentCallbackScenarios.Keys];

	[Theory]
	[MemberData(nameof(SilentCallbackScenarioNames))]
	public void CallbackThatCSharpAccepts_StaysSilentAndCompiles(string scenarioName)
	{
		var scenario = silentCallbackScenarios[scenarioName];

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(scenario.ArgumentName, scenario.Expression, scenario.HostMembers, scenario.BaseMembers, scenario.OuterMembers, scenario.OtherTypes, scenario.Usings);

			AssertSilentAndCompiles(source);
		}
	}

	[Fact]
	public void QualifiedNameofCallback_IsCalledThroughItsFullyQualifiedType()
	{
		var scenario = silentCallbackScenarios["QualifiedNameof"];

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(scenario.ArgumentName, scenario.Expression, scenario.HostMembers, scenario.BaseMembers, scenario.OuterMembers, scenario.OtherTypes, scenario.Usings);

			foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
			{
				var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

				Assert.Contains(result.Sources.Values, static generated => generated.Contains("global::Misuse.Callbacks.OtherCallbacks.Callback", StringComparison.Ordinal));
			}
		}
	}

	public static TheoryData<string, string> ProtectedFamilyAccessibilities
	{
		get
		{
			var data = new TheoryData<string, string>();
			foreach (var argumentName in new[] { "GetterAccessibility", "SetterAccessibility", "BindablePropertyAccessibility" })
			{
				foreach (var modifier in new[] { "Protected", "PrivateProtected", "ProtectedInternal" })
				{
					data.Add(argumentName, modifier);
				}
			}

			return data;
		}
	}

	[Theory]
	[MemberData(nameof(ProtectedFamilyAccessibilities))]
	public void ProtectedFamilyAccessibilityOnStaticHost_IsReportedOnTheAttribute(string argumentName, string modifier)
	{
		var source = CreateAttachedSource($"[AttachedBindableProperty<int>(\"Rank\", {argumentName} = AccessModifier.{modifier})]", "public static partial class StaticHost");

		AssertReported(source, protectedAccessibilityOnStaticHostId, DiagnosticSeverity.Error, "AttachedBindableProperty<int>");
	}

	[Theory]
	[InlineData("GetterAccessibility", "Public")]
	[InlineData("SetterAccessibility", "Internal")]
	[InlineData("SetterAccessibility", "Private")]
	[InlineData("SetterAccessibility", "None")]
	[InlineData("BindablePropertyAccessibility", "Internal")]
	public void NonProtectedAccessibilityOnStaticHost_StaysSilent(string argumentName, string modifier)
	{
		var source = CreateAttachedSource($"[AttachedBindableProperty<int>(\"Rank\", {argumentName} = AccessModifier.{modifier})]", "public static partial class StaticHost");

		AssertSilentAndCompiles(source);
	}

	[Theory]
	[InlineData("GetterAccessibility", "Protected")]
	[InlineData("SetterAccessibility", "ProtectedInternal")]
	[InlineData("BindablePropertyAccessibility", "PrivateProtected")]
	public void ProtectedFamilyAccessibilityOnInstanceHost_StaysSilent(string argumentName, string modifier)
	{
		var source = CreateAttachedSource($"[AttachedBindableProperty<int>(\"Rank\", {argumentName} = AccessModifier.{modifier})]", "public partial class InstanceHost : View");

		AssertSilentAndCompiles(source);
	}

	[Theory]
	[InlineData("Foo", "foo")]
	[InlineData("Id", "id")]
	[InlineData("Item", "item")]
	public void ReadOnlyBindablePropertiesWithTheSameKeyName_AreReportedOnTheLaterOne(string firstName, string secondName)
	{
		var source = CreateBindablePropertySource($$"""
			[BindableProperty]
			public partial string {{firstName}} { get; private set; }

			[BindableProperty]
			public partial string {{secondName}} { get; private set; }
			""");

		AssertReported(source, readOnlyKeyNameCollisionId, DiagnosticSeverity.Error, $"string {secondName} {{");
	}

	// Only a titlecase letter (which is not lowercase, so a valid attached name) and its uppercase twin lowercase to the same first character.
	[Fact]
	public void ReadOnlyAttachedPropertiesWithTheSameKeyName_AreReportedOnTheLaterOne()
	{
		var source = CreateAttachedSource("""
			[AttachedBindableProperty<string>("\u01C5Item", SetterAccessibility = AccessModifier.Private)]
			[AttachedBindableProperty<string>("\u01C4Item", SetterAccessibility = AccessModifier.Private)]
			""", "public partial class Host : View");

		AssertReported(source, readOnlyKeyNameCollisionId, DiagnosticSeverity.Error, "\"\\u01C4Item\"");
	}

	[Fact]
	public void ReadOnlyPropertiesWithDifferentKeyNamesOrOnlyOneReadOnly_StaySilent()
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial string Foo { get; private set; }

			[BindableProperty]
			public partial string foo { get; set; }

			[BindableProperty]
			public partial string Bar { get; private set; }
			""");

		AssertSilentAndCompiles(source);
	}

	[Fact]
	public void AttachedPropertyNamedTwiceOnOneClass_IsReportedOnTheSecondAttribute()
	{
		var source = CreateAttachedSource("""
			[AttachedBindableProperty<int>("Rank")]
			[AttachedBindableProperty<string>("Rank")]
			""", "public partial class Host : View");

		AssertReported(source, duplicateAttachedNameId, DiagnosticSeverity.Error, "AttachedBindableProperty<string>");
	}

	[Fact]
	public void AttachedPropertyNamedOnTheClassAndOnAConstructor_IsReportedOnTheConstructorAttribute()
	{
		var source = $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse;

			[AttachedBindableProperty<int>("Rank")]
			public partial class Host : View
			{
			    [AttachedBindableProperty<int>("Rank")]
			    public Host() { }
			}
			""";

		AssertReported(source, duplicateAttachedNameId, DiagnosticSeverity.Error, "    [AttachedBindableProperty<int>(\"Rank\")]");
	}

	[Fact]
	public void AttachedPropertiesWithDistinctNamesOrOnDistinctHosts_StaySilent()
	{
		var source = $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse;

			[AttachedBindableProperty<int>("Rank")]
			[AttachedBindableProperty<int>("RANK")]
			[AttachedBindableProperty<int>("Order")]
			public partial class FirstHost : View
			{
			}

			[AttachedBindableProperty<int>("Rank")]
			public partial class SecondHost : View
			{
			}
			""";

		AssertSilentAndCompiles(source);
	}

	[Fact]
	public void InitializerUnderCSharp13_IsReportedOnTheProperty()
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int Number { get; set; } = 10;
			""");

		AssertReported(source, initializerNeedsCSharp14Id, DiagnosticSeverity.Error, "int Number", LanguageVersion.CSharp13);
	}

	[Fact]
	public void PropertyWithoutInitializerUnderCSharp13_StaysSilent()
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int Number { get; set; }
			""");

		AssertSilentAndCompiles(source, LanguageVersion.CSharp13);
	}

	[Theory]
	[InlineData(LanguageVersion.CSharp14)]
	[InlineData(LanguageVersion.Latest)]
	[InlineData(LanguageVersion.Preview)]
	public void InitializerUnderCSharp14OrNewer_StaysSilent(LanguageVersion languageVersion)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int Number { get; set; } = 10;
			""");

		AssertSilentAndCompiles(source, languageVersion);
	}

	[Fact]
	public void StaticBindableProperty_IsReportedOnTheProperty()
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public static partial int Number { get; set; }
			""");

		AssertReported(source, staticPropertyId, DiagnosticSeverity.Error, "int Number");
	}

	[Fact]
	public void NonPartialBindableProperty_IsReportedOnTheProperty()
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public int Number { get; set; }
			""");

		AssertReported(source, nonPartialPropertyId, DiagnosticSeverity.Error, "int Number");
	}

	[Fact]
	public void SetOnlyBindableProperty_IsReportedOnTheProperty()
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int Number { set; }
			""");

		AssertReported(source, setOnlyPropertyId, DiagnosticSeverity.Error, "int Number");
	}

	[Fact]
	public void PartialIndexerWithBindableProperty_IsReportedInsteadOfSkippedSilently()
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int this[int index] { get; set; }
			""");

		AssertReported(source, indexerId, DiagnosticSeverity.Error, "int this[int index]");
	}

	[Fact]
	public void NonPartialIndexer_StaysSilentAndCompiles()
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public int this[int index] { get => index; set { } }
			""");

		AssertSilentAndCompiles(source);
	}

	[Fact]
	public void BindablePropertyOnPartialImplementation_PointsToTheDefiningDeclaration()
	{
		var source = CreateBindablePropertySource("""
			public partial int Number { get; set; }

			[BindableProperty]
			public partial int Number { get => field; set => field = value; }
			""");

		AssertReported(source, nonPartialPropertyId, DiagnosticSeverity.Error, "get => field");
	}

	[Fact]
	public void AttachedPropertyOnFileLocalHost_IsReportedAsInfoAndStillGenerated()
	{
		var source = CreateAttachedSource("[AttachedBindableProperty<int>(\"Rank\")]", "file partial class FileLocalHost : View");

		AssertReported(source, fileLocalAttachedHostId, DiagnosticSeverity.Info, "AttachedBindableProperty<int>");

		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
			Assert.Contains(result.Sources.Values, static generated => generated.Contains("RankProperty", StringComparison.Ordinal));
		}
	}

	[Fact]
	public void AttachedPropertyOnHostNestedInFileLocalType_IsReportedAsInfo()
	{
		var source = $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Misuse;

			file partial class FileLocalOuter
			{
			    [AttachedBindableProperty<int>("Rank")]
			    public partial class NestedHost : View
			    {
			    }
			}
			""";

		AssertReported(source, fileLocalAttachedHostId, DiagnosticSeverity.Info, "AttachedBindableProperty<int>");
	}

	[Fact]
	public void InitializerAndDefaultValueCreator_ReportsInfoAndKeepsTheCreator()
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber))]
			public partial int Number { get; set; } = 10;

			static object CreateNumber(BindableObject bindable) => 20;
			""");

		AssertReported(source, initializerIgnoredId, DiagnosticSeverity.Info, "int Number");

		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
			Assert.Contains(result.Sources.Values, static generated => generated.Contains("CreateNumber", StringComparison.Ordinal));
		}
	}

	[Fact]
	public void InitializerWithoutCreatorOrCreatorWithoutInitializer_StaysSilent()
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int WithInitializer { get; set; } = 10;

			[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber))]
			public partial int WithCreator { get; set; }

			static object CreateNumber(BindableObject bindable) => 20;
			""");

		AssertSilentAndCompiles(source);
	}

	static readonly IReadOnlyDictionary<string, CallbackScenario> silentCallbackScenarios = new Dictionary<string, CallbackScenario>(StringComparer.Ordinal)
	{
		["CovariantReturn"] = new("DefaultValueCreatorMethodName", "nameof(Callback)", "static string Callback(BindableObject bindable) => string.Empty;"),
		["ContravariantParameters"] = new("PropertyChangedMethodName", "nameof(Callback)", "static void Callback(object bindable, object oldValue, object newValue) { }"),
		["NullableAnnotatedParameters"] = new("PropertyChangedMethodName", "nameof(Callback)", "static void Callback(BindableObject bindable, object? oldValue, object? newValue) { }"),
		["BaseClassStatic"] = new("PropertyChangedMethodName", "nameof(Callback)", string.Empty, BaseMembers: "protected static void Callback(BindableObject bindable, object oldValue, object newValue) { }"),
		["Overloads"] = new("PropertyChangedMethodName", "nameof(Callback)", "static void Callback(string text) { } static void Callback(BindableObject bindable, object oldValue, object newValue) { }"),
		["DelegateTypedStaticField"] = new("PropertyChangedMethodName", "nameof(Callback)", "static readonly BindableProperty.BindingPropertyChangedDelegate Callback = static (bindable, oldValue, newValue) => { };"),
		["DelegateTypedStaticProperty"] = new("PropertyChangedMethodName", "nameof(Callback)", "static BindableProperty.BindingPropertyChangedDelegate Callback { get; } = static (bindable, oldValue, newValue) => { };"),
		["GenericStaticMethod"] = new("PropertyChangedMethodName", "nameof(Callback)", "static void Callback<T>(BindableObject bindable, T oldValue, T newValue) { }"),
		["OuterClassStatic"] = new("PropertyChangedMethodName", "nameof(Callback)", string.Empty, OuterMembers: "static void Callback(BindableObject bindable, object oldValue, object newValue) { }"),
		["QualifiedStringLiteral"] = new("PropertyChangedMethodName", "\"OtherCallbacks.Callback\"", string.Empty, OtherTypes: otherCallbacksInSameNamespaceType),
		["QualifiedNameof"] = new("PropertyChangedMethodName", "nameof(OtherCallbacks.Callback)", string.Empty, OtherTypes: otherCallbacksInNestedNamespaceType, Usings: "using Misuse.Callbacks;"),
		["StaticFieldLikeEvent"] = new("PropertyChangedMethodName", "nameof(Changed)", "static event BindableProperty.BindingPropertyChangedDelegate? Changed;"),
		["KeywordNamedCallback"] = new("PropertyChangedMethodName", "nameof(@event)", "static void @event(BindableObject bindable, object oldValue, object newValue) { }"),
		["NullLiteral"] = new("PropertyChangedMethodName", "null", string.Empty),
	};

	const string otherCallbacksInSameNamespaceType = """
		public static class OtherCallbacks
		{
		    public static void Callback(BindableObject bindable, object oldValue, object newValue) { }
		}
		""";

	const string otherCallbacksInNestedNamespaceType = """
		namespace Callbacks
		{
		    public static class OtherCallbacks
		    {
		        public static void Callback(BindableObject bindable, object oldValue, object newValue) { }
		    }
		}
		""";

	const string importedCallbacksType = """
		namespace Callbacks
		{
		    public static class ImportedCallbacks
		    {
		        public static void Callback(BindableObject bindable, object oldValue, object newValue) { }
		    }
		}
		""";

	const string genericCallbacksType = """
		namespace Callbacks
		{
		    public static class GenericCallbacks
		    {
		        public static void Callback<T>(BindableObject bindable, object oldValue, object newValue) { }
		    }
		}
		""";

	const string globalUsingStaticImport = "global using static Misuse.Callbacks.ImportedCallbacks;";

	delegate string CallbackSourceFactory(string argumentName, string expression, string hostMembers, string baseMembers, string outerMembers, string otherTypes, string usings);

	static readonly CallbackSourceFactory[] callbackSourceFactories = [CreateBindablePropertyCallbackSource, CreateAttachedCallbackSource];

	static string CreateCallbackMethod(string argumentName, bool isStatic)
	{
		var (returnType, parameters) = callbackShapes[argumentName];
		var body = returnType is "void" ? "{ }" : "{ throw new System.NotImplementedException(); }";
		return $"{(isStatic ? "static " : string.Empty)}{returnType} Callback({parameters}) {body}";
	}

	static string CreateBindablePropertyCallbackSource(string argumentName, string expression, string hostMembers, string baseMembers, string outerMembers, string otherTypes, string usings)
	{
		var host = $$"""
			public partial class Host : BaseHost
			{
			    [BindableProperty({{argumentName}} = {{expression}})]
			    public partial string Text { get; set; }

			    {{hostMembers}}
			}
			""";

		return CreateCallbackFile(host, baseMembers, outerMembers, otherTypes, usings);
	}

	static string CreateAttachedCallbackSource(string argumentName, string expression, string hostMembers, string baseMembers, string outerMembers, string otherTypes, string usings)
	{
		var host = $$"""
			[AttachedBindableProperty<string>("Rank", {{argumentName}} = {{expression}})]
			public partial class Host : BaseHost
			{
			    {{hostMembers}}
			}
			""";

		return CreateCallbackFile(host, baseMembers, outerMembers, otherTypes, usings);
	}

	static string CreateCallbackFile(string host, string baseMembers, string outerMembers, string otherTypes, string usings)
	{
		var wrappedHost = outerMembers.Length is 0
			? host
			: $$"""
				public partial class Outer
				{
				    {{outerMembers}}

				    {{host}}
				}
				""";

		return $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;
			{{usings}}

			namespace Misuse
			{
			    {{otherTypes}}

			    public class BaseHost : View
			    {
			        {{baseMembers}}
			    }

			    {{wrappedHost}}
			}
			""";
	}

	static string CreateBindablePropertySource(string members) => $$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Misuse;

		public partial class Host : View
		{
		    {{members}}
		}
		""";

	static string CreateAttachedSource(string attributes, string hostDeclaration, string hostMembers = "") => $$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Misuse;

		{{attributes}}
		{{hostDeclaration}}
		{
		    {{hostMembers}}
		}
		""";

	static void AssertReported(string source, string expectedId, DiagnosticSeverity expectedSeverity, string lineMarker, LanguageVersion languageVersion = LanguageVersion.Preview)
	{
		var expectedLine = GetFirstLineContaining(source, lineMarker);

		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, languageVersion: languageVersion);
			var report = FormatReport(result);

			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is "CS8785"), $"[{cultureName}] A generator crashed:{Environment.NewLine}{report}");

			var toolkitDiagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
			Assert.True(toolkitDiagnostic.Id == expectedId, $"[{cultureName}] Expected {expectedId}:{Environment.NewLine}{report}");
			Assert.Equal(expectedSeverity, toolkitDiagnostic.Severity);
			Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, toolkitDiagnostic.FilePath);
			Assert.True(toolkitDiagnostic.LineSpan.Start.Line == expectedLine, $"[{cultureName}] {expectedId} is on line {toolkitDiagnostic.LineSpan.Start.Line}, expected line {expectedLine} (\"{lineMarker}\"):{Environment.NewLine}{report}");

			var errorsInGeneratedFiles = result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && diagnostic.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath).ToList();
			Assert.True(errorsInGeneratedFiles.Count is 0, $"[{cultureName}] The generated files have errors:{Environment.NewLine}{report}");
		}
	}

	static TheoryData<bool, string> CreateTwoGlobalUsingStaticTypesCases()
	{
		var cases = new TheoryData<bool, string>();
		foreach (var isWrongShapeFirst in new[] { true, false })
		{
			foreach (var expression in new[] { "nameof(Callback)", "\"Callback\"" })
			{
				cases.Add(isWrongShapeFirst, expression);
			}
		}

		return cases;
	}

	static void AssertReportedMessageContains(string source, string expectedId, string expectedText)
	{
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
			var toolkitDiagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == expectedId);

			Assert.Contains(expectedText, toolkitDiagnostic.Text, StringComparison.Ordinal);
		}
	}

	static void AssertReportedMessageDoesNotContain(string source, string expectedId, string unexpectedText)
	{
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
			var toolkitDiagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == expectedId);

			Assert.DoesNotContain(unexpectedText, toolkitDiagnostic.Text, StringComparison.Ordinal);
		}
	}

	static void AssertGeneratedCodeContains(string source, string expectedText)
	{
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

			Assert.Contains(result.Sources.Values, generated => generated.Contains(expectedText, StringComparison.Ordinal));
		}
	}

	static void AssertGeneratedCodeContains(IReadOnlyList<UserSourceFile> sourceFiles, string expectedText, IReadOnlyList<MetadataReference>? extraReferences = null)
	{
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run(sourceFiles, cultureName, TestContext.Current.CancellationToken, extraReferences);

			Assert.Contains(result.Sources.Values, generated => generated.Contains(expectedText, StringComparison.Ordinal));
		}
	}

	static void AssertGeneratedCodeDoesNotContain(IReadOnlyList<UserSourceFile> sourceFiles, string unexpectedText, IReadOnlyList<MetadataReference>? extraReferences = null)
	{
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run(sourceFiles, cultureName, TestContext.Current.CancellationToken, extraReferences);

			Assert.DoesNotContain(result.Sources.Values, generated => generated.Contains(unexpectedText, StringComparison.Ordinal));
		}
	}

	static void AssertSilentAndCompiles(IReadOnlyList<UserSourceFile> sourceFiles, IReadOnlyList<MetadataReference>? extraReferences = null)
	{
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run(sourceFiles, cultureName, TestContext.Current.CancellationToken, extraReferences);
			var report = FormatReport(result);

			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) || diagnostic.Id is "CS8785"), $"[{cultureName}] Unexpected toolkit diagnostic:{Environment.NewLine}{report}");
			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"[{cultureName}] The code does not compile:{Environment.NewLine}{report}");
		}
	}

	static void AssertSilentAndCompiles(string source, LanguageVersion languageVersion = LanguageVersion.Preview)
	{
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, languageVersion: languageVersion);
			var report = FormatReport(result);

			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) || diagnostic.Id is "CS8785"), $"[{cultureName}] Unexpected toolkit diagnostic:{Environment.NewLine}{report}");
			Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"[{cultureName}] The code does not compile:{Environment.NewLine}{report}");
		}
	}

	static int GetFirstLineContaining(string source, string marker)
	{
		var lines = source.ReplaceLineEndings("\n").Split('\n');
		var index = Array.FindIndex(lines, line => line.Contains(marker, StringComparison.Ordinal));
		Assert.True(index >= 0, $"The marker \"{marker}\" is not in the source.");
		return index;
	}

	static string FormatReport(GeneratedCodeResult result) =>
		string.Join(Environment.NewLine, result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Info).Select(static diagnostic => $"{diagnostic.Severity} {diagnostic.Text}"));

	sealed record CallbackScenario(string ArgumentName, string Expression, string HostMembers, string BaseMembers = "", string OuterMembers = "", string OtherTypes = "", string Usings = "");
}