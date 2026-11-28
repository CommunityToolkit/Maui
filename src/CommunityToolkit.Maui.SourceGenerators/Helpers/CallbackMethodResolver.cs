using System.Collections.Immutable;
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

	public static CallbackResolution ResolveAll(SemanticModel semanticModel, AttributeData attributeData, string declaringTypeName, string? fileLocalHostName, bool needsExpressions, CancellationToken cancellationToken)
	{
		var attributeSyntax = attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken) as AttributeSyntax;
		var lookupPosition = GetLookupPosition(attributeSyntax);
		var expressions = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
		var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
		var canBeGenerated = true;

		foreach (var callbackKind in callbackKinds)
		{
			var (expression, diagnostic, isFixableOnlyInUserCode) = Resolve(semanticModel, attributeData, attributeSyntax, lookupPosition, callbackKind, declaringTypeName, fileLocalHostName, needsExpressions, cancellationToken);
			expressions[callbackKind.ArgumentName] = expression;
			if (diagnostic is not null)
			{
				diagnostics.Add(diagnostic);
				canBeGenerated &= IsMissingOrBodyless(diagnostic) && !isFixableOnlyInUserCode;
			}
		}

		// Another source generator, whose output this one cannot see, may still write a missing or body-less callback. Nothing can remove a [Conditional] attribute, and every other problem is fixed only in the user's code.
		return new CallbackResolution(expressions.ToImmutable(), diagnostics.ToImmutable(), canBeGenerated);
	}

	static CallbackStep Resolve(SemanticModel semanticModel, AttributeData attributeData, AttributeSyntax? attributeSyntax, int lookupPosition, CallbackKind callbackKind, string declaringTypeName, string? fileLocalHostName, bool needsExpressions, CancellationToken cancellationToken)
	{
		var namedArgument = attributeData.NamedArguments.FirstOrDefault(argument => argument.Key == callbackKind.ArgumentName).Value;
		if (namedArgument.Value is not string untrimmedName)
		{
			return ("null", null);
		}

		var name = untrimmedName.Trim();

		// Roslyn throws a NullReferenceException (CS8785, all generator output lost) when a speculatively bound expression contains nameof(...), so such a string is left as written like 17.0.0 did.
		if (ContainsNameofInvocation(name))
		{
			return (name, null);
		}

		var argumentSyntax = attributeSyntax?.ArgumentList?.Arguments.FirstOrDefault(argument => argument.NameEquals?.Name.Identifier.ValueText == callbackKind.ArgumentName);
		var argumentLocation = argumentSyntax?.GetLocation();
		var argumentDisplayName = callbackKind.ArgumentName;

		var delegateType = semanticModel.Compilation.GetTypeByMetadataName($"{bindablePropertyMetadataName}+{callbackKind.DelegateTypeName}");

		if (name.Contains('.'))
		{
			return delegateType is null
				? (name, null)
				: ResolveDottedString(semanticModel, argumentSyntax, lookupPosition, name, delegateType, callbackKind, argumentLocation, argumentDisplayName, declaringTypeName, needsExpressions, cancellationToken);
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

			return CallbackStep.From(expression, CheckConvertedMethod(conversion.MethodSymbol, argumentLocation, argumentDisplayName, name, declaringTypeName, fileLocalHostName: null));
		}

		return (expression, null);
	}

	// The generated file repeats none of the user's using directives, so a callback imported by "using static" is called through its declaring type, and one the generated code cannot reach is reported instead.
	static CallbackStep ResolvePassThroughExpression(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, string name, IMethodSymbol? method, Location? argumentLocation, string argumentDisplayName, string declaringTypeName, string? fileLocalHostName, CancellationToken cancellationToken)
	{
		if (method is null)
		{
			return (name, null);
		}

		var hostType = GetHostType(semanticModel, argumentSyntax, cancellationToken);
		var isReachableBySimpleName = hostType is null || IsDeclaredInHostOrItsBasesOrEnclosingTypes(method, hostType);
		var fileLocalType = GeneratedTypeNames.FindFileLocalTypeNamedByMethod(method);
		if (isReachableBySimpleName)
		{
			var fileLocalTypeArgument = method.TypeArguments.Select(GeneratedTypeNames.FindFileLocalType).FirstOrDefault(static found => found is not null);
			if (fileLocalTypeArgument is not null && fileLocalHostName is null)
			{
				return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalTypeArgument.Name));
			}

			return CallbackStep.From(name, CheckConvertedMethod(method, argumentLocation, argumentDisplayName, name, declaringTypeName, fileLocalHostName));
		}

		if (fileLocalType is not null)
		{
			return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalType.Name));
		}

		var outcome = CheckConvertedMethod(method, argumentLocation, argumentDisplayName, name, declaringTypeName, fileLocalHostName: null);
		return CallbackStep.From(TryQualifyThroughDeclaringType(name, method, out var qualifiedExpression) ? qualifiedExpression : name, outcome);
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
			// The type arguments come from the converted method because the ones written by the user can name types imported by a file-scoped using directive.
			var typeArguments = expression is GenericNameSyntax && !method.TypeArguments.IsEmpty
				? $"<{string.Join(", ", method.TypeArguments.Select(static typeArgument => typeArgument.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)))}>"
				: string.Empty;
			qualifiedExpression = $"{method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(method.Name)}{typeArguments}";
			return true;
		}

		qualifiedExpression = name;
		return false;
	}

	// 17.0.0 pasted a dotted string as written. It stays as written wherever the generated file can resolve it; the generated file repeats none of the user's non-global using directives, so a first name that only those directives provide is qualified.
	static CallbackStep ResolveDottedString(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, int lookupPosition, string name, INamedTypeSymbol delegateType, CallbackKind callbackKind, Location? argumentLocation, string argumentDisplayName, string declaringTypeName, bool needsExpressions, CancellationToken cancellationToken)
	{
		var parsedExpression = SyntaxFactory.ParseExpression(name);

		// A file-scoped and a global using can both provide the first name; the generated file sees only the global one, so the string is left as written.
		if (IsFirstNameAmbiguous(semanticModel, lookupPosition, parsedExpression))
		{
			return (name, null);
		}

		var symbolInfo = semanticModel.GetSpeculativeSymbolInfo(lookupPosition, parsedExpression, SpeculativeBindingOption.BindAsExpression);
		var boundCallbacks = symbolInfo.CandidateReason is CandidateReason.Inaccessible
			? ImmutableArray<ISymbol>.Empty
			: (symbolInfo.Symbol is null ? symbolInfo.CandidateSymbols : [symbolInfo.Symbol]).Where(IsCallbackCandidate).ToImmutableArray();

		var fileLocalType = boundCallbacks.Select(static symbol => symbol is IMethodSymbol method ? GeneratedTypeNames.FindFileLocalTypeNamedByMethod(method) : GeneratedTypeNames.FindFileLocalType(symbol.ContainingType)).FirstOrDefault(static type => type is not null);
		if (fileLocalType is null && semanticModel.ClassifyConversion(lookupPosition, parsedExpression, delegateType).MethodSymbol is IMethodSymbol convertedMethod)
		{
			fileLocalType = GeneratedTypeNames.FindFileLocalTypeNamedByMethod(convertedMethod);
		}

		if (fileLocalType is not null)
		{
			return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalType.Name));
		}

		var conversion = semanticModel.ClassifyConversion(lookupPosition, parsedExpression, delegateType);
		if (conversion.Exists)
		{
			// The receiver of a dotted string can be an instance (Singleton.Instance.Callback), so a non-static method is fine here.
			var outcome = conversion.MethodSymbol is not null ? CreateHasNoBodyDiagnostic(conversion.MethodSymbol, argumentLocation, argumentDisplayName, name) : DiagnosticOutcome.None;
			if (!needsExpressions)
			{
				return CallbackStep.From(name, outcome);
			}

			var hostType = GetHostType(semanticModel, argumentSyntax, cancellationToken);
			return CallbackStep.From(QualifyFirstNameTheGeneratedFileCannotSee(semanticModel, hostType, lookupPosition, name, parsedExpression, cancellationToken), outcome);
		}

		if (boundCallbacks.IsEmpty)
		{
			return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, argumentDisplayName, name, declaringTypeName));
		}

		var instanceMethod = parsedExpression is MemberAccessExpressionSyntax memberAccess && BindsToType(semanticModel, lookupPosition, memberAccess.Expression)
			? boundCallbacks.OfType<IMethodSymbol>().FirstOrDefault(method => !method.IsStatic && HasShapeOfDelegate(semanticModel.Compilation, method, delegateType))
			: null;
		return instanceMethod is not null
			? (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic, argumentLocation, argumentDisplayName, name, instanceMethod.ContainingType.Name))
			: (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch, argumentLocation, argumentDisplayName, name, callbackKind.DelegateTypeName, callbackKind.SignatureText));
	}

	static bool ContainsNameofInvocation(string name) =>
		name.Contains("nameof", StringComparison.Ordinal)
		&& SyntaxFactory.ParseExpression(name).DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(static invocation => invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" });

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

	static bool HasShapeOfDelegate(Compilation compilation, IMethodSymbol method, INamedTypeSymbol delegateType)
	{
		var invokeMethod = delegateType.DelegateInvokeMethod;
		if (invokeMethod is null || method.IsGenericMethod || method.Parameters.Length != invokeMethod.Parameters.Length)
		{
			return false;
		}

		return method.Parameters.Select((parameter, index) => IsIdentityOrReferenceConversion(compilation, invokeMethod.Parameters[index].Type, parameter.Type)).All(static isConvertible => isConvertible)
			&& IsIdentityOrReferenceConversion(compilation, method.ReturnType, invokeMethod.ReturnType);
	}

	static bool IsIdentityOrReferenceConversion(Compilation compilation, ITypeSymbol from, ITypeSymbol to)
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
			qualifiedFirstName = firstSymbol is null || IsVisibleToGeneratedCode(semanticModel.Compilation, firstSymbol, hostType, cancellationToken) ? null : QualifyThroughDeclaration(firstSymbol);
		}

		return qualifiedFirstName is null
			? name
			: string.Concat(name.Substring(0, firstName.SpanStart), qualifiedFirstName, name.Substring(firstName.Span.End));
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

	static bool IsGlobalAlias(IAliasSymbol alias, CancellationToken cancellationToken) =>
		alias.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax(cancellationToken) is UsingDirectiveSyntax usingDirective && usingDirective.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword));

	static string? QualifyThroughDeclaration(ISymbol symbol) => symbol switch
	{
		INamedTypeSymbol type => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
		IFieldSymbol or IPropertySymbol or IEventSymbol when symbol.ContainingType is not null => $"{symbol.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(symbol.Name)}",
		_ => null,
	};

	static bool IsVisibleToGeneratedCode(Compilation compilation, ISymbol symbol, INamedTypeSymbol hostType, CancellationToken cancellationToken)
	{
		if (symbol is INamespaceSymbol or ITypeParameterSymbol)
		{
			return true;
		}

		if (symbol is INamedTypeSymbol type && IsHostOrItsBaseOrEnclosingType(type, hostType))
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

	static DiagnosticOutcome CheckConvertedMethod(IMethodSymbol? method, Location? argumentLocation, string argumentDisplayName, string name, string declaringTypeName, string? fileLocalHostName)
	{
		if (method is null)
		{
			return DiagnosticOutcome.None;
		}

		if (fileLocalHostName is not null)
		{
			return new(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalHostName));
		}

		// C# picks the best overload for the delegate, which can be an instance one even when another overload is static; the generated static code cannot call it.
		if (!method.IsStatic)
		{
			return new(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic, argumentLocation, argumentDisplayName, name, declaringTypeName));
		}

		return CreateHasNoBodyDiagnostic(method, argumentLocation, argumentDisplayName, name);
	}

	static DiagnosticOutcome CreateHasNoBodyDiagnostic(IMethodSymbol method, Location? argumentLocation, string argumentDisplayName, string name)
	{
		if (!IsPartialWithoutImplementation(method) && !HasConditionalAttribute(method))
		{
			return DiagnosticOutcome.None;
		}

		return new(DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodHasNoBody, argumentLocation, argumentDisplayName, name), IsFixableOnlyInUserCode: HasConditionalAttribute(method));
	}

	static bool IsMissingOrBodyless(DiagnosticInfo diagnostic) =>
		diagnostic.DescriptorId == BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound.Id || diagnostic.DescriptorId == BindablePropertyGeneratorDiagnostics.CallbackMethodHasNoBody.Id;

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

	// A [Conditional] callback cannot be fixed by any generator, so the diagnostic must stay even when another generator might write a missing one.
	readonly record struct DiagnosticOutcome(DiagnosticInfo? Diagnostic, bool IsFixableOnlyInUserCode = false)
	{
		public static DiagnosticOutcome None => default;
	}

	readonly record struct CallbackStep(string Expression, DiagnosticInfo? Diagnostic, bool IsFixableOnlyInUserCode = false)
	{
		public static implicit operator CallbackStep((string Expression, DiagnosticInfo? Diagnostic) step) => new(step.Expression, step.Diagnostic);

		public static CallbackStep From(string expression, DiagnosticOutcome outcome) => new(expression, outcome.Diagnostic, outcome.IsFixableOnlyInUserCode);
	}
}

public sealed record CallbackResolution(ImmutableDictionary<string, string> Expressions, ImmutableArray<DiagnosticInfo> Diagnostics, bool CanBeGenerated)
{
	public string GetExpression(string argumentName) => Expressions[argumentName];
}