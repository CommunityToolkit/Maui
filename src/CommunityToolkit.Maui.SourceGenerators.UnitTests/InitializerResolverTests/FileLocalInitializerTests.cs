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
