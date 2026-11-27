using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

static class AttributeExtensions
{
	// Matches BindableProperty.CreateReadOnly and CreateAttachedReadOnly, which a read-only property falls back to when no mode is given.
	public const string ReadOnlyDefaultBindingMode = "global::Microsoft.Maui.Controls.BindingMode.OneWayToSource";

	public const string WritableDefaultBindingMode = "(global::Microsoft.Maui.Controls.BindingMode)0";

	static readonly string[] forwardedAttributeNames =
	[
		"System.ObsoleteAttribute",
		"System.Diagnostics.CodeAnalysis.ExperimentalAttribute"
	];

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

	/// <summary>
	/// Rebuilds [Obsolete] and [Experimental] as source text, so the generated public field warns callers the same way its property does.
	/// </summary>
	public static string GetForwardedAttributesText(this ISymbol symbol)
	{
		var text = new StringBuilder();
		foreach (var attribute in symbol.GetAttributes())
		{
			if (attribute.AttributeClass?.ToDisplayString() is string attributeName
				&& Array.IndexOf(forwardedAttributeNames, attributeName) >= 0)
			{
				text.Append('[')
					.Append(attribute.AttributeClass.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))
					.Append(FormatArguments(attribute))
					.Append("]\n");
			}
		}

		return text.ToString();
	}

	static string FormatArguments(AttributeData attribute)
	{
		var arguments = attribute.ConstructorArguments.Select(static argument => argument.ToCSharpString())
			.Concat(attribute.NamedArguments.Select(static named => $"{named.Key} = {named.Value.ToCSharpString()}"))
			.ToList();

		return arguments.Count is 0 ? string.Empty : $"({string.Join(", ", arguments)})";
	}
}