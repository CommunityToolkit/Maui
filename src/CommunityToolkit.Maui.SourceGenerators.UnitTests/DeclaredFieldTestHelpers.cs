using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

static class DeclaredFieldTestHelpers
{
	/// <summary>
	/// The generated file of one host. It must be the same text in every culture, because generated code is culture-invariant.
	/// </summary>
	public static string GetGeneratedInEveryCulture(string source, string fileNameEnd) =>
		GetInEveryCulture(source, result => result.GetSource(fileNameEnd));

	public static string GetAllGeneratedInEveryCulture(string source) =>
		GetInEveryCulture(source, static result => string.Concat(result.Sources.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => pair.Value)));

	static string GetInEveryCulture(string source, Func<GeneratedCodeResult, string> select)
	{
		var generatedByCulture = GeneratedCodeCompilation.CultureNames
			.Select(cultureName => select(GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken)))
			.ToList();

		Assert.All(generatedByCulture, generated => Assert.Equal(generatedByCulture[0], generated));
		return generatedByCulture[0];
	}
}
