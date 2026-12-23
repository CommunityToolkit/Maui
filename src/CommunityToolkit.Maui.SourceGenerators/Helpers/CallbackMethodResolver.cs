using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// Checks the callback names of [BindableProperty] and [AttachedBindableProperty] against the declaring type with C# rules. The generators use the expressions; the callback analyzer reports the diagnostics, because only it sees the code that other generators write.
/// The file that calls a callback by its name repeats none of the developer's non-global using directives, so a name that only those provide is qualified. Code goes to another file, which repeats them (see <see cref="InlineCallbackSources"/>).
/// </summary>
static class CallbackMethodResolver
{
	const string bindablePropertyMetadataName = "Microsoft.Maui.Controls.BindableProperty";

	internal static ImmutableArray<CallbackKind> CallbackKinds { get; } =
	[
		new("ValidateValueMethodName", "ValidateValueDelegate", "bool (BindableObject bindable, object value)"),
		new("PropertyChangedMethodName", "BindingPropertyChangedDelegate", "void (BindableObject bindable, object oldValue, object newValue)"),
		new("PropertyChangingMethodName", "BindingPropertyChangingDelegate", "void (BindableObject bindable, object oldValue, object newValue)"),
		new("CoerceValueMethodName", "CoerceValueDelegate", "object (BindableObject bindable, object value)"),
		new("DefaultValueCreatorMethodName", "CreateDefaultValueDelegate", "object (BindableObject bindable)"),
	];

	internal static bool TryGetCallbackKind(string argumentName, out CallbackKind callbackKind)
	{
		foreach (var kind in CallbackKinds)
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

	public static CallbackResolution ResolveAll(SemanticModel semanticModel, AttributeData attributeData, string declaringTypeName, INamedTypeSymbol? fileLocalHost, CancellationToken cancellationToken)
	{
		var attributeSyntax = attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken) as AttributeSyntax;
		var lookupPosition = GetLookupPosition(attributeSyntax);
		var expressions = ImmutableDictionary.CreateBuilder<string, CallbackExpression>(StringComparer.Ordinal);
		var diagnostics = ImmutableArray.CreateBuilder<DiagnosticInfo>();
		var canBeGenerated = true;

		foreach (var callbackKind in CallbackKinds)
		{
			var (expression, diagnostic, canAnotherGeneratorFix, isCode) = Resolve(semanticModel, attributeData, attributeSyntax, lookupPosition, callbackKind, declaringTypeName, fileLocalHost, cancellationToken);
			expressions[callbackKind.ArgumentName] = new CallbackExpression(expression, isCode);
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

	static CallbackStep Resolve(SemanticModel semanticModel, AttributeData attributeData, AttributeSyntax? attributeSyntax, int lookupPosition, CallbackKind callbackKind, string declaringTypeName, INamedTypeSymbol? fileLocalHost, CancellationToken cancellationToken)
	{
		var namedArgument = attributeData.NamedArguments.FirstOrDefault(argument => argument.Key == callbackKind.ArgumentName).Value;
		if (namedArgument.Value is not string untrimmedName)
		{
			return ("null", null);
		}

		var name = untrimmedName.Trim();
		var argumentSyntax = attributeSyntax?.ArgumentList?.Arguments.FirstOrDefault(argument => argument.NameEquals?.Name.Identifier.ValueText == callbackKind.ArgumentName);
		var argumentLocation = argumentSyntax?.GetLocation();

		// Pasting a string that does not parse breaks the generated file's syntax, and no generator can declare a member with such a name. A keyword such as "event" (from nameof(@event)) is an identifier that the generated code escapes.
		var isIdentifier = SyntaxFacts.IsValidIdentifier(name);
		var parsedName = SyntaxFactory.ParseExpression(name, options: attributeSyntax?.SyntaxTree.Options);
		if (!isIdentifier && parsedName.GetDiagnostics().FirstOrDefault(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error) is Diagnostic syntaxError)
		{
			return (name, name.Contains("=>", StringComparison.Ordinal) || parsedName.DescendantNodesAndSelf().OfType<AnonymousFunctionExpressionSyntax>().Any()
				? CreateCodeDoesNotCompileDiagnostic(argumentLocation, callbackKind.ArgumentName, syntaxError)
				: DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, callbackKind.ArgumentName, name, declaringTypeName, callbackKind.SignatureText));
		}

		// Code can use members that only another generator's output declares, such as the field of another [BindableProperty] or an x:Name element, so only the compiler can judge it, in the generated file.
		if (!isIdentifier && !IsMemberName(parsedName))
		{
			return CallbackStep.FromCode(name);
		}

		var step = ResolveMember(semanticModel, argumentSyntax, lookupPosition, callbackKind, name, isIdentifier, parsedName, argumentLocation, declaringTypeName, fileLocalHost, cancellationToken);
		return isIdentifier || !NeedsUsingDirectivesInside(parsedName) ? step : step with { Expression = name, IsCode = true };
	}

	internal static DiagnosticInfo CreateCodeDoesNotCompileDiagnostic(Location? argumentLocation, string argumentName, Diagnostic error) =>
		DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackCodeDoesNotCompile, argumentLocation, argumentName, $"{error.Id}: {error.GetMessage(CultureInfo.InvariantCulture)}");

	static CallbackStep ResolveMember(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, int lookupPosition, CallbackKind callbackKind, string name, bool isIdentifier, ExpressionSyntax parsedName, Location? argumentLocation, string declaringTypeName, INamedTypeSymbol? fileLocalHost, CancellationToken cancellationToken)
	{
		var argumentDisplayName = callbackKind.ArgumentName;

		var delegateType = semanticModel.Compilation.GetTypeByMetadataName($"{bindablePropertyMetadataName}+{callbackKind.DelegateTypeName}");

		if (name.Contains('.'))
		{
			return delegateType is null
				? (name, null)
				: ResolveDottedString(semanticModel, argumentSyntax, lookupPosition, name, parsedName, delegateType, callbackKind, argumentLocation, argumentDisplayName, declaringTypeName, cancellationToken);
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
				return CheckPassThroughExpression(semanticModel, argumentSyntax, name, passThroughConversion.MethodSymbol, argumentLocation, argumentDisplayName, declaringTypeName, fileLocalHost, cancellationToken);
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
				return (name, null);
			}

			var inaccessibleCallbacks = FindInaccessibleCallbacks(semanticModel, lookupPosition, parsedName);
			if (!inaccessibleCallbacks.IsEmpty)
			{
				return new(expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackIsInaccessible, argumentLocation, argumentDisplayName, name, declaringTypeName).AddDeclarationLocationOf(GetSingleSymbol(inaccessibleCallbacks)), CanAnotherGeneratorFix: true);
			}

			if (delegateType is not null && parsedName is GenericNameSyntax genericName && FindGenericCallbackThatDoesNotConvert(semanticModel, lookupPosition, genericName) is IMethodSymbol existingGenericCallback)
			{
				var diagnostic = existingGenericCallback.IsStatic
					? DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch, argumentLocation, argumentDisplayName, name, callbackKind.DelegateTypeName, callbackKind.SignatureText)
					: DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic, argumentLocation, argumentDisplayName, name, existingGenericCallback.ContainingType.Name);
				return new(expression, diagnostic, CanAnotherGeneratorAddMethod(existingGenericCallback.ContainingType, genericName.Identifier.ValueText, cancellationToken));
			}

			return new(expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, argumentDisplayName, name, declaringTypeName, callbackKind.SignatureText), CanAnotherGeneratorFix: true);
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
				return new(expression, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch, argumentLocation, argumentDisplayName, name, callbackKind.DelegateTypeName, callbackKind.SignatureText).AddDeclarationLocationOf(GetSingleSymbol(candidateSymbols)), CanAnotherGeneratorAddMethod(receivingType, name, cancellationToken) || CanGeneratedBaseClassFixCallback(semanticModel, argumentSyntax, candidateSymbols, delegateType, cancellationToken));
			}

			return CallbackStep.From(expression, CheckConvertedMethod(conversion.MethodSymbol, receivingType, argumentLocation, argumentDisplayName, name, declaringTypeName, fileLocalHost: null, cancellationToken));
		}

		return (expression, null);
	}

	// A method group with type arguments, such as "OnChanged<int>", follows the rules of a callback name.
	static CallbackStep CheckPassThroughExpression(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, string name, IMethodSymbol? method, Location? argumentLocation, string argumentDisplayName, string declaringTypeName, INamedTypeSymbol? fileLocalHost, CancellationToken cancellationToken)
	{
		if (method is null)
		{
			return (name, null);
		}

		var hostType = GetHostType(semanticModel, argumentSyntax, cancellationToken);
		var isReachableBySimpleName = hostType is null || IsDeclaredInHostOrItsBasesOrEnclosingTypes(method, hostType);
		var hostThatCannotBeExtended = isReachableBySimpleName ? fileLocalHost : null;
		if (hostThatCannotBeExtended is null && GeneratedTypeNames.FindFileLocalTypeNamedByMethod(method) is INamedTypeSymbol fileLocalType)
		{
			return (name, DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.FileLocalCallbackType, argumentLocation, argumentDisplayName, name, fileLocalType.Name).AddDeclarationLocationsOf(fileLocalType));
		}

		return CallbackStep.From(name, CheckConvertedMethod(method, isReachableBySimpleName ? hostType : method.ContainingType, argumentLocation, argumentDisplayName, name, declaringTypeName, hostThatCannotBeExtended, cancellationToken));
	}

	// 17.0.0 pasted a dotted string as written. It stays as written wherever the generated file can resolve it, and otherwise only its first name is qualified.
	static CallbackStep ResolveDottedString(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, int lookupPosition, string name, ExpressionSyntax parsedExpression, INamedTypeSymbol delegateType, CallbackKind callbackKind, Location? argumentLocation, string argumentDisplayName, string declaringTypeName, CancellationToken cancellationToken)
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
			var expression = QualifyFirstNameTheGeneratedFileCannotSee(semanticModel, GetHostType(semanticModel, argumentSyntax, cancellationToken), lookupPosition, name, parsedExpression, cancellationToken);
			return new(expression.Text, outcome.Diagnostic, outcome.CanAnotherGeneratorFix, expression.IsCode);
		}

		if (boundCallbacks.IsEmpty)
		{
			var canAnotherGeneratorFix = CanAnotherGeneratorAddMethodToReceiver(semanticModel, lookupPosition, parsedExpression, cancellationToken);
			var inaccessibleCallbacks = symbolInfo.CandidateReason is CandidateReason.Inaccessible ? symbolInfo.CandidateSymbols.Where(IsCallbackCandidate).ToImmutableArray() : ImmutableArray<ISymbol>.Empty;
			var unresolvedDiagnostic = inaccessibleCallbacks.IsEmpty
				? DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound, argumentLocation, argumentDisplayName, name, declaringTypeName, callbackKind.SignatureText)
				: DiagnosticInfo.Create(BindablePropertyGeneratorDiagnostics.CallbackIsInaccessible, argumentLocation, argumentDisplayName, name, declaringTypeName, callbackKind.SignatureText).AddDeclarationLocationOf(GetSingleSymbol(inaccessibleCallbacks));
			if (!CanGeneratedBaseClassFixCallback(semanticModel, argumentSyntax, inaccessibleCallbacks, delegateType, cancellationToken))
			{
				return new(name, unresolvedDiagnostic, canAnotherGeneratorFix);
			}

			var expression = QualifyFirstNameTheGeneratedFileCannotSee(semanticModel, GetHostType(semanticModel, argumentSyntax, cancellationToken), lookupPosition, name, parsedExpression, cancellationToken);
			return new(expression.Text, unresolvedDiagnostic, CanAnotherGeneratorFix: true, expression.IsCode);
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

	// Everything but a member name, optionally behind type or member names, is code. Only such a name can be declared by another generator.
	static bool IsMemberName(ExpressionSyntax expression) => expression switch
	{
		SimpleNameSyntax => true,
		MemberAccessExpressionSyntax { RawKind: (int)SyntaxKind.SimpleMemberAccessExpression, Name: SimpleNameSyntax } memberAccess => IsTypeOrMemberName(memberAccess.Expression),
		_ => false,
	};

	static bool IsTypeOrMemberName(ExpressionSyntax expression) => expression is AliasQualifiedNameSyntax or QualifiedNameSyntax || IsMemberName(expression);

	// In a dotted name only the first name depends on the using directives, but type arguments ("Changed<Status>") and an alias before "::" do so too.
	static bool NeedsUsingDirectivesInside(ExpressionSyntax memberName) =>
		memberName.DescendantNodesAndSelf().Any(static node => node is GenericNameSyntax || (node is AliasQualifiedNameSyntax aliasQualifiedName && !aliasQualifiedName.Alias.Identifier.IsKind(SyntaxKind.GlobalKeyword)));

	// A generator can add a method only to a type of this compilation that is partial all the way out, and not where a field, property, event or nested type already owns the name.
	static bool CanAnotherGeneratorAddMethod(INamedTypeSymbol? receivingType, string methodName, CancellationToken cancellationToken) =>
		receivingType is not null
		&& GeneratedTypeNames.CanOtherCodeAddMembers(receivingType, cancellationToken)
		&& receivingType.GetMembers(methodName).All(static member => member is IMethodSymbol);

	// Until another generator adds the base class of the host, a protected callback of that base class is inaccessible.
	static bool CanGeneratedBaseClassFixCallback(SemanticModel semanticModel, AttributeArgumentSyntax? argumentSyntax, ImmutableArray<ISymbol> callbacks, INamedTypeSymbol? delegateType, CancellationToken cancellationToken) =>
		delegateType is not null
		&& callbacks.OfType<IMethodSymbol>().Any(method => IsProtectedStaticMethod(method) && HasShapeOfDelegate(semanticModel.Compilation, method, delegateType))
		&& GetHostType(semanticModel, argumentSyntax, cancellationToken) is INamedTypeSymbol hostType
		&& BindablePropertyRules.CanAnotherGeneratorAddBaseClass(hostType, cancellationToken);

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

	static CallbackExpression QualifyFirstNameTheGeneratedFileCannotSee(SemanticModel semanticModel, INamedTypeSymbol? hostType, int lookupPosition, string name, ExpressionSyntax parsedExpression, CancellationToken cancellationToken)
	{
		var firstName = FindFirstName(parsedExpression);
		if (firstName is null || hostType is null)
		{
			return new(name);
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

			// With a host property named like its type (Badge Badge), C# reads Badge.OnChanged as a member of the type only where the type's using directive applies.
			if (GetValueType(firstSymbol) is INamedTypeSymbol valueType && string.Equals(valueType.Name, firstName.Identifier.ValueText, StringComparison.Ordinal) && !IsVisibleToGeneratedCode(semanticModel.Compilation, valueType, hostType, cancellationToken))
			{
				return new(name, IsCode: true);
			}

			qualifiedFirstName = firstSymbol is null || IsVisibleToGeneratedCode(semanticModel.Compilation, firstSymbol, hostType, cancellationToken) ? null : QualifyThroughDeclaration(firstSymbol);
		}

		return new(qualifiedFirstName is null
			? name
			: string.Concat(name.Substring(0, firstName.SpanStart), qualifiedFirstName, name.Substring(firstName.Span.End)));
	}

	static ITypeSymbol? GetValueType(ISymbol? symbol) => symbol switch
	{
		IPropertySymbol property => property.Type,
		IFieldSymbol field => field.Type,
		_ => null,
	};

	static IdentifierNameSyntax? FindFirstName(ExpressionSyntax expression)
	{
		while (expression is MemberAccessExpressionSyntax memberAccess)
		{
			expression = memberAccess.Expression;
		}

		return expression as IdentifierNameSyntax;
	}

	// "global" in "global::" is an alias that no directive declares.
	internal static bool IsGlobalAlias(IAliasSymbol alias, CancellationToken cancellationToken) =>
		alias.DeclaringSyntaxReferences.All(reference => reference.GetSyntax(cancellationToken) is UsingDirectiveSyntax usingDirective && usingDirective.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword));

	static string? QualifyThroughDeclaration(ISymbol symbol) => symbol switch
	{
		INamedTypeSymbol type => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
		IFieldSymbol or IPropertySymbol when symbol.ContainingType is not null => $"{symbol.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(symbol.Name)}",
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
			// nameof(Other.M) evaluates to just "M", so the callback is called through its declaring type.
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

		// The member came from a "using static" import, so it is called through its declaring type.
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

	// No known member name makes Roslyn throw here, but one that did would lose all generator output (CS8785) or crash the analyzer (AD0001), so its callback text is then used unchecked.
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
		if (parsedExpression.ContainsDiagnostics || !IsMemberName(parsedExpression))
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

	readonly record struct CallbackStep(string Expression, DiagnosticInfo? Diagnostic, bool CanAnotherGeneratorFix = false, bool IsCode = false)
	{
		public static implicit operator CallbackStep((string Expression, DiagnosticInfo? Diagnostic) step) => new(step.Expression, step.Diagnostic);

		public static CallbackStep From(string expression, DiagnosticOutcome outcome) => new(expression, outcome.Diagnostic, outcome.CanAnotherGeneratorFix);

		public static CallbackStep FromCode(string code) => new(code, Diagnostic: null, IsCode: true);
	}
}

/// <param name="Text">What the generated code calls the callback by, or the code of the callback.</param>
/// <param name="IsCode">Whether <paramref name="Text"/> is code as the developer wrote it, which only compiles next to the using directives of the developer's file.</param>
public readonly record struct CallbackExpression(string Text, bool IsCode = false);

public sealed record CallbackResolution(ImmutableDictionary<string, CallbackExpression> Expressions, ImmutableArray<DiagnosticInfo> Diagnostics, bool CanBeGenerated)
{
	public string GetExpression(string argumentName) => Expressions[argumentName].Text;

	/// <summary>
	/// The argument of the BindableProperty.Create call: the callback's name, or a call of the generated method that holds its code.
	/// </summary>
	public string GetCreateArgument(string argumentName, string propertyName) =>
		Expressions[argumentName].IsCode ? $"{InlineCallbackSources.GetMethodName(propertyName, argumentName)}()" : GetExpression(argumentName);
}