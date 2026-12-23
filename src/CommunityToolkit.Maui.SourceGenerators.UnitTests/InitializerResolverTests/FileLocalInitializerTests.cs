using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class FileLocalInitializerTests
{
	const string fileLocalConstantsSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		file static class Defaults
		{
			public const double Spacing = 6;
			public static readonly string Name = "n";
			public enum Kind { A, B }
		}

		public partial class Fl : View
		{
			[BindableProperty]
			public partial double Spacing { get; set; } = Defaults.Spacing;

			[BindableProperty]
			public partial string Name { get; set; } = Defaults.Name;

			[BindableProperty]
			public partial int Count { get; set; } = (int)Defaults.Kind.B;
		}
		""";

	// Inner is not file-local itself, so a fix that checks only the referenced type's IsFileLocal would still emit an unreachable name.
	const string typeNestedInFileLocalClassSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		file static class Outer
		{
			public static class Inner
			{
				public const double Gap = 4;
				public static readonly string Label = "label";
			}
		}

		public partial class Fn : View
		{
			[BindableProperty]
			public partial double Gap { get; set; } = Outer.Inner.Gap;

			[BindableProperty]
			public partial string Label { get; set; } = Outer.Inner.Label;
		}
		""";

	// Constant folding must not name the file-local enum in a cast either.
	const string boxedFileLocalValuesSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		file static class Defaults
		{
			public enum Kind { A, B }
		}

		file struct FileLocalStruct
		{
			public int Number;
		}

		public partial class Boxed : View
		{
			[BindableProperty]
			public partial object Tag { get; set; } = Defaults.Kind.B;

			[BindableProperty]
			public partial object Value { get; set; } = default(FileLocalStruct);
		}
		""";

	// A file-local type used as a type argument, array element or Nullable<T> argument is just as unreachable from generated code as a file-local initializer type.
	const string fileLocalTypeInsideCompositeTypesSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using System.Collections.Generic;
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		file struct FileLocalStruct
		{
			public int Number;
		}

		public partial class Composite : View
		{
			[BindableProperty]
			public partial object Pair { get; set; } = new KeyValuePair<FileLocalStruct, int>();

			[BindableProperty]
			public partial object? NullableValue { get; set; } = default(FileLocalStruct?);

			[BindableProperty]
			public partial object? ArrayValue { get; set; } = default(FileLocalStruct[]);

			[BindableProperty]
			public partial object? CastArray { get; set; } = (FileLocalStruct[]?)null;
		}
		""";

	const string genericReceiverSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public static class Outer
		{
			public static class Inner<T>
			{
				public const int Size = 3;
			}
		}

		public partial class GenericReceiver : View
		{
			[BindableProperty]
			public partial int Size { get; set; } = Outer.Inner<int>.Size;
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_CompilesAndUsesTheCreator_WhenFileLocalTypeIsInsideAnotherType(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(fileLocalTypeInsideCompositeTypesSource, cultureName, "Probe.Composite.g.cs");

		var generatedSource = GeneratedCodeCompilation.Run(fileLocalTypeInsideCompositeTypesSource, cultureName, TestContext.Current.CancellationToken).GetSource("Probe.Composite.g.cs");
		Assert.Contains("CreateDefaultPair", generatedSource, StringComparison.Ordinal);
		Assert.Contains("CreateDefaultNullableValue", generatedSource, StringComparison.Ordinal);
		Assert.Contains("CreateDefaultArrayValue", generatedSource, StringComparison.Ordinal);
		Assert.Contains("CreateDefaultCastArray", generatedSource, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_Compiles_WhenInitializerReadsConstantOfGenericNestedType(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(genericReceiverSource, cultureName, "Probe.GenericReceiver.g.cs");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_CompilesAndUsesTheCreator_WhenBoxedInitializerNamesFileLocalTypes(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(boxedFileLocalValuesSource, cultureName, "Probe.Boxed.g.cs");

		var generatedSource = GeneratedCodeCompilation.Run(boxedFileLocalValuesSource, cultureName, TestContext.Current.CancellationToken).GetSource("Probe.Boxed.g.cs");
		Assert.DoesNotContain("global::Probe.Defaults", generatedSource, StringComparison.Ordinal);
		Assert.Contains("CreateDefaultTag", generatedSource, StringComparison.Ordinal);
		Assert.Contains("CreateDefaultValue", generatedSource, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_Compiles_WhenInitializerReadsMembersOfFileLocalClass(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(fileLocalConstantsSource, cultureName, "Probe.Fl.g.cs");
	}

	[Fact]
	public void GeneratedFile_DoesNotReferenceFileLocalClass_ThatIsInvisibleOutsideItsOwnFile()
	{
		var result = GeneratedCodeCompilation.Run(fileLocalConstantsSource, "", TestContext.Current.CancellationToken);

		var unreachableTypeErrors = result.Findings.Where(static finding => finding.Id is "CS0234" or "CS0246").Select(static finding => finding.Text).ToList();
		Assert.True(unreachableTypeErrors.Count == 0, string.Join(Environment.NewLine, unreachableTypeErrors));

		var generatedSource = result.GetSource("Probe.Fl.g.cs");
		Assert.DoesNotContain("global::Probe.Defaults", generatedSource, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_Compiles_WhenInitializerReadsTypeNestedInsideFileLocalClass(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(typeNestedInFileLocalClassSource, cultureName, "Probe.Fn.g.cs");
	}
}