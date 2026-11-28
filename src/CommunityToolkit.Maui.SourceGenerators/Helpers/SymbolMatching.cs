using Microsoft.CodeAnalysis;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

static class SymbolMatching
{
	public const string BindablePropertyAttributeMetadataName = "CommunityToolkit.Maui.BindablePropertyAttribute";
	public const string AttachedBindablePropertyAttributeMetadataName = "CommunityToolkit.Maui.AttachedBindablePropertyAttribute`1";

	public static bool IsNamedType(ITypeSymbol? type, string fullMetadataName)
	{
		if (type is not INamedTypeSymbol { ContainingType: null } namedType)
		{
			return false;
		}

		var lastDotIndex = fullMetadataName.LastIndexOf('.');
		var metadataName = fullMetadataName.Substring(lastDotIndex + 1);
		return namedType.MetadataName.Equals(metadataName, StringComparison.Ordinal)
			&& IsNamespaceChainOf(namedType.ContainingNamespace, fullMetadataName, lastDotIndex);
	}

	public static bool HasAttribute(ISymbol symbol, string fullMetadataName) =>
		symbol.GetAttributes().Any(attribute => IsAttribute(attribute, fullMetadataName));

	public static bool IsAttribute(AttributeData attribute, string fullMetadataName) =>
		IsNamedType(attribute.AttributeClass?.OriginalDefinition, fullMetadataName);

	// Walks from the innermost namespace outwards, so the chain must end at the global namespace and "MyApp.System" can never pass for "System".
	static bool IsNamespaceChainOf(INamespaceSymbol? @namespace, string fullMetadataName, int namespaceLength)
	{
		var remainingLength = namespaceLength;
		for (var current = @namespace; current is not null && !current.IsGlobalNamespace; current = current.ContainingNamespace)
		{
			if (remainingLength <= 0)
			{
				return false;
			}

			var segmentStart = fullMetadataName.LastIndexOf('.', remainingLength - 1, remainingLength) + 1;
			var segmentLength = remainingLength - segmentStart;
			if (segmentLength != current.Name.Length || string.CompareOrdinal(fullMetadataName, segmentStart, current.Name, 0, segmentLength) != 0)
			{
				return false;
			}

			remainingLength = segmentStart - 1;
		}

		return remainingLength < 0;
	}
}