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
	public void UnsupportedSetterAccessibility_IsDeclaredByTheDeclarationAnalyzerAsAnError()
	{
		var descriptor = new BindablePropertyDeclarationAnalyzer().SupportedDiagnostics.Single(static descriptor => descriptor.Id is "MCTSG007");

		Assert.Equal(DiagnosticSeverity.Error, descriptor.DefaultSeverity);
		Assert.Equal(BindablePropertyGeneratorDiagnostics.UnsupportedSetterAccessibility.Id, descriptor.Id);
	}

	static DiagnosticInfo CreateDiagnosticInfo(string propertyName, string accessibility) =>
		new(BindablePropertyGeneratorDiagnostics.UnsupportedPropertyAccessibility.Id, "File.cs", new TextSpan(10, 3), System.Collections.Immutable.ImmutableArray.Create(propertyName, accessibility));
}