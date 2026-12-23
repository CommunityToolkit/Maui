using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// Resolves property initializer expressions to fully qualified C# code suitable for use
/// as the <c>defaultValue</c> parameter in <c>BindableProperty.Create</c>.
/// </summary>
static class InitializerExpressionResolver
{
	/// <summary>
	/// Attempts to resolve an initializer expression to a fully qualified C# expression string.
	/// Returns <c>null</c> if the expression cannot be resolved (e.g. collection expressions, complex lambdas).
	/// </summary>
	public static bool TryResolve(ExpressionSyntax expression, SemanticModel semanticModel, [NotNullWhen(true)] out string? resolvedExpressionString, VariableDeclaratorSyntax? declaredFieldInitializedByFactory = null)
	{
		var typeInfo = semanticModel.GetTypeInfo(expression);
		var conversion = semanticModel.GetConversion(expression);

		// The resolved text keeps the source type, which BindableProperty.Create rejects, and a cast would share one converted instance
		// (ImageSource = "a.png" creates a mutable FileImageSource), so the creator evaluates it per instance.
		if (conversion.IsUserDefined || ContainsExplicitUserDefinedCast(expression, semanticModel))
		{
			resolvedExpressionString = null;
			return false;
		}

		var host = new HostContext(semanticModel.GetEnclosingSymbol(expression.SpanStart)?.ContainingType, semanticModel.Compilation, declaredFieldInitializedByFactory);

		// Try symbolic resolution first, preserves readable identifiers like float.Epsilon
		if (TryResolveExpression(expression, semanticModel, host, out var resolved))
		{
			return TryConvertToPropertyType(resolved, typeInfo, conversion, out resolvedExpressionString);
		}

		// Fall back to constant folding, handles nameof(), some compiler-reduced expressions
		var constantValue = semanticModel.GetConstantValue(expression);
		if (constantValue.HasValue)
		{
			if (ReferencesFileLocalType(typeInfo.Type))
			{
				resolvedExpressionString = null;
				return false;
			}

			return TryConvertToPropertyType(FormatConstantValue(constantValue.Value, typeInfo.Type), typeInfo, conversion, out resolvedExpressionString);
		}

		resolvedExpressionString = null;
		return false;
	}

	static bool ContainsExplicitUserDefinedCast(ExpressionSyntax expression, SemanticModel semanticModel)
	{
		foreach (var cast in expression.DescendantNodesAndSelf().OfType<CastExpressionSyntax>())
		{
			var castType = semanticModel.GetTypeInfo(cast.Type).Type;
			if (castType is not null && semanticModel.ClassifyConversion(cast.Expression, castType, isExplicitInSource: true).IsUserDefined)
			{
				return true;
			}
		}

		return false;
	}

	// BindableProperty.Create boxes the default value as-is, so an int for a double property would throw during type initialization
	static bool TryConvertToPropertyType(string resolvedExpression, TypeInfo typeInfo, Conversion conversion, [NotNullWhen(true)] out string? convertedExpressionString)
	{
		var naturalType = typeInfo.Type;
		var propertyType = typeInfo.ConvertedType;

		if (naturalType is null
			|| propertyType is null
			|| conversion.IsIdentity
			|| conversion.IsReference
			|| conversion.IsBoxing
			|| conversion.IsNullLiteral
			|| conversion.IsDefaultLiteral
			|| SymbolEqualityComparer.Default.Equals(naturalType, propertyType))
		{
			convertedExpressionString = resolvedExpression;
			return true;
		}

		var naturalUnderlyingType = GetUnderlyingTypeOfNullable(naturalType);
		if (SymbolEqualityComparer.Default.Equals(naturalUnderlyingType, GetUnderlyingTypeOfNullable(propertyType)))
		{
			convertedExpressionString = resolvedExpression;
			return true;
		}

		if (conversion.IsNumeric || conversion.IsEnumeration || conversion.IsNullable || conversion.IsConstantExpression)
		{
			var qualifiedPropertyType = propertyType.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
			convertedExpressionString = $"({qualifiedPropertyType})({resolvedExpression})";
			return true;
		}

		convertedExpressionString = null;
		return false;
	}

	static ITypeSymbol GetUnderlyingTypeOfNullable(ITypeSymbol type) =>
		type is INamedTypeSymbol { IsGenericType: true, ConstructedFrom.SpecialType: SpecialType.System_Nullable_T } nullableType
			? nullableType.TypeArguments[0]
			: type;

	static bool ReferencesFileLocalType(ITypeSymbol? type) => GeneratedTypeNames.FindFileLocalType(type) is not null;

	static bool IsWritePosition(IdentifierNameSyntax identifier)
	{
		SyntaxNode target = identifier;
		if (target.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == identifier)
		{
			target = memberAccess;
		}

		switch (target.Parent)
		{
			case AssignmentExpressionSyntax assignment:
				return assignment.Left == target;
			case PrefixUnaryExpressionSyntax prefix:
				return prefix.IsKind(SyntaxKind.PreIncrementExpression) || prefix.IsKind(SyntaxKind.PreDecrementExpression);
			case PostfixUnaryExpressionSyntax:
				return true;
			case RefExpressionSyntax:
				return true;
			case ArgumentSyntax argument when argument.RefKindKeyword.IsKind(SyntaxKind.RefKeyword) || argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword):
				return true;
			case ArgumentSyntax { Parent: TupleExpressionSyntax } tupleElement:
				return IsDeconstructionTarget(tupleElement);
			default:
				return false;
		}
	}

	static bool IsDeconstructionTarget(SyntaxNode tupleElement)
	{
		SyntaxNode current = tupleElement;
		while (current.Parent is ArgumentSyntax or TupleExpressionSyntax)
		{
			current = current.Parent;
		}

		return current.Parent is AssignmentExpressionSyntax assignment && assignment.Left == current;
	}

	// A host field declared in another partial file is assigned before the generated BindableProperty reads it only because Roslyn orders generated trees after user trees; C# leaves that order undefined.
	// A static readonly field of the host is read while the host's own static fields (including the generated BindableProperty) initialize, which is before the user's static constructor body assigns it.
	static bool IsAssignedByStaticConstructorOfHost(IFieldSymbol field, INamedTypeSymbol? hostType)
	{
		if (hostType is null || field.IsConst || !SymbolEqualityComparer.Default.Equals(field.ContainingType.OriginalDefinition, hostType.OriginalDefinition))
		{
			return false;
		}

		var explicitStaticConstructors = hostType.StaticConstructors.Where(static constructor => !constructor.IsImplicitlyDeclared).ToList();
		if (explicitStaticConstructors.Count is 0)
		{
			return false;
		}

		var hasInitializer = field.DeclaringSyntaxReferences
			.Select(static reference => reference.GetSyntax())
			.OfType<VariableDeclaratorSyntax>()
			.Any(static declarator => declarator.Initializer is not null);
		if (!hasInitializer)
		{
			return true;
		}

		return explicitStaticConstructors
			.SelectMany(static constructor => constructor.DeclaringSyntaxReferences)
			.Select(static reference => reference.GetSyntax())
			.SelectMany(static constructorSyntax => constructorSyntax.DescendantNodes().OfType<IdentifierNameSyntax>())
			.Any(identifier => string.Equals(identifier.Identifier.ValueText, field.Name, StringComparison.Ordinal) && IsWritePosition(identifier));
	}

	// The user's field initializer runs in textual order among the host's static fields, so a host static readonly field declared after it is still unassigned when the factory runs.
	// Another type's static readonly field is read while that type initializes, which can happen inside the host's own static initialization, so what it reads counts too.
	static bool CanBeUnassignedWhenBindablePropertyIsCreated(IFieldSymbol field, HostContext host) =>
		CanBeUnassignedWhenBindablePropertyIsCreated(field, host, [], 0);

	static bool CanBeUnassignedWhenBindablePropertyIsCreated(IFieldSymbol field, HostContext host, HashSet<IFieldSymbol> visitedFields, int depth)
	{
		if (field.IsConst || host.Type is null)
		{
			return false;
		}

		if (SymbolEqualityComparer.Default.Equals(field.ContainingType.OriginalDefinition, host.Type.OriginalDefinition))
		{
			return IsAssignedByStaticConstructorOfHost(field, host.Type) || IsDeclaredAfterFactoryInitializer(field, host);
		}

		return depth < maximumDependencyDepth
			&& SymbolEqualityComparer.Default.Equals(field.ContainingAssembly, host.Type.ContainingAssembly)
			&& field.DeclaringSyntaxReferences.Length > 0
			&& (host.DeclaredFieldInitializedByFactory is not null || HasExplicitStaticConstructor(host.Type))
			&& visitedFields.Add(field)
			&& ReadsFieldThatCanBeUnassigned(field, host, visitedFields, depth);
	}

	static bool HasExplicitStaticConstructor(INamedTypeSymbol type) => type.StaticConstructors.Any(static constructor => !constructor.IsImplicitlyDeclared);

	static bool IsDeclaredAfterFactoryInitializer(IFieldSymbol field, HostContext host)
	{
		if (host.DeclaredFieldInitializedByFactory is null)
		{
			return false;
		}

		var declarator = field.DeclaringSyntaxReferences.Select(static reference => reference.GetSyntax()).OfType<VariableDeclaratorSyntax>().FirstOrDefault();
		return declarator is null
			|| declarator.SyntaxTree != host.DeclaredFieldInitializedByFactory.SyntaxTree
			|| declarator.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Span != host.DeclaredFieldInitializedByFactory.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Span
			|| declarator.SpanStart >= host.DeclaredFieldInitializedByFactory.SpanStart;
	}

	static bool ReadsFieldThatCanBeUnassigned(IFieldSymbol field, HostContext host, HashSet<IFieldSymbol> visitedFields, int depth)
	{
		var nodesRunDuringTypeInitialization = field.DeclaringSyntaxReferences
			.Select(static reference => reference.GetSyntax())
			.OfType<VariableDeclaratorSyntax>()
			.Select(static declarator => (SyntaxNode?)declarator.Initializer)
			.Concat(field.ContainingType.StaticConstructors
				.Where(static constructor => !constructor.IsImplicitlyDeclared)
				.SelectMany(static constructor => constructor.DeclaringSyntaxReferences)
				.Select(static reference => (SyntaxNode?)reference.GetSyntax()))
			.OfType<SyntaxNode>();

		foreach (var node in nodesRunDuringTypeInitialization)
		{
			if (!host.Compilation.ContainsSyntaxTree(node.SyntaxTree))
			{
				continue;
			}

			var semanticModel = host.Compilation.GetSemanticModel(node.SyntaxTree);
			foreach (var name in node.DescendantNodesAndSelf().OfType<SimpleNameSyntax>())
			{
				if (semanticModel.GetSymbolInfo(name).Symbol is IFieldSymbol { IsStatic: true } readField
					&& CanBeUnassignedWhenBindablePropertyIsCreated(readField, host, visitedFields, depth + 1))
				{
					return true;
				}
			}
		}

		return false;
	}

	readonly record struct HostContext(INamedTypeSymbol? Type, Compilation Compilation, VariableDeclaratorSyntax? DeclaredFieldInitializedByFactory);

	const int maximumDependencyDepth = 8;

	static bool TryResolveExpression(ExpressionSyntax expression, SemanticModel semanticModel, HostContext host, [NotNullWhen(true)] out string? resolvedExpressionString)
	{
		switch (expression)
		{
			case LiteralExpressionSyntax literal:
				if (literal.IsKind(SyntaxKind.DefaultLiteralExpression))
				{
					var defaultLiteralType = semanticModel.GetTypeInfo(literal).Type;
					if (defaultLiteralType is not null && !ReferencesFileLocalType(defaultLiteralType))
					{
						resolvedExpressionString = $"default({defaultLiteralType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})";
						return true;
					}
				}

				resolvedExpressionString = literal.Token.Text;
				return true;

			case PrefixUnaryExpressionSyntax prefixUnary:
				if (!TryResolveExpression(prefixUnary.Operand, semanticModel, host, out var operand))
				{
					resolvedExpressionString = null;
					return false;
				}

				// Joining two prefix operators without a separator lexes "- -1" as the decrement operator "--1"
				resolvedExpressionString = prefixUnary.Operand is PrefixUnaryExpressionSyntax
					? $"{prefixUnary.OperatorToken.Text}({operand})"
					: $"{prefixUnary.OperatorToken.Text}{operand}";
				return true;

			case MemberAccessExpressionSyntax memberAccess:
				return TryResolveMemberAccess(memberAccess, semanticModel, host, out resolvedExpressionString);

			case IdentifierNameSyntax identifier:
				return TryResolveIdentifier(identifier, semanticModel, host, out resolvedExpressionString);

			case GenericNameSyntax:
			case AliasQualifiedNameSyntax:
				return TryResolveQualifiedTypeOrNamespace(expression, semanticModel, out resolvedExpressionString);

			case PredefinedTypeSyntax:
				// Keywords like int, double, string, valid as-is in generated code
				resolvedExpressionString = expression.ToString();
				return true;

			case CastExpressionSyntax castExpression:
				if (!TryResolveExpression(castExpression.Expression, semanticModel, host, out var innerExpression))
				{
					resolvedExpressionString = null;
					return false;
				}

				var castType = semanticModel.GetTypeInfo(castExpression.Type).Type;
				if (castType is null || ReferencesFileLocalType(castType))
				{
					resolvedExpressionString = null;
					return false;
				}

				var qualifiedCastType = castType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
				resolvedExpressionString = $"({qualifiedCastType}){innerExpression}";

				return true;

			case ParenthesizedExpressionSyntax paren:
				if (!TryResolveExpression(paren.Expression, semanticModel, host, out var inner))
				{
					resolvedExpressionString = null;
					return false;
				}

				resolvedExpressionString = $"({inner})";
				return true;

			case BinaryExpressionSyntax binary:
				if (!TryResolveExpression(binary.Left, semanticModel, host, out var left) || !TryResolveExpression(binary.Right, semanticModel, host, out var right))
				{
					resolvedExpressionString = null;
					return false;
				}

				resolvedExpressionString = $"{left} {binary.OperatorToken.Text} {right}";
				return true;

			case DefaultExpressionSyntax defaultExpr:
				if (defaultExpr.Type is not null)
				{
					var defType = semanticModel.GetTypeInfo(defaultExpr.Type).Type;
					if (defType is not null && !ReferencesFileLocalType(defType))
					{
						resolvedExpressionString = $"default({defType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})";
						return true;
					}
				}

				resolvedExpressionString = null;
				return false;

			case InvocationExpressionSyntax:
				// Invocations (e.g. Guid.NewGuid(), TimeSpan.FromSeconds(5)) may return different
				// values per call; resolve only if GetConstantValue can fold them (e.g. nameof()).
				resolvedExpressionString = null;
				return false;

			case ObjectCreationExpressionSyntax objectCreation:
				var objectCreationType = semanticModel.GetTypeInfo(objectCreation).Type;
				if (objectCreationType is null || !objectCreationType.IsValueType || ReferencesFileLocalType(objectCreationType))
				{
					resolvedExpressionString = null;
					return false;
				}

				// Could incorrectly drop the initializer block if present, so early exit in that case
				// to avoid this. If required can add a traversal to resolve the initializer block,
				// but probably a rare case so not worth the complexity for now.
				if (objectCreation.Initializer is not null)
				{
					resolvedExpressionString = null;
					return false;
				}

				return TryResolveObjectCreation(objectCreation, semanticModel, host, out resolvedExpressionString);

			default:
				// Collection expressions, lambdas, etc., cannot resolve
				resolvedExpressionString = null;
				return false;
		}
	}

	static bool TryResolveMemberAccess(MemberAccessExpressionSyntax memberAccess, SemanticModel semanticModel, HostContext host, [NotNullWhen(true)] out string? memberAccessString)
	{
		// Only resolve member accesses that are provably safe to evaluate once and share
		// across all instances (type/namespace navigation, const fields, static readonly fields).
		// Reject static properties (e.g. DateTimeOffset.UtcNow) which may return different
		// values per call or have side effects.
		var symbol = semanticModel.GetSymbolInfo(memberAccess).Symbol;
		switch (symbol)
		{
			case INamedTypeSymbol namedType when !ReferencesFileLocalType(namedType):
			case INamespaceSymbol:
				break; // Type/namespace navigation, always safe
			case IFieldSymbol { IsConst: true } constField when !ReferencesFileLocalType(constField.ContainingType):
				break; // Compile-time constants (including enum members)
			case IFieldSymbol { IsStatic: true, IsReadOnly: true } staticReadonlyField
				when !ReferencesFileLocalType(staticReadonlyField.ContainingType) && !CanBeUnassignedWhenBindablePropertyIsCreated(staticReadonlyField, host):
				break; // Static readonly fields (e.g. TimeSpan.Zero)
			default:
				memberAccessString = null;
				return false; // Reject properties, non-readonly fields, methods, etc.
		}

		if (!TryResolveExpression(memberAccess.Expression, semanticModel, host, out var receiver))
		{
			memberAccessString = null;
			return false;
		}

		memberAccessString = symbol is INamedTypeSymbol receiverType
			? receiverType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
			: $"{receiver}.{GeneratedTypeNames.EscapeIdentifier(memberAccess.Name.Identifier.ValueText)}";
		return true;
	}

	static bool TryResolveQualifiedTypeOrNamespace(ExpressionSyntax expression, SemanticModel semanticModel, [NotNullWhen(true)] out string? qualifiedString)
	{
		// An extern alias has no spelling that works inside the generated file, so its receiver stays on the creator path.
		if (expression is AliasQualifiedNameSyntax aliasQualifiedName
			&& !aliasQualifiedName.Alias.Identifier.IsKind(SyntaxKind.GlobalKeyword)
			&& semanticModel.GetAliasInfo(aliasQualifiedName.Alias)?.Target is INamespaceSymbol { IsGlobalNamespace: true })
		{
			qualifiedString = null;
			return false;
		}

		switch (semanticModel.GetSymbolInfo(expression).Symbol)
		{
			case INamedTypeSymbol namedType when !ReferencesFileLocalType(namedType):
				qualifiedString = namedType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
				return true;
			case INamespaceSymbol namespaceSymbol:
				qualifiedString = namespaceSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
				return true;
			default:
				qualifiedString = null;
				return false;
		}
	}

	static bool TryResolveIdentifier(IdentifierNameSyntax identifier, SemanticModel semanticModel, HostContext host, [NotNullWhen(true)] out string? identifierString)
	{
		var symbolInfo = semanticModel.GetSymbolInfo(identifier);
		var symbol = symbolInfo.Symbol;

		if (symbol is null)
		{
			identifierString = null;
			return false;
		}

		// For type references (e.g. the "ValidationBehaviorDefaults" in "ValidationBehaviorDefaults.Flags")
		if (symbol is INamedTypeSymbol typeSymbol)
		{
			if (ReferencesFileLocalType(typeSymbol))
			{
				identifierString = null;
				return false;
			}

			identifierString = typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
			return true;
		}

		// For namespace references (e.g. "System" in "System.TimeSpan.Zero")
		if (symbol is INamespaceSymbol namespaceSymbol)
		{
			identifierString = namespaceSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
			return true;
		}

		if (symbol is IFieldSymbol { IsConst: true } or IFieldSymbol { IsStatic: true, IsReadOnly: true })
		{
			var containingType = symbol.ContainingType;
			if (containingType is not null && !ReferencesFileLocalType(containingType) && !CanBeUnassignedWhenBindablePropertyIsCreated((IFieldSymbol)symbol, host))
			{
				identifierString = $"{containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}.{GeneratedTypeNames.EscapeIdentifier(symbol.Name)}";
				return true;
			}
		}

		identifierString = null;
		return false;
	}

	static bool TryResolveObjectCreation(ObjectCreationExpressionSyntax objectCreation, SemanticModel semanticModel, HostContext host, [NotNullWhen(true)] out string? objectCreationString)
	{
		var typeInfo = semanticModel.GetTypeInfo(objectCreation);
		if (typeInfo.Type is null)
		{
			objectCreationString = null;
			return false;
		}

		var qualifiedTypeName = typeInfo.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

		if (objectCreation.ArgumentList is null || objectCreation.ArgumentList.Arguments.Count is 0)
		{
			objectCreationString = $"new {qualifiedTypeName}()";
			return true;
		}

		var args = new List<string>(objectCreation.ArgumentList.Arguments.Count);
		foreach (var arg in objectCreation.ArgumentList.Arguments)
		{
			if (!arg.RefKindKeyword.IsKind(SyntaxKind.RefKeyword) && !arg.RefKindKeyword.IsKind(SyntaxKind.OutKeyword) && TryResolveExpression(arg.Expression, semanticModel, host, out var resolved))
			{
				var argumentValue = arg.RefKindKeyword.IsKind(SyntaxKind.InKeyword) ? $"in {resolved}" : resolved;
				args.Add(arg.NameColon is null ? argumentValue : $"{GeneratedTypeNames.EscapeIdentifier(arg.NameColon.Name.Identifier.ValueText)}: {argumentValue}");
			}
			else
			{
				objectCreationString = null;
				return false;
			}
		}

		objectCreationString = $"new {qualifiedTypeName}({string.Join(", ", args)})";
		return true;
	}

	static string FormatConstantValue(object? value, ITypeSymbol? typeSymbol)
	{
		if (value is null)
		{
			return "null";
		}

		// For enum types, cast the underlying value to the enum type
		if (typeSymbol is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType)
		{
			var qualifiedType = enumType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
			var underlyingValue = ConstantFormatter.Format(value);
			return underlyingValue.StartsWith("-", StringComparison.Ordinal)
				? $"({qualifiedType})({underlyingValue})"
				: $"({qualifiedType}){underlyingValue}";
		}

		if (typeSymbol is not null && RequiresExplicitCastToKeepType(typeSymbol.SpecialType))
		{
			return $"({typeSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})({ConstantFormatter.Format(value)})";
		}

		return ConstantFormatter.Format(value);
	}

	// A bare integer literal is an int, so boxing it would register Int32 instead of the declared narrower type
	static bool RequiresExplicitCastToKeepType(SpecialType specialType) =>
		specialType is SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_IntPtr or SpecialType.System_UIntPtr;
}