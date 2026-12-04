using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

static class AttributeEditing
{
	public static bool TryRemoveNamedArgument(AttributeSyntax attribute, string argumentName, out AttributeSyntax editedAttribute)
	{
		editedAttribute = attribute;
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
	public static PropertyDeclarationSyntax RemoveAttribute(PropertyDeclarationSyntax property, int attributeListIndex, int attributeIndex)
	{
		var attributeLists = property.AttributeLists;
		if (attributeListIndex < 0 || attributeListIndex >= attributeLists.Count || attributeIndex < 0 || attributeIndex >= attributeLists[attributeListIndex].Attributes.Count)
		{
			return property;
		}

		var attributeList = attributeLists[attributeListIndex];
		if (attributeList.Attributes.Count > 1)
		{
			return property.WithAttributeLists(attributeLists.Replace(attributeList, attributeList.WithAttributes(attributeList.Attributes.RemoveAt(attributeIndex))));
		}

		var propertyWithoutList = property.WithAttributeLists(attributeLists.RemoveAt(attributeListIndex));
		var tokenAfterList = propertyWithoutList.AttributeLists.Count > attributeListIndex
			? propertyWithoutList.AttributeLists[attributeListIndex].GetFirstToken()
			: propertyWithoutList.Modifiers.Count > 0 ? propertyWithoutList.Modifiers[0] : propertyWithoutList.Type.GetFirstToken();

		var mergedLeadingTrivia = MergeLeadingTrivia(attributeList.GetLeadingTrivia(), attributeList.GetTrailingTrivia(), tokenAfterList.LeadingTrivia);
		return propertyWithoutList.ReplaceToken(tokenAfterList, tokenAfterList.WithLeadingTrivia(mergedLeadingTrivia));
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