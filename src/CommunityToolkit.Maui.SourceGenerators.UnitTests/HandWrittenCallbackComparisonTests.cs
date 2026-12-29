using Microsoft.CodeAnalysis;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

// The documentation scenarios prove nothing unless this comparison accepts another spelling of an attribute's value and rejects another value.
public class HandWrittenCallbackComparisonTests
{
	[Theory]
	[InlineData("[Description(nameof(Status))]", true)]
	[InlineData("[Description(\"Status\")]", true)]
	[InlineData("[Description(\"Other\")]", false)]
	[InlineData("", false)]
	public void FindDifference_ReportsAGeneratedMemberWithoutTheHandWrittenAttribute(string generatedAttributeList, bool isSame)
	{
		// Arrange
		var sources = new CallbackSources([new("Card.cs",
			"""
			using System.ComponentModel;
			enum Status { Active }
			partial class Card
			{
				[Description(nameof(Status))]
				static void HandWritten() { }
			}
			""")]);
		var generatedSources = new Dictionary<string, string>
		{
			["Card.g.cs"] = $$"""
				using System.ComponentModel;
				partial class Card
				{
					{{generatedAttributeList}}
					static void Generated() { }
				}
				"""
		};
		var compilation = HandWrittenCallbackComparison.Compile(sources, sources.Files, generatedSources);

		// Act
		var difference = HandWrittenCallbackComparison.FindDifference(compilation, compilation, new HandWrittenCallbackComparison.AttributedMemberPair("global::Card", "Generated", "HandWritten"));

		// Assert
		Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
		Assert.Equal(isSame, difference is null);
	}
}