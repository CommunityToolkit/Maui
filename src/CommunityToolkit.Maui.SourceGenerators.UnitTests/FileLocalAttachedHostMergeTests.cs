using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// The generated file is named after the type, so file-local hosts of the same name in different files (and a regular host of that name) share one generated part.
/// </summary>
public class FileLocalAttachedHostMergeTests
{
	static string CreateHostSource(string modifiers, string propertyName) =>
		/* language=C#-test */
		//lang=csharp
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace A;

		[AttachedBindableProperty<int>("{{propertyName}}")]
		{{modifiers}} partial class H : View
		{
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void TwoFileLocalHostsWithTheSameNameAndAttachedProperty_ReportTheLaterAttributeAndGenerateOnePropertyOnly(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(
			[new UserSourceFile("File1.cs", CreateHostSource("file", "Tag")), new UserSourceFile("File2.cs", CreateHostSource("file", "Tag"))],
			cultureName,
			TestContext.Current.CancellationToken);

		AssertOnlyTheDuplicateNameIsReported(result);
		AssertGeneratedOnce(result.GetSource("A.H.g.cs"), "TagProperty", "GetTag", "SetTag");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void FileLocalHostNamedLikeARegularHostWithTheSameAttachedProperty_ReportsTheLaterAttributeWithoutCompilerErrors(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(
			[new UserSourceFile("File1.cs", CreateHostSource("file", "Tag")), new UserSourceFile("File2.cs", CreateHostSource("public", "Tag"))],
			cultureName,
			TestContext.Current.CancellationToken);

		AssertOnlyTheDuplicateNameIsReported(result);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void FileLocalHostNamedLikeARegularHostWithAnotherAttachedProperty_KeepsTheRegularHostAccessibility(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(
			[new UserSourceFile("File1.cs", CreateHostSource("file", "Tag")), new UserSourceFile("File2.cs", CreateHostSource("public", "Other"))],
			cultureName,
			TestContext.Current.CancellationToken);

		Assert.True(result.Findings.Count is 0, string.Join(Environment.NewLine, result.Diagnostics));
		var generated = result.GetSource("A.H.g.cs");
		Assert.Contains("public partial class H", generated, StringComparison.Ordinal);
		AssertGeneratedOnce(generated, "TagProperty", "OtherProperty");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void FileLocalHostAloneKeepsGeneratingAnInternalPartial_AndTwoWithDifferentNamesMerge(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(
			[new UserSourceFile("File1.cs", CreateHostSource("file", "Tag")), new UserSourceFile("File2.cs", CreateHostSource("file", "Other"))],
			cultureName,
			TestContext.Current.CancellationToken);

		Assert.True(result.Findings.Count is 0, string.Join(Environment.NewLine, result.Diagnostics));
		Assert.All(result.AllDiagnostics.Where(static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)), static diagnostic => Assert.Equal("MCTSG019", diagnostic.Id));

		var generated = result.GetSource("A.H.g.cs");
		Assert.Contains("internal partial class H", generated, StringComparison.Ordinal);
		AssertGeneratedOnce(generated, "TagProperty", "OtherProperty");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void NonPartialFileLocalRecordWithTheSameNameAndAttachedProperty_DoesNotCollideWithTheRegularHost(string cultureName)
	{
		const string fileLocalRecordSource =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;

			namespace A;

			[AttachedBindableProperty<int>("Tag")]
			file record H;
			""";

		var result = GeneratedCodeCompilation.Run(
			[new UserSourceFile("File1.cs", fileLocalRecordSource), new UserSourceFile("File2.cs", CreateHostSource("public", "Tag"))],
			cultureName,
			TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG014");
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && !diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		AssertGeneratedOnce(result.GetSource("A.H.g.cs"), "TagProperty");
	}

	static void AssertOnlyTheDuplicateNameIsReported(GeneratedCodeResult result)
	{
		var compilerErrors = result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error && !diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal)).Select(static diagnostic => diagnostic.Text).ToList();
		Assert.True(compilerErrors.Count is 0, string.Join(Environment.NewLine, compilerErrors));
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is "CS8785" or "AD0001");

		var duplicateNames = result.AllDiagnostics.Where(static diagnostic => diagnostic.Id is "MCTSG014").ToList();
		var duplicate = Assert.Single(duplicateNames);
		Assert.Equal(DiagnosticSeverity.Error, duplicate.Severity);
		Assert.Equal("File2.cs", duplicate.FilePath);
	}

	static void AssertGeneratedOnce(string generated, params string[] members)
	{
		foreach (var member in members)
		{
			Assert.True(CountOccurrences(generated, $" {member}") is 1, $"{member} must be declared once");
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
}