using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class KeywordNamedFieldInitializerTests : BaseTest
{
	const string keywordNamedFieldInitializersSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class KeywordFieldView : View
		{
			const int @event = 5;
			static readonly int @class = 7;

			[BindableProperty]
			public partial int Count { get; set; } = @event;

			[BindableProperty]
			public partial int Total { get; set; } = @class;
		}
		""";

	const string qualifiedKeywordNamedConstInitializerSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Probe;

		public partial class QualifiedKeywordFieldView : View
		{
			const int @event = 5;

			[BindableProperty]
			public partial int Count { get; set; } = QualifiedKeywordFieldView.@event;
		}
		""";

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void BareKeywordNamedConstAndStaticReadOnlyFieldInitializers_CompileWithoutDiagnostics(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(keywordNamedFieldInitializersSource, cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.Sources.Keys.Any(static key => key.Contains("KeywordFieldView", StringComparison.Ordinal)), $"Generated: {string.Join(", ", result.Sources.Keys)}");
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Fact]
	public void BareKeywordNamedFieldInitializers_AreEmittedAsVerbatimIdentifiers()
	{
		var result = GeneratedCodeCompilation.Run(keywordNamedFieldInitializersSource, "", TestContext.Current.CancellationToken);
		var generatedSource = string.Concat(result.Sources.Where(static pair => pair.Key.Contains("KeywordFieldView", StringComparison.Ordinal)).Select(static pair => pair.Value));
		Assert.False(string.IsNullOrEmpty(generatedSource), $"Generated: {string.Join(", ", result.Sources.Keys)}");

		// NormalizeWhitespace spacing differs between valid and error-recovered trees, so only the tokens are compared.
		var generatedSourceWithoutWhitespace = string.Concat(generatedSource.Where(static character => !char.IsWhiteSpace(character)));
		Assert.Contains("global::Probe.KeywordFieldView.@event", generatedSourceWithoutWhitespace, StringComparison.Ordinal);
		Assert.Contains("global::Probe.KeywordFieldView.@class", generatedSourceWithoutWhitespace, StringComparison.Ordinal);
	}

	// Expected to pass today: the member-access path copies Identifier.Text, which keeps the @, so it isolates the bug to the bare-identifier path.
	[Fact]
	public void Control_QualifiedKeywordNamedConstInitializer_CompilesWithoutDiagnostics()
	{
		var result = GeneratedCodeCompilation.Run(qualifiedKeywordNamedConstInitializerSource, "", TestContext.Current.CancellationToken);

		Assert.True(result.Sources.Keys.Any(static key => key.Contains("QualifiedKeywordFieldView", StringComparison.Ordinal)), $"Generated: {string.Join(", ", result.Sources.Keys)}");
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}
}
