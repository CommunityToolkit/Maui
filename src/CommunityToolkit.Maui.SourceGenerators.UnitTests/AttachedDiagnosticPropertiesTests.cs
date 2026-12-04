using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// The code fixes read these properties and locations instead of parsing message text, so the analyzers must fill them exactly.
/// </summary>
public class AttachedDiagnosticPropertiesTests
{
	const string hostHeader = "using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n";

	static string CreateAttachedHost(string attributes, string declaration = "public partial class Host : View") =>
		$"{hostHeader}{attributes}\n{declaration}\n{{\n}}\n";

	public static TheoryData<string, string> InvalidAccessibilityArgumentRows => new()
	{
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", BindablePropertyAccessibility = AccessModifier.None)]"), "BindablePropertyAccessibility" },
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", GetterAccessibility = (AccessModifier)99)]"), "GetterAccessibility" },
		{ CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", SetterAccessibility = (AccessModifier)42)]"), "SetterAccessibility" },
	};

	[Theory]
	[CultureMemberData(nameof(InvalidAccessibilityArgumentRows))]
	public void InvalidAccessibility_NamesTheInvalidArgument(string cultureName, string source, string expectedArgumentName)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG009");
		Assert.NotNull(diagnostic.Properties);
		Assert.Equal(expectedArgumentName, diagnostic.Properties[DiagnosticPropertyNames.ArgumentName]);
	}

	const string hiddenEnum = "\ninternal enum Hidden\n{\n\tA\n}\n";

	public static TheoryData<string, string, string, int> LessAccessibleTypeRows => new()
	{
		{ CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]") + hiddenEnum, "GetterAccessibility,SetterAccessibility", "Internal", 0 },
		{ CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\", SetterAccessibility = AccessModifier.Internal)]") + hiddenEnum, "GetterAccessibility", "Internal", 0 },
		{ CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\", GetterAccessibility = AccessModifier.Internal)]") + hiddenEnum, "SetterAccessibility", "Internal", 0 },
		{ CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]", "public static partial class Host") + hiddenEnum, "GetterAccessibility,SetterAccessibility", "Internal", 0 },
		{ CreateAttachedHost("[AttachedBindableProperty<System.Collections.Generic.List<Hidden>>(\"Values\")]") + hiddenEnum, "GetterAccessibility,SetterAccessibility", "Internal", 0 },
		{ CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]") + "\ninternal class Hidden\n{\n}\n", "GetterAccessibility,SetterAccessibility", "Internal", 0 },
		{ CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]") + "\ninternal partial class Hidden\n{\n}\n\ninternal partial class Hidden\n{\n}\n", "GetterAccessibility,SetterAccessibility", "Internal", -1 },
	};

	[Theory]
	[CultureMemberData(nameof(LessAccessibleTypeRows))]
	public void LessAccessibleType_ListsTheSettingsToLowerTheSuggestedModifierAndTheTypeLocation(string cultureName, string source, string expectedSettingNames, string expectedSuggestedAccessModifier, int expectedTypeLineOffset)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG036");
		Assert.NotNull(diagnostic.Properties);
		Assert.Equal(expectedSettingNames, diagnostic.Properties[DiagnosticPropertyNames.SettingNames]);
		Assert.Equal(expectedSuggestedAccessModifier, diagnostic.Properties[DiagnosticPropertyNames.SuggestedAccessModifier]);

		Assert.NotNull(diagnostic.AdditionalLocationSpans);
		if (expectedTypeLineOffset < 0)
		{
			Assert.Empty(diagnostic.AdditionalLocationSpans);
			return;
		}

		var declarationLine = Array.FindIndex(source.Split('\n'), static line => line.StartsWith("internal ", StringComparison.Ordinal));
		var typeLocation = Assert.Single(diagnostic.AdditionalLocationSpans);
		Assert.Equal(declarationLine + expectedTypeLineOffset, typeLocation.Start.Line);
		Assert.Equal(typeLocation.Start.Line, typeLocation.End.Line);
		Assert.Equal("Hidden", source.Split('\n')[typeLocation.Start.Line][typeLocation.Start.Character..typeLocation.End.Character]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void LessAccessibleTypeFromAnotherDocument_PointsAtTheDeclarationInThatDocument(string cultureName)
	{
		var attributeSource = new UserSourceFile("/Host.cs", CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]"));
		var typeSource = new UserSourceFile("/Hidden.cs", "namespace Shared;\n\ninternal enum Hidden\n{\n\tA\n}\n");

		var result = GeneratedCodeCompilation.Run([attributeSource, typeSource], cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG036");
		Assert.NotNull(diagnostic.AdditionalLocationSpans);
		var typeLocation = Assert.Single(diagnostic.AdditionalLocationSpans);
		Assert.Equal(2, typeLocation.Start.Line);
	}
}