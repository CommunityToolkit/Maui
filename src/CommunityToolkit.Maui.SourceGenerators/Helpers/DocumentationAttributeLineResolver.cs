using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// An attribute list that starts a line in an *XmlDocumentation setting is copied onto the generated member, and the generated file repeats none of the user's non-global using directives.
/// So each name the list uses that only those directives provide is written fully qualified, and a name no spelling can reach is reported and its list left out.
/// </summary>
static class DocumentationAttributeLineResolver
{
	const string attributeSuffix = "Attribute";

	public static ImmutableArray<string> OptionNames { get; } = ["GetterMethodXmlDocumentation", "SetterMethodXmlDocumentation", "BindablePropertyXmlDocumentation"];

	public static string QualifyNames(string attributeList, SemanticModel semanticModel, AttributeData attributeData, INamedTypeSymbol hostType, string optionName, ImmutableArray<DiagnosticInfo>.Builder? diagnostics, CancellationToken cancellationToken)
	{
		try
		{
			var attributeSyntax = attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken) as AttributeSyntax;
			var lookupPosition = CallbackMethodResolver.GetLookupPosition(attributeSyntax);
			if (SyntaxFactory.ParseMemberDeclaration(attributeList + "\nvoid M();") is not MethodDeclarationSyntax method || method.ContainsDiagnostics || method.AttributeLists.Count is 0)
			{
				return attributeList;
			}

			var replacements = new List<(int Start, int End, string Text)>();
			foreach (var attribute in method.AttributeLists.SelectMany(static list => list.Attributes))
			{
				if (!TryAddNameReplacement(semanticModel, hostType, lookupPosition, attribute, replacements, out var unreachableName, cancellationToken)
					|| !TryAddArgumentReplacements(semanticModel, hostType, lookupPosition, attribute, replacements, out unreachableName, cancellationToken))
				{
					ReportUnreachableName(diagnostics, attributeSyntax, optionName, unreachableName);
					return string.Empty;
				}
			}

			var qualifiedLine = attributeList;
			foreach (var (start, end, text) in replacements.OrderByDescending(static replacement => replacement.Start))
			{
				qualifiedLine = string.Concat(qualifiedLine.Substring(0, start), text, qualifiedLine.Substring(end));
			}

			return qualifiedLine;
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// Roslyn throws when it binds some expressions speculatively; the line then stays as written, like 17.0.0.
			return attributeList;
		}
	}

	static bool TryAddNameReplacement(SemanticModel semanticModel, INamedTypeSymbol hostType, int lookupPosition, AttributeSyntax attribute, List<(int Start, int End, string Text)> replacements, out string unreachableName, CancellationToken cancellationToken)
	{
		unreachableName = attribute.Name.ToString();
		if (GetFirstName(attribute.Name) is not IdentifierNameSyntax firstName)
		{
			return true;
		}

		var isWholeName = firstName == attribute.Name;
		var candidates = isWholeName ? new[] { firstName.Identifier.ValueText, firstName.Identifier.ValueText + attributeSuffix } : [firstName.Identifier.ValueText];
		foreach (var candidate in candidates)
		{
			var candidateName = SyntaxFactory.ParseName(candidate);
			if (candidateName is not IdentifierNameSyntax candidateIdentifier)
			{
				continue;
			}

			var alias = semanticModel.GetSpeculativeAliasInfo(lookupPosition, candidateIdentifier, SpeculativeBindingOption.BindAsTypeOrNamespace);
			var symbol = alias?.Target ?? semanticModel.GetSpeculativeSymbolInfo(lookupPosition, candidateIdentifier, SpeculativeBindingOption.BindAsTypeOrNamespace).Symbol;
			// C# attribute lookup skips a visible type that is not an attribute and binds the suffixed name instead.
			if (symbol is null || (isWholeName && !IsAttributeType(semanticModel.Compilation, symbol)))
			{
				continue;
			}

			if (!TryQualify(semanticModel, hostType, symbol, isNonGlobalAlias: alias is not null && !CallbackMethodResolver.IsGlobalAlias(alias, cancellationToken), cancellationToken, out var qualifiedName))
			{
				return false;
			}

			AddReplacementWhenQualified(replacements, firstName, qualifiedName);
			return true;
		}

		return true;
	}

	static bool IsAttributeType(Compilation compilation, ISymbol symbol)
	{
		var attributeBaseType = compilation.GetTypeByMetadataName("System.Attribute");
		for (var current = (symbol as INamedTypeSymbol)?.BaseType; current is not null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current, attributeBaseType))
			{
				return true;
			}
		}

		return false;
	}

	static bool TryQualify(SemanticModel semanticModel, INamedTypeSymbol hostType, ISymbol symbol, bool isNonGlobalAlias, CancellationToken cancellationToken, out string? qualifiedName)
	{
		qualifiedName = null;
		if (symbol is INamespaceSymbol && !isNonGlobalAlias)
		{
			return true;
		}

		if (symbol is INamedTypeSymbol type && GeneratedTypeNames.FindFileLocalType(type) is not null)
		{
			return false;
		}

		if (symbol is ITypeParameterSymbol || (!isNonGlobalAlias && CallbackMethodResolver.IsVisibleToGeneratedCode(semanticModel.Compilation, symbol, hostType, cancellationToken)))
		{
			return true;
		}

		qualifiedName = symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
		return true;
	}

	static void AddReplacementWhenQualified(List<(int Start, int End, string Text)> replacements, SyntaxNode node, string? qualifiedName)
	{
		if (qualifiedName is not null)
		{
			replacements.Add((node.SpanStart, node.Span.End, qualifiedName));
		}
	}

	static bool TryAddArgumentReplacements(SemanticModel semanticModel, INamedTypeSymbol hostType, int lookupPosition, AttributeSyntax attribute, List<(int Start, int End, string Text)> replacements, out string unreachableName, CancellationToken cancellationToken)
	{
		unreachableName = string.Empty;
		foreach (var argument in attribute.ArgumentList?.Arguments ?? default)
		{
			var expressionText = argument.Expression.ToString();
			var qualifiedExpression = CallbackMethodResolver.QualifyNamesInExpression(semanticModel, hostType, lookupPosition, expressionText, cancellationToken);
			if (qualifiedExpression is null)
			{
				unreachableName = expressionText;
				return false;
			}

			if (!string.Equals(qualifiedExpression, expressionText, StringComparison.Ordinal))
			{
				replacements.Add((argument.Expression.SpanStart, argument.Expression.Span.End, qualifiedExpression));
			}
		}

		return true;
	}

	static NameSyntax? GetFirstName(NameSyntax name) => name switch
	{
		QualifiedNameSyntax qualifiedName => GetFirstName(qualifiedName.Left),
		IdentifierNameSyntax => name,
		_ => null,
	};

	static void ReportUnreachableName(ImmutableArray<DiagnosticInfo>.Builder? diagnostics, AttributeSyntax? attributeSyntax, string optionName, string unreachableName)
	{
		if (diagnostics is null)
		{
			return;
		}

		var optionArgument = attributeSyntax?.ArgumentList?.Arguments.FirstOrDefault(argument => argument.NameEquals?.Name.Identifier.ValueText == optionName);
		diagnostics.Add(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.DocumentationAttributeLineNameIsUnreachable, optionArgument?.GetLocation() ?? attributeSyntax?.GetLocation(), optionName, unreachableName));
	}
}