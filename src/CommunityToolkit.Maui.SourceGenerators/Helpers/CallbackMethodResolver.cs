using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// Checks the callback names of [BindableProperty] and [AttachedBindableProperty] against the declaring type with C# rules. The generators use the expressions; the callback analyzer reports the diagnostics, because only it sees the code that other generators write.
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

	internal static bool TryGetCallbackKind(string argumentName, out CallbackKind callbackKind)
	{
		foreach (var kind in callbackKinds)
		{
			if (string.Equals(kind.ArgumentName, argumentName, StringComparison.Ordinal))
			{
				callbackKind = kind;
				return true;
			}
		}

		callbackKind = default;
		return false;
	}

	internal static INamedTypeSymbol? GetDelegateType(Compilation compilation, CallbackKind callbackKind) =>
		compilation.GetTypeByMetadataName($"{bindablePropertyMetadataName}+{callbackKind.DelegateTypeName}");

	public static CallbackResolution ResolveAll(SemanticModel semanticModel, AttributeData attributeData, string declaringTypeName, INamedTypeSymbol? fileLocalHost, bool needsExpressions, CancellationToken cancellationToken)
	{
		var attributeSyntax = attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken) as AttributeSyntax;
		var lookupPosition = GetLookupPosition(attributeSyntax);
		var expressions = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
		var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
		var canBeGenerated = true;

		foreach (var callbackKind in callbackKinds)
		{
			var (expression, diagnostic, canAnotherGeneratorFix) = Resolve(semanticModel, attributeData, attributeSyntax, lookupPosition, callbackKind, declaringTypeName, fileLocalHost, needsExpressions, cancellationToken);
			expressions[callbackKind.ArgumentName] = expression;
			if (diagnostic is not null)
			{
				diagnostics.Add(diagnostic);
				canBeGenerated &= canAnotherGeneratorFix;
			}
		}

		// A generator never sees another generator's output, which may still declare a missing callback, add a static or matching overload, implement a partial one, or add the base class that a callback needs; 17.0.0 emitted such callbacks and they worked.
		// The analyzer sees that output and reports only what is still wrong. Every other problem is fixed only in the user's code, so the declaration is skipped instead of breaking the generated file.
		return new CallbackResolution(expressions.ToImmutable(), diagnostics.ToImmutable(), canBeGenerated);
	}

	static CallbackStep Resolve(SemanticModel semanticModel, AttributeData attributeData, AttributeSyntax? attributeSyntax, int lookupPosition, CallbackKind callbackKind, string declaringTypeName, INamedTypeSymbol? fileLocalHost, bool needsExpressions, CancellationToken cancellationToken)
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

		// Pasting a string that does not parse breaks the generated file's syntax, and no generator can declare a member with such a name. A keyword such as "event" (from nameof(@event)) is an identifier that the generated code escapes.
		var isIdentifier = SyntaxFacts.IsValidIdentifier(name);
		var parsedName = SyntaxFactory.ParseExpression(name);
		if (!isIdentifier && parsedName.ContainsDiagnostics)
		{
			return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, argumentDisplayName, name, declaringTypeName, callbackKind.SignatureText));
		}

		// Roslyn throws (CS8785 in a generator, AD0001 in an analyzer) when it binds nameof(...), a declared variable such as "out var x" or "is int i", a switch expression, or checked(...) or unchecked(...) speculatively at the type-body position, so such a string is left as written like 17.0.0 did.
		if (!CanBeBoundSpeculatively(parsedName))
		{
			return (name, null);
		}

		var delegateType = semanticModel.Compilation.GetTypeByMetadataName($"{bindablePropertyMetadataName}+{callbackKind.DelegateTypeName}");

		if (name.Contains('.'))
		{
			return delegateType is null
				? (name, null)
				: ResolveDottedString(semanticModel, argumentSyntax, lookupPosition, name, parsedName, delegateType, callbackKind, argumentLocation, argumentDisplayName, declaringTypeName, needsExpressions, cancellationToken);
		}

		// 17.0.0 pasted any string into the generated code, so an expression such as "OnChanged<int>" that converts to the delegate keeps working.
		if (delegateType is not null && !isIdentifier)
		{
			if (!TryClassifyConversion(semanticModel, lookupPosition, parsedName, delegateType, out var passThroughConversion))
			{
				return (name, null);
			}

			if (passThroughConversion.Exists)
			{
				return ResolvePassThroughExpression(semanticModel, argumentSyntax, lookupPosition, name, parsedName, needsExpressions, passThroughConversion.MethodSymbol, argumentLocation, argumentDisplayName, declaringTypeName, callbackKind.SignatureText, fileLocalHost, cancellationToken);
			}
		}

		var (candidateSymbols, qualifiedName, qualifyingType, isUnboundGenericQualifier) = FindCandidates(semanticModel, argumentSyntax, lookupPosition, name, delegateType, cancellationToken);
		var expression = qualifiedName ?? GeneratedTypeNames.EscapeIdentifier(name);

		if (isUnboundGenericQualifier)
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackTypeIsUnboundGeneric, argumentLocation, argumentDisplayName, name));
		}

		if (candidateSymbols.Length is 0)
		{
			// 17.0.0 pasted the string as written, so "null" and "default" meant "no callback" and built.
			if (delegateType is not null
				&& SyntaxFacts.GetKeywordKind(name) is SyntaxKind.NullKeyword or SyntaxKind.DefaultKeyword
				&& TryClassifyConversion(semanticModel, lookupPosition, parsedName, delegateType, out var keywordConversion)
				&& keywordConversion.Exists)
			{
				return ResolvePassThroughExpression(semanticModel, argumentSyntax, lookupPosition, name, parsedName, needsExpressions, keywordConversion.MethodSymbol, argumentLocation, argumentDisplayName, declaringTypeName, callbackKind.SignatureText, fileLocalHost, cancellationToken);
			}

			var canGeneratedBaseClassFix = CanGeneratedBaseClassFixCallback(semanticModel, argumentSyntax, parsedName, candidateSymbols, delegateType, cancellationToken);
			if (canGeneratedBaseClassFix)
			{
				expression = QualifyCallbackThatNeedsTheBaseClass(semanticModel, argumentSyntax, lookupPosition, expression, parsedName, argumentLocation, argumentDisplayName, declaringTypeName, callbackKind.SignatureText, cancellationToken);
			}

			var canAnotherGeneratorFix = canGeneratedBaseClassFix || isIdentifier || IsMemberName(parsedName);
			var inaccessibleCallbacks = FindInaccessibleCallbacks(semanticModel, lookupPosition, parsedName);
			if (!inaccessibleCallbacks.IsEmpty)
			{
				return new(expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackIsInaccessible, argumentLocation, argumentDisplayName, name, declaringTypeName).AddDeclarationLocationOf(GetSingleSymbol(inaccessibleCallbacks)), canAnotherGeneratorFix);
			}

			if (delegateType is not null && parsedName is GenericNameSyntax genericName && FindGenericCallbackThatDoesNotConvert(semanticModel, lookupPosition, genericName) is IMethodSymbol existingGenericCallback)
			{
				var diagnostic = existingGenericCallback.IsStatic
					? DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch, argumentLocation, argumentDisplayName, name, callbackKind.DelegateTypeName, callbackKind.SignatureText)
					: DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic, argumentLocation, argumentDisplayName, name, existingGenericCallback.ContainingType.Name);
				return new(expression, diagnostic, CanAnotherGeneratorAddMethod(existingGenericCallback.ContainingType, genericName.Identifier.ValueText, cancellationToken));
			}

			return new(expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, argumentDisplayName, name, declaringTypeName, callbackKind.SignatureText), canAnotherGeneratorFix);
		}

		var fileLocalType = FindFileLocalContainingType(candidateSymbols, qualifiedName is not null);
		if (fileLocalType is not null)
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalType.Name).AddDeclarationLocationsOf(fileLocalType));
		}

		if (fileLocalHost is not null && qualifiedName is null)
		{
			return (expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalHost.Name).AddDeclarationLocationsOf(fileLocalHost));
		}

		var receivingType = qualifyingType ?? GetHostType(semanticModel, argumentSyntax, cancellationToken);
		if (!candidateSymbols.Any(static symbol => symbol.IsStatic))
		{
			return new(expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic, argumentLocation, argumentDisplayName, name, GetSingleSymbol(candidateSymbols)?.ContainingType.Name ?? declaringTypeName).AddDeclarationLocationOf(GetSingleSymbol(candidateSymbols)), CanAnotherGeneratorAddMethod(receivingType, name, cancellationToken));
		}

		if (delegateType is not null)
		{
			if (!TryClassifyConversion(semanticModel, lookupPosition, SyntaxFactory.ParseExpression(expression), delegateType, out var conversion))
			{
				return (expression, null);
			}

			if (!conversion.Exists)
			{
				return new(expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch, argumentLocation, argumentDisplayName, name, callbackKind.DelegateTypeName, callbackKind.SignatureText).AddDeclarationLocationOf(GetSingleSymbol(candidateSymbols)), CanAnotherGeneratorAddMethod(receivingType, name, cancellationToken) || CanGeneratedBaseClassFixCallback(semanticModel, argumentSyntax, parsedName, candidateSymbols, delegateType, cancellationToken));
			}

			return CallbackStep.From(expression, CheckConvertedMethod(conversion.MethodSymbol, receivingType, argumentLocation, argumentDisplayName, name, declaringTypeName, fileLocalHost: null, cancellationToken));
		}

		return (expression, null);
	}

	// The generated file repeats none of the user's using directives, so a callback imported by "using static" is called through its declaring type, and one the generated code cannot reach is reported instead.
	static CallbackStep ResolvePassThroughExpression(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, int lookupPosition, string name, ExpressionSyntax parsedExpression, bool needsExpressions, IMethodSymbol? method, Location? argumentLocation, string argumentDisplayName, string declaringTypeName, string callbackSignature, INamedTypeSymbol? fileLocalHost, CancellationToken cancellationToken)
	{
		if (method is null)
		{
			var qualifiedStep = QualifyNamesTheGeneratedFileCannotSee(semanticModel, GetHostType(semanticModel, argumentSyntax, cancellationToken), lookupPosition, name, parsedExpression, argumentLocation, argumentDisplayName, declaringTypeName, callbackSignature, cancellationToken);
			return needsExpressions || qualifiedStep.Diagnostic is not null
				? qualifiedStep
				: (name, null);
		}

		var hostType = GetHostType(semanticModel, argumentSyntax, cancellationToken);
		var isReachableBySimpleName = hostType is null || IsDeclaredInHostOrItsBasesOrEnclosingTypes(method, hostType);
		var fileLocalType = GeneratedTypeNames.FindFileLocalTypeNamedByMethod(method);
		if (isReachableBySimpleName)
		{
			var fileLocalTypeArgument = method.TypeArguments.Select(GeneratedTypeNames.FindFileLocalType).FirstOrDefault(static found => found is not null);
			if (fileLocalTypeArgument is not null && fileLocalHost is null)
			{
				return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalTypeArgument.Name).AddDeclarationLocationsOf(fileLocalTypeArgument));
			}

			return CallbackStep.From(name, CheckConvertedMethod(method, hostType, argumentLocation, argumentDisplayName, name, declaringTypeName, fileLocalHost, cancellationToken));
		}

		if (fileLocalType is not null)
		{
			return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalType.Name).AddDeclarationLocationsOf(fileLocalType));
		}

		var outcome = CheckConvertedMethod(method, method.ContainingType, argumentLocation, argumentDisplayName, name, declaringTypeName, fileLocalHost: null, cancellationToken);
		return CallbackStep.From(TryQualifyThroughDeclaringType(name, method, out var qualifiedExpression) ? qualifiedExpression : name, outcome);
	}

	static bool TryQualifyThroughDeclaringType(string name, IMethodSymbol method, [NotNullWhen(true)] out string? qualifiedExpression)
	{
		var expression = SyntaxFactory.ParseExpression(name);
		while (expression is ParenthesizedExpressionSyntax parenthesizedExpression)
		{
			expression = parenthesizedExpression.Expression;
		}

		if (expression is IdentifierNameSyntax or GenericNameSyntax)
		{
			// The type arguments come from the converted method because the ones written by the user can name types imported by a file-scoped using directive.
			var typeArguments = expression is GenericNameSyntax && !method.TypeArguments.IsEmpty
				? $"<{string.Join(", ", method.TypeArguments.Select(static typeArgument => typeArgument.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)))}>"
				: string.Empty;
			qualifiedExpression = $"{method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(method.Name)}{typeArguments}";
			return true;
		}

		qualifiedExpression = null;
		return false;
	}

	// 17.0.0 pasted a dotted string as written. It stays as written wherever the generated file can resolve it; the generated file repeats none of the user's non-global using directives, so a first name that only those directives provide is qualified.
	static CallbackStep ResolveDottedString(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, int lookupPosition, string name, ExpressionSyntax parsedExpression, INamedTypeSymbol delegateType, CallbackKind callbackKind, Location? argumentLocation, string argumentDisplayName, string declaringTypeName, bool needsExpressions, CancellationToken cancellationToken)
	{
		// A file-scoped and a global using can both provide the first name; the generated file sees only the global one, so the string is left as written.
		if (IsFirstNameAmbiguous(semanticModel, lookupPosition, parsedExpression))
		{
			return (name, null);
		}

		var symbolInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, parsedExpression, SpeculativeBindingOption.BindAsExpression);
		var boundCallbacks = symbolInfo.CandidateReason is CandidateReason.Inaccessible
			? ImmutableArray<ISymbol>.Empty
			: (symbolInfo.Symbol is null ? symbolInfo.CandidateSymbols : [symbolInfo.Symbol]).Where(IsCallbackCandidate).ToImmutableArray();

		if (!TryClassifyConversion(semanticModel, lookupPosition, parsedExpression, delegateType, out var conversion))
		{
			return (name, null);
		}

		var fileLocalType = boundCallbacks.Select(static symbol => symbol is IMethodSymbol method ? GeneratedTypeNames.FindFileLocalTypeNamedByMethod(method) : GeneratedTypeNames.FindFileLocalType(symbol.ContainingType)).FirstOrDefault(static type => type is not null);
		if (fileLocalType is null && conversion.MethodSymbol is IMethodSymbol convertedMethod)
		{
			fileLocalType = GeneratedTypeNames.FindFileLocalTypeNamedByMethod(convertedMethod);
		}

		if (fileLocalType is not null)
		{
			return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalType.Name).AddDeclarationLocationsOf(fileLocalType));
		}

		if (conversion.Exists)
		{
			// The receiver of a dotted string can be an instance (Singleton.Instance.Callback), so a non-static method is fine here.
			var outcome = conversion.MethodSymbol is not null ? CreateHasNoBodyDiagnostic(conversion.MethodSymbol, argumentLocation, argumentDisplayName, name) : DiagnosticOutcome.None;
			var hostType = GetHostType(semanticModel, argumentSyntax, cancellationToken);
			if (FindFirstName(parsedExpression) is null)
			{
				var qualifiedStep = QualifyNamesTheGeneratedFileCannotSee(semanticModel, hostType, lookupPosition, name, parsedExpression, argumentLocation, argumentDisplayName, declaringTypeName, callbackKind.SignatureText, cancellationToken);
				return needsExpressions || qualifiedStep.Diagnostic is not null
					? qualifiedStep
					: CallbackStep.From(name, outcome);
			}

			if (!needsExpressions)
			{
				return CallbackStep.From(name, outcome);
			}

			return CallbackStep.From(QualifyFirstNameTheGeneratedFileCannotSee(semanticModel, hostType, lookupPosition, name, parsedExpression, cancellationToken), outcome);
		}

		if (boundCallbacks.IsEmpty)
		{
			var canAnotherGeneratorFix = IsMemberName(parsedExpression) && CanAnotherGeneratorAddMethodToReceiver(semanticModel, lookupPosition, parsedExpression, cancellationToken);
			var inaccessibleCallbacks = symbolInfo.CandidateReason is CandidateReason.Inaccessible ? symbolInfo.CandidateSymbols.Where(IsCallbackCandidate).ToImmutableArray() : ImmutableArray<ISymbol>.Empty;
			var unresolvedDiagnostic = inaccessibleCallbacks.IsEmpty
				? DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, argumentDisplayName, name, declaringTypeName, callbackKind.SignatureText)
				: DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackIsInaccessible, argumentLocation, argumentDisplayName, name, declaringTypeName, callbackKind.SignatureText).AddDeclarationLocationOf(GetSingleSymbol(inaccessibleCallbacks));
			return CanGeneratedBaseClassFixCallback(semanticModel, argumentSyntax, parsedExpression, inaccessibleCallbacks, delegateType, cancellationToken)
				? new(QualifyCallbackThatNeedsTheBaseClass(semanticModel, argumentSyntax, lookupPosition, name, parsedExpression, argumentLocation, argumentDisplayName, declaringTypeName, callbackKind.SignatureText, cancellationToken), unresolvedDiagnostic, CanAnotherGeneratorFix: true)
				: new(name, unresolvedDiagnostic, canAnotherGeneratorFix);
		}

		var instanceMethod = parsedExpression is MemberAccessExpressionSyntax memberAccess && BindsToType(semanticModel, lookupPosition, memberAccess.Expression)
			? boundCallbacks.OfType<IMethodSymbol>().FirstOrDefault(method => !method.IsStatic && HasShapeOfDelegate(semanticModel.Compilation, method, delegateType))
			: null;
		var diagnostic = instanceMethod is not null
			? DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic, argumentLocation, argumentDisplayName, name, instanceMethod.ContainingType.Name).AddDeclarationLocationOf(instanceMethod)
			: DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch, argumentLocation, argumentDisplayName, name, callbackKind.DelegateTypeName, callbackKind.SignatureText).AddDeclarationLocationOf(GetSingleSymbol(boundCallbacks));
		return new(name, diagnostic, CanAnotherGeneratorAddMethodToReceiver(semanticModel, lookupPosition, parsedExpression, cancellationToken));
	}

	// LookupSymbols leaves out members the host cannot access, so a callback that exists but is private would otherwise be reported as missing.
	static ImmutableArray<ISymbol> FindInaccessibleCallbacks(SemanticModel semanticModel, int lookupPosition, ExpressionSyntax parsedName)
	{
		var symbolInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, parsedName, SpeculativeBindingOption.BindAsExpression);
		return symbolInfo.CandidateReason is CandidateReason.Inaccessible ? symbolInfo.CandidateSymbols.Where(IsCallbackCandidate).ToImmutableArray() : ImmutableArray<ISymbol>.Empty;
	}

	// With overloads a code fix cannot tell which one the developer meant, so none is pointed at.
	static ISymbol? GetSingleSymbol(ImmutableArray<ISymbol> symbols) => symbols.Length is 1 ? symbols[0] : null;

	// FindCandidates only looks up plain identifiers, so a generic name such as "Gen<string>" that binds to a method which does not convert to the delegate would otherwise be reported as missing.
	static IMethodSymbol? FindGenericCallbackThatDoesNotConvert(SemanticModel semanticModel, int lookupPosition, GenericNameSyntax genericName)
	{
		var symbolInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, genericName, SpeculativeBindingOption.BindAsExpression);
		if (symbolInfo.CandidateReason is CandidateReason.Inaccessible)
		{
			return null;
		}

		var candidates = (symbolInfo.Symbol is null ? symbolInfo.CandidateSymbols : [symbolInfo.Symbol]).OfType<IMethodSymbol>().Where(static method => method.MethodKind is MethodKind.Ordinary).ToList();
		return candidates.FirstOrDefault(static method => method.IsStatic) ?? candidates.FirstOrDefault();
	}

	static bool CanBeBoundSpeculatively(ExpressionSyntax parsedName) =>
		!parsedName.DescendantNodesAndSelf().Any(static node => node is VariableDesignationSyntax or SwitchExpressionSyntax or CheckedExpressionSyntax or InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } });

	// Only a plain member name, optionally behind type or member names, can be declared by code another generator writes.
	static bool IsMemberName(ExpressionSyntax expression) => expression switch
	{
		SimpleNameSyntax => true,
		MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression, Name: SimpleNameSyntax } memberAccess => IsTypeOrMemberName(memberAccess.Expression),
		_ => false,
	};

	static bool IsTypeOrMemberName(ExpressionSyntax expression) => expression is AliasQualifiedNameSyntax or QualifiedNameSyntax || IsMemberName(expression);

	// A generator can add a method only to a type of this compilation that is partial all the way out, and not where a field, property, event or nested type already owns the name.
	static bool CanAnotherGeneratorAddMethod(INamedTypeSymbol? receivingType, string methodName, CancellationToken cancellationToken) =>
		receivingType is not null
		&& GeneratedTypeNames.CanOtherCodeAddMembers(receivingType, cancellationToken)
		&& receivingType.GetMembers(methodName).All(static member => member is IMethodSymbol);

	// Until another generator adds the base class of the host, a protected callback of that base class is inaccessible, and a lambda that casts to the host does not compile.
	static bool CanGeneratedBaseClassFixCallback(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, ExpressionSyntax parsedExpression, ImmutableArray<ISymbol> callbacks, INamedTypeSymbol? delegateType, CancellationToken cancellationToken)
	{
		var canDependOnBaseClass = parsedExpression is LambdaExpressionSyntax
			|| (delegateType is not null && callbacks.OfType<IMethodSymbol>().Any(method => IsProtectedStaticMethod(method) && HasShapeOfDelegate(semanticModel.Compilation, method, delegateType)));

		return canDependOnBaseClass
			&& GetHostType(semanticModel, argumentSyntax, cancellationToken) is INamedTypeSymbol hostType
			&& BindablePropertyRules.CanAnotherGeneratorAddBaseClass(hostType, cancellationToken);
	}

	// The missing base class does not hide the types the callback names, so they are qualified as in a callback that already compiles.
	static string QualifyCallbackThatNeedsTheBaseClass(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, int lookupPosition, string name, ExpressionSyntax parsedExpression, Location? argumentLocation, string argumentDisplayName, string declaringTypeName, string callbackSignature, CancellationToken cancellationToken) =>
		QualifyNamesTheGeneratedFileCannotSee(semanticModel, GetHostType(semanticModel, argumentSyntax, cancellationToken), lookupPosition, name, parsedExpression, argumentLocation, argumentDisplayName, declaringTypeName, callbackSignature, cancellationToken).Expression;

	static bool IsProtectedStaticMethod(IMethodSymbol method) =>
		method is { IsStatic: true, DeclaredAccessibility: Accessibility.Protected or Accessibility.ProtectedOrInternal or Accessibility.ProtectedAndInternal };

	// A receiver that does not bind may itself come from another generator; one that binds is a namespace (which holds no methods), a type, or a value of some type.
	static bool CanAnotherGeneratorAddMethodToReceiver(SemanticModel semanticModel, int lookupPosition, ExpressionSyntax parsedExpression, CancellationToken cancellationToken)
	{
		if (parsedExpression is not MemberAccessExpressionSyntax memberAccess)
		{
			return false;
		}

		var receiverExpression = SyntaxFactory.ParseExpression(memberAccess.Expression.ToString());
		var receiverInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, receiverExpression, SpeculativeBindingOption.BindAsExpression);
		var receiver = receiverInfo.Symbol ?? receiverInfo.CandidateSymbols.FirstOrDefault();
		var receivingType = receiver switch
		{
			null or INamespaceSymbol => null,
			INamedTypeSymbol type => type,
			_ => semanticModel.GetSpeculativeTypeInfo(lookupPosition, receiverExpression, SpeculativeBindingOption.BindAsExpression).Type as INamedTypeSymbol,
		};

		return receiver is null || CanAnotherGeneratorAddMethod(receivingType, memberAccess.Name.Identifier.ValueText, cancellationToken);
	}

	static bool IsFirstNameAmbiguous(SemanticModel semanticModel, int lookupPosition, ExpressionSyntax parsedExpression)
	{
		var firstName = FindFirstName(parsedExpression);
		if (firstName is null)
		{
			return false;
		}

		var firstNameInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, SyntaxFactory.ParseExpression(firstName.ToString()), SpeculativeBindingOption.BindAsExpression);
		return firstNameInfo.CandidateReason is CandidateReason.Ambiguous;
	}

	static bool BindsToType(SemanticModel semanticModel, int lookupPosition, ExpressionSyntax receiver)
	{
		var receiverInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, SyntaxFactory.ParseExpression(receiver.ToString()), SpeculativeBindingOption.BindAsExpression);
		return (receiverInfo.Symbol ?? receiverInfo.CandidateSymbols.FirstOrDefault()) is INamedTypeSymbol;
	}

	internal static bool HasShapeOfDelegate(Compilation compilation, IMethodSymbol method, INamedTypeSymbol delegateType)
	{
		var invokeMethod = delegateType.DelegateInvokeMethod;
		if (invokeMethod is null || method.IsGenericMethod || method.Parameters.Length != invokeMethod.Parameters.Length)
		{
			return false;
		}

		return method.Parameters.Select((parameter, index) => IsIdentityOrReferenceConversion(compilation, invokeMethod.Parameters[index].Type, parameter.Type)).All(static isConvertible => isConvertible)
			&& IsIdentityOrReferenceConversion(compilation, method.ReturnType, invokeMethod.ReturnType);
	}

	internal static bool IsIdentityOrReferenceConversion(Compilation compilation, ITypeSymbol from, ITypeSymbol to)
	{
		var conversion = compilation.ClassifyCommonConversion(from, to);
		return conversion.IsIdentity || (conversion.IsImplicit && conversion.IsReference);
	}

	static string QualifyFirstNameTheGeneratedFileCannotSee(SemanticModel semanticModel, INamedTypeSymbol? hostType, int lookupPosition, string name, ExpressionSyntax parsedExpression, CancellationToken cancellationToken)
	{
		var firstName = FindFirstName(parsedExpression);
		if (firstName is null || hostType is null)
		{
			return name;
		}

		var firstNameExpression = SyntaxFactory.ParseExpression(firstName.ToString());
		string? qualifiedFirstName;
		var alias = firstNameExpression is IdentifierNameSyntax identifierName
			? semanticModel.GetSpeculativeAliasInfo(lookupPosition, identifierName, SpeculativeBindingOption.BindAsExpression)
			: null;
		if (alias is not null)
		{
			qualifiedFirstName = IsGlobalAlias(alias, cancellationToken) ? null : alias.Target.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
		}
		else
		{
			var firstNameInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, firstNameExpression, SpeculativeBindingOption.BindAsExpression);
			var firstSymbol = firstNameInfo.Symbol ?? firstNameInfo.CandidateSymbols.FirstOrDefault();
			qualifiedFirstName = firstSymbol is null || IsVisibleToGeneratedCode(semanticModel.Compilation, firstSymbol, hostType, cancellationToken) ? null : QualifyThroughDeclaration(firstSymbol, firstNameExpression is GenericNameSyntax);
		}

		return qualifiedFirstName is null
			? name
			: string.Concat(name.Substring(0, firstName.SpanStart), qualifiedFirstName, name.Substring(firstName.Span.End));
	}

	// A lambda or an object creation is pasted as written, and the generated file repeats none of the user's non-global using directives, so each name that only those directives provide is qualified.
	static CallbackStep QualifyNamesTheGeneratedFileCannotSee(SemanticModel semanticModel, INamedTypeSymbol? hostType, int lookupPosition, string name, ExpressionSyntax parsedExpression, Location? argumentLocation, string argumentDisplayName, string declaringTypeName, string callbackSignature, CancellationToken cancellationToken)
	{
		if (hostType is null)
		{
			return (name, null);
		}

		var namesDeclaredInsideExpression = GetNamesDeclaredInside(parsedExpression);
		var replacements = new List<(int Start, int End, string Text)>();
		foreach (var simpleName in parsedExpression.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Where(static simpleName => IsFirstNameOfChain(simpleName)))
		{
			if (replacements.Count > 0 && simpleName.SpanStart < replacements[^1].End)
			{
				continue;
			}

			// A lambda parameter or local can shadow an imported type, and a standalone name cannot see it.
			if (namesDeclaredInsideExpression.Contains(simpleName.Identifier.ValueText))
			{
				continue;
			}

			var qualifiedName = QualifyNameTheGeneratedFileCannotSee(semanticModel, lookupPosition, simpleName, hostType, cancellationToken, out var isUnreachable);
			if (isUnreachable)
			{
				return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, argumentDisplayName, name, declaringTypeName, callbackSignature));
			}

			if (qualifiedName is not null)
			{
				replacements.Add((simpleName.SpanStart, simpleName.Span.End, qualifiedName));
			}
		}

		var qualifiedExpression = name;
		foreach (var (start, end, text) in Enumerable.Reverse(replacements))
		{
			qualifiedExpression = string.Concat(qualifiedExpression.Substring(0, start), text, qualifiedExpression.Substring(end));
		}

		return (qualifiedExpression, null);
	}

	// Returns null when a name in the expression cannot be reached from the generated file by any spelling.
	internal static string? QualifyNamesInExpression(SemanticModel semanticModel, INamedTypeSymbol hostType, int lookupPosition, string expressionText, CancellationToken cancellationToken)
	{
		var parsedExpression = SyntaxFactory.ParseExpression(expressionText);
		if (parsedExpression.ContainsDiagnostics || !CanBeBoundSpeculatively(parsedExpression))
		{
			return expressionText;
		}

		var step = QualifyNamesTheGeneratedFileCannotSee(semanticModel, hostType, lookupPosition, expressionText, parsedExpression, argumentLocation: null, argumentDisplayName: string.Empty, declaringTypeName: string.Empty, callbackSignature: string.Empty, cancellationToken);
		return step.Diagnostic is null ? step.Expression : null;
	}

	static HashSet<string> GetNamesDeclaredInside(ExpressionSyntax expression)
	{
		var names = new HashSet<string>(StringComparer.Ordinal);
		foreach (var node in expression.DescendantNodesAndSelf())
		{
			switch (node)
			{
				case ParameterSyntax parameter:
					names.Add(parameter.Identifier.ValueText);
					break;
				case VariableDeclaratorSyntax declarator:
					names.Add(declarator.Identifier.ValueText);
					break;
				case SingleVariableDesignationSyntax designation:
					names.Add(designation.Identifier.ValueText);
					break;
				case LocalFunctionStatementSyntax localFunction:
					names.Add(localFunction.Identifier.ValueText);
					break;
				case ForEachStatementSyntax forEach:
					names.Add(forEach.Identifier.ValueText);
					break;
			}
		}

		return names;
	}

	// The right side of a member access or qualified name, and a named-argument label, are looked up inside what the left side names.
	static bool IsFirstNameOfChain(SimpleNameSyntax simpleName) => simpleName.Parent switch
	{
		MemberAccessExpressionSyntax memberAccess => memberAccess.Name != simpleName,
		QualifiedNameSyntax qualifiedName => qualifiedName.Right != simpleName,
		AliasQualifiedNameSyntax => false,
		MemberBindingExpressionSyntax => false,
		NameColonSyntax => false,
		NameEqualsSyntax => false,
		_ => true,
	};

	static string? QualifyNameTheGeneratedFileCannotSee(SemanticModel semanticModel, int lookupPosition, SimpleNameSyntax simpleName, INamedTypeSymbol hostType, CancellationToken cancellationToken, out bool isUnreachable)
	{
		isUnreachable = false;
		var standaloneName = SyntaxFactory.ParseExpression(simpleName.ToString());
		var alias = standaloneName is IdentifierNameSyntax identifierName
			? semanticModel.GetSpeculativeAliasInfo(lookupPosition, identifierName, SpeculativeBindingOption.BindAsExpression)
			: null;
		if (alias is not null)
		{
			return IsGlobalAlias(alias, cancellationToken) ? null : alias.Target.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
		}

		var symbolInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, standaloneName, SpeculativeBindingOption.BindAsExpression);
		var symbol = symbolInfo.Symbol ?? symbolInfo.CandidateSymbols.FirstOrDefault();
		if (symbol is null or ILocalSymbol or IParameterSymbol or IRangeVariableSymbol or ILabelSymbol or IDiscardSymbol or INamespaceSymbol or ITypeParameterSymbol or IDynamicTypeSymbol
			|| IsVisibleToGeneratedCode(semanticModel.Compilation, symbol, hostType, cancellationToken))
		{
			return null;
		}

		var qualifiedName = QualifyThroughDeclaration(symbol, standaloneName is GenericNameSyntax);
		isUnreachable = qualifiedName is null;
		return qualifiedName;
	}

	static ExpressionSyntax? FindFirstName(ExpressionSyntax expression)
	{
		while (true)
		{
			switch (expression)
			{
				case MemberAccessExpressionSyntax memberAccess:
					expression = memberAccess.Expression;
					break;
				case InvocationExpressionSyntax invocation:
					expression = invocation.Expression;
					break;
				case ParenthesizedExpressionSyntax parenthesized:
					expression = parenthesized.Expression;
					break;
				case IdentifierNameSyntax or GenericNameSyntax:
					return expression;
				default:
					return null;
			}
		}
	}

	internal static bool IsGlobalAlias(IAliasSymbol alias, CancellationToken cancellationToken) =>
		alias.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax(cancellationToken) is UsingDirectiveSyntax usingDirective && usingDirective.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword));

	// A generic method named with explicit type arguments would lose them when the name is replaced; inferred type arguments are fine.
	static string? QualifyThroughDeclaration(ISymbol symbol, bool hasExplicitTypeArguments) => symbol switch
	{
		INamedTypeSymbol type => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
		IMethodSymbol { IsStatic: true, ContainingType: not null } method when !(hasExplicitTypeArguments && method.IsGenericMethod) => $"{method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(method.Name)}",
		IFieldSymbol or IPropertySymbol or IEventSymbol when symbol.ContainingType is not null => $"{symbol.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(symbol.Name)}",
		_ => null,
	};

	internal static bool IsVisibleToGeneratedCode(Compilation compilation, ISymbol symbol, INamedTypeSymbol hostType, CancellationToken cancellationToken)
	{
		if (symbol is INamespaceSymbol or ITypeParameterSymbol)
		{
			return true;
		}

		// C# finds a base type's members and nested types by simple name, but not the base type's own name, which needs a using directive the generated file may not repeat.
		if (symbol is INamedTypeSymbol type && IsHostOrEnclosingType(type, hostType))
		{
			return true;
		}

		if (symbol.ContainingType is not null)
		{
			return IsDeclaredInHostOrItsBasesOrEnclosingTypes(symbol, hostType)
				|| GetGlobalUsingTargets(compilation, isStatic: true, cancellationToken).Any(target => target is INamedTypeSymbol importedType && IsHostOrItsBaseOrEnclosingType(symbol.ContainingType, importedType));
		}

		return IsInNamespaceChainOf(compilation, symbol.ContainingNamespace, hostType)
			|| GetGlobalUsingTargets(compilation, isStatic: false, cancellationToken).Any(target => target is INamespaceSymbol importedNamespace && AreSameNamespace(compilation, importedNamespace, symbol.ContainingNamespace));
	}

	static bool IsInNamespaceChainOf(Compilation compilation, INamespaceSymbol? namespaceSymbol, INamedTypeSymbol hostType)
	{
		for (var hostNamespace = hostType.ContainingNamespace; hostNamespace is not null; hostNamespace = hostNamespace.ContainingNamespace)
		{
			if (AreSameNamespace(compilation, hostNamespace, namespaceSymbol))
			{
				return true;
			}
		}

		return false;
	}

	// A namespace declared in a referenced assembly is a different symbol from the same-named source namespace, but the compilation merges them into one.
	static bool AreSameNamespace(Compilation compilation, INamespaceSymbol first, INamespaceSymbol? second) =>
		second is not null && SymbolEqualityComparer.Default.Equals(compilation.GetCompilationNamespace(first), compilation.GetCompilationNamespace(second));

	static ImmutableArray<ISymbol> GetGlobalUsingTargets(Compilation compilation, bool isStatic, CancellationToken cancellationToken)
	{
		var targets = ImmutableArray.CreateBuilder<ISymbol>();
		foreach (var syntaxTree in compilation.SyntaxTrees)
		{
			if (syntaxTree.GetRoot(cancellationToken) is not CompilationUnitSyntax compilationUnit)
			{
				continue;
			}

			foreach (var usingDirective in compilationUnit.Usings)
			{
				if (usingDirective.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword) && usingDirective.Alias is null && usingDirective.StaticKeyword.IsKind(SyntaxKind.StaticKeyword) == isStatic
					&& usingDirective.NamespaceOrType is not null
					&& compilation.GetSemanticModel(syntaxTree).GetSymbolInfo(usingDirective.NamespaceOrType, cancellationToken).Symbol is ISymbol target)
				{
					targets.Add(target);
				}
			}
		}

		return targets.ToImmutable();
	}

	static (ImmutableArray<ISymbol> Candidates, string? QualifiedName, INamedTypeSymbol? QualifyingType, bool IsUnboundGenericQualifier) FindCandidates(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, int lookupPosition, string name, INamedTypeSymbol? delegateType, CancellationToken cancellationToken)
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
				? (qualifiedCandidates, null, null, isUnboundGenericQualifier)
				: (qualifiedCandidates, $"{containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(name)}", containingType, isUnboundGenericQualifier);
		}

		if (!SyntaxFacts.IsValidIdentifier(name))
		{
			return (ImmutableArray<ISymbol>.Empty, null, null, false);
		}

		var hostType = GetHostType(semanticModel, argumentSyntax, cancellationToken);
		var visibleCandidates = semanticModel.LookupSymbols(lookupPosition, name: name, includeReducedExtensionMethods: false)
			.Where(IsCallbackCandidate)
			.ToImmutableArray();

		var candidatesFromHost = visibleCandidates.Where(symbol => hostType is null || IsDeclaredInHostOrItsBasesOrEnclosingTypes(symbol, hostType)).ToImmutableArray();
		if (candidatesFromHost.Length > 0 || visibleCandidates.Length is 0)
		{
			return (candidatesFromHost, null, null, false);
		}

		// The member came from a "using static" import; the generated file does not repeat the user's using directives (a global one is visible, a file-scoped one is not), so it is called through its declaring type.
		// With several imported types sharing the name, C# picks the overload that converts to the delegate, which is not necessarily the first one listed.
		var chosenMethod = delegateType is not null && TryClassifyConversion(semanticModel, lookupPosition, SyntaxFactory.ParseExpression(name), delegateType, out var importedConversion) ? importedConversion.MethodSymbol : null;
		var importedContainingType = chosenMethod?.ContainingType ?? visibleCandidates[0].ContainingType;
		return (visibleCandidates, $"{importedContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(name)}", importedContainingType, false);
	}

	static DiagnosticOutcome CheckConvertedMethod(IMethodSymbol? method, INamedTypeSymbol? receivingType, Location? argumentLocation, string argumentDisplayName, string name, string declaringTypeName, INamedTypeSymbol? fileLocalHost, CancellationToken cancellationToken)
	{
		if (method is null)
		{
			return DiagnosticOutcome.None;
		}

		if (fileLocalHost is not null)
		{
			return new(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalHost.Name).AddDeclarationLocationsOf(fileLocalHost));
		}

		// C# picks the best overload for the delegate, which can be an instance one even when another overload is static; the generated static code cannot call it.
		if (!method.IsStatic)
		{
			return new(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic, argumentLocation, argumentDisplayName, name, method.ContainingType.Name).AddDeclarationLocationOf(method), CanAnotherGeneratorAddMethod(receivingType, method.Name, cancellationToken));
		}

		return CreateHasNoBodyDiagnostic(method, argumentLocation, argumentDisplayName, name);
	}

	static DiagnosticOutcome CreateHasNoBodyDiagnostic(IMethodSymbol method, Location? argumentLocation, string argumentDisplayName, string name)
	{
		if (!IsPartialWithoutImplementation(method) && !HasConditionalAttribute(method))
		{
			return DiagnosticOutcome.None;
		}

		// Another generator can write the implementation of a partial method, but nothing can remove a [Conditional] attribute.
		return new(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodHasNoBody, argumentLocation, argumentDisplayName, name).AddDeclarationLocationOf(HasConditionalAttribute(method) ? null : method), CanAnotherGeneratorFix: !HasConditionalAttribute(method));
	}

	static bool IsPartialWithoutImplementation(IMethodSymbol method) =>
		method.IsPartialDefinition && method.PartialImplementationPart is null;

	static bool HasConditionalAttribute(IMethodSymbol method) =>
		SymbolMatching.HasAttribute(method, "System.Diagnostics.ConditionalAttribute");

	static INamedTypeSymbol? GetHostType(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, CancellationToken cancellationToken)
	{
		var typeDeclaration = argumentSyntax?.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
		return typeDeclaration is null ? null : semanticModel.GetDeclaredSymbol(typeDeclaration, cancellationToken);
	}

	// Only members the generated partial type sees by simple name count; members imported with "using static" are handled by the caller.
	static bool IsDeclaredInHostOrItsBasesOrEnclosingTypes(ISymbol symbol, INamedTypeSymbol hostType) =>
		symbol.ContainingType is not null && IsHostOrItsBaseOrEnclosingType(symbol.ContainingType, hostType);

	static bool IsHostOrEnclosingType(INamedTypeSymbol type, INamedTypeSymbol hostType)
	{
		for (var enclosingType = hostType; enclosingType is not null; enclosingType = enclosingType.ContainingType)
		{
			if (SymbolEqualityComparer.Default.Equals(enclosingType.OriginalDefinition, type.OriginalDefinition))
			{
				return true;
			}
		}

		return false;
	}

	static bool IsHostOrItsBaseOrEnclosingType(INamedTypeSymbol type, INamedTypeSymbol hostType)
	{
		for (var enclosingType = hostType; enclosingType is not null; enclosingType = enclosingType.ContainingType)
		{
			for (var baseType = enclosingType; baseType is not null; baseType = baseType.BaseType)
			{
				if (SymbolEqualityComparer.Default.Equals(baseType.OriginalDefinition, type.OriginalDefinition))
				{
					return true;
				}
			}
		}

		return false;
	}

	static INamedTypeSymbol? FindFileLocalContainingType(ImmutableArray<ISymbol> candidates, bool isCalledThroughQualifiedType) =>
		isCalledThroughQualifiedType && candidates.Length is not 0 ? GeneratedTypeNames.FindFileLocalType(candidates[0].ContainingType) : null;

	static bool TryGetQualifiedNameofOperand(ExpressionSyntax expression, [NotNullWhen(true)] out MemberAccessExpressionSyntax? qualifiedOperand)
	{
		if (expression is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" }, ArgumentList.Arguments: [{ Expression: MemberAccessExpressionSyntax memberAccess }] })
		{
			qualifiedOperand = memberAccess;
			return true;
		}

		qualifiedOperand = null;
		return false;
	}

	static bool IsCallbackCandidate(ISymbol symbol) => symbol is IMethodSymbol { MethodKind: MethodKind.Ordinary } or IFieldSymbol or IPropertySymbol or IEventSymbol;

	// CanBeBoundSpeculatively skips the expressions Roslyn is known to throw on; an unknown one would otherwise lose all generator output (CS8785) or crash the analyzer (AD0001), so its callback text is used unchecked, like 17.0.0 did.
	static bool TryClassifyConversion(SemanticModel semanticModel, int lookupPosition, ExpressionSyntax expression, INamedTypeSymbol delegateType, out Conversion conversion)
	{
		try
		{
			conversion = semanticModel.ClassifyConversion(lookupPosition, expression, delegateType);
			return true;
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			conversion = default;
			return false;
		}
	}

	// A body-less type (public partial class Host;) has no open brace, and position 0 would hide its members; the attribute's own position sees them too.
	// The generated partial class is nested in the same type body as the user's code, so a position inside that body sees the same members the generated call will see.
	internal static int GetLookupPosition(AttributeSyntax? attributeSyntax)
	{
		var typeDeclaration = attributeSyntax?.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
		return typeDeclaration is null || typeDeclaration.OpenBraceToken.IsKind(SyntaxKind.None) ? attributeSyntax?.SpanStart ?? 0 : typeDeclaration.OpenBraceToken.Span.End;
	}

	/// <summary>
	/// Finds the member that the resolved DefaultValueCreatorMethodName expression names: the method, or the delegate field or property.
	/// </summary>
	internal static ISymbol? FindDefaultValueCreator(SemanticModel semanticModel, AttributeData attributeData, string creatorExpression, CancellationToken cancellationToken)
	{
		var attributeSyntax = attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken) as AttributeSyntax;
		var lookupPosition = GetLookupPosition(attributeSyntax);
		var parsedExpression = SyntaxFactory.ParseExpression(creatorExpression);
		if (parsedExpression.ContainsDiagnostics || !CanBeBoundSpeculatively(parsedExpression))
		{
			return null;
		}

		var delegateType = semanticModel.Compilation.GetTypeByMetadataName($"{bindablePropertyMetadataName}+CreateDefaultValueDelegate");
		if (delegateType is not null && TryClassifyConversion(semanticModel, lookupPosition, parsedExpression, delegateType, out var conversion) && conversion.MethodSymbol is IMethodSymbol convertedMethod)
		{
			return convertedMethod;
		}

		var symbolInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, parsedExpression, SpeculativeBindingOption.BindAsExpression);
		return symbolInfo.Symbol is IFieldSymbol or IPropertySymbol ? symbolInfo.Symbol : null;
	}

	internal readonly record struct CallbackKind(string ArgumentName, string DelegateTypeName, string SignatureText);

	// Unless a rule says otherwise, a problem is fixed only in the user's code, so the generators skip the declaration instead of emitting code that cannot build.
	readonly record struct DiagnosticOutcome(DiagnosticInfo? Diagnostic, bool CanAnotherGeneratorFix = false)
	{
		public static DiagnosticOutcome None => default;
	}

	readonly record struct CallbackStep(string Expression, DiagnosticInfo? Diagnostic, bool CanAnotherGeneratorFix = false)
	{
		public static implicit operator CallbackStep((string Expression, DiagnosticInfo? Diagnostic) step) => new(step.Expression, step.Diagnostic);

		public static CallbackStep From(string expression, DiagnosticOutcome outcome) => new(expression, outcome.Diagnostic, outcome.CanAnotherGeneratorFix);
	}
}

public sealed record CallbackResolution(ImmutableDictionary<string, string> Expressions, ImmutableArray<DiagnosticInfo> Diagnostics, bool CanBeGenerated)
{
	public string GetExpression(string argumentName) => Expressions[argumentName];
}