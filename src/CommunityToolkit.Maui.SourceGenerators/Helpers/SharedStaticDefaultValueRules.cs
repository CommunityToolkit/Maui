using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// MCTSG043: a default value that is a static field or property holding a mutable reference-type instance, which every bindable object then shares.
/// </summary>
static class SharedStaticDefaultValueRules
{
	const string creatorArgumentName = "DefaultValueCreatorMethodName";

	// Written as metadata names so a type is recognized without loading it, and so a generic type is matched by its definition.
	static readonly HashSet<string> immutableOrReadOnlyTypeMetadataNames = new(StringComparer.Ordinal)
	{
		"System.Type",
		"System.Uri",
		"Microsoft.Maui.Easing",
		"System.Version",
		"Microsoft.Maui.Graphics.Color",
		"System.Collections.ObjectModel.ReadOnlyCollection`1",
		"System.Collections.ObjectModel.ReadOnlyDictionary`2",
		"System.Collections.ObjectModel.ReadOnlyObservableCollection`1",
		"System.Collections.ObjectModel.ReadOnlySet`1",
		"System.Collections.Generic.IReadOnlyList`1",
		"System.Collections.Generic.IReadOnlyCollection`1",
		"System.Collections.Generic.IReadOnlyDictionary`2",
		"System.Collections.Generic.IReadOnlySet`1",
		"System.Collections.Generic.IEnumerable`1",
		"System.Collections.IEnumerable",
	};

	const string immutableCollectionsNamespace = "System.Collections.Immutable";
	const string frozenCollectionsNamespace = "System.Collections.Frozen";

	/// <summary>
	/// Sharing one instance of a type that cannot change, or that exposes no way to change it, is harmless and often intended (a Color, a Uri), so only mutable types count.
	/// A value type is copied on every read, and object, a type parameter or a delegate tells nothing about what the instance can do, so none of them is reported.
	/// </summary>
	internal static bool IsMutableReferenceType(ITypeSymbol type)
	{
		if (type.IsValueType
			|| type.TypeKind is TypeKind.Delegate or TypeKind.TypeParameter or TypeKind.Dynamic or TypeKind.Pointer or TypeKind.FunctionPointer or TypeKind.Error
			|| type.SpecialType is SpecialType.System_String or SpecialType.System_Object)
		{
			return false;
		}

		var definition = type.OriginalDefinition;
		var containingNamespace = definition.ContainingNamespace?.ToDisplayString() ?? string.Empty;
		if (string.Equals(containingNamespace, immutableCollectionsNamespace, StringComparison.Ordinal) || string.Equals(containingNamespace, frozenCollectionsNamespace, StringComparison.Ordinal))
		{
			return false;
		}

		return definition.ContainingType is not null || !immutableOrReadOnlyTypeMetadataNames.Contains($"{containingNamespace}.{definition.MetadataName}");
	}

	/// <summary>
	/// A static field always holds one instance. A static property does only when the compiler wrote its backing field, because a property with its own getter may build a new instance on every read.
	/// A static property of another project is never reported: its backing field is private, so a project reference sees it (IDE) and a package reference does not (build), and both must give the same result.
	/// A read-only member that is set to null shares nothing, but only its own project's syntax is trusted for that: a referenced project's syntax exists in the IDE and not in a build.
	/// </summary>
	internal static bool IsStaticMemberHoldingSharedInstance(ISymbol member, IAssemblySymbol analyzedAssembly) => member switch
	{
		IFieldSymbol { IsStatic: true, IsConst: false } field => IsMutableReferenceType(field.Type)
			&& !(SymbolEqualityComparer.Default.Equals(field.ContainingAssembly, analyzedAssembly) && IsReadOnlyMemberSetToNull(field)),
		IPropertySymbol { IsStatic: true, IsIndexer: false } property => IsMutableReferenceType(property.Type)
			&& SymbolEqualityComparer.Default.Equals(property.ContainingAssembly, analyzedAssembly)
			&& HasCompilerWrittenBackingField(property)
			&& !IsReadOnlyMemberSetToNull(property),
		_ => false
	};

	static bool IsReadOnlyMemberSetToNull(ISymbol member)
	{
		var isReadOnly = member switch
		{
			IFieldSymbol field => field.IsReadOnly,
			IPropertySymbol property => property.SetMethod is null,
			_ => false
		};

		return isReadOnly && member.DeclaringSyntaxReferences.Any(reference => IsNullOrDefaultInitializer(reference.GetSyntax()));
	}

	static bool IsNullOrDefaultInitializer(SyntaxNode declaration)
	{
		var initializerValue = declaration switch
		{
			VariableDeclaratorSyntax variable => variable.Initializer?.Value,
			PropertyDeclarationSyntax property => property.Initializer?.Value,
			_ => null
		};

		while (initializerValue is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression })
		{
			initializerValue = initializerValue is ParenthesizedExpressionSyntax parenthesized ? parenthesized.Expression : ((PostfixUnaryExpressionSyntax)initializerValue).Operand;
		}

		return initializerValue is LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NullLiteralExpression or (int)SyntaxKind.DefaultLiteralExpression }
			or DefaultExpressionSyntax;
	}

	public static Diagnostic? GetInitializerDiagnostic(SemanticModel semanticModel, PropertyDeclarationSyntax propertyDeclaration, string propertyName, CancellationToken cancellationToken)
	{
		if (propertyDeclaration.Initializer?.Value is not ExpressionSyntax initializerValue || semanticModel.GetOperation(initializerValue, cancellationToken) is not IOperation initializerOperation)
		{
			return null;
		}

		var sharedReference = GetSharedStaticReferenceThroughParenthesesAndConversions(initializerOperation, semanticModel.Compilation.Assembly);
		return sharedReference is null ? null : CreateDiagnostic(sharedReference, propertyName, "used as its initializer", "give each object its own instance instead", sharedReference.Syntax.GetLocation(), additionalLocations: []);
	}

	/// <summary>
	/// The diagnostic is reported at the creator argument of the attribute, which lies inside the declaration that the analyzer is looking at, so IDEs and test harnesses treat it as local.
	/// The returned expression, which can be in another type or file, is its additional location, and the code fix edits it there.
	/// </summary>
	public static IEnumerable<Diagnostic> GetCreatorDiagnostics(SemanticModel attributeSemanticModel, AttributeData attributeData, string propertyName, string creatorExpression, CancellationToken cancellationToken)
	{
		var creatorNameAsWritten = GetCreatorNameAsWritten(attributeData);
		var creatorArgumentLocation = (attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken) as AttributeSyntax)?.ArgumentList?.Arguments
			.FirstOrDefault(static argument => string.Equals(argument.NameEquals?.Name.Identifier.ValueText, creatorArgumentName, StringComparison.Ordinal))?.GetLocation();
		if (creatorNameAsWritten.Length is 0 || creatorArgumentLocation is null || CallbackMethodResolver.FindDefaultValueCreator(attributeSemanticModel, attributeData, creatorExpression, cancellationToken) is not ISymbol creator)
		{
			return [];
		}

		var clause = $"returned by the creator '{creatorNameAsWritten}'";
		return FindReturnedValues(attributeSemanticModel.Compilation, creator, new HashSet<ISymbol>(SymbolEqualityComparer.Default), cancellationToken)
			.SelectMany(returnedValue => FindSharedStaticReferences(returnedValue, attributeSemanticModel.Compilation.Assembly))
			.GroupBy(static reference => reference.Syntax)
			.Select(group => CreateDiagnostic(group.First(), propertyName, clause, "return a new instance instead", creatorArgumentLocation, [group.First().Syntax.GetLocation()]))
			.ToList();
	}

	static string GetCreatorNameAsWritten(AttributeData attributeData)
	{
		var creatorArgument = attributeData.NamedArguments.FirstOrDefault(static argument => string.Equals(argument.Key, creatorArgumentName, StringComparison.Ordinal)).Value;
		return creatorArgument.Value is string creatorName ? creatorName.Trim() : string.Empty;
	}

	static Diagnostic CreateDiagnostic(IOperation sharedReference, string propertyName, string clause, string fixHint, Location location, IEnumerable<Location> additionalLocations)
	{
		var member = sharedReference is IFieldReferenceOperation fieldReference ? (ISymbol)fieldReference.Field : ((IPropertyReferenceOperation)sharedReference).Property;
		var kind = member is IFieldSymbol ? "field" : "property";
		return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.DefaultValueIsSharedStaticInstance, location, additionalLocations, properties: null, propertyName, kind, $"{member.ContainingType.Name}.{member.Name}", clause, fixHint);
	}

	static bool HasCompilerWrittenBackingField(IPropertySymbol property) =>
		property.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

	// A lambda, an anonymous method or a local function returns to its own caller, so its returns say nothing about what the creator returns.
	static IEnumerable<IOperation> FindReturnedValues(Compilation compilation, ISymbol creator, HashSet<ISymbol> visitedCreators, CancellationToken cancellationToken)
	{
		if (!visitedCreators.Add(creator))
		{
			return [];
		}

		return creator switch
		{
			IMethodSymbol method => FindReturnedValuesOfMethod(compilation, method.PartialImplementationPart ?? method, cancellationToken),
			IFieldSymbol field => FindDelegateValuesOfDeclarations(compilation, field.DeclaringSyntaxReferences, visitedCreators, cancellationToken),
			IPropertySymbol property => FindDelegateValuesOfDeclarations(compilation, property.DeclaringSyntaxReferences, visitedCreators, cancellationToken),
			_ => []
		};
	}

	static IEnumerable<IOperation> FindReturnedValuesOfMethod(Compilation compilation, IMethodSymbol method, CancellationToken cancellationToken)
	{
		foreach (var reference in method.DeclaringSyntaxReferences)
		{
			var declaration = reference.GetSyntax(cancellationToken);
			if (compilation.ContainsSyntaxTree(declaration.SyntaxTree) && compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(declaration, cancellationToken) is IMethodBodyOperation body)
			{
				foreach (var returnedValue in FindReturnedValuesOfBody(body.BlockBody ?? body.ExpressionBody))
				{
					yield return returnedValue;
				}
			}
		}
	}

	static IEnumerable<IOperation> FindReturnedValuesOfBody(IOperation? body)
	{
		if (body is null)
		{
			yield break;
		}

		var pending = new Stack<IOperation>();
		pending.Push(body);
		while (pending.Count > 0)
		{
			var operation = pending.Pop();
			if (operation is IReturnOperation { ReturnedValue: IOperation returnedValue })
			{
				yield return returnedValue;
			}

			foreach (var child in operation.ChildOperations)
			{
				if (child is not (IAnonymousFunctionOperation or ILocalFunctionOperation))
				{
					pending.Push(child);
				}
			}
		}
	}

	// A delegate field or property holds the creator as a lambda, an anonymous method or a method group, so what the creator returns is found one level further in.
	static IEnumerable<IOperation> FindDelegateValuesOfDeclarations(Compilation compilation, IEnumerable<SyntaxReference> declarations, HashSet<ISymbol> visitedCreators, CancellationToken cancellationToken)
	{
		foreach (var reference in declarations)
		{
			var declaration = reference.GetSyntax(cancellationToken);
			if (!compilation.ContainsSyntaxTree(declaration.SyntaxTree))
			{
				continue;
			}

			var semanticModel = compilation.GetSemanticModel(declaration.SyntaxTree);
			foreach (var delegateExpression in GetDelegateExpressions(declaration))
			{
				if (semanticModel.GetOperation(delegateExpression, cancellationToken) is not IOperation delegateOperation)
				{
					continue;
				}

				foreach (var returnedValue in FindReturnedValuesOfDelegate(compilation, delegateOperation, visitedCreators, cancellationToken))
				{
					yield return returnedValue;
				}
			}
		}
	}

	static IEnumerable<SyntaxNode> GetDelegateExpressions(SyntaxNode declaration)
	{
		switch (declaration)
		{
			case VariableDeclaratorSyntax { Initializer.Value: ExpressionSyntax initializerValue }:
				yield return initializerValue;
				break;

			case PropertyDeclarationSyntax property:
				if (property.Initializer?.Value is ExpressionSyntax propertyInitializer)
				{
					yield return propertyInitializer;
				}

				if (property.ExpressionBody?.Expression is ExpressionSyntax expressionBody)
				{
					yield return expressionBody;
				}

				foreach (var returnStatement in property.AccessorList?.Accessors.SelectMany(static accessor => accessor.Body?.DescendantNodes().OfType<ReturnStatementSyntax>() ?? []) ?? [])
				{
					if (returnStatement.Expression is ExpressionSyntax returnedExpression)
					{
						yield return returnedExpression;
					}
				}

				break;
		}
	}

	static IEnumerable<IOperation> FindReturnedValuesOfDelegate(Compilation compilation, IOperation delegateOperation, HashSet<ISymbol> visitedCreators, CancellationToken cancellationToken)
	{
		switch (Unwrap(delegateOperation))
		{
			case IDelegateCreationOperation delegateCreation:
				return FindReturnedValuesOfDelegate(compilation, delegateCreation.Target, visitedCreators, cancellationToken);

			case IAnonymousFunctionOperation anonymousFunction:
				return FindReturnedValuesOfBody(anonymousFunction.Body);

			case IMethodReferenceOperation methodReference:
				return FindReturnedValues(compilation, methodReference.Method.OriginalDefinition, visitedCreators, cancellationToken);

			default:
				return [];
		}
	}

	static IOperation Unwrap(IOperation operation)
	{
		while (true)
		{
			switch (operation)
			{
				case IConversionOperation conversion:
					operation = conversion.Operand;
					break;

				case IParenthesizedOperation parenthesized:
					operation = parenthesized.Operand;
					break;

				default:
					return operation;
			}
		}
	}

	static IOperation? GetSharedStaticReferenceThroughParenthesesAndConversions(IOperation operation, IAssemblySymbol analyzedAssembly) =>
		IsSharedStaticReference(Unwrap(operation), analyzedAssembly) ? Unwrap(operation) : null;

	static bool IsSharedStaticReference(IOperation operation, IAssemblySymbol analyzedAssembly) => operation switch
	{
		IFieldReferenceOperation fieldReference => IsStaticMemberHoldingSharedInstance(fieldReference.Field, analyzedAssembly),
		IPropertyReferenceOperation propertyReference => IsStaticMemberHoldingSharedInstance(propertyReference.Property, analyzedAssembly),
		_ => false
	};

	// The returned expression can pick the static in only one branch, so every branch is searched.
	static IEnumerable<IOperation> FindSharedStaticReferences(IOperation returnedValue, IAssemblySymbol analyzedAssembly)
	{
		var operation = Unwrap(returnedValue);
		switch (operation)
		{
			case IConditionalOperation conditional:
				foreach (var reference in FindSharedStaticReferences(conditional.WhenTrue, analyzedAssembly))
				{
					yield return reference;
				}

				if (conditional.WhenFalse is IOperation whenFalse)
				{
					foreach (var reference in FindSharedStaticReferences(whenFalse, analyzedAssembly))
					{
						yield return reference;
					}
				}

				break;

			case ICoalesceOperation coalesce:
				foreach (var reference in FindSharedStaticReferences(coalesce.Value, analyzedAssembly).Concat(FindSharedStaticReferences(coalesce.WhenNull, analyzedAssembly)))
				{
					yield return reference;
				}

				break;

			case ISwitchExpressionOperation switchExpression:
				foreach (var reference in switchExpression.Arms.SelectMany(arm => FindSharedStaticReferences(arm.Value, analyzedAssembly)))
				{
					yield return reference;
				}

				break;

			default:
				if (IsSharedStaticReference(operation, analyzedAssembly))
				{
					yield return operation;
				}

				break;
		}
	}
}