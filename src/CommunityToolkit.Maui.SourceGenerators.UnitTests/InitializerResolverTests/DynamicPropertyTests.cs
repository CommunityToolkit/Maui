using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class DynamicPropertyTests : BaseTest
{
	const string dynamicPropertiesSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class DynamicView : View
		{
			[BindableProperty]
			public partial dynamic? Value { get; set; }
		}

		public partial class ReadOnlyDynamicView : View
		{
			[BindableProperty]
			public partial dynamic? Value { get; private set; }
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void DynamicProperties_CompileWithoutErrors(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(dynamicPropertiesSource, cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.HasFile("Probe.DynamicView.g.cs"), $"Generated: {string.Join(", ", result.Sources.Keys)}");
		Assert.True(result.HasFile("Probe.ReadOnlyDynamicView.g.cs"), $"Generated: {string.Join(", ", result.Sources.Keys)}");
		Assert.DoesNotContain(result.Findings, static finding => finding.Id is "CS1962");
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Fact]
	public void DynamicProperty_RegistersBindablePropertyWithObjectReturnType()
	{
		var source = GetSourceWithoutSpaces("/Probe.DynamicView.g.cs");

		Assert.Contains(".Create(\"Value\",typeof(object),", source, StringComparison.Ordinal);
		Assert.DoesNotContain("typeof(dynamic)", source, StringComparison.Ordinal);
	}

	[Fact]
	public void ReadOnlyDynamicProperty_RegistersReadOnlyBindablePropertyWithObjectReturnType()
	{
		var source = GetSourceWithoutSpaces("/Probe.ReadOnlyDynamicView.g.cs");

		Assert.Contains(".CreateReadOnly(\"Value\",typeof(object),", source, StringComparison.Ordinal);
		Assert.DoesNotContain("typeof(dynamic)", source, StringComparison.Ordinal);
	}

	[Fact]
	public void DynamicProperty_KeepsDynamicAsTheDeclaredPropertyType()
	{
		var source = GetSourceWithoutSpaces("/Probe.DynamicView.g.cs");

		Assert.Contains("publicpartialdynamic?Value", source, StringComparison.Ordinal);
	}

	// The generator's formatter writes casts as "(dynamic? )", so spaces are not part of what is asserted.
	static string GetSourceWithoutSpaces(string fileNameEnd) =>
		GeneratedCodeCompilation.Run(dynamicPropertiesSource, "", TestContext.Current.CancellationToken)
			.GetSource(fileNameEnd)
			.Replace(" ", string.Empty, StringComparison.Ordinal);
}
