using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class DiagnosticInfoTests
{
	[Fact]
	public void DiagnosticInfo_WithSameValues_IsEqualSoThePipelineCanCacheIt()
	{
		var first = CreateDiagnosticInfo("Foo", "private");
		var second = CreateDiagnosticInfo("Foo", "private");

		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	[Fact]
	public void DiagnosticInfo_WithDifferentArguments_IsNotEqual() =>
		Assert.NotEqual(CreateDiagnosticInfo("Foo", "private"), CreateDiagnosticInfo("Foo", "protected"));

	[Fact]
	public void DiagnosticInfo_WithoutLocation_ReportsOnNoLocation()
	{
		var diagnosticInfo = DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.UnsupportedPropertyAccessibility, null, "Foo", "private");

		var diagnostic = diagnosticInfo.ToDiagnostic(BindablePropertyGeneratorDiagnostics.UnsupportedPropertyAccessibility);

		Assert.Equal(Microsoft.CodeAnalysis.Location.None, diagnostic.Location);
		Assert.Equal("MCTSG005", diagnostic.Id);
	}

	[Fact]
	public void DiagnosticInfo_RoundTripsFilePathAndSpans()
	{
		var diagnosticInfo = CreateDiagnosticInfo("Foo", "private");

		var diagnostic = diagnosticInfo.ToDiagnostic(BindablePropertyGeneratorDiagnostics.UnsupportedPropertyAccessibility);

		Assert.Equal("File.cs", diagnostic.Location.GetLineSpan().Path);
		Assert.Equal(new TextSpan(10, 3), diagnostic.Location.SourceSpan);
		Assert.Equal(new LinePositionSpan(new LinePosition(1, 2), new LinePosition(1, 5)), diagnostic.Location.GetLineSpan().Span);
		Assert.Contains("'Foo' is private", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
	}

	// C# cannot declare a setter with an unsupported accessibility on a property that compiles, so only the reporting path can be checked.
	[Fact]
	public void UnsupportedSetterAccessibility_ReportsItsIdAndMessageThroughTheDictionary()
	{
		var diagnosticInfo = DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.UnsupportedSetterAccessibility, null, "Foo");

		var diagnostic = diagnosticInfo.ToDiagnostic(BindablePropertyGeneratorDiagnostics.DescriptorsById[diagnosticInfo.DescriptorId]);

		Assert.Equal("MCTSG007", diagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Contains("'Foo'", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
	}

	static DiagnosticInfo CreateDiagnosticInfo(string propertyName, string accessibility) =>
		new(BindablePropertyGeneratorDiagnostics.UnsupportedPropertyAccessibility.Id, "File.cs", new TextSpan(10, 3), new LinePositionSpan(new LinePosition(1, 2), new LinePosition(1, 5)), System.Collections.Immutable.ImmutableArray.Create(propertyName, accessibility));
}