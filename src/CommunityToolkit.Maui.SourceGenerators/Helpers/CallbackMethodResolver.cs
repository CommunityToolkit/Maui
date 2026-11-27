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

	public static CallbackResolution ResolveAll(SemanticModel semanticModel, AttributeData attributeData, string declaringTypeName, string? fileLocalHostName, CancellationToken cancellationToken)
	{
		var attributeSyntax = attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken) as AttributeSyntax;
		var lookupPosition = GetLookupPosition(attributeSyntax);
		var expressions = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
		var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();

		foreach (var callbackKind in callbackKinds)
		{
			var (expression, diagnostic) = Resolve(semanticModel, attributeData, attributeSyntax, lookupPosition, callbackKind, declaringTypeName, fileLocalHostName, cancellationToken);
			expressions[callbackKind.ArgumentName] = expression;
			if (diagnostic is not null)
			{
				diagnostics.Add(diagnostic);
			}
		}

		return new CallbackResolution(expressions.ToImmutable(), diagnostics.ToImmutable());
	}

	static (string Expression, DiagnosticInfo? Diagnostic) Resolve(SemanticModel semanticModel, AttributeData attributeData, AttributeSyntax? attributeSyntax, int lookupPosition, CallbackKind callbackKind, string declaringTypeName, string? fileLocalHostName, CancellationToken cancellationToken)
	{
		var namedArgument = attributeData.NamedArguments.FirstOrDefault(argument => argument.Key == callbackKind.ArgumentName).Value;
		if (namedArgument.Value is not string untrimmedName)
		{
			return ("null", null);
		}

		var name = untrimmedName.Trim();

		var argumentSyntax = attributeSyntax?.ArgumentList?.Arguments.FirstOrDefault(argument => argument.NameEquals?.Name.Identifier.ValueText == callbackKind.ArgumentName);
		var argumentLocation = argumentSyntax?.GetLocation();
		var argumentDisplayName = callbackKind.ArgumentName;

		var delegateType = semanticModel.Compilation.GetTypeByMetadataName($"{bindablePropertyMetadataName}+{callbackKind.DelegateTypeName}");

		if (name.Contains('.'))
		{
			return delegateType is null
				? (name, null)
				: ResolveDottedString(semanticModel, lookupPosition, name, delegateType, callbackKind, argumentLocation, argumentDisplayName, declaringTypeName);
		}

		// 17.0.0 pasted any string into the generated code, so an expression such as "OnChanged<int>" that converts to the delegate keeps working.
		if (delegateType is not null && !SyntaxFacts.IsValidIdentifier(name))
		{
			var passThroughConversion = Classify(semanticModel, lookupPosition, name, delegateType);
			if (passThroughConversion.Exists)
			{
				return ResolvePassThroughExpression(semanticModel, argumentSyntax, name, passThroughConversion.MethodSymbol, argumentLocation, argumentDisplayName, declaringTypeName, fileLocalHostName, cancellationToken);
			}
		}

		var (candidateSymbols, qualifiedName, isUnboundGenericQualifier) = FindCandidates(semanticModel, argumentSyntax, lookupPosition, name, delegateType, cancellationToken);
		var expression = qualifiedName ?? GeneratedTypeNames.EscapeIdentifier(name);

		if (isUnboundGenericQualifier)
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackTypeIsUnboundGeneric, argumentLocation, argumentDisplayName, name));
		}

		if (candidateSymbols.Length is 0)
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, argumentDisplayName, name, declaringTypeName));
		}

		var fileLocalType = FindFileLocalContainingType(candidateSymbols, qualifiedName is not null);
		if (fileLocalType is not null)
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalType.Name));
		}

		if (fileLocalHostName is not null && qualifiedName is null)
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalHostName));
		}

		if (!candidateSymbols.Any(static symbol => symbol.IsStatic))
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic, argumentLocation, argumentDisplayName, name, declaringTypeName));
		}

		if (delegateType is not null)
		{
			var conversion = Classify(semanticModel, lookupPosition, expression, delegateType);
			if (!conversion.Exists)
			{
				return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch, argumentLocation, argumentDisplayName, name, callbackKind.DelegateTypeName, callbackKind.SignatureText));
			}

			return (expression, CheckConvertedMethod(conversion.MethodSymbol, argumentLocation, argumentDisplayName, name, declaringTypeName, fileLocalHostName: null));
		}

		return (expression, null);
	}

	// The generated file repeats none of the user's using directives, so a callback imported by "using static" is called through its declaring type, and one the generated code cannot reach is reported instead.
	static (string Expression, DiagnosticInfo? Diagnostic) ResolvePassThroughExpression(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, string name, IMethodSymbol? method, Location? argumentLocation, string argumentDisplayName, string declaringTypeName, string? fileLocalHostName, CancellationToken cancellationToken)
	{
		if (method is null)
		{
			return (name, null);
		}

		var hostType = GetHostType(semanticModel, argumentSyntax, cancellationToken);
		var isReachableBySimpleName = hostType is null || IsDeclaredInHostOrItsBasesOrEnclosingTypes(method, hostType);
		if (isReachableBySimpleName)
		{
			return (name, CheckConvertedMethod(method, argumentLocation, argumentDisplayName, name, declaringTypeName, fileLocalHostName));
		}

		var fileLocalType = GeneratedTypeNames.GetFileLocalTypeInChain(method.ContainingType);
		if (fileLocalType is not null)
		{
			return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalType.Name));
		}

		var diagnostic = CheckConvertedMethod(method, argumentLocation, argumentDisplayName, name, declaringTypeName, fileLocalHostName: null);
		return (TryQualifyThroughDeclaringType(name, method, out var qualifiedExpression) ? qualifiedExpression : name, diagnostic);
	}

	static bool TryQualifyThroughDeclaringType(string name, IMethodSymbol method, out string qualifiedExpression)
	{
		var expression = SyntaxFactory.ParseExpression(name);
		while (expression is ParenthesizedExpressionSyntax parenthesizedExpression)
		{
			expression = parenthesizedExpression.Expression;
		}

		if (expression is IdentifierNameSyntax or GenericNameSyntax)
		{
			qualifiedExpression = $"{method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{expression.ToString().Trim()}";
			return true;
		}

		qualifiedExpression = name;
		return false;
	}

	// 17.0.0 pasted a dotted string as written; it is kept as written, and reported only where the generated code would not build.
	static (string Expression, DiagnosticInfo? Diagnostic) ResolveDottedString(SemanticModel semanticModel, int lookupPosition, string name, INamedTypeSymbol delegateType, CallbackKind callbackKind, Location? argumentLocation, string argumentDisplayName, string declaringTypeName)
	{
		var parsedExpression = SyntaxFactory.ParseExpression(name);
		var symbolInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, parsedExpression, SpeculativeBindingOption.BindAsExpression);
		var boundCallbacks = (symbolInfo.Symbol is null ? symbolInfo.CandidateSymbols : [symbolInfo.Symbol]).Where(IsCallbackCandidate).ToImmutableArray();

		var fileLocalType = boundCallbacks.Select(static symbol => symbol.ContainingType).Where(static type => type is not null).Select(GeneratedTypeNames.GetFileLocalTypeInChain).FirstOrDefault(static type => type is not null);
		if (fileLocalType is not null)
		{
			return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalType.Name));
		}

		var conversion = semanticModel.ClassifyConversion(lookupPosition, parsedExpression, delegateType);
		if (conversion.Exists)
		{
			// The receiver of a dotted string can be an instance (Singleton.Instance.Callback), so a non-static method is fine here.
			var diagnostic = conversion.MethodSymbol is not null && CannotBeUsedAsDelegate(conversion.MethodSymbol)
				? DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodHasNoBody, argumentLocation, argumentDisplayName, name)
				: null;
			return (name, diagnostic);
		}

		return boundCallbacks.IsEmpty
			? (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, argumentDisplayName, name, declaringTypeName))
			: (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch, argumentLocation, argumentDisplayName, name, callbackKind.DelegateTypeName, callbackKind.SignatureText));
	}

	static (ImmutableArray<ISymbol> Candidates, string? QualifiedName, bool IsUnboundGenericQualifier) FindCandidates(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, int lookupPosition, string name, INamedTypeSymbol? delegateType, CancellationToken cancellationToken)
	{
		if (argumentSyntax is not null && TryGetQualifiedNameofOperand(argumentSyntax.Expression, out var qualifiedOperand))
		{
			// nameof(Other.M) evaluates to just "M"; the generated file has no using directives, so the callback is called through its fully qualified declaring type.
			var symbolInfo = semanticModel.GetSymbolInfo(qualifiedOperand, cancellationToken);
			var qualifiedCandidates = (symbolInfo.Symbol is null ? symbolInfo.CandidateSymbols : [symbolInfo.Symbol]).Where(IsCallbackCandidate).ToImmutableArray();
			var containingType = qualifiedCandidates.Length is 0 ? null : qualifiedCandidates[0].ContainingType;

			// nameof(Other<>.M) is valid C# 14, but the unbound type argument would be pasted into the generated code as an undefined type parameter.
			var isUnboundGenericQualifier = qualifiedOperand.Expression.DescendantNodesAndSelf().OfType<OmittedTypeArgumentSyntax>().Any();

			return containingType is null
				? (qualifiedCandidates, null, isUnboundGenericQualifier)
				: (qualifiedCandidates, $"{containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(name)}", isUnboundGenericQualifier);
		}

		if (!SyntaxFacts.IsValidIdentifier(name))
		{
			return (ImmutableArray<ISymbol>.Empty, null, false);
		}

		var hostType = GetHostType(semanticModel, argumentSyntax, cancellationToken);
		var visibleCandidates = semanticModel.LookupSymbols(lookupPosition, name: name, includeReducedExtensionMethods: false)
			.Where(IsCallbackCandidate)
			.ToImmutableArray();

		var candidatesFromHost = visibleCandidates.Where(symbol => hostType is null || IsDeclaredInHostOrItsBasesOrEnclosingTypes(symbol, hostType)).ToImmutableArray();
		if (candidatesFromHost.Length > 0 || visibleCandidates.Length is 0)
		{
			return (candidatesFromHost, null, false);
		}

		// The member came from a "using static" import; the generated file does not repeat the user's using directives (a global one is visible, a file-scoped one is not), so it is called through its declaring type.
		// With several imported types sharing the name, C# picks the overload that converts to the delegate, which is not necessarily the first one listed.
		var chosenMethod = delegateType is null ? null : Classify(semanticModel, lookupPosition, name, delegateType).MethodSymbol;
		var importedContainingType = chosenMethod?.ContainingType ?? visibleCandidates[0].ContainingType;
		return (visibleCandidates, $"{importedContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(name)}", false);
	}

	static DiagnosticInfo? CheckConvertedMethod(IMethodSymbol? method, Location? argumentLocation, string argumentDisplayName, string name, string declaringTypeName, string? fileLocalHostName)
	{
		if (method is null)
		{
			return null;
		}

		if (fileLocalHostName is not null)
		{
			return DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalHostName);
		}

		// C# picks the best overload for the delegate, which can be an instance one even when another overload is static; the generated static code cannot call it.
		if (!method.IsStatic)
		{
			return DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic, argumentLocation, argumentDisplayName, name, declaringTypeName);
		}

		return CannotBeUsedAsDelegate(method)
			? DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodHasNoBody, argumentLocation, argumentDisplayName, name)
			: null;
	}

	static bool CannotBeUsedAsDelegate(IMethodSymbol method) =>
		(method.IsPartialDefinition && method.PartialImplementationPart is null)
		|| method.GetAttributes().Any(static attribute => attribute.AttributeClass is { Name: "ConditionalAttribute", ContainingNamespace: { Name: "Diagnostics", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } });

	static INamedTypeSymbol? GetHostType(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, CancellationToken cancellationToken)
	{
		var typeDeclaration = argumentSyntax?.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
		return typeDeclaration is null ? null : semanticModel.GetDeclaredSymbol(typeDeclaration, cancellationToken);
	}

	// Only members the generated partial type sees by simple name count; members imported with "using static" are handled by the caller.
	static bool IsDeclaredInHostOrItsBasesOrEnclosingTypes(ISymbol symbol, INamedTypeSymbol hostType)
	{
		for (var enclosingType = hostType; enclosingType is not null; enclosingType = enclosingType.ContainingType)
		{
			for (var type = enclosingType; type is not null; type = type.BaseType)
			{
				if (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, symbol.ContainingType?.OriginalDefinition))
				{
					return true;
				}
			}
		}

		return false;
	}

	static INamedTypeSymbol? FindFileLocalContainingType(ImmutableArray<ISymbol> candidates, bool isCalledThroughQualifiedType)
	{
		if (!isCalledThroughQualifiedType || candidates.Length is 0)
		{
			return null;
		}

		for (var type = candidates[0].ContainingType; type is not null; type = type.ContainingType)
		{
			if (type.IsFileLocal)
			{
				return type;
			}
		}

		return null;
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

	static bool IsCallbackCandidate(ISymbol symbol) => symbol is IMethodSymbol { MethodKind: MethodKind.Ordinary } or IFieldSymbol or IPropertySymbol or IEventSymbol;

	static Conversion Classify(SemanticModel semanticModel, int lookupPosition, string expression, INamedTypeSymbol delegateType)
	{
		var parsedExpression = SyntaxFactory.ParseExpression(expression);
		return semanticModel.ClassifyConversion(lookupPosition, parsedExpression, delegateType);
	}

	// A body-less type (public partial class Host;) has no open brace, and position 0 would hide its members; the attribute's own position sees them too.
	// The generated partial class is nested in the same type body as the user's code, so a position inside that body sees the same members the generated call will see.
	static int GetLookupPosition(AttributeSyntax? attributeSyntax)
	{
		var typeDeclaration = attributeSyntax?.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
		return typeDeclaration is null || typeDeclaration.OpenBraceToken.IsKind(SyntaxKind.None) ? attributeSyntax?.SpanStart ?? 0 : typeDeclaration.OpenBraceToken.Span.End;
	}

	readonly record struct CallbackKind(string ArgumentName, string DelegateTypeName, string SignatureText);
}

public sealed record CallbackResolution(ImmutableDictionary<string, string> Expressions, ImmutableArray<DiagnosticInfo> Diagnostics)
{
	public string GetExpression(string argumentName) => Expressions[argumentName];
}