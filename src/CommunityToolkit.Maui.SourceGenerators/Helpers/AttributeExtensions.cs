using System.Globalization;
using Microsoft.CodeAnalysis;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

static class AttributeExtensions
{
	public static TypedConstant GetAttributeValueByName(this AttributeData attribute, string name)
	{
		var x = attribute.NamedArguments.FirstOrDefault(kvp => kvp.Key == name).Value;
		return x;
	}

	public static string GetNamedTypeArgumentsAttributeValueForDefaultBindingMode(this AttributeData attribute, string name, string placeholder)
	{
		var data = attribute.NamedArguments.FirstOrDefault(kvp => kvp.Key == name).Value;

		return data.Value is null ? placeholder : FormattableString.Invariant($"({data.Type?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}){data.Value}");
	}

	public static string GetNamedMethodGroupArgumentsAttributeValueByNameAsString(this AttributeData attribute, string name)
	{
		var data = attribute.NamedArguments.FirstOrDefault(kvp => kvp.Key == name).Value;

		return data.Value?.ToString() ?? "null";
	}
}