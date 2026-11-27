using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class ReadOnlyAttachedArrayTypeofTests : BaseTest
{
	public static TheoryData<string, string, string> ReadOnlyArrayCases { get; } = CreateReadOnlyArrayCases();

	[Theory]
	[MemberData(nameof(ReadOnlyArrayCases))]
	public void AttachedPropertyOfArray_CompilesWithoutErrors(string cultureName, string arrayType, string setterAccessibility)
	{
		var result = GeneratedCodeCompilation.Run(CreateSource(arrayType, setterAccessibility), cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.HasFile("Probe.Host.g.cs"), $"Generated: {string.Join(", ", result.Sources.Keys)}");
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Theory]
	[MemberData(nameof(ReadOnlyArrayCases))]
	public void AttachedPropertyOfArray_PassesTheArrayTypeToTypeofWithoutAsterisks(string cultureName, string arrayType, string setterAccessibility)
	{
		var source = GeneratedCodeCompilation.Run(CreateSource(arrayType, setterAccessibility), cultureName, TestContext.Current.CancellationToken).GetSource("Probe.Host.g.cs");

		// The generator's formatter writes int[,] as "int[, ]", so spaces are not part of what is asserted.
		var sourceWithoutSpaces = source.Replace(" ", string.Empty, StringComparison.Ordinal);
		var factoryMethodName = setterAccessibility is "Internal" ? "CreateAttached" : "CreateAttachedReadOnly";
		Assert.Contains($"{factoryMethodName}(\"Arr\",typeof({arrayType}),", sourceWithoutSpaces, StringComparison.Ordinal);
		Assert.DoesNotContain("[*", sourceWithoutSpaces, StringComparison.Ordinal);
	}

	static string CreateSource(string arrayType, string setterAccessibility) =>
		$$"""
		using CommunityToolkit.Maui;

		namespace Probe;

		[AttachedBindableProperty<{{arrayType}}>("Arr", IsNullable = true, SetterAccessibility = AccessModifier.{{setterAccessibility}})]
		public partial class Host { }
		""";

	static TheoryData<string, string, string> CreateReadOnlyArrayCases()
	{
		var data = new TheoryData<string, string, string>();
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			foreach (var arrayType in new[] { "int[,]", "int[][,]", "string[,][]" })
			{
				foreach (var setterAccessibility in new[] { "Private", "Protected", "Internal" })
				{
					data.Add(cultureName, arrayType, setterAccessibility);
				}
			}
		}

		return data;
	}
}