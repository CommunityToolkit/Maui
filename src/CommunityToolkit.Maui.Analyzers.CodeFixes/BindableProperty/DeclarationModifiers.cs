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

	public static bool IsStaticReadonlyFieldFixable(FieldDeclarationSyntax field) =>
		field.Modifiers.All(static modifier => IsAccessibilityKeyword(modifier) || modifier.Kind() is SyntaxKind.StaticKeyword or SyntaxKind.ReadOnlyKeyword);

	/// <summary>
	/// Adds the missing 'static' and 'readonly' modifiers after the accessibility, which is where C# style puts them. Call it only for a field that <see cref="IsStaticReadonlyFieldFixable"/> accepts.
	/// </summary>
	public static FieldDeclarationSyntax AddStaticReadonly(FieldDeclarationSyntax field)
	{
		var modifiers = field.Modifiers;
		var firstToken = modifiers.Count > 0 ? modifiers[0] : field.Declaration.Type.GetFirstToken();
		var accessibilityTokens = modifiers.Where(static modifier => IsAccessibilityKeyword(modifier)).ToList();
		var staticToken = modifiers.FirstOrDefault(static modifier => modifier.IsKind(SyntaxKind.StaticKeyword));
		var readOnlyToken = modifiers.FirstOrDefault(static modifier => modifier.IsKind(SyntaxKind.ReadOnlyKeyword));

		var orderedModifiers = new List<SyntaxToken>(accessibilityTokens)
		{
			staticToken.IsKind(SyntaxKind.None) ? Token(TriviaList(), SyntaxKind.StaticKeyword, TriviaList(Space)) : staticToken,
			readOnlyToken.IsKind(SyntaxKind.None) ? Token(TriviaList(), SyntaxKind.ReadOnlyKeyword, TriviaList(Space)) : readOnlyToken,
		};

		// The first token of a declaration carries its indentation and comments, which stay on whichever modifier is now first.
		orderedModifiers[0] = orderedModifiers[0].WithLeadingTrivia(firstToken.LeadingTrivia);
		for (var index = 1; index < orderedModifiers.Count; index++)
		{
			orderedModifiers[index] = orderedModifiers[index].WithLeadingTrivia(TriviaList());
		}

		var fieldWithTrimmedType = modifiers.Count > 0 ? field : field.ReplaceToken(firstToken, firstToken.WithLeadingTrivia(TriviaList()));
		return fieldWithTrimmedType.WithModifiers(TokenList(orderedModifiers));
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

	public static TMember RemoveModifier<TMember>(TMember member, SyntaxKind kind)
		where TMember : MemberDeclarationSyntax
	{
		var index = member.Modifiers.IndexOf(kind);
		if (index < 0)
		{
			return member;
		}

		// The first token of a declaration carries its indentation and comments, and a comment after the modifier belongs to the code that follows it, so both move to the token that comes next.
		var removedToken = member.Modifiers[index];
		var nextToken = removedToken.GetNextToken();
		var keptLeadingTrivia = index is 0 ? removedToken.LeadingTrivia : TriviaList();
		var keptTrailingTrivia = TriviaList(removedToken.TrailingTrivia.SkipWhile(static trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia)));
		var memberWithMovedTrivia = member.ReplaceToken(nextToken, nextToken.WithLeadingTrivia(keptLeadingTrivia.AddRange(keptTrailingTrivia).AddRange(nextToken.LeadingTrivia)));
		return (TMember)memberWithMovedTrivia.WithModifiers(memberWithMovedTrivia.Modifiers.RemoveAt(index));
	}

	/// <summary>
	/// Replaces the accessibility keywords of a property with the ones for <paramref name="accessibility"/>, or adds them first when it has none. Accessor modifiers are not touched.
	/// </summary>
	public static PropertyDeclarationSyntax SetAccessibility(PropertyDeclarationSyntax property, Accessibility accessibility) =>
		property.Modifiers.Count is 0 ? property : SetAccessibilityOfMember(property, accessibility);

	/// <summary>
	/// Replaces the accessibility keywords of a member (a type, field or method) with the ones for <paramref name="accessibility"/>, or adds them first when it has none, as an enum has by default.
	/// </summary>
	public static TMember SetAccessibility<TMember>(TMember memberDeclaration, Accessibility accessibility)
		where TMember : MemberDeclarationSyntax =>
		SetAccessibilityOfMember(memberDeclaration, accessibility);

	static TMember SetAccessibilityOfMember<TMember>(TMember member, Accessibility accessibility)
		where TMember : MemberDeclarationSyntax
	{
		var modifiers = member.Modifiers;
		var accessibilityKinds = GetAccessibilityKeywordKinds(accessibility);
		var firstAccessibilityIndex = -1;
		var lastAccessibilityIndex = -1;
		for (var index = 0; index < modifiers.Count; index++)
		{
			if (IsAccessibilityKeyword(modifiers[index]))
			{
				firstAccessibilityIndex = firstAccessibilityIndex < 0 ? index : firstAccessibilityIndex;
				lastAccessibilityIndex = index;
			}
		}

		if (modifiers.Count is 0)
		{
			var tokenAfterAttributeLists = GetFirstTokenAfterAttributeLists(member, member.AttributeLists);
			var keywordTokens = CreateKeywordTokens(accessibilityKinds, tokenAfterAttributeLists.LeadingTrivia, TriviaList(Space));
			var memberWithTrimmedNextToken = member.ReplaceToken(tokenAfterAttributeLists, tokenAfterAttributeLists.WithLeadingTrivia(TriviaList()));
			return (TMember)memberWithTrimmedNextToken.WithModifiers(TokenList(keywordTokens));
		}

		var leadingTrivia = firstAccessibilityIndex >= 0 ? modifiers[firstAccessibilityIndex].LeadingTrivia : modifiers[0].LeadingTrivia;
		var trailingTrivia = firstAccessibilityIndex >= 0 ? modifiers[lastAccessibilityIndex].TrailingTrivia : TriviaList(Space);
		var accessibilityTokens = CreateKeywordTokens(accessibilityKinds, leadingTrivia, trailingTrivia);

		var editedModifiers = new List<SyntaxToken>(modifiers.Count + accessibilityTokens.Count);
		var insertAt = firstAccessibilityIndex >= 0 ? firstAccessibilityIndex : 0;
		for (var index = 0; index < modifiers.Count; index++)
		{
			if (index == insertAt)
			{
				editedModifiers.AddRange(accessibilityTokens);
			}

			if (IsAccessibilityKeyword(modifiers[index]))
			{
				continue;
			}

			// The indentation moved to the new first keyword.
			editedModifiers.Add(firstAccessibilityIndex < 0 && index is 0 ? modifiers[index].WithLeadingTrivia(TriviaList()) : modifiers[index]);
		}

		return (TMember)member.WithModifiers(TokenList(editedModifiers));
	}

	static List<SyntaxToken> CreateKeywordTokens(SyntaxKind[] kinds, SyntaxTriviaList leadingTrivia, SyntaxTriviaList trailingTrivia)
	{
		var tokens = new List<SyntaxToken>(kinds.Length);
		for (var index = 0; index < kinds.Length; index++)
		{
			var isFirst = index is 0;
			var isLast = index == kinds.Length - 1;
			tokens.Add(Token(isFirst ? leadingTrivia : TriviaList(), kinds[index], isLast ? trailingTrivia : TriviaList(Space)));
		}

		return tokens;
	}

	static SyntaxKind[] GetAccessibilityKeywordKinds(Accessibility accessibility) => accessibility switch
	{
		Accessibility.Public => [SyntaxKind.PublicKeyword],
		Accessibility.Internal => [SyntaxKind.InternalKeyword],
		Accessibility.ProtectedOrInternal => [SyntaxKind.ProtectedKeyword, SyntaxKind.InternalKeyword],
		Accessibility.Protected => [SyntaxKind.ProtectedKeyword],
		Accessibility.ProtectedAndInternal => [SyntaxKind.PrivateKeyword, SyntaxKind.ProtectedKeyword],
		_ => [SyntaxKind.PrivateKeyword]
	};

	static bool IsAccessibilityKeyword(SyntaxToken modifier) =>
		modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.InternalKeyword;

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