using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class DiagnosticInfoTests
{
	[Fact]
	public void DiagnosticInfo_WithSameValues_IsEqual()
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
	public void DiagnosticInfo_WithSameAdditionalLocations_IsEqual()
	{
		var first = CreateDiagnosticInfo("Foo", "private") with { AdditionalLocations = System.Collections.Immutable.ImmutableArray.Create(new SourceLocationInfo("Other.cs", new TextSpan(4, 20))) };
		var second = CreateDiagnosticInfo("Foo", "private") with { AdditionalLocations = System.Collections.Immutable.ImmutableArray.Create(new SourceLocationInfo("Other.cs", new TextSpan(4, 20))) };

		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	[Fact]
	public void DiagnosticInfo_WithDifferentAdditionalLocations_IsNotEqual()
	{
		var first = CreateDiagnosticInfo("Foo", "private") with { AdditionalLocations = System.Collections.Immutable.ImmutableArray.Create(new SourceLocationInfo("Other.cs", new TextSpan(4, 20))) };
		var second = CreateDiagnosticInfo("Foo", "private") with { AdditionalLocations = System.Collections.Immutable.ImmutableArray.Create(new SourceLocationInfo("Other.cs", new TextSpan(5, 20))) };

		Assert.NotEqual(first, second);
		Assert.NotEqual(first, CreateDiagnosticInfo("Foo", "private"));
	}

	[Fact]
	public void DiagnosticInfo_AddDeclarationLocationOfNothing_ChangesNothing()
	{
		var info = CreateDiagnosticInfo("Foo", "private");

		Assert.Equal(info, info.AddDeclarationLocationOf(null));
	}

	static DiagnosticInfo CreateDiagnosticInfo(string propertyName, string accessibility) =>
		new(BindablePropertyGeneratorDiagnostics.UnsupportedPropertyAccessibility.Id, "File.cs", new TextSpan(10, 3), System.Collections.Immutable.ImmutableArray.Create(propertyName, accessibility));
}