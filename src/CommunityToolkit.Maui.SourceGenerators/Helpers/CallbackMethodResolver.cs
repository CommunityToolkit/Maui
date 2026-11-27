using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// Checks the callback names of [BindableProperty] and [AttachedBindableProperty] against the declaring type with C# rules, so a mistake is reported on the user's attribute instead of inside the generated file.
/// </summary>
static class CallbackMethodResolver
{
	const string bindablePropertyMetadataName = "Microsoft.Maui.Controls.BindableProperty";

	static readonly CallbackKind[] callbackKinds =
	[
		new("ValidateValueMethodName", "ValidateValueDelegate", "bool (BindableObject bindable, object value)"),
		new("PropertyChangedMethodName", "BindingPropertyChangedDelegate", "void (BindableObject bindable, object oldValue, object newValue)"),
		new("PropertyChangingMethodName", "BindingPropertyChangingDelegate", "void (BindableObject bindable, object oldValue, object newValue)"),
		new("CoerceValueMethodName", "CoerceValueDelegate", "object (BindableObject bindable, object value)"),
		new("DefaultValueCreatorMethodName", "CreateDefaultValueDelegate", "object (BindableObject bindable)"),
	];

	public static CallbackResolution ResolveAll(SemanticModel semanticModel, AttributeData attributeData, string declaringTypeName, CancellationToken cancellationToken)
	{
		var attributeSyntax = attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken) as AttributeSyntax;
		var lookupPosition = GetLookupPosition(attributeSyntax);
		var expressions = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
		var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();

		foreach (var callbackKind in callbackKinds)
		{
			var (expression, diagnostic) = Resolve(semanticModel, attributeData, attributeSyntax, lookupPosition, callbackKind, declaringTypeName, cancellationToken);
			expressions[callbackKind.ArgumentName] = expression;
			if (diagnostic is not null)
			{
				diagnostics.Add(diagnostic);
			}
		}

		return new CallbackResolution(expressions.ToImmutable(), diagnostics.ToImmutable());
	}

	static (string Expression, DiagnosticInfo? Diagnostic) Resolve(SemanticModel semanticModel, AttributeData attributeData, AttributeSyntax? attributeSyntax, int lookupPosition, CallbackKind callbackKind, string declaringTypeName, CancellationToken cancellationToken)
	{
		var namedArgument = attributeData.NamedArguments.FirstOrDefault(argument => argument.Key == callbackKind.ArgumentName).Value;
		if (namedArgument.Value is not string name)
		{
			return ("null", null);
		}

		// A dotted string such as "Other.Callback" is pasted into the generated code as written, which C# resolves from the generated file's own scope.
		if (name.Contains('.'))
		{
			return (name, null);
		}

		var argumentSyntax = attributeSyntax?.ArgumentList?.Arguments.FirstOrDefault(argument => argument.NameEquals?.Name.Identifier.ValueText == callbackKind.ArgumentName);
		var argumentLocation = argumentSyntax?.GetLocation();
		var argumentDisplayName = callbackKind.ArgumentName;

		var (candidateSymbols, qualifiedName) = FindCandidates(semanticModel, argumentSyntax, lookupPosition, name, cancellationToken);
		var expression = qualifiedName ?? name;

		if (candidateSymbols.Length is 0)
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, argumentDisplayName, name, declaringTypeName));
		}

		if (!candidateSymbols.Any(static symbol => symbol.IsStatic))
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic, argumentLocation, argumentDisplayName, name, declaringTypeName));
		}

		var delegateType = semanticModel.Compilation.GetTypeByMetadataName($"{bindablePropertyMetadataName}+{callbackKind.DelegateTypeName}");
		if (delegateType is not null && !CanConvert(semanticModel, lookupPosition, expression, delegateType))
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch, argumentLocation, argumentDisplayName, name, callbackKind.DelegateTypeName, callbackKind.SignatureText));
		}

		return (expression, null);
	}

	static (ImmutableArray<ISymbol> Candidates, string? QualifiedName) FindCandidates(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, int lookupPosition, string name, CancellationToken cancellationToken)
	{
		if (argumentSyntax is not null && TryGetQualifiedNameofOperand(argumentSyntax.Expression, out var qualifiedOperand))
		{
			// nameof(Other.M) evaluates to just "M"; the generated file has no using directives, so the callback is called through its fully qualified declaring type.
			var symbolInfo = semanticModel.GetSymbolInfo(qualifiedOperand, cancellationToken);
			var qualifiedCandidates = (symbolInfo.Symbol is null ? symbolInfo.CandidateSymbols : [symbolInfo.Symbol]).Where(IsCallbackCandidate).ToImmutableArray();
			var containingType = qualifiedCandidates.Length is 0 ? null : qualifiedCandidates[0].ContainingType;

			return containingType is null
				? (qualifiedCandidates, null)
				: (qualifiedCandidates, $"{containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{name}");
		}

		if (!SyntaxFacts.IsValidIdentifier(name))
		{
			return (ImmutableArray<ISymbol>.Empty, null);
		}

		return (semanticModel.LookupSymbols(lookupPosition, name: name, includeReducedExtensionMethods: false).Where(IsCallbackCandidate).ToImmutableArray(), null);
	}

	static bool TryGetQualifiedNameofOperand(ExpressionSyntax expression, out MemberAccessExpressionSyntax qualifiedOperand)
	{
		if (expression is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" }, ArgumentList.Arguments: [{ Expression: MemberAccessExpressionSyntax memberAccess }] })
		{
			qualifiedOperand = memberAccess;
			return true;
		}

		qualifiedOperand = null!;
		return false;
	}

	static bool IsCallbackCandidate(ISymbol symbol) => symbol is IMethodSymbol { MethodKind: MethodKind.Ordinary } or IFieldSymbol or IPropertySymbol;

	static bool CanConvert(SemanticModel semanticModel, int lookupPosition, string expression, INamedTypeSymbol delegateType)
	{
		var parsedExpression = SyntaxFactory.ParseExpression(expression);
		return semanticModel.ClassifyConversion(lookupPosition, parsedExpression, delegateType).Exists;
	}

	// The generated partial class is nested in the same type body as the user's code, so a position inside that body sees the same members the generated call will see.
	static int GetLookupPosition(AttributeSyntax? attributeSyntax)
	{
		var typeDeclaration = attributeSyntax?.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
		return typeDeclaration is null ? attributeSyntax?.SpanStart ?? 0 : typeDeclaration.OpenBraceToken.Span.End;
	}

	readonly record struct CallbackKind(string ArgumentName, string DelegateTypeName, string SignatureText);
}

public sealed record CallbackResolution(ImmutableDictionary<string, string> Expressions, ImmutableArray<DiagnosticInfo> Diagnostics)
{
	public string GetExpression(string argumentName) => Expressions[argumentName];
}