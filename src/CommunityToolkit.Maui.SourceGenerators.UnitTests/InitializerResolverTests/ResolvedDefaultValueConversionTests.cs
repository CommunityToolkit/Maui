using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class ResolvedDefaultValueConversionTests
{
	const string hostFileName = "TestNamespace.TestView.g.cs";

	public static TheoryData<string, string, string> NumericAndEnumConversionCases { get; } = new()
	{
		{ "double", "1", "(double)(1)" },
		{ "float", "2", "(float)(2)" },
		{ "long", "1", "(long)(1)" },
		{ "decimal", "3", "(decimal)(3)" },
		{ "byte", "1", "(byte)(1)" },
		{ "short", "-1", "(short)(-1)" },
		{ "uint", "1", "(uint)(1)" },
		{ "ulong", "1", "(ulong)(1)" },
		{ "nint", "1", "(nint)(1)" },
		{ "double?", "1", "(double?)(1)" },
		{ "double", "1 + 2", "(double)(1+2)" },
		{ "double", "DefaultAmount", "(double)(global::TestNamespace.TestView.DefaultAmount)" },
		{ "Mode", "0", "(global::TestNamespace.Mode)(0)" },
		{ "Mode", "Mode.On", "global::TestNamespace.Mode.On" },
	};

	public static TheoryData<string, string, string> NoConversionNeededCases { get; } = new()
	{
		{ "double", "1.0", "1.0" },
		{ "int", "1", "1" },
		{ "object", "1", "1" },
		{ "string", "\"a\"", "\"a\"" },
	};

	// checked(...) and unchecked(...) are not resolved symbolically, so these take the constant-folding path.
	public static TheoryData<string, string, string> FoldedNarrowIntegerCases { get; } = new()
	{
		{ "byte", "checked((byte)5)", "(byte)(5)" },
		{ "sbyte", "checked((sbyte)-5)", "(sbyte)(-5)" },
		{ "short", "unchecked((short)-1)", "(short)(-1)" },
		{ "ushort", "checked((ushort)7)", "(ushort)(7)" },
		{ "nint", "checked((nint)7)", "(nint)(7)" },
		{ "nuint", "checked((nuint)7)", "(nuint)(7U)" },
		{ "object", "unchecked((short)-1)", "(short)(-1)" },
	};

	[Theory]
	[MemberData(nameof(FoldedNarrowIntegerCases))]
	public void FoldedNarrowIntegerInitializer_IsCastToItsOwnType(string propertyType, string initializer, string expectedCastText)
	{
		var generatedSource = RunWithoutSpaces(CreateSource(propertyType, initializer, isReadOnly: false), "");

		Assert.Contains(expectedCastText, generatedSource, StringComparison.Ordinal);
	}

	public static TheoryData<string, string, string> FoldedNarrowIntegerCompileCases { get; } = CreateFoldedNarrowIntegerCompileCases();

	[Theory]
	[MemberData(nameof(FoldedNarrowIntegerCompileCases))]
	public void FoldedNarrowIntegerInitializers_CompileWithoutErrors(string cultureName, string propertyType, string initializer)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(CreateSource(propertyType, initializer, isReadOnly: false), cultureName, hostFileName);
	}

	static TheoryData<string, string, string> CreateFoldedNarrowIntegerCompileCases()
	{
		var cases = new TheoryData<string, string, string>();
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			foreach (var row in FoldedNarrowIntegerCases)
			{
				cases.Add(cultureName, row.Data.Item1, row.Data.Item2);
			}
		}

		return cases;
	}

	[Theory]
	[MemberData(nameof(NumericAndEnumConversionCases))]
	public void InitializerNeedingAnImplicitConversion_IsCastToThePropertyType(string propertyType, string initializer, string expectedCastText)
	{
		var generatedSource = RunWithoutSpaces(CreateSource(propertyType, initializer, isReadOnly: false), "");

		Assert.Contains(expectedCastText, generatedSource, StringComparison.Ordinal);
	}

	[Theory]
	[MemberData(nameof(NumericAndEnumConversionCases))]
	public void ReadOnlyInitializerNeedingAnImplicitConversion_IsCastToThePropertyType(string propertyType, string initializer, string expectedCastText)
	{
		var generatedSource = RunWithoutSpaces(CreateSource(propertyType, initializer, isReadOnly: true), "");

		Assert.Contains(expectedCastText, generatedSource, StringComparison.Ordinal);
	}

	public static TheoryData<string, string, string, bool> ConvertedInitializerCompileCases { get; } = CreateCompileCases();

	[Theory]
	[MemberData(nameof(ConvertedInitializerCompileCases))]
	public void ConvertedInitializers_CompileWithoutErrors(string cultureName, string propertyType, string initializer, bool isReadOnly)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(CreateSource(propertyType, initializer, isReadOnly), cultureName, hostFileName);
	}

	[Theory]
	[MemberData(nameof(NoConversionNeededCases))]
	public void InitializerOfTheExactPropertyType_IsNotCast(string propertyType, string initializer, string expectedDefaultValueText)
	{
		var generatedSource = RunWithoutSpaces(CreateSource(propertyType, initializer, isReadOnly: false), "");

		Assert.Contains($"typeof(global::TestNamespace.TestView),{expectedDefaultValueText},", generatedSource, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Brush", "Colors.Red")]
	[InlineData("ImageSource", "\"a.png\"")]
	[InlineData("Thickness", "10")]
	public void InitializerNeedingAUserDefinedConversion_UsesTheDefaultValueCreator(string propertyType, string initializer)
	{
		var generatedSource = RunWithoutSpaces(CreateSource(propertyType, initializer, isReadOnly: false), "");

		Assert.Contains("CreateDefaultValue", generatedSource, StringComparison.Ordinal);
		Assert.Contains($"typeof(global::TestNamespace.TestView),null,", generatedSource, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Brush", "(Brush)Colors.Red", "")]
	[InlineData("Brush", "(Brush)Colors.Red", "tr-TR")]
	[InlineData("Brush", "(Brush)Colors.Red", "az-Latn-AZ")]
	[InlineData("ImageSource", "(ImageSource)\"a.png\"", "")]
	[InlineData("ImageSource", "(ImageSource)\"a.png\"", "tr-TR")]
	[InlineData("ImageSource", "(ImageSource)\"a.png\"", "az-Latn-AZ")]
	[InlineData("Thickness", "(Thickness)10", "")]
	[InlineData("Thickness", "(Thickness)10", "tr-TR")]
	[InlineData("Thickness", "(Thickness)10", "az-Latn-AZ")]
	[InlineData("ImageSource", "((ImageSource)\"a.png\")", "tr-TR")]
	public void ExplicitCastWithAUserDefinedConversion_UsesTheDefaultValueCreator(string propertyType, string initializer, string cultureName)
	{
		foreach (var isReadOnly in new[] { false, true })
		{
			var generatedSource = RunWithoutSpaces(CreateSource(propertyType, initializer, isReadOnly), cultureName);

			Assert.Contains("CreateDefaultValue", generatedSource, StringComparison.Ordinal);
			Assert.Contains("typeof(global::TestNamespace.TestView),null,", generatedSource, StringComparison.Ordinal);
			GeneratedCodeCompilation.AssertCompilesCleanly(CreateSource(propertyType, initializer, isReadOnly), cultureName, hostFileName);
		}
	}

	[Theory]
	[InlineData("double", "(double)1", "(double)1", "")]
	[InlineData("double", "(double)1", "(double)1", "tr-TR")]
	[InlineData("double", "(double)1", "(double)1", "az-Latn-AZ")]
	[InlineData("Mode", "(Mode)1", "(global::TestNamespace.Mode)1", "tr-TR")]
	[InlineData("long", "(long)3", "(long)3", "az-Latn-AZ")]
	[InlineData("decimal", "(decimal)3", "(decimal)3", "tr-TR")]
	[InlineData("double", "(double)(float)1", "(double)(float)1", "")]
	public void ExplicitBuiltInCast_StillFoldsToAConstant(string propertyType, string initializer, string expectedFoldedText, string cultureName)
	{
		var generatedSource = RunWithoutSpaces(CreateSource(propertyType, initializer, isReadOnly: false), cultureName);

		Assert.DoesNotContain("CreateDefaultValue", generatedSource, StringComparison.Ordinal);
		Assert.DoesNotContain("typeof(global::TestNamespace.TestView),null,", generatedSource, StringComparison.Ordinal);
		Assert.Contains($"typeof(global::TestNamespace.TestView),{expectedFoldedText},", generatedSource, StringComparison.Ordinal);
		GeneratedCodeCompilation.AssertCompilesCleanly(CreateSource(propertyType, initializer, isReadOnly: false), cultureName, hostFileName);
	}

	[Theory]
	[InlineData("Token", "(Token)\"x\"", "")]
	[InlineData("Token", "(Token)\"x\"", "tr-TR")]
	[InlineData("Token", "(Token)\"x\"", "az-Latn-AZ")]
	[InlineData("Holder", "new Holder((ImageSource)\"a.png\")", "")]
	[InlineData("Holder", "new Holder((ImageSource)\"a.png\")", "tr-TR")]
	[InlineData("Holder", "new Holder((ImageSource)\"a.png\")", "az-Latn-AZ")]
	public void ExplicitUserWrittenOperatorOrNestedCast_UsesTheDefaultValueCreator(string propertyType, string initializer, string cultureName)
	{
		var source = CreateSource(propertyType, initializer, isReadOnly: false)
			.Replace("public enum Mode { Off, On }", """
				public enum Mode { Off, On }

				public readonly struct Token
				{
					public static explicit operator Token(string value) => default;
				}

				public readonly struct Holder(ImageSource source)
				{
					public ImageSource Source { get; } = source;
				}
				""", StringComparison.Ordinal);

		var generatedSource = RunWithoutSpaces(source, cultureName);

		Assert.Contains("CreateDefaultValue", generatedSource, StringComparison.Ordinal);
		Assert.Contains("typeof(global::TestNamespace.TestView),null,", generatedSource, StringComparison.Ordinal);
		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, hostFileName);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void UserDefinedConversionInitializers_CompileWithoutErrors(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(CreateSource("Brush", "Colors.Red", isReadOnly: false), cultureName, hostFileName);
		GeneratedCodeCompilation.AssertCompilesCleanly(CreateSource("ImageSource", "\"a.png\"", isReadOnly: true), cultureName, hostFileName);
		GeneratedCodeCompilation.AssertCompilesCleanly(CreateSource("Thickness", "10", isReadOnly: false), cultureName, hostFileName);
	}

	static TheoryData<string, string, string, bool> CreateCompileCases()
	{
		var cases = new TheoryData<string, string, string, bool>();
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			foreach (var row in NumericAndEnumConversionCases)
			{
				cases.Add(cultureName, row.Data.Item1, row.Data.Item2, false);
				cases.Add(cultureName, row.Data.Item1, row.Data.Item2, true);
			}
		}

		return cases;
	}

	static string RunWithoutSpaces(string source, string cultureName) =>
		GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken)
			.GetSource(hostFileName)
			.Replace(" ", string.Empty, StringComparison.Ordinal)
			.Replace("\r", string.Empty, StringComparison.Ordinal)
			.Replace("\n", string.Empty, StringComparison.Ordinal);

	static string CreateSource(string propertyType, string initializer, bool isReadOnly)
	{
		var setter = isReadOnly ? "private set" : "set";

		return $$"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui;
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Graphics;

			namespace TestNamespace;

			public enum Mode { Off, On }

			public partial class TestView : View
			{
				public const int DefaultAmount = 4;

				[BindableProperty]
				public partial {{propertyType}} Value { get; {{setter}}; } = {{initializer}};
			}
			""";
	}
}