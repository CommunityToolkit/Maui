using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class MisuseDiagnosticTests
{
	const string invalidAttachedNameId = "MCTSG008";
	const string callbackNotFoundId = "MCTSG010";
	const string callbackIsInaccessibleId = "MCTSG039";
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

	// The analyzers call the same callback resolver as the generators, so a crash there is reported as AD0001 instead of CS8785.
	const string analyzerCrashedId = "AD0001";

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
	[CultureMemberData(nameof(CallbackArgumentNames))]
	public void InstanceCallback_IsReportedAsNotStatic(string cultureName, string argumentName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(argumentName, "nameof(Callback)", CreateCallbackMethod(argumentName, isStatic: false), string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackNotStaticId, DiagnosticSeverity.Error, $"{argumentName} =", allowedGeneratedErrorIds: errorIdsOfOverloadsNoOneAdded);
		}
	}

	[Theory]
	[CultureMemberData(nameof(CallbackArgumentNames))]
	public void MissingCallback_IsReportedAsNotFound(string cultureName, string argumentName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(argumentName, "\"Misspelled\"", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackNotFoundId, DiagnosticSeverity.Error, $"{argumentName} =", allowedGeneratedErrorIds: errorIdsOfNamesNoOneDeclared);
		}
	}

	[Theory]
	[CultureMemberData(nameof(CallbackArgumentNames))]
	public void CallbackWithIncompatibleSignature_IsReported(string cultureName, string argumentName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(argumentName, "nameof(Callback)", "static void Callback(string text) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackSignatureId, DiagnosticSeverity.Error, $"{argumentName} =", allowedGeneratedErrorIds: errorIdsOfOverloadsNoOneAdded);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void CallbackReturningTheWrongType_IsReported(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("ValidateValueMethodName", "nameof(Callback)", "static string Callback(BindableObject bindable, object value) => string.Empty;", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackSignatureId, DiagnosticSeverity.Error, "ValidateValueMethodName =", allowedGeneratedErrorIds: errorIdsOfOverloadsNoOneAdded);
		}
	}

	[Theory]
	[CultureMemberData(nameof(CallbackArgumentNames))]
	public void InstanceOverloadChosenByTheDelegate_IsReportedAsNotStatic(string cultureName, string argumentName)
	{
		var wrongShapeStaticOverload = "static void Callback(string text) { }";
		var instanceOverload = CreateCallbackMethod(argumentName, isStatic: false);

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(argumentName, "nameof(Callback)", $"{wrongShapeStaticOverload} {instanceOverload}", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackNotStaticId, DiagnosticSeverity.Error, $"{argumentName} =", allowedGeneratedErrorIds: errorIdsOfOverloadsNoOneAdded);
		}
	}

	public static TheoryData<bool, string> TwoGlobalUsingStaticTypesCases { get; } = CreateTwoGlobalUsingStaticTypesCases();

	[Theory]
	[CultureMemberData(nameof(TwoGlobalUsingStaticTypesCases))]
	public void CallbackNamedInTwoGlobalUsingStaticTypes_IsCalledThroughTheTypeCSharpPicks(string cultureName, bool isWrongShapeFirst, string expression)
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

			AssertSilentAndCompiles(cultureName, [new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, source), new UserSourceFile("GlobalUsings.cs", globalUsings)]);
		}
	}

	public static TheoryData<string, string> NonIdentifierCallbackStringCases => new()
	{
		{ "\"Callback \"", "static void Callback(BindableObject bindable, object oldValue, object newValue) { }" },
		{ "\"Callback<int>\"", "static void Callback<T>(BindableObject bindable, object oldValue, object newValue) { }" },
	};

	[Theory]
	[CultureMemberData(nameof(NonIdentifierCallbackStringCases))]
	public void CallbackStringThatIsAnExpressionConvertingToTheDelegate_StaysSilentAndCompiles(string cultureName, string expression, string hostMembers)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, hostMembers, string.Empty, string.Empty, string.Empty, string.Empty);

			AssertSilentAndCompiles(cultureName, source);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void CallbackStringThatIsAnExpressionNotConvertingToTheDelegate_IsStillReported(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Misspelled \"", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackNotFoundId, DiagnosticSeverity.Error, "PropertyChangedMethodName =", allowedGeneratedErrorIds: errorIdsOfNamesNoOneDeclared);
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
	[CultureMemberData(nameof(UsingStaticCallbackExpressions))]
	public void CallbackFromUsingStaticImport_IsCalledThroughItsDeclaringType(string cultureName, string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, importedCallbacksType, "using static Misuse.Callbacks.ImportedCallbacks;");

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContains(cultureName, source, "global::Misuse.Callbacks.ImportedCallbacks.Callback");
		}
	}

	[Theory]
	[CultureMemberData(nameof(UsingStaticCallbackExpressions))]
	public void CallbackFromGlobalUsingStaticImport_StaysSilentAndCompiles(string cultureName, string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, importedCallbacksType, string.Empty);

			AssertSilentAndCompiles(cultureName, [new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, source), new UserSourceFile("GlobalUsings.cs", globalUsingStaticImport)]);
		}
	}

	[Theory]
	[CultureMemberData(nameof(UsingStaticCallbackExpressions))]
	public void CallbackFromGlobalUsingStaticImportOnStaticAttachedHost_StaysSilentAndCompiles(string cultureName, string expression)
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

		AssertSilentAndCompiles(cultureName, [new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, source), new UserSourceFile("GlobalUsings.cs", globalUsingStaticImport)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ExplicitGenericCallbackFromUsingStaticImport_IsCalledThroughItsDeclaringType(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Callback<int>\"", string.Empty, string.Empty, string.Empty, genericCallbacksType, "using static Misuse.Callbacks.GenericCallbacks;");

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContains(cultureName, source, "global::Misuse.Callbacks.GenericCallbacks.Callback<int>");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ExplicitGenericCallbackFromFileLocalUsingStaticImport_IsReportedAsFileLocal(string cultureName)
	{
		const string fileLocalGenericCallbacksType = "file static class FileLocalCallbacks { public static void Callback<T>(BindableObject bindable, object oldValue, object newValue) { } }";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Callback<int>\"", string.Empty, string.Empty, string.Empty, fileLocalGenericCallbacksType, "using static Misuse.FileLocalCallbacks;");

			AssertReported(cultureName, source, fileLocalCallbackTypeId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
			AssertReportedMessageContains(cultureName, source, fileLocalCallbackTypeId, "'FileLocalCallbacks'");
		}
	}

	public static TheoryData<string> PaddedUsingStaticCallbackExpressions => ["\" Callback\"", "\"Callback \"", "\"\\tCallback\\n\""];

	[Theory]
	[CultureMemberData(nameof(PaddedUsingStaticCallbackExpressions))]
	public void CallbackNameWithSurroundingWhitespaceFromUsingStaticImport_IsCalledThroughItsDeclaringType(string cultureName, string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, importedCallbacksType, "using static Misuse.Callbacks.ImportedCallbacks;");

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContains(cultureName, source, "global::Misuse.Callbacks.ImportedCallbacks.Callback");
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
	[CultureMemberData(nameof(PaddedUsingStaticFieldCallbackExpressions))]
	public void CallbackFieldNameWithSurroundingWhitespaceFromUsingStaticImport_IsCalledThroughItsDeclaringType(string cultureName, string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, paddedFieldCallbackType, "using static Misuse.Callbacks.Fields;");

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContains(cultureName, source, "global::Misuse.Callbacks.Fields.OnChangedField");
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
	[CultureMemberData(nameof(DottedCallbackStringsFromFileScopedUsings))]
	public void DottedCallbackStringWhoseFirstNameComesFromFileScopedUsing_IsQualified(string cultureName, string expression, string usings, string expectedText)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, elsewhereCallbacksType, usings);

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContains(cultureName, source, expectedText);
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
	[CultureMemberData(nameof(DottedCallbackStringsTheGeneratedFileSees))]
	public void DottedCallbackStringTheGeneratedFileCanResolve_StaysSilentAndKeepsItsText(string cultureName, string expression, string globalUsings, string expectedText)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, elsewhereCallbacksType, string.Empty);
			var sourceFiles = new List<UserSourceFile> { new(GeneratedCodeCompilation.DefaultSourceFilePath, source) };
			if (globalUsings.Length > 0)
			{
				sourceFiles.Add(new UserSourceFile("GlobalUsings.cs", globalUsings));
			}

			AssertSilentAndCompiles(cultureName, sourceFiles);
			AssertGeneratedCodeContains(cultureName, sourceFiles, expectedText);
			AssertGeneratedCodeDoesNotContain(cultureName, sourceFiles, expectedText.StartsWith("global::", StringComparison.Ordinal) ? "global::global::" : "global::Misuse.Elsewhere");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ExplicitGenericCallbackWithTypeArgumentFromFileScopedUsing_QualifiesTheTypeArgument(string cultureName)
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

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContains(cultureName, source, "global::Misuse.Callbacks.GenericCallbacks.Callback<global::Misuse.Models.Item>");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ExplicitGenericCallbackFromGlobalUsingStaticImportOnFileLocalAttachedHost_ReportsOnlyTheHostInfo(string cultureName)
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

		AssertReported(cultureName, source, fileLocalAttachedHostId, DiagnosticSeverity.Info, "AttachedBindableProperty<int>");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void SimpleNameCallbackInBaseOfFileLocalAttachedHost_NamesTheFileLocalHostInTheMessage(string cultureName)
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

		AssertReportedMessageContains(cultureName, source, fileLocalCallbackTypeId, "the file-local type 'FileLocalHost'");
		AssertReportedMessageDoesNotContain(cultureName, source, fileLocalCallbackTypeId, "declared in the file-local type");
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
		{ "\"OtherCallbacks.Hidden\"", callbackIsInaccessibleId, "public static class OtherCallbacks { static void Hidden(BindableObject bindable, object oldValue, object newValue) { } }" },
	};

	[Theory]
	[CultureMemberData(nameof(DottedCallbackStringsThatDoNotBuild))]
	public void DottedCallbackStringThatDoesNotBuild_IsReportedOnTheAttribute(string cultureName, string expression, string expectedId, string otherTypes)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, otherTypes, string.Empty);

			AssertReported(cultureName, source, expectedId, DiagnosticSeverity.Error, "PropertyChangedMethodName =", allowedGeneratedErrorIds: expectedId is callbackNotFoundId or callbackIsInaccessibleId ? errorIdsOfNamesNoOneDeclared : []);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void DottedCallbackStringNamingAnInstanceMethodThroughTheHostType_IsReportedAsNotStatic(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Host.OnInstance\"", "void OnInstance(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackNotStaticId, DiagnosticSeverity.Error, "PropertyChangedMethodName =", allowedGeneratedErrorIds: errorIdsOfOverloadsNoOneAdded);
			AssertReportedMessageContains(cultureName, source, callbackNotStaticId, "static method of 'Host'");
		}
	}

	public static TheoryData<string, string> DottedCallbackStringsThatBuild { get; } = new()
	{
		{ "\"OtherCallbacks.Callback\"", "public static class OtherCallbacks { public static void Callback(BindableObject bindable, object oldValue, object newValue) { } }" },
		{ "\"OtherCallbacks.Callback<int>\"", "public static class OtherCallbacks { public static void Callback<T>(BindableObject bindable, object oldValue, object newValue) { } }" },
		{ "\"Singleton.Instance.Callback\"", "public static class Singleton { public static Instances Instance { get; } = new(); } public sealed class Instances { public void Callback(BindableObject bindable, object oldValue, object newValue) { } }" },
	};

	[Theory]
	[CultureMemberData(nameof(DottedCallbackStringsThatBuild))]
	public void DottedCallbackStringThatBuilds_StaysSilentAndKeepsItsText(string cultureName, string expression, string otherTypes)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, string.Empty, string.Empty, otherTypes, string.Empty);

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContains(cultureName, source, $", {expression.Trim('"')},");
			AssertGeneratedCodeDoesNotContain(cultureName, [new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, source)], "global::Misuse.OtherCallbacks");
			AssertGeneratedCodeDoesNotContain(cultureName, [new UserSourceFile(GeneratedCodeCompilation.DefaultSourceFilePath, source)], "global::Misuse.Singleton");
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
	[CultureMemberData(nameof(CallbackStringsWithNameofThatBuild))]
	public void CallbackStringContainingNameofThatBuilds_StaysSilentAndKeepsItsText(string cultureName, string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, callbackFactoryHostMember, string.Empty, string.Empty, string.Empty, string.Empty);

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContains(cultureName, source, expression.Trim('"'));
		}
	}

	public static TheoryData<string> CallbackStringsWithNameofThatDoNotBuild { get; } = new()
	{
		{ "\"nameof(Host).Length\"" },
		{ "\"nameof(Host.Make)\"" },
		{ "\"nameof(OnChanged)\"" },
	};

	[Theory]
	[CultureMemberData(nameof(CallbackStringsWithNameofThatDoNotBuild))]
	public void CallbackStringContainingNameofThatDoesNotBuild_DoesNotCrashTheGenerator(string cultureName, string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, callbackFactoryHostMember, string.Empty, string.Empty, string.Empty, string.Empty);

			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

			Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS8785" or analyzerCrashedId);
		}
	}

	const string membersUsedByCallbackStringsThatCannotBeBoundSpeculatively = """
		static BindableProperty.BindingPropertyChangedDelegate Make(object value) => static (bindable, oldValue, newValue) => { };
		static bool TryGet(out BindableProperty.BindingPropertyChangedDelegate handler) { handler = static (bindable, oldValue, newValue) => { }; return true; }
		static int Field;
		static System.Collections.Generic.List<BindableProperty.BindingPropertyChangedDelegate> Items = new();
		static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }
		""";

	public static TheoryData<string> CallbackStringsThatCannotBeBoundSpeculatively { get; } = new()
	{
		{ "\"TryGet(out var handler) ? handler : null\"" },
		{ "\"Host.TryGet(out var handler) ? handler : null\"" },
		{ "\"Make(Field is var y ? y : 0)\"" },
		{ "\"Host.Make(Host.Field is var y ? y : 0)\"" },
		{ "\"Make(Field is int i ? i : 0)\"" },
		{ "\"Host.Make(Host.Field is int i ? i : 0)\"" },
		{ "\"Host.Make(Host.Items is { Count: var c } ? c : 0)\"" },
		{ "\"Host.Make(Host.Items is [var first, ..] ? first : null)\"" },
		{ "\"Make(Field switch { _ => 1 })\"" },
		{ "\"Host.Make(1 switch { _ => 1 })\"" },
		{ "\"Make(checked(Field + 1))\"" },
		{ "\"Make(unchecked(Field + 1))\"" },
		{ "\"Host.Make(checked(Host.Field + 1))\"" },
		{ "\"Host.Make(unchecked(Host.Field + 1))\"" },
		{ "\"Host.Make(checked((int)Host.Field))\"" },
		{ "\"checked(Host.OnChanged)\"" },
		{ "\"unchecked(OnChanged)\"" },
	};

	[Theory]
	[CultureMemberData(nameof(CallbackStringsThatCannotBeBoundSpeculatively))]
	public void CallbackStringThatCannotBeBoundSpeculatively_StaysSilentAndKeepsItsText(string cultureName, string expression)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, membersUsedByCallbackStringsThatCannotBeBoundSpeculatively, string.Empty, string.Empty, string.Empty, string.Empty);

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContainsIgnoringWhitespace(cultureName, source, $", {expression.Trim('"')},");
		}
	}

	const string elsewhereBaseType = """
		namespace Elsewhere
		{
		    public class ElsewhereBase : View
		    {
		        public static void Callback(BindableObject bindable, object oldValue, object newValue) { }

		        public static class Nested
		        {
		            public static void Callback(BindableObject bindable, object oldValue, object newValue) { }
		        }
		    }
		}
		""";

	public static TheoryData<string, string> DottedCallbackStringsThroughTheHostsBaseTypes { get; } = new()
	{
		{ "\"ElsewhereBase.Callback\"", ", global::Misuse.Elsewhere.ElsewhereBase.Callback," },
		{ "\"BaseHost.BaseCallback\"", ", BaseHost.BaseCallback," },
		{ "\"Nested.Callback\"", ", Nested.Callback," },
	};

	[Theory]
	[CultureMemberData(nameof(DottedCallbackStringsThroughTheHostsBaseTypes))]
	public void DottedCallbackStringThroughTheHostsBaseTypes_IsQualifiedOnlyWhenTheGeneratedFileCannotSeeTheFirstName(string cultureName, string expression, string expectedText)
	{
		const string baseHostDeclaration = "public class BaseHost : View";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, string.Empty, "public static void BaseCallback(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, elsewhereBaseType, "using Misuse.Elsewhere;");
			Assert.Contains(baseHostDeclaration, source, StringComparison.Ordinal);
			source = source.Replace(baseHostDeclaration, "public class BaseHost : ElsewhereBase", StringComparison.Ordinal);

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContains(cultureName, source, expectedText);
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
	[CultureMemberData(nameof(DottedCallbackStringsOfReferencedLibraryTypes))]
	public void DottedCallbackStringOfALibraryTypeTheGeneratedFileCanResolve_StaysSilentAndKeepsItsText(string cultureName, string scenario, string librarySource, string callbackText, string globalUsings)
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

			AssertSilentAndCompiles(cultureName, sourceFiles, [library]);
			AssertGeneratedCodeContains(cultureName, sourceFiles, $", {callbackText},", [library]);
			AssertGeneratedCodeDoesNotContain(cultureName, sourceFiles, $"global::Misuse.{callbackText.Split('.')[0]}", [library]);
			AssertGeneratedCodeDoesNotContain(cultureName, sourceFiles, $"global::{callbackText.Split('.')[0]}", [library]);
			AssertGeneratedCodeDoesNotContain(cultureName, sourceFiles, $"global::Probe.Lib.{callbackText.Split('.')[0]}", [library]);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void DottedCallbackStringWhoseFirstNameIsAmbiguousAtTheAttributeButNotInTheGeneratedFile_StaysSilentAndKeepsItsText(string cultureName)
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

			AssertSilentAndCompiles(cultureName, sourceFiles);
			AssertGeneratedCodeContains(cultureName, sourceFiles, ", Callbacks.OnChanged,");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void QualifiedNameofCallbackWhenTheHostDeclaresAMethodWithTheSameName_CallsTheQualifiedMethod(string cultureName)
	{
		const string hostMembers = "static void Callback(BindableObject bindable, object oldValue, object newValue) { }";

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(OtherCallbacks.Callback)", hostMembers, string.Empty, string.Empty, otherCallbacksInNestedNamespaceType, "using Misuse.Callbacks;");

			AssertSilentAndCompiles(cultureName, source);
			AssertGeneratedCodeContains(cultureName, source, "global::Misuse.Callbacks.OtherCallbacks.Callback");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void SimpleNameCallbackOnFileLocalAttachedHost_IsReported(string cultureName)
	{
		var source = CreateAttachedSource("[AttachedBindableProperty<int>(\"Rank\", PropertyChangedMethodName = nameof(OnChanged))]", "file partial class FileLocalHost : View", "static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }");

		AssertReported(cultureName, source, fileLocalCallbackTypeId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ExplicitGenericInstanceCallback_IsReportedAsNotStatic(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Callback<int>\"", "void Callback<T>(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackNotStaticId, DiagnosticSeverity.Error, "PropertyChangedMethodName =", allowedGeneratedErrorIds: errorIdsOfOverloadsNoOneAdded);
		}
	}

	public static TheoryData<string, string, string> CallbacksOnlyTheUserCanFix => new()
	{
		{ callbackNotStaticId, "nameof(Callback)", "BindableProperty.BindingPropertyChangedDelegate Callback = static (bindable, oldValue, newValue) => { };" },
		{ callbackSignatureId, "nameof(Callback)", "static readonly System.Action<string> Callback = static text => { };" },
		{ callbackSignatureId, "\"System.Math.Abs\"", string.Empty },
	};

	// A field already owns the name, or the type comes from another assembly, so no generator can add an overload and nothing may be pasted into the generated code.
	[Theory]
	[CultureMemberData(nameof(CallbacksOnlyTheUserCanFix))]
	public void CallbackOnlyTheUserCanFix_IsReportedWithoutErrorsInTheGeneratedCode(string cultureName, string expectedId, string expression, string hostMembers)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", expression, hostMembers, string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, expectedId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ExplicitGenericConditionalCallback_IsReportedAsHavingNoBody(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "\"Callback<int>\"", "[System.Diagnostics.Conditional(\"DEBUG\")] static void Callback<T>(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackHasNoBodyId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ExplicitGenericCallbackOnFileLocalAttachedHost_IsReported(string cultureName)
	{
		var source = CreateAttachedSource("[AttachedBindableProperty<int>(\"Rank\", PropertyChangedMethodName = \"OnChanged<int>\")]", "file partial class FileLocalHost : View", "static void OnChanged<T>(BindableObject bindable, object oldValue, object newValue) { }");

		AssertReported(cultureName, source, fileLocalCallbackTypeId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void SimpleNameCallbackInBaseOfFileLocalAttachedHost_IsReported(string cultureName)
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

		AssertReported(cultureName, source, fileLocalCallbackTypeId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void QualifiedCallbackOnFileLocalAttachedHost_StaysSilentWhenTheTypeIsNotFileLocal(string cultureName)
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

		AssertReported(cultureName, source, fileLocalAttachedHostId, DiagnosticSeverity.Info, "AttachedBindableProperty<int>");
	}

	[Theory]
	[CultureMemberData(nameof(CallbackArgumentNames))]
	public void CallbackThroughAnUnboundGenericType_IsReported(string cultureName, string argumentName)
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

			AssertReported(cultureName, source, unboundGenericCallbackTypeId, DiagnosticSeverity.Error, $"{argumentName} =");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void CallbackThroughAConstructedGenericType_StaysSilentAndCompiles(string cultureName)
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

			AssertSilentAndCompiles(cultureName, source);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void PartialCallbackWithoutImplementation_IsReported(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Callback)", "static partial void Callback(BindableObject bindable, object oldValue, object newValue);", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackHasNoBodyId, DiagnosticSeverity.Error, "PropertyChangedMethodName =", allowedGeneratedErrorIds: errorIdsOfNamesNoOneDeclared);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void QualifiedNameofCallbackNamingAPartialMethodWithoutImplementationInTheOuterType_IsReported(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Outer.OnChanged)", string.Empty, string.Empty, "static partial void OnChanged(BindableObject bindable, object oldValue, object newValue);", string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackHasNoBodyId, DiagnosticSeverity.Error, "PropertyChangedMethodName =", allowedGeneratedErrorIds: errorIdsOfNamesNoOneDeclared);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void QualifiedNameofCallbackNamingAPartialMethodWithoutImplementationInTheHost_IsReported(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Host.OnChanged)", "static partial void OnChanged(BindableObject bindable, object oldValue, object newValue);", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackHasNoBodyId, DiagnosticSeverity.Error, "PropertyChangedMethodName =", allowedGeneratedErrorIds: errorIdsOfNamesNoOneDeclared);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void QualifiedNameofCallbackNamingAPartialMethodWithoutImplementationInTheOuterTypeWhileTheHostDeclaresAMatchingMethod_IsReported(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Outer.OnChanged)", "public static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, "static partial void OnChanged(BindableObject bindable, object oldValue, object newValue);", string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackHasNoBodyId, DiagnosticSeverity.Error, "PropertyChangedMethodName =", allowedGeneratedErrorIds: errorIdsOfNamesNoOneDeclared);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void QualifiedNameofCallbackNamingAPartialMethodWithImplementationInTheOuterType_StaysSilentAndCompiles(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Outer.OnChanged)", string.Empty, string.Empty, "static partial void OnChanged(BindableObject bindable, object oldValue, object newValue);\n\n    static partial void OnChanged(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty);

			AssertSilentAndCompiles(cultureName, source);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ConditionalCallback_IsReported(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Callback)", "[System.Diagnostics.Conditional(\"NEVER_DEFINED\")] static void Callback(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertReported(cultureName, source, callbackHasNoBodyId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void PartialCallbackWithImplementation_StaysSilentAndCompiles(string cultureName)
	{
		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource("PropertyChangedMethodName", "nameof(Callback)", "static partial void Callback(BindableObject bindable, object oldValue, object newValue); static partial void Callback(BindableObject bindable, object oldValue, object newValue) { }", string.Empty, string.Empty, string.Empty, string.Empty);

			AssertSilentAndCompiles(cultureName, source);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void QualifiedCallbackInFileLocalType_IsReported(string cultureName)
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

			AssertReported(cultureName, source, fileLocalCallbackTypeId, DiagnosticSeverity.Error, "PropertyChangedMethodName =");
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BodylessStaticPartialHostWithCallbackInAnotherPart_StaysSilentAndCompiles(string cultureName)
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

		AssertSilentAndCompiles(cultureName, source);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BodylessHostWithCallbackInBaseClass_StaysSilentAndCompiles(string cultureName)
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

		AssertSilentAndCompiles(cultureName, source);
	}

	public static TheoryData<string> SilentCallbackScenarioNames => [.. silentCallbackScenarios.Keys];

	[Theory]
	[CultureMemberData(nameof(SilentCallbackScenarioNames))]
	public void CallbackThatCSharpAccepts_StaysSilentAndCompiles(string cultureName, string scenarioName)
	{
		var scenario = silentCallbackScenarios[scenarioName];

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(scenario.ArgumentName, scenario.Expression, scenario.HostMembers, scenario.BaseMembers, scenario.OuterMembers, scenario.OtherTypes, scenario.Usings);

			AssertSilentAndCompiles(cultureName, source);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void QualifiedNameofCallback_IsCalledThroughItsFullyQualifiedType(string cultureName)
	{
		var scenario = silentCallbackScenarios["QualifiedNameof"];

		foreach (var createSource in callbackSourceFactories)
		{
			var source = createSource(scenario.ArgumentName, scenario.Expression, scenario.HostMembers, scenario.BaseMembers, scenario.OuterMembers, scenario.OtherTypes, scenario.Usings);

			var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

			Assert.Contains(result.Sources.Values, static generated => generated.Contains("global::Misuse.Callbacks.OtherCallbacks.Callback", StringComparison.Ordinal));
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
	[CultureMemberData(nameof(ProtectedFamilyAccessibilities))]
	public void ProtectedFamilyAccessibilityOnStaticHost_IsReportedOnTheAttribute(string cultureName, string argumentName, string modifier)
	{
		var source = CreateAttachedSource($"[AttachedBindableProperty<int>(\"Rank\", {argumentName} = AccessModifier.{modifier})]", "public static partial class StaticHost");

		AssertReported(cultureName, source, protectedAccessibilityOnStaticHostId, DiagnosticSeverity.Error, "AttachedBindableProperty<int>");
	}

	[Theory]
	[InlineData("", "GetterAccessibility", "Public")]
	[InlineData("tr-TR", "GetterAccessibility", "Public")]
	[InlineData("az-Latn-AZ", "GetterAccessibility", "Public")]
	[InlineData("", "SetterAccessibility", "Internal")]
	[InlineData("tr-TR", "SetterAccessibility", "Internal")]
	[InlineData("az-Latn-AZ", "SetterAccessibility", "Internal")]
	[InlineData("", "SetterAccessibility", "Private")]
	[InlineData("tr-TR", "SetterAccessibility", "Private")]
	[InlineData("az-Latn-AZ", "SetterAccessibility", "Private")]
	[InlineData("", "SetterAccessibility", "None")]
	[InlineData("tr-TR", "SetterAccessibility", "None")]
	[InlineData("az-Latn-AZ", "SetterAccessibility", "None")]
	[InlineData("", "BindablePropertyAccessibility", "Internal")]
	[InlineData("tr-TR", "BindablePropertyAccessibility", "Internal")]
	[InlineData("az-Latn-AZ", "BindablePropertyAccessibility", "Internal")]
	public void NonProtectedAccessibilityOnStaticHost_StaysSilent(string cultureName, string argumentName, string modifier)
	{
		var source = CreateAttachedSource($"[AttachedBindableProperty<int>(\"Rank\", {argumentName} = AccessModifier.{modifier})]", "public static partial class StaticHost");

		AssertSilentAndCompiles(cultureName, source);
	}

	[Theory]
	[InlineData("", "GetterAccessibility", "Protected")]
	[InlineData("tr-TR", "GetterAccessibility", "Protected")]
	[InlineData("az-Latn-AZ", "GetterAccessibility", "Protected")]
	[InlineData("", "SetterAccessibility", "ProtectedInternal")]
	[InlineData("tr-TR", "SetterAccessibility", "ProtectedInternal")]
	[InlineData("az-Latn-AZ", "SetterAccessibility", "ProtectedInternal")]
	[InlineData("", "BindablePropertyAccessibility", "PrivateProtected")]
	[InlineData("tr-TR", "BindablePropertyAccessibility", "PrivateProtected")]
	[InlineData("az-Latn-AZ", "BindablePropertyAccessibility", "PrivateProtected")]
	public void ProtectedFamilyAccessibilityOnInstanceHost_StaysSilent(string cultureName, string argumentName, string modifier)
	{
		var source = CreateAttachedSource($"[AttachedBindableProperty<int>(\"Rank\", {argumentName} = AccessModifier.{modifier})]", "public partial class InstanceHost : View");

		AssertSilentAndCompiles(cultureName, source);
	}

	[Theory]
	[InlineData("", "Foo", "foo")]
	[InlineData("tr-TR", "Foo", "foo")]
	[InlineData("az-Latn-AZ", "Foo", "foo")]
	[InlineData("", "Id", "id")]
	[InlineData("tr-TR", "Id", "id")]
	[InlineData("az-Latn-AZ", "Id", "id")]
	[InlineData("", "Item", "item")]
	[InlineData("tr-TR", "Item", "item")]
	[InlineData("az-Latn-AZ", "Item", "item")]
	public void ReadOnlyBindablePropertiesWithTheSameKeyName_AreReportedOnTheLaterOne(string cultureName, string firstName, string secondName)
	{
		var source = CreateBindablePropertySource($$"""
			[BindableProperty]
			public partial string {{firstName}} { get; private set; }

			[BindableProperty]
			public partial string {{secondName}} { get; private set; }
			""");

		AssertReported(cultureName, source, readOnlyKeyNameCollisionId, DiagnosticSeverity.Error, $"string {secondName} {{");
	}

	// A property whose name is being retyped parses with an empty name; the check against earlier read-only properties must skip it instead of crashing the generator.
	[Theory]
	[InlineData("", "public string  { get; }")]
	[InlineData("tr-TR", "public string  { get; }")]
	[InlineData("az-Latn-AZ", "public string  { get; }")]
	[InlineData("", "public string  => \"\";")]
	[InlineData("tr-TR", "public string  => \"\";")]
	[InlineData("az-Latn-AZ", "public string  => \"\";")]
	public void NamelessBindablePropertyBeforeAReadOnlyOne_DoesNotCrashTheGeneratorOrAnalyzer(string cultureName, string namelessProperty)
	{
		var source = CreateBindablePropertySource($$"""
			[BindableProperty]
			{{namelessProperty}}

			[BindableProperty]
			public partial string Title { get; }
			""");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS8785" or analyzerCrashedId);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is readOnlyKeyNameCollisionId);
		Assert.Contains(result.AllDiagnostics, static diagnostic => diagnostic.Id is nonPartialPropertyId);
		Assert.Contains(result.Sources, static generatedSource => generatedSource.Value.Contains("TitleProperty", StringComparison.Ordinal));
	}

	// Only a titlecase letter (which is not lowercase, so a valid attached name) and its uppercase twin lowercase to the same first character.
	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ReadOnlyAttachedPropertiesWithTheSameKeyName_AreReportedOnTheLaterOne(string cultureName)
	{
		var source = CreateAttachedSource("""
			[AttachedBindableProperty<string>("\u01C5Item", SetterAccessibility = AccessModifier.Private)]
			[AttachedBindableProperty<string>("\u01C4Item", SetterAccessibility = AccessModifier.Private)]
			""", "public partial class Host : View");

		AssertReported(cultureName, source, readOnlyKeyNameCollisionId, DiagnosticSeverity.Error, "\"\\u01C4Item\"");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ReadOnlyPropertiesWithDifferentKeyNamesOrOnlyOneReadOnly_StaySilent(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial string Foo { get; private set; }

			[BindableProperty]
			public partial string foo { get; set; }

			[BindableProperty]
			public partial string Bar { get; private set; }
			""");

		AssertSilentAndCompiles(cultureName, source);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedPropertyNamedTwiceOnOneClass_IsReportedOnTheSecondAttribute(string cultureName)
	{
		var source = CreateAttachedSource("""
			[AttachedBindableProperty<int>("Rank")]
			[AttachedBindableProperty<string>("Rank")]
			""", "public partial class Host : View");

		AssertReported(cultureName, source, duplicateAttachedNameId, DiagnosticSeverity.Error, "AttachedBindableProperty<string>");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedPropertyNamedOnTheClassAndOnAConstructor_IsReportedOnTheConstructorAttribute(string cultureName)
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

		AssertReported(cultureName, source, duplicateAttachedNameId, DiagnosticSeverity.Error, "    [AttachedBindableProperty<int>(\"Rank\")]");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedPropertiesWithDistinctNamesOrOnDistinctHosts_StaySilent(string cultureName)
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

		AssertSilentAndCompiles(cultureName, source);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void InitializerUnderCSharp13_IsReportedOnTheProperty(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int Number { get; set; } = 10;
			""");

		AssertReported(cultureName, source, initializerNeedsCSharp14Id, DiagnosticSeverity.Error, "int Number", LanguageVersion.CSharp13);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void PropertyWithoutInitializerUnderCSharp13_StaysSilent(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int Number { get; set; }
			""");

		AssertSilentAndCompiles(cultureName, source, LanguageVersion.CSharp13);
	}

	[Theory]
	[InlineData("", LanguageVersion.CSharp14)]
	[InlineData("tr-TR", LanguageVersion.CSharp14)]
	[InlineData("az-Latn-AZ", LanguageVersion.CSharp14)]
	[InlineData("", LanguageVersion.Latest)]
	[InlineData("tr-TR", LanguageVersion.Latest)]
	[InlineData("az-Latn-AZ", LanguageVersion.Latest)]
	[InlineData("", LanguageVersion.Preview)]
	[InlineData("tr-TR", LanguageVersion.Preview)]
	[InlineData("az-Latn-AZ", LanguageVersion.Preview)]
	public void InitializerUnderCSharp14OrNewer_StaysSilent(string cultureName, LanguageVersion languageVersion)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int Number { get; set; } = 10;
			""");

		AssertSilentAndCompiles(cultureName, source, languageVersion);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void StaticBindableProperty_IsReportedOnTheProperty(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public static partial int Number { get; set; }
			""");

		AssertReported(cultureName, source, staticPropertyId, DiagnosticSeverity.Error, "int Number");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void NonPartialBindableProperty_IsReportedOnTheProperty(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public int Number { get; set; }
			""");

		AssertReported(cultureName, source, nonPartialPropertyId, DiagnosticSeverity.Error, "int Number");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void SetOnlyBindableProperty_IsReportedOnTheProperty(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int Number { set; }
			""");

		AssertReported(cultureName, source, setOnlyPropertyId, DiagnosticSeverity.Error, "int Number");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void PartialIndexerWithBindableProperty_IsReportedInsteadOfSkippedSilently(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int this[int index] { get; set; }
			""");

		AssertReported(cultureName, source, indexerId, DiagnosticSeverity.Error, "int this[int index]");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void NonPartialIndexer_StaysSilentAndCompiles(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public int this[int index] { get => index; set { } }
			""");

		AssertSilentAndCompiles(cultureName, source);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyOnPartialImplementation_PointsToTheDefiningDeclaration(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			public partial int Number { get; set; }

			[BindableProperty]
			public partial int Number { get => field; set => field = value; }
			""");

		AssertReported(cultureName, source, nonPartialPropertyId, DiagnosticSeverity.Error, "get => field");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedPropertyOnFileLocalHost_IsReportedAsInfoAndStillGenerated(string cultureName)
	{
		var source = CreateAttachedSource("[AttachedBindableProperty<int>(\"Rank\")]", "file partial class FileLocalHost : View");

		AssertReported(cultureName, source, fileLocalAttachedHostId, DiagnosticSeverity.Info, "AttachedBindableProperty<int>");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		Assert.Contains(result.Sources.Values, static generated => generated.Contains("RankProperty", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedPropertyOnHostNestedInFileLocalType_IsReportedAsInfo(string cultureName)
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

		AssertReported(cultureName, source, fileLocalAttachedHostId, DiagnosticSeverity.Info, "AttachedBindableProperty<int>");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void InitializerAndDefaultValueCreator_ReportsInfoAndKeepsTheCreator(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber))]
			public partial int Number { get; set; } = 10;

			static object CreateNumber(BindableObject bindable) => 20;
			""");

		AssertReported(cultureName, source, initializerIgnoredId, DiagnosticSeverity.Info, "int Number");

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		Assert.Contains(result.Sources.Values, static generated => generated.Contains("CreateNumber", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void InitializerAndDefaultValueCreator_MessageShowsTheCreatorAndInitializerAsWritten(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty(DefaultValueCreatorMethodName = "Factory.Create")]
			public partial int Number { get; set; } = 10 +  5;

			static class Factory
			{
			    public static object Create(BindableObject bindable) => 20;
			}
			""");

		AssertReportedMessageContains(cultureName, source, initializerIgnoredId, "The initializer '10 +  5' of 'Number' is ignored because DefaultValueCreatorMethodName is set to 'Factory.Create'");
	}

	[Theory]
	[InlineData("", "rank")]
	[InlineData("tr-TR", "rank")]
	[InlineData("az-Latn-AZ", "rank")]
	[InlineData("", "ıtem")]
	[InlineData("tr-TR", "ıtem")]
	[InlineData("az-Latn-AZ", "ıtem")]
	public void AttachedPropertyNameStartingWithALowercaseLetter_IsReportedWithTheRealRule(string cultureName, string propertyName)
	{
		var source = CreateAttachedSource($"[AttachedBindableProperty<int>(\"{propertyName}\")]", "partial class NamedHost : View");

		AssertReportedMessageContains(cultureName, source, invalidAttachedNameId, "does not start with a lowercase letter");
		AssertReportedMessageDoesNotContain(cultureName, source, invalidAttachedNameId, "uppercase");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedPropertyNameStartingWithAnUnderscore_StaysSilentAndCompiles(string cultureName)
	{
		var source = CreateAttachedSource("[AttachedBindableProperty<int>(\"_Rank\")]", "partial class UnderscoreHost : View");

		AssertSilentAndCompiles(cultureName, source);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void InitializerWithoutCreatorOrCreatorWithoutInitializer_StaysSilent(string cultureName)
	{
		var source = CreateBindablePropertySource("""
			[BindableProperty]
			public partial int WithInitializer { get; set; } = 10;

			[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber))]
			public partial int WithCreator { get; set; }

			static object CreateNumber(BindableObject bindable) => 20;
			""");

		AssertSilentAndCompiles(cultureName, source);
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

	static readonly CallbackSourceFactory[] callbackSourceFactories = [CreateBindablePropertyCallbackSource, CreateAttachedCallbackSource, CreateAttachedInstanceConstructorCallbackSource, CreateAttachedStaticConstructorCallbackSource];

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

	static string CreateAttachedInstanceConstructorCallbackSource(string argumentName, string expression, string hostMembers, string baseMembers, string outerMembers, string otherTypes, string usings) =>
		CreateAttachedConstructorCallbackSource(argumentName, expression, hostMembers, baseMembers, outerMembers, otherTypes, usings, constructorModifiers: string.Empty);

	static string CreateAttachedStaticConstructorCallbackSource(string argumentName, string expression, string hostMembers, string baseMembers, string outerMembers, string otherTypes, string usings) =>
		CreateAttachedConstructorCallbackSource(argumentName, expression, hostMembers, baseMembers, outerMembers, otherTypes, usings, constructorModifiers: "static ");

	static string CreateAttachedConstructorCallbackSource(string argumentName, string expression, string hostMembers, string baseMembers, string outerMembers, string otherTypes, string usings, string constructorModifiers)
	{
		var host = $$"""
			public partial class Host : BaseHost
			{
			    [AttachedBindableProperty<string>("Rank", {{argumentName}} = {{expression}})]
			    {{constructorModifiers}}Host() { }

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

	// Another source generator may still declare a missing or body-less callback, so the generated code names it and these errors are expected there; a [Conditional] callback can never be fixed that way.
	static readonly string[] errorIdsOfNamesNoOneDeclared = ["CS0103", "CS0117", "CS0122", "CS0234", "CS0246", "CS0762"];

	// Another source generator may still add a static or matching overload to a partial type, which C# then picks, so the generated code names the callback and these errors are expected there.
	static readonly string[] errorIdsOfOverloadsNoOneAdded = ["CS0120", "CS0123", "CS0236", "CS0407", "CS1503"];

	static void AssertReported(string cultureName, string source, string expectedId, DiagnosticSeverity expectedSeverity, string lineMarker, LanguageVersion languageVersion = LanguageVersion.Preview, IReadOnlyCollection<string>? allowedGeneratedErrorIds = null)
	{
		var expectedLine = GetFirstLineContaining(source, lineMarker);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, languageVersion: languageVersion);
		var report = FormatReport(result);

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id is "CS8785" or analyzerCrashedId), $"[{cultureName}] A generator or analyzer crashed:{Environment.NewLine}{report}");

		var toolkitDiagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.True(toolkitDiagnostic.Id == expectedId, $"[{cultureName}] Expected {expectedId}:{Environment.NewLine}{report}");
		Assert.Equal(expectedSeverity, toolkitDiagnostic.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, toolkitDiagnostic.FilePath);
		Assert.True(toolkitDiagnostic.LineSpan.Start.Line == expectedLine, $"[{cultureName}] {expectedId} is on line {toolkitDiagnostic.LineSpan.Start.Line}, expected line {expectedLine} (\"{lineMarker}\"):{Environment.NewLine}{report}");

		var errorsInGeneratedFiles = result.AllDiagnostics
			.Where(diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && diagnostic.FilePath != GeneratedCodeCompilation.DefaultSourceFilePath && allowedGeneratedErrorIds?.Contains(diagnostic.Id) is not true)
			.ToList();
		Assert.True(errorsInGeneratedFiles.Count is 0, $"[{cultureName}] The generated files have errors:{Environment.NewLine}{report}");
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

	static void AssertReportedMessageContains(string cultureName, string source, string expectedId, string expectedText)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var toolkitDiagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == expectedId);

		Assert.Contains(expectedText, toolkitDiagnostic.Text, StringComparison.Ordinal);
	}

	static void AssertReportedMessageDoesNotContain(string cultureName, string source, string expectedId, string unexpectedText)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var toolkitDiagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == expectedId);

		Assert.DoesNotContain(unexpectedText, toolkitDiagnostic.Text, StringComparison.Ordinal);
	}

	static void AssertGeneratedCodeContains(string cultureName, string source, string expectedText)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Contains(result.Sources.Values, generated => generated.Contains(expectedText, StringComparison.Ordinal));
	}

	// The generators normalize the whitespace of the generated file, which spreads a switch expression or a property pattern over several lines.
	static void AssertGeneratedCodeContainsIgnoringWhitespace(string cultureName, string source, string expectedText)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var expectedTextWithoutWhitespace = RemoveWhitespace(expectedText);

		Assert.Contains(result.Sources.Values, generated => RemoveWhitespace(generated).Contains(expectedTextWithoutWhitespace, StringComparison.Ordinal));
	}

	static string RemoveWhitespace(string text) => string.Concat(text.Where(static character => !char.IsWhiteSpace(character)));

	static void AssertGeneratedCodeContains(string cultureName, IReadOnlyList<UserSourceFile> sourceFiles, string expectedText, IReadOnlyList<MetadataReference>? extraReferences = null)
	{
		var result = GeneratedCodeCompilation.Run(sourceFiles, cultureName, TestContext.Current.CancellationToken, extraReferences);

		Assert.Contains(result.Sources.Values, generated => generated.Contains(expectedText, StringComparison.Ordinal));
	}

	static void AssertGeneratedCodeDoesNotContain(string cultureName, IReadOnlyList<UserSourceFile> sourceFiles, string unexpectedText, IReadOnlyList<MetadataReference>? extraReferences = null)
	{
		var result = GeneratedCodeCompilation.Run(sourceFiles, cultureName, TestContext.Current.CancellationToken, extraReferences);

		Assert.DoesNotContain(result.Sources.Values, generated => generated.Contains(unexpectedText, StringComparison.Ordinal));
	}

	static void AssertSilentAndCompiles(string cultureName, IReadOnlyList<UserSourceFile> sourceFiles, IReadOnlyList<MetadataReference>? extraReferences = null)
	{
		var result = GeneratedCodeCompilation.Run(sourceFiles, cultureName, TestContext.Current.CancellationToken, extraReferences);
		var report = FormatReport(result);

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) || diagnostic.Id is "CS8785" or analyzerCrashedId), $"[{cultureName}] Unexpected toolkit diagnostic:{Environment.NewLine}{report}");
		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"[{cultureName}] The code does not compile:{Environment.NewLine}{report}");
	}

	static void AssertSilentAndCompiles(string cultureName, string source, LanguageVersion languageVersion = LanguageVersion.Preview)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, languageVersion: languageVersion);
		var report = FormatReport(result);

		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal) || diagnostic.Id is "CS8785" or analyzerCrashedId), $"[{cultureName}] Unexpected toolkit diagnostic:{Environment.NewLine}{report}");
		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"[{cultureName}] The code does not compile:{Environment.NewLine}{report}");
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