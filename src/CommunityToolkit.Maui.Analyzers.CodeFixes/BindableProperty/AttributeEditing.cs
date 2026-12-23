using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

static class AttributeEditing
{
	public static bool TryRemoveNamedArgument(AttributeSyntax attribute, string argumentName, [NotNullWhen(true)] out AttributeSyntax? editedAttribute)
	{
		editedAttribute = null;
		if (attribute.ArgumentList is not AttributeArgumentListSyntax argumentList)
		{
			return false;
		}

		var arguments = argumentList.Arguments;
		var index = IndexOfNamedArgument(arguments, argumentName);
		if (index < 0)
		{
			return false;
		}

		if (arguments.Count is 1)
		{
			editedAttribute = attribute.WithArgumentList(null).WithTrailingTrivia(argumentList.GetTrailingTrivia());
			return true;
		}

		// The new first argument would keep the indentation of its own line, so it takes the removed argument's leading trivia.
		var remainingArguments = index is 0
			? arguments.Replace(arguments[1], arguments[1].WithLeadingTrivia(arguments[0].GetLeadingTrivia())).RemoveAt(0)
			: arguments.RemoveAt(index);

		editedAttribute = attribute.WithArgumentList(argumentList.WithArguments(remainingArguments));
		return true;
	}

	/// <summary>
	/// Removes one attribute, and its list when it is the only one in it. Comments around a removed list move to the token that follows it.
	/// </summary>
	public static TMember RemoveAttribute<TMember>(TMember member, int attributeListIndex, int attributeIndex)
		where TMember : MemberDeclarationSyntax
	{
		var attributeLists = member.AttributeLists;
		if (attributeListIndex < 0 || attributeListIndex >= attributeLists.Count || attributeIndex < 0 || attributeIndex >= attributeLists[attributeListIndex].Attributes.Count)
		{
			return member;
		}

		var attributeList = attributeLists[attributeListIndex];
		if (attributeList.Attributes.Count > 1)
		{
			return (TMember)member.WithAttributeLists(attributeLists.Replace(attributeList, attributeList.WithAttributes(attributeList.Attributes.RemoveAt(attributeIndex))));
		}

		var memberWithoutList = (TMember)member.WithAttributeLists(attributeLists.RemoveAt(attributeListIndex));
		var tokenAfterList = GetFirstTokenAfterRemovedList(memberWithoutList, attributeListIndex);

		var mergedLeadingTrivia = MergeLeadingTrivia(attributeList.GetLeadingTrivia(), attributeList.GetTrailingTrivia(), tokenAfterList.LeadingTrivia);
		return memberWithoutList.ReplaceToken(tokenAfterList, tokenAfterList.WithLeadingTrivia(mergedLeadingTrivia));
	}

	/// <summary>
	/// Sets the named argument to <paramref name="value"/>, replacing the value of an existing one in place or appending a new one.
	/// </summary>
	public static AttributeSyntax SetNamedArgument(AttributeSyntax attribute, string argumentName, ExpressionSyntax value)
	{
		if (attribute.ArgumentList is not AttributeArgumentListSyntax argumentList)
		{
			return attribute;
		}

		var arguments = argumentList.Arguments;
		var index = IndexOfNamedArgument(arguments, argumentName);
		if (index >= 0)
		{
			var existing = arguments[index];
			return attribute.WithArgumentList(argumentList.WithArguments(arguments.Replace(existing, existing.WithExpression(value.WithTriviaFrom(existing.Expression)))));
		}

		// Tokens get explicit trivia, because elastic trivia would make the code action reformat the user's indentation.
		var nameEquals = SyntaxFactory.NameEquals(SyntaxFactory.IdentifierName(SyntaxFactory.Identifier(SyntaxFactory.TriviaList(), argumentName, SyntaxFactory.TriviaList(SyntaxFactory.Space))))
			.WithEqualsToken(SyntaxFactory.Token(SyntaxFactory.TriviaList(), SyntaxKind.EqualsToken, SyntaxFactory.TriviaList(SyntaxFactory.Space)));
		var newArgument = SyntaxFactory.AttributeArgument(nameEquals, nameColon: null, value.WithoutTrivia());
		if (arguments.Count is 0)
		{
			return attribute.WithArgumentList(argumentList.WithArguments(arguments.Add(newArgument)));
		}

		// Arguments that sit one per line keep that layout, and the new one takes the indentation of the last.
		var lastArgument = arguments[arguments.Count - 1];
		var tokenBeforeLastArgument = lastArgument.GetFirstToken().GetPreviousToken();
		var isEachArgumentOnItsOwnLine = tokenBeforeLastArgument.TrailingTrivia.Any(SyntaxKind.EndOfLineTrivia);
		var separator = isEachArgumentOnItsOwnLine
			? SyntaxFactory.Token(SyntaxFactory.TriviaList(), SyntaxKind.CommaToken, SyntaxFactory.TriviaList(tokenBeforeLastArgument.TrailingTrivia.Where(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia))))
			: SyntaxFactory.Token(SyntaxFactory.TriviaList(), SyntaxKind.CommaToken, SyntaxFactory.TriviaList(SyntaxFactory.Space));
		var nodesAndTokens = arguments.GetWithSeparators().Add(separator).Add(newArgument.WithLeadingTrivia(isEachArgumentOnItsOwnLine ? lastArgument.GetLeadingTrivia() : SyntaxFactory.TriviaList()));
		return attribute.WithArgumentList(argumentList.WithArguments(SyntaxFactory.SeparatedList<AttributeArgumentSyntax>(nodesAndTokens)));
	}

	static SyntaxToken GetFirstTokenAfterRemovedList(MemberDeclarationSyntax memberWithoutList, int removedListIndex)
	{
		var attributeLists = memberWithoutList.AttributeLists;
		if (attributeLists.Count > removedListIndex)
		{
			return attributeLists[removedListIndex].GetFirstToken();
		}

		return attributeLists.Count > 0 ? attributeLists.Last().GetLastToken().GetNextToken() : memberWithoutList.GetFirstToken();
	}

	static SyntaxTriviaList MergeLeadingTrivia(SyntaxTriviaList removedLeadingTrivia, SyntaxTriviaList removedTrailingTrivia, SyntaxTriviaList followingLeadingTrivia)
	{
		var keptTrailingTrivia = removedTrailingTrivia.Any(static trivia => IsComment(trivia))
			? SyntaxFactory.TriviaList(removedTrailingTrivia.SkipWhile(static trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia)))
			: SyntaxFactory.TriviaList();
		var hasFollowingComment = followingLeadingTrivia.Any(static trivia => IsComment(trivia));

		if (keptTrailingTrivia.Count is 0 && !hasFollowingComment)
		{
			return removedLeadingTrivia;
		}

		// The following token brings its own indentation, so the removed list's indentation must not be doubled.
		var leadingTriviaWithoutIndentation = keptTrailingTrivia.Count is 0 && removedLeadingTrivia.Count > 0 && removedLeadingTrivia.Last().IsKind(SyntaxKind.WhitespaceTrivia)
			? SyntaxFactory.TriviaList(removedLeadingTrivia.Take(removedLeadingTrivia.Count - 1))
			: removedLeadingTrivia;
		return leadingTriviaWithoutIndentation.AddRange(keptTrailingTrivia).AddRange(followingLeadingTrivia);
	}

	static bool IsComment(SyntaxTrivia trivia) =>
		trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia;

	static int IndexOfNamedArgument(SeparatedSyntaxList<AttributeArgumentSyntax> arguments, string argumentName)
	{
		for (var index = 0; index < arguments.Count; index++)
		{
			if (arguments[index].NameEquals is NameEqualsSyntax nameEquals && string.Equals(nameEquals.Name.Identifier.ValueText, argumentName, StringComparison.Ordinal))
			{
				return index;
			}
		}

		return -1;
	}
}