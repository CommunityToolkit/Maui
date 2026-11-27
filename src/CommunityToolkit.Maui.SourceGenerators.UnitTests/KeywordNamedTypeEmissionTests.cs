using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

// ISymbol.Name never carries the '@' of a verbatim identifier (the name of `@event` is "event"), so every type or type parameter name the generators write must be re-escaped.
public class KeywordNamedTypeEmissionTests : BaseTest
{
	const string keywordNamedBindablePropertyHostSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class @event : BindableObject
		{
			[BindableProperty]
			public partial string Name { get; set; }
		}
		""";

	// An initializer the resolver cannot fold (an invocation) sends the default value through the helper class and its cast to the declaring type.
	const string keywordNamedBindablePropertyHostWithComputedInitializerSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class @event : BindableObject
		{
			[BindableProperty]
			public partial string Identifier { get; set; } = System.Guid.NewGuid().ToString();
		}
		""";

	const string bindablePropertyHostNestedInKeywordNamedTypeSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class @struct
		{
			public partial class Inner : View
			{
				[BindableProperty]
				public partial int Count { get; set; }
			}
		}
		""";

	const string keywordNamedTypeParameterSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class Gen<@in> : BindableObject
		{
			[BindableProperty]
			public partial @in Item { get; set; }
		}

		public partial class Outer<@in>
		{
			public partial class Inner : View
			{
				[BindableProperty]
				public partial @in OuterItem { get; set; }
			}
		}
		""";

	const string keywordNamedAttachedHostSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		[AttachedBindableProperty<int>("Rank")]
		public partial class @event : View
		{
		}
		""";

	const string attachedHostNestedInKeywordNamedTypeSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class @class
		{
			[AttachedBindableProperty<string>("Tag")]
			public static partial class Inner
			{
			}
		}
		""";

	const string attachedHostWithKeywordNamedTypeParameterSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		[AttachedBindableProperty<string>("Label")]
		public partial class AttachedGen<@in> : View
		{
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void KeywordNamedBindablePropertyHost_CompilesWithoutDiagnostics(string cultureName) =>
		AssertGeneratedCodeCompilesWithoutDiagnostics(keywordNamedBindablePropertyHostSource, cultureName, "Create(\"Name\"");

	[Fact]
	public void KeywordNamedBindablePropertyHost_IsDeclaredAsVerbatimIdentifier()
	{
		var generatedSourceWithoutWhitespace = GetGeneratedSourceWithoutWhitespace(keywordNamedBindablePropertyHostSource, "", "Create(\"Name\"");

		Assert.Contains("partialclass@event", generatedSourceWithoutWhitespace, StringComparison.Ordinal);
		Assert.DoesNotContain("partialclassevent", generatedSourceWithoutWhitespace, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void KeywordNamedBindablePropertyHostWithComputedInitializer_CompilesWithoutDiagnostics(string cultureName) =>
		AssertGeneratedCodeCompilesWithoutDiagnostics(keywordNamedBindablePropertyHostWithComputedInitializerSource, cultureName, "Create(\"Identifier\"");

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BindablePropertyHostNestedInKeywordNamedType_CompilesWithoutDiagnostics(string cultureName) =>
		AssertGeneratedCodeCompilesWithoutDiagnostics(bindablePropertyHostNestedInKeywordNamedTypeSource, cultureName, "Create(\"Count\"");

	[Fact]
	public void KeywordNamedContainingType_IsDeclaredAsVerbatimIdentifier()
	{
		var generatedSourceWithoutWhitespace = GetGeneratedSourceWithoutWhitespace(bindablePropertyHostNestedInKeywordNamedTypeSource, "", "Create(\"Count\"");

		Assert.Contains("partialclass@struct", generatedSourceWithoutWhitespace, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void KeywordNamedTypeParameters_CompileWithoutDiagnostics(string cultureName) =>
		AssertGeneratedCodeCompilesWithoutDiagnostics(keywordNamedTypeParameterSource, cultureName, "Create(\"Item\"", "Create(\"OuterItem\"");

	[Fact]
	public void KeywordNamedTypeParameters_AreDeclaredAsVerbatimIdentifiers()
	{
		Assert.Contains("partialclassGen<@in>", GetGeneratedSourceWithoutWhitespace(keywordNamedTypeParameterSource, "", "Create(\"Item\""), StringComparison.Ordinal);
		Assert.Contains("partialclassOuter<@in>", GetGeneratedSourceWithoutWhitespace(keywordNamedTypeParameterSource, "", "Create(\"OuterItem\""), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void KeywordNamedAttachedHost_CompilesWithoutDiagnostics(string cultureName) =>
		AssertGeneratedCodeCompilesWithoutDiagnostics(keywordNamedAttachedHostSource, cultureName, "CreateAttached(\"Rank\"");

	[Fact]
	public void KeywordNamedAttachedHost_IsDeclaredAsVerbatimIdentifier()
	{
		var generatedSourceWithoutWhitespace = GetGeneratedSourceWithoutWhitespace(keywordNamedAttachedHostSource, "", "CreateAttached(\"Rank\"");

		Assert.Contains("partialclass@event", generatedSourceWithoutWhitespace, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedHostNestedInKeywordNamedType_CompilesWithoutDiagnostics(string cultureName) =>
		AssertGeneratedCodeCompilesWithoutDiagnostics(attachedHostNestedInKeywordNamedTypeSource, cultureName, "CreateAttached(\"Tag\"");

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void AttachedHostWithKeywordNamedTypeParameter_CompilesWithoutDiagnostics(string cultureName) =>
		AssertGeneratedCodeCompilesWithoutDiagnostics(attachedHostWithKeywordNamedTypeParameterSource, cultureName, "CreateAttached(\"Label\"");

	// Not AssertCompilesCleanly: its strict pass strips the generated #pragma warning disable, which would surface CS8981 (an all-lowercase type name) on the generated partial declaration of these intentionally lowercase types.
	static void AssertGeneratedCodeCompilesWithoutDiagnostics(string source, string cultureName, params string[] generatedPropertyRegistrations)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		foreach (var generatedPropertyRegistration in generatedPropertyRegistrations)
		{
			Assert.True(FindGeneratedSourceWithoutWhitespace(result, generatedPropertyRegistration) is not null, $"No generated file contains {generatedPropertyRegistration}. Generated: {string.Join(", ", result.Sources.Keys)}");
		}

		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	static string GetGeneratedSourceWithoutWhitespace(string source, string cultureName, string generatedPropertyRegistration)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);
		var generatedSourceWithoutWhitespace = FindGeneratedSourceWithoutWhitespace(result, generatedPropertyRegistration);

		Assert.True(generatedSourceWithoutWhitespace is not null, $"No generated file contains {generatedPropertyRegistration}. Generated: {string.Join(", ", result.Sources.Keys)}");
		return generatedSourceWithoutWhitespace;
	}

	// NormalizeWhitespace spacing differs between valid and error-recovered trees (`G< event >`), so only the tokens are compared.
	static string? FindGeneratedSourceWithoutWhitespace(GeneratedCodeResult result, string generatedPropertyRegistration) =>
		result.Sources.Values
			.Select(static generatedSource => string.Concat(generatedSource.Where(static character => !char.IsWhiteSpace(character))))
			.FirstOrDefault(generatedSourceWithoutWhitespace => generatedSourceWithoutWhitespace.Contains(generatedPropertyRegistration, StringComparison.Ordinal));
}
