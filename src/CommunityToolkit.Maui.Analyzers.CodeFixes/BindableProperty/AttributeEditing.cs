using Microsoft.CodeAnalysis;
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