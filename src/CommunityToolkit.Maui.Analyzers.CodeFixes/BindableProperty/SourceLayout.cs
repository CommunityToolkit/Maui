using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Reads the line endings and indentation the developer already uses, so a member written as text fits the file without running the formatter over the developer's code.
/// </summary>
static class SourceLayout
{
	public static string GetEndOfLine(SyntaxNode node)
	{
		var endOfLine = node.SyntaxTree.GetRoot().DescendantTrivia().FirstOrDefault(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia));
		return endOfLine.IsKind(SyntaxKind.EndOfLineTrivia) ? endOfLine.ToString() : "\n";
	}

	public static string GetIndentation(SyntaxNode node)
	{
		var leadingTrivia = node.GetLeadingTrivia();
		return leadingTrivia.Count > 0 && leadingTrivia[leadingTrivia.Count - 1].IsKind(SyntaxKind.WhitespaceTrivia) ? leadingTrivia[leadingTrivia.Count - 1].ToString() : string.Empty;
	}

	public static string GetIndentationUnit(SyntaxNode node)
	{
		var usesTabs = node.SyntaxTree.GetRoot().DescendantTrivia().Any(static trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia) && trivia.ToString().Contains('\t'));
		return usesTabs ? "\t" : "    ";
	}

	public static string GetMemberIndentation(TypeDeclarationSyntax type) =>
		type.Members.Count > 0 ? GetIndentation(type.Members[0]) : GetIndentation(type) + GetIndentationUnit(type);

	/// <summary>
	/// Adds the lines as the last member of <paramref name="type"/>, or returns null when the type has no braces or a brace shares its line with a member, where a new line cannot be added without reformatting.
	/// </summary>
	public static TypeDeclarationSyntax? TryAddMemberAtEnd(TypeDeclarationSyntax type, IReadOnlyList<string> memberLines)
	{
		var isFirstMember = type.Members.Count is 0;
		var precedingTrivia = isFirstMember ? type.OpenBraceToken.TrailingTrivia : type.Members[type.Members.Count - 1].GetTrailingTrivia();
		if (type.OpenBraceToken.IsKind(SyntaxKind.None) || !precedingTrivia.Any(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)))
		{
			return null;
		}

		return CreateMember(type, GetMemberIndentation(type), memberLines, startsWithBlankLine: !isFirstMember) is MemberDeclarationSyntax member
			? type.WithMembers(type.Members.Add(member))
			: null;
	}

	/// <summary>
	/// Parses a member written at <paramref name="indentation"/>, with a blank line before it when asked and a line break after it.
	/// </summary>
	public static MemberDeclarationSyntax? CreateMember(SyntaxNode locationInDocument, string indentation, IReadOnlyList<string> memberLines, bool startsWithBlankLine)
	{
		var endOfLine = GetEndOfLine(locationInDocument);
		var text = (startsWithBlankLine ? endOfLine : string.Empty) + string.Join(endOfLine, memberLines.Select(line => indentation + line)) + endOfLine;
		return SyntaxFactory.ParseMemberDeclaration(text);
	}
}
