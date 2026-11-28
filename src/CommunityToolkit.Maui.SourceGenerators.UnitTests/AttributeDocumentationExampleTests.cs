using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// The &lt;example&gt; in each attribute's XML documentation is the code users copy first, so it must build as written with the generators of this commit.
/// </summary>
public class AttributeDocumentationExampleTests
{
	const string exampleHeader =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace DocumentationExample;

		""";

	public static TheoryData<string, string, string> DocumentedAttributes => new()
	{
		{ "T:CommunityToolkit.Maui.BindablePropertyAttribute", "Counter", "CountProperty" },
		{ "T:CommunityToolkit.Maui.AttachedBindablePropertyAttribute`1", "Stars", "RatingProperty" },
	};

	[Theory]
	[CultureMemberData(nameof(DocumentedAttributes))]
	public void DocumentedExample_CompilesCleanlyAndAssignsTheDeclaredField(string cultureName, string documentationMemberName, string hostName, string declaredFieldName)
	{
		var source = exampleHeader + ReadDocumentedExample(documentationMemberName);

		GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, hostName);

		// A public field that is never assigned gets no CS0649, so a clean build alone does not prove that the generator assigned the declared field.
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var generatedHost = Assert.Single(result.Sources, generatedFile => generatedFile.Key.Contains(hostName, StringComparison.Ordinal)).Value;
		Assert.Single(Regex.Matches(source + generatedHost, $@"\b{declaredFieldName}\s*=(?![=>])"));
	}

	// The compiled XML file is read instead of the attribute's source file, so the test sees the text exactly as IntelliSense and the docs site show it.
	static string ReadDocumentedExample(string documentationMemberName)
	{
		var documentationPath = Path.ChangeExtension(typeof(BindablePropertyAttribute).Assembly.Location, ".xml");
		var member = XDocument.Load(documentationPath)
			.Descendants("member")
			.Single(element => string.Equals((string?)element.Attribute("name"), documentationMemberName, StringComparison.Ordinal));

		return Assert.Single(member.Elements("example").Elements("code")).Value;
	}
}
