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
				// Bound as a whole, each name means what C# makes of it there: a host property named like its type, a named argument and the "Attribute" suffix need no rules of their own.
				if (!semanticModel.TryGetSpeculativeSemanticModel(lookupPosition, attribute, out var attributeModel))
				{
					return attributeList;
				}

				foreach (var name in attribute.DescendantNodes().OfType<SimpleNameSyntax>())
				{
					if (!TryMakeNameReachable(attributeModel, name, hostType, replacements, cancellationToken))
					{
						ReportUnreachableName(diagnostics, attributeSyntax, optionName, name.ToString());
						return string.Empty;
					}
				}

				AddParenthesesAroundQualifiedInterpolations(attribute, replacements);
			}

			var qualifiedLine = attributeList;
			foreach (var (start, end, text) in replacements.OrderByDescending(static replacement => replacement.Start).ThenByDescending(static replacement => replacement.End))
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

	// Returns false when no spelling of the name can reach what it means from the generated file.
	static bool TryMakeNameReachable(SemanticModel attributeModel, SimpleNameSyntax name, INamedTypeSymbol hostType, List<(int Start, int End, string Text)> replacements, CancellationToken cancellationToken)
	{
		var alias = name is IdentifierNameSyntax identifierName ? attributeModel.GetAliasInfo(identifierName, cancellationToken) : null;
		if (IsFoundThroughItsReceiver(name) || (alias is not null && CallbackMethodResolver.IsGlobalAlias(alias, cancellationToken)))
		{
			return true;
		}

		// The value of nameof(alias) is the name of the alias, not the name of what it stands for.
		if (alias is not null && name.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax nameofCall })
		{
			replacements.Add((nameofCall.SpanStart, nameofCall.Span.End, SymbolDisplay.FormatLiteral(alias.Name, quote: true)));
			return true;
		}

		var symbolInfo = attributeModel.GetSymbolInfo(name, cancellationToken);

		// A file-scoped and a global using can both provide the name; the generated file sees only the global one, so the name is left as written.
		if (symbolInfo.CandidateReason is CandidateReason.Ambiguous)
		{
			return true;
		}

		var symbol = alias?.Target ?? symbolInfo.Symbol ?? symbolInfo.CandidateSymbols.FirstOrDefault();
		symbol = symbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor ? constructor.ContainingType : symbol;

		// No other file can name a file-local type, or use an extern alias of this file.
		if (GeneratedTypeNames.FindFileLocalType(symbol as INamedTypeSymbol ?? symbol?.ContainingType) is not null || symbol is INamespaceSymbol { IsGlobalNamespace: true })
		{
			return false;
		}

		if (alias is not null)
		{
			replacements.Add(name.Parent is AliasQualifiedNameSyntax aliasQualifiedName
				? (name.SpanStart, aliasQualifiedName.ColonColonToken.Span.End, $"{GetFullName(alias.Target)}.")
				: (name.SpanStart, name.Span.End, GetFullName(alias.Target)));
			return true;
		}

		if (symbol is INamedTypeSymbol or { IsStatic: true, ContainingType: not null }
			&& !CallbackMethodResolver.IsVisibleToGeneratedCode(attributeModel.Compilation, symbol, hostType, cancellationToken))
		{
			replacements.Add((name.Identifier.SpanStart, name.Identifier.Span.End, GetFullNameWithoutTypeArguments(symbol)));
		}

		return true;
	}

	static bool IsFoundThroughItsReceiver(SimpleNameSyntax name) => name.Parent switch
	{
		MemberAccessExpressionSyntax memberAccess => memberAccess.Name == name,
		QualifiedNameSyntax qualifiedName => qualifiedName.Right == name,
		AliasQualifiedNameSyntax aliasQualifiedName => aliasQualifiedName.Name == name,
		_ => false,
	};

	static string GetFullName(ISymbol symbol) => symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

	static string GetFullNameWithoutTypeArguments(ISymbol symbol)
	{
		var container = symbol.ContainingType ?? (ISymbol)symbol.ContainingNamespace;
		return container is INamespaceSymbol { IsGlobalNamespace: true }
			? $"global::{GeneratedTypeNames.EscapeIdentifier(symbol.Name)}"
			: $"{GetFullName(container)}.{GeneratedTypeNames.EscapeIdentifier(symbol.Name)}";
	}

	// Without the parentheses, the colons of a "global::" inside an interpolation would start its format.
	static void AddParenthesesAroundQualifiedInterpolations(AttributeSyntax attribute, List<(int Start, int End, string Text)> replacements)
	{
		foreach (var value in attribute.DescendantNodes().OfType<InterpolationSyntax>().Select(static interpolation => interpolation.Expression))
		{
			if (replacements.Any(replacement => replacement.Start >= value.SpanStart && replacement.End <= value.Span.End))
			{
				replacements.Add((value.SpanStart, value.SpanStart, "("));
				replacements.Add((value.Span.End, value.Span.End, ")"));
			}
		}
	}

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