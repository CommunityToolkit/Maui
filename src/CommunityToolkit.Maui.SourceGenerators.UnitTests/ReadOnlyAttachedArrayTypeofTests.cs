using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class ReadOnlyAttachedArrayTypeofTests : BaseTest
{
	const string readOnlyRectangularArraySource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;

		namespace Probe;

		[AttachedBindableProperty<int[,]>("Arr", IsNullable = true, SetterAccessibility = AccessModifier.Private)]
		public static partial class Host { }
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ReadOnlyAttachedPropertyOfRectangularArray_CompilesWithoutErrors(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(readOnlyRectangularArraySource, cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.HasFile("Probe.Host.g.cs"), $"Generated: {string.Join(", ", result.Sources.Keys)}");
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Fact]
	public void ReadOnlyAttachedPropertyOfRectangularArray_PassesTheArrayTypeToTypeofWithoutAsterisks()
	{
		var source = GeneratedCodeCompilation.Run(readOnlyRectangularArraySource, "", TestContext.Current.CancellationToken).GetSource("Probe.Host.g.cs");

		// The generator's formatter writes int[,] as "int[, ]", so spaces are not part of what is asserted.
		var sourceWithoutSpaces = source.Replace(" ", string.Empty, StringComparison.Ordinal);
		Assert.Contains("CreateAttachedReadOnly(\"Arr\",typeof(int[,]),", sourceWithoutSpaces, StringComparison.Ordinal);
		Assert.DoesNotContain("[*", sourceWithoutSpaces, StringComparison.Ordinal);
	}
}
