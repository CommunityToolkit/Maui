using System.Globalization;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class SharedHelperTests
{
	const string fileLocalSecretSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Shared;

		file class Secret
		{
		}

		public class Outer<T>
		{
			public class Inner
			{
				public static void Changed(BindableObject bindable, object oldValue, object newValue)
				{
				}
			}
		}

		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void FileLocalTypeArgumentOfAContainingType_InAttachedPropertyType_IsReportedWithoutBreakingTheGeneratedFile(string cultureName)
	{
		const string source = fileLocalSecretSource +
			"""
			[AttachedBindableProperty<Outer<Secret>.Inner>("Value")]
			public partial class TypeHost : View
			{
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG028");
		Assert.DoesNotContain(result.Findings, static finding => finding.Id.StartsWith("CS", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void FileLocalTypeArgumentOfAContainingType_InAttachedPropertyArrayElementType_IsReported(string cultureName)
	{
		const string source = fileLocalSecretSource +
			"""
			[AttachedBindableProperty<Outer<Secret>.Inner[]>("Values")]
			public partial class ArrayHost : View
			{
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG028");
		Assert.DoesNotContain(result.Findings, static finding => finding.Id.StartsWith("CS", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void FileLocalTypeArgumentOfAContainingType_InADottedCallbackString_IsReportedAsFileLocalCallbackType(string cultureName)
	{
		const string source = fileLocalSecretSource +
			"""
			[AttachedBindableProperty<int>("Value", PropertyChangedMethodName = "Outer<Secret>.Inner.Changed")]
			public partial class CallbackHost : View
			{
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG023");
		Assert.DoesNotContain(result.Findings, static finding => finding.Id.StartsWith("CS", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void FileLocalTypeArgumentOfAContainingType_InAQualifiedCallbackName_IsReportedAsFileLocalCallbackType(string cultureName)
	{
		const string source = fileLocalSecretSource +
			"""
			public partial class QualifiedCallbackHost : View
			{
				[BindableProperty(PropertyChangedMethodName = "Outer<Secret>.Inner.Changed")]
				public partial int Value { get; set; }
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG023");
		Assert.DoesNotContain(result.Findings, static finding => finding.Id.StartsWith("CS", StringComparison.Ordinal) && finding.FilePath.EndsWith(".g.cs", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("", "Changed<Secret>")]
	[InlineData("tr-TR", "Changed<Secret>")]
	[InlineData("az-Latn-AZ", "Changed<Secret>")]
	[InlineData("", "Helpers.Changed<Secret>")]
	[InlineData("tr-TR", "Helpers.Changed<Secret>")]
	[InlineData("az-Latn-AZ", "Helpers.Changed<Secret>")]
	[InlineData("", "Shared.Helpers.Changed<Secret>")]
	[InlineData("tr-TR", "Shared.Helpers.Changed<Secret>")]
	[InlineData("az-Latn-AZ", "Shared.Helpers.Changed<Secret>")]
	public void FileLocalTypeArgumentOfAGenericCallback_IsReportedAsFileLocalCallbackType(string cultureName, string callbackName)
	{
		var source = fileLocalSecretSource +
			$$"""
			public static class Helpers
			{
				public static void Changed<T>(BindableObject bindable, object oldValue, object newValue)
				{
				}
			}

			public partial class BindableGenericCallbackHost : View
			{
				[BindableProperty(PropertyChangedMethodName = "{{callbackName}}")]
				public partial int Value { get; set; }

				public static void Changed<T>(BindableObject bindable, object oldValue, object newValue)
				{
				}
			}

			[AttachedBindableProperty<int>("Value", PropertyChangedMethodName = "{{callbackName}}")]
			public partial class AttachedGenericCallbackHost : View
			{
				public static void Changed<T>(BindableObject bindable, object oldValue, object newValue)
				{
				}
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.Equal(2, result.AllDiagnostics.Count(static diagnostic => diagnostic.Id is "MCTSG023"));
		Assert.DoesNotContain(result.Findings, static finding => finding.Id.StartsWith("CS", StringComparison.Ordinal) && finding.FilePath.EndsWith(".g.cs", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GenericCallbackWithAnAccessibleTypeArgument_StillCompiles(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Probe;

			public partial class GenericCallbackHost : View
			{
				[BindableProperty(PropertyChangedMethodName = "Changed<int>")]
				public partial int Value { get; set; }

				public static void Changed<T>(BindableObject bindable, object oldValue, object newValue)
				{
				}
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.DoesNotContain(result.Findings, static finding => finding.Id.StartsWith("CS", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("", "default(Outer<Secret>.Inner)", "class")]
	[InlineData("tr-TR", "default(Outer<Secret>.Inner)", "class")]
	[InlineData("az-Latn-AZ", "default(Outer<Secret>.Inner)", "class")]
	[InlineData("", "new Outer<Secret>.Inner()", "struct")]
	[InlineData("tr-TR", "new Outer<Secret>.Inner()", "struct")]
	[InlineData("az-Latn-AZ", "new Outer<Secret>.Inner()", "struct")]
	public void FileLocalTypeArgumentOfAContainingType_InABindablePropertyInitializer_CompilesWithoutNamingTheFileLocalType(string cultureName, string initializer, string innerKind)
	{
		var source = fileLocalSecretSource.Replace("class Inner", innerKind + " Inner", StringComparison.Ordinal) +
			$$"""
			public partial class InitializerHost : View
			{
				[BindableProperty]
				public partial object? Value { get; set; } = {{initializer}};
			}
			""";

		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, "InitializerHost");
		var generatedText = string.Concat(GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken).Sources.Values);

		Assert.DoesNotContain("Secret", generatedText, StringComparison.Ordinal);
	}

	[Fact]
	public void FindFileLocalType_WalksContainingTypesTypeArgumentsOfContainingTypesArraysAndPointers()
	{
		var compilation = CSharpCompilation.Create(
			"Walker",
			[CSharpSyntaxTree.ParseText("""
				file class Secret { }
				class Plain { public class Nested { } }
				class Outer<T> { public class Inner<U> { } }
				class Probe
				{
					public Outer<Secret>.Inner<int> ContainingTypeArgument;
					public Outer<int>.Inner<Secret> OwnTypeArgument;
					public Outer<Secret>.Inner<int>[][] Array;
					public System.Collections.Generic.List<Outer<Secret>.Inner<int>[]> Nested;
					public unsafe Secret* Pointer;
					public Plain.Nested Clean;
					public Outer<int>.Inner<string> CleanGeneric;
				}
				""", cancellationToken: TestContext.Current.CancellationToken)],
			[MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
		var probe = compilation.GetTypeByMetadataName("Probe") ?? throw new InvalidOperationException("Probe is missing");

		ITypeSymbol GetFieldType(string name) => ((IFieldSymbol)probe.GetMembers(name).Single()).Type;

		Assert.Equal("Secret", GeneratedTypeNames.FindFileLocalType(GetFieldType("ContainingTypeArgument"))?.Name);
		Assert.Equal("Secret", GeneratedTypeNames.FindFileLocalType(GetFieldType("OwnTypeArgument"))?.Name);
		Assert.Equal("Secret", GeneratedTypeNames.FindFileLocalType(GetFieldType("Array"))?.Name);
		Assert.Equal("Secret", GeneratedTypeNames.FindFileLocalType(GetFieldType("Nested"))?.Name);
		Assert.Equal("Secret", GeneratedTypeNames.FindFileLocalType(GetFieldType("Pointer"))?.Name);
		Assert.Null(GeneratedTypeNames.FindFileLocalType(GetFieldType("Clean")));
		Assert.Null(GeneratedTypeNames.FindFileLocalType(GetFieldType("CleanGeneric")));
		Assert.Null(GeneratedTypeNames.FindFileLocalType(null));
	}

	public static TheoryData<string, object, string> ConstantFormatCases { get; } = CreateConstantFormatCases();

	[Theory]
	[MemberData(nameof(ConstantFormatCases))]
	public void ConstantFormatter_WritesTheSameInvariantRoundTripTextInEveryCulture(string cultureName, object value, string expectedText)
	{
		var originalCulture = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo(cultureName);

			Assert.Equal(expectedText, ConstantFormatter.Format(value));
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
		}
	}

	[Theory]
	[MemberData(nameof(ConstantFormatCases))]
	public void ConstantFormatter_WritesLiteralsThatCompileBackToTheSameValue(string cultureName, object value, string formattedText)
	{
		var originalCulture = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo(cultureName);
			var typeName = value.GetType().FullName;
			var tree = CSharpSyntaxTree.ParseText($"class Probe {{ public const {typeName} Value = {formattedText}; }}", cancellationToken: TestContext.Current.CancellationToken);
			var compilation = CSharpCompilation.Create("RoundTrip", [tree], [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
			var field = (IFieldSymbol)compilation.GetTypeByMetadataName("Probe")!.GetMembers("Value").Single();

			Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error));
			Assert.Equal(GetBitPattern(value), GetBitPattern(field.ConstantValue!));
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void FoldedBindablePropertyInitializerAndAttachedDefault_WriteTheSameDoubleLiteral(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Shared;

			[AttachedBindableProperty<double>("Third", DefaultValue = 1.0 / 3.0)]
			[AttachedBindableProperty<double>("Tenth", DefaultValue = 0.1)]
			[AttachedBindableProperty<double>("NegativeZero", DefaultValue = -0.0)]
			public partial class AttachedConstantsHost : View
			{
			}

			public partial class InitializerConstantsHost : View
			{
				[BindableProperty]
				public partial double Third { get; set; } = checked(1.0 / 3.0);

				[BindableProperty]
				public partial double Tenth { get; set; } = checked(0.1);

				[BindableProperty]
				public partial double NegativeZero { get; set; } = checked(-0.0);

				[BindableProperty]
				public partial decimal Price { get; set; } = checked(1.10m);
			}
			""";

		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, "AttachedConstantsHost", "InitializerConstantsHost");
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var attached = result.GetSource("AttachedConstantsHost.g.cs");
		var initializer = result.GetSource("InitializerConstantsHost.g.cs");

		Assert.Contains("0.3333333333333333d", attached, StringComparison.Ordinal);
		Assert.Contains("0.3333333333333333d", initializer, StringComparison.Ordinal);
		Assert.Contains("0.1d", attached, StringComparison.Ordinal);
		Assert.Contains("0.1d", initializer, StringComparison.Ordinal);
		Assert.Contains("-0.0d", attached, StringComparison.Ordinal);
		Assert.Contains("-0.0d", initializer, StringComparison.Ordinal);
		Assert.Contains("1.10m", initializer, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void UserAttributeWithTheToolkitNameInAnotherNamespace_IsNotTreatedAsTheToolkitAttributeOnABaseProperty(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace MyApp.CommunityToolkit.Maui
			{
				[global::System.AttributeUsage(global::System.AttributeTargets.Property)]
				public sealed class BindablePropertyAttribute : global::System.Attribute
				{
				}
			}

			namespace Probe
			{
				public class LookalikeBase : View
				{
					[global::MyApp.CommunityToolkit.Maui.BindableProperty]
					public virtual int A { get; set; }
				}

				public partial class LookalikeDerived : LookalikeBase
				{
					[BindableProperty]
					public override partial int A { get; set; }
				}
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG027");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void UserAttachedAttributeWithTheToolkitNameInAnotherNamespace_IsNotCountedAsADuplicateName(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace MyApp.CommunityToolkit.Maui
			{
				[global::System.AttributeUsage(global::System.AttributeTargets.Class, AllowMultiple = true)]
				public sealed class AttachedBindablePropertyAttribute<T> : global::System.Attribute
				{
					public AttachedBindablePropertyAttribute(string name)
					{
					}
				}
			}

			namespace Probe
			{
				[global::MyApp.CommunityToolkit.Maui.AttachedBindableProperty<int>("Value")]
				[AttachedBindableProperty<int>("Value")]
				public partial class LookalikeAttachedHost : View
				{
				}
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG014");
		Assert.Contains("ValueProperty", result.GetSource("LookalikeAttachedHost.g.cs"), StringComparison.Ordinal);
		Assert.DoesNotContain(result.Findings, static finding => finding.Id.StartsWith("CS", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void UserConditionalAttributeInAnotherNamespace_DoesNotMakeACallbackUnusableAsADelegate(string cultureName)
	{
		const string source =
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace MyApp.System.Diagnostics
			{
				public sealed class ConditionalAttribute : global::System.Attribute
				{
				}
			}

			namespace Probe
			{
				public partial class ConditionalLookalikeHost : View
				{
					[BindableProperty(PropertyChangedMethodName = nameof(Changed))]
					public partial int Value { get; set; }

					[global::MyApp.System.Diagnostics.Conditional]
					static void Changed(BindableObject bindable, object oldValue, object newValue)
					{
					}
				}
			}
			""";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG025");
	}

	static TheoryData<string, object, string> CreateConstantFormatCases()
	{
		(object Value, string ExpectedText)[] cases =
		[
			(0.1, "0.1d"),
			(1.0 / 3.0, "0.3333333333333333d"),
			(double.Epsilon, "double.Epsilon"),
			(1e308, "1E+308d"),
			(-0.0, "-0.0d"),
			(1.0, "1d"),
			(-1.5, "-1.5d"),
			(double.NaN, "double.NaN"),
			(double.PositiveInfinity, "double.PositiveInfinity"),
			(double.NegativeInfinity, "double.NegativeInfinity"),
			(double.MaxValue, "double.MaxValue"),
			(BitConverter.Int64BitsToDouble(0x7FEFFFFFFFFFFFFE), "1.7976931348623155E+308d"),
			(-BitConverter.Int64BitsToDouble(0x7FEFFFFFFFFFFFFE), "-1.7976931348623155E+308d"),
			(0.68228719991740006, "0.6822871999174001d"),
			(0.6822871999174, "0.6822871999174d"),
			(0.1f, "0.1f"),
			(-0f, "-0f"),
			(1f / 3f, "0.33333334f"),
			(float.Epsilon, "float.Epsilon"),
			(1.10m, "1.10m"),
			(decimal.MaxValue, "79228162514264337593543950335m"),
			(-7.250m, "-7.250m"),
			(7u, "7U"),
			(7L, "7L"),
			(7ul, "7UL"),
			(7, "7"),
		];

		var data = new TheoryData<string, object, string>();
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			foreach (var (value, expectedText) in cases)
			{
				data.Add(cultureName, value, expectedText);
			}
		}

		return data;
	}

	static string GetBitPattern(object value) => value switch
	{
		double doubleValue => BitConverter.DoubleToInt64Bits(doubleValue).ToString(CultureInfo.InvariantCulture),
		float floatValue => BitConverter.DoubleToInt64Bits(floatValue).ToString(CultureInfo.InvariantCulture),
		decimal decimalValue => string.Join(",", decimal.GetBits(decimalValue)),
		_ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
	};
}