using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

static class DeclarationModifiers
{
	public static PropertyDeclarationSyntax AddPartial(PropertyDeclarationSyntax property)
	{
		var nextToken = GetFirstTokenAfterAttributeLists(property, property.AttributeLists);
		return AddPartial(property, property.Modifiers, nextToken, static (node, modifiers) => node.WithModifiers(modifiers));
	}

	public static TypeDeclarationSyntax AddPartial(TypeDeclarationSyntax type)
	{
		var nextToken = GetFirstTokenAfterAttributeLists(type, type.AttributeLists);
		return AddPartial(type, type.Modifiers, nextToken, static (node, modifiers) => node.WithModifiers(modifiers));
	}

	public static PropertyDeclarationSyntax RemoveModifier(PropertyDeclarationSyntax property, SyntaxKind kind)
	{
		var index = property.Modifiers.IndexOf(kind);
		if (index < 0)
		{
			return property;
		}

		var removedToken = property.Modifiers[index];
		var withoutModifier = property.WithModifiers(property.Modifiers.RemoveAt(index));
		if (index > 0)
		{
			return withoutModifier;
		}

		// The first token of a declaration carries its indentation and comments, which must move to the token that becomes first.
		var nextToken = withoutModifier.Modifiers.Count > 0 ? withoutModifier.Modifiers[0] : withoutModifier.Type.GetFirstToken();
		var nextTokenWithTrivia = nextToken.WithLeadingTrivia(removedToken.LeadingTrivia.AddRange(nextToken.LeadingTrivia));
		return withoutModifier.ReplaceToken(nextToken, nextTokenWithTrivia);
	}

	static SyntaxToken GetFirstTokenAfterAttributeLists(SyntaxNode declaration, SyntaxList<AttributeListSyntax> attributeLists) =>
		attributeLists.Count > 0 ? attributeLists.Last().GetLastToken().GetNextToken() : declaration.GetFirstToken();

	static TNode AddPartial<TNode>(TNode declaration, SyntaxTokenList modifiers, SyntaxToken tokenAfterModifiers, Func<TNode, SyntaxTokenList, TNode> replaceModifiers)
		where TNode : SyntaxNode
	{
		if (modifiers.Count > 0)
		{
			var lastModifier = modifiers.Last();
			var partialToken = Token(TriviaList(), SyntaxKind.PartialKeyword, lastModifier.TrailingTrivia);
			var modifiersWithPartial = modifiers.Replace(lastModifier, lastModifier.WithTrailingTrivia(Space)).Add(partialToken);
			return replaceModifiers(declaration, modifiersWithPartial);
		}

		// With no modifiers, 'partial' becomes the first token and takes over the indentation and comments of the token that followed them.
		var partialAsFirstToken = Token(tokenAfterModifiers.LeadingTrivia, SyntaxKind.PartialKeyword, TriviaList(Space));
		var declarationWithTrimmedNextToken = declaration.ReplaceToken(tokenAfterModifiers, tokenAfterModifiers.WithLeadingTrivia(TriviaList()));
		return replaceModifiers(declarationWithTrimmedNextToken, TokenList(partialAsFirstToken));
	}
}