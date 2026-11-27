using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class FoldedLiteralEscapingTests : BaseTest
{
	const string foldedStringFileName = "FoldedEscaping.FoldedStringHost.g.cs";
	const string foldedCharFileName = "FoldedEscaping.FoldedCharHost.g.cs";
	const string foldedStringPrefix = "FoldedStringHost";
	const int loneHighSurrogateCode = 0xD800;

	public static TheoryData<int, string> NewLineClassCharacterCases { get; } = CreateCasesForEveryCulture(0x2028, 0x2029, 0x0085);

	[Theory]
	[MemberData(nameof(NewLineClassCharacterCases))]
	public void GeneratedCode_CompilesWithoutErrors_WhenAFoldedStringDefaultContainsANewLineClassCharacter(int characterCode, string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(CreateFoldedStringSource(characterCode), cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.HasFile(foldedStringFileName), $"Generated: {string.Join(", ", result.Sources.Keys)}");
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));
	}

	[Theory]
	[MemberData(nameof(NewLineClassCharacterCases))]
	public void GeneratedCode_KeepsTheExactFoldedStringDefault_WhenItContainsANewLineClassCharacter(int characterCode, string cultureName)
	{
		var generatedSource = GeneratedCodeCompilation.Run(CreateFoldedStringSource(characterCode), cultureName, TestContext.Current.CancellationToken).GetSource(foldedStringFileName);

		var stringLiteralValues = GetStringLiteralValues(generatedSource);

		Assert.Contains(CreateExpectedFoldedString(characterCode), stringLiteralValues);
	}

	[Theory]
	[MemberData(nameof(NewLineClassCharacterCases))]
	public void GeneratedCode_CompilesWithoutErrors_WhenAFoldedCharDefaultIsANewLineClassCharacter(int characterCode, string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(CreateFoldedCharSource(characterCode), cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.HasFile(foldedCharFileName), $"Generated: {string.Join(", ", result.Sources.Keys)}");
		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));

		var characterLiteralValues = GetCharacterLiteralValues(result.GetSource(foldedCharFileName));
		Assert.Contains((char)characterCode, characterLiteralValues);
	}

	// Guards the candidate's title claim: the compiler parses the generator's string-backed SourceText directly, so a lone surrogate is never re-encoded to U+FFFD. Expected to pass with and without the fix.
	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void GeneratedCode_KeepsTheExactFoldedStringDefault_WhenItContainsALoneSurrogate(string cultureName)
	{
		var result = GeneratedCodeCompilation.Run(CreateFoldedStringSource(loneHighSurrogateCode), cultureName, TestContext.Current.CancellationToken);

		Assert.True(result.Diagnostics.Count == 0, string.Join(Environment.NewLine, result.Diagnostics));

		var stringLiteralValues = GetStringLiteralValues(result.GetSource(foldedStringFileName));
		Assert.Contains(CreateExpectedFoldedString(loneHighSurrogateCode), stringLiteralValues);
	}

	static TheoryData<int, string> CreateCasesForEveryCulture(params int[] characterCodes)
	{
		var cases = new TheoryData<int, string>();
		foreach (var characterCode in characterCodes)
		{
			foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
			{
				cases.Add(characterCode, cultureName);
			}
		}

		return cases;
	}

	// The test source must hold the \uXXXX escape, not the raw character: a raw U+2028 would already break the user's own string literal before the generator runs.
	// The interpolated nameof() keeps the initializer off the symbolic path, so the generator takes the constant-folding fallback.
	static string CreateFoldedStringSource(int characterCode) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace FoldedEscaping;

		public partial class FoldedStringHost : View
		{
			[BindableProperty]
			public partial string Name { get; set; } = $"{nameof(FoldedStringHost)}\u{{FormatAsFourHexDigits(characterCode)}}x";
		}
		""";

	// checked(...) is not one of the expression kinds the resolver walks symbolically, so it too reaches the constant-folding fallback.
	static string CreateFoldedCharSource(int characterCode) =>
		$$"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace FoldedEscaping;

		public partial class FoldedCharHost : View
		{
			[BindableProperty]
			public partial char Separator { get; set; } = checked((char)0x{{FormatAsFourHexDigits(characterCode)}});
		}
		""";

	static string CreateExpectedFoldedString(int characterCode) =>
		string.Concat(foldedStringPrefix, new string((char)characterCode, 1), "x");

	static string FormatAsFourHexDigits(int characterCode) =>
		characterCode.ToString("X4", CultureInfo.InvariantCulture);

	static IReadOnlyList<string> GetStringLiteralValues(string generatedSource) =>
	[
		.. CSharpSyntaxTree.ParseText(generatedSource, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken).DescendantNodes()
			.OfType<LiteralExpressionSyntax>()
			.Where(static literal => literal.IsKind(SyntaxKind.StringLiteralExpression))
			.Select(static literal => literal.Token.ValueText)
	];

	static IReadOnlyList<char> GetCharacterLiteralValues(string generatedSource) =>
	[
		.. CSharpSyntaxTree.ParseText(generatedSource, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken).DescendantNodes()
			.OfType<LiteralExpressionSyntax>()
			.Where(static literal => literal.IsKind(SyntaxKind.CharacterLiteralExpression))
			.Select(static literal => literal.Token.Value)
			.OfType<char>()
	];
}
