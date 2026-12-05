using Microsoft.CodeAnalysis;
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
		"System.Version",
		"Microsoft.Maui.Graphics.Color",
		"System.Collections.ObjectModel.ReadOnlyCollection`1",
		"System.Collections.ObjectModel.ReadOnlyDictionary`2",
		"System.Collections.Generic.IReadOnlyList`1",
		"System.Collections.Generic.IReadOnlyCollection`1",
		"System.Collections.Generic.IReadOnlyDictionary`2",
		"System.Collections.Generic.IReadOnlySet`1",
	};

	const string immutableCollectionsNamespace = "System.Collections.Immutable";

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
		if (string.Equals(containingNamespace, immutableCollectionsNamespace, StringComparison.Ordinal))
		{
			return false;
		}

		return definition.ContainingType is not null || !immutableOrReadOnlyTypeMetadataNames.Contains($"{containingNamespace}.{definition.MetadataName}");
	}

	/// <summary>
	/// A static field always holds one instance. A static property does only when the compiler wrote its backing field, because a property with its own getter may build a new instance on every read.
	/// </summary>
	internal static bool IsStaticMemberHoldingSharedInstance(ISymbol member, out ITypeSymbol memberType)
	{
		memberType = null!;
		switch (member)
		{
			case IFieldSymbol { IsStatic: true, IsConst: false } field when IsMutableReferenceType(field.Type):
				memberType = field.Type;
				return true;

			case IPropertySymbol { IsStatic: true, IsIndexer: false } property when IsMutableReferenceType(property.Type) && HasCompilerWrittenBackingField(property):
				memberType = property.Type;
				return true;

			default:
				return false;
		}
	}

	public static Diagnostic? GetInitializerDiagnostic(SemanticModel semanticModel, PropertyDeclarationSyntax propertyDeclaration, string propertyName, CancellationToken cancellationToken)
	{
		if (propertyDeclaration.Initializer?.Value is not ExpressionSyntax initializerValue || semanticModel.GetOperation(initializerValue, cancellationToken) is not IOperation initializerOperation)
		{
			return null;
		}

		var sharedReference = GetSharedStaticReferenceThroughParenthesesAndConversions(initializerOperation);
		return sharedReference is null ? null : CreateDiagnostic(sharedReference, propertyName, "used as its initializer", sharedReference.Syntax.GetLocation(), additionalLocations: []);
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
			.SelectMany(returnedValue => FindSharedStaticReferences(returnedValue))
			.GroupBy(static reference => reference.Syntax)
			.Select(group => CreateDiagnostic(group.First(), propertyName, clause, creatorArgumentLocation, [group.First().Syntax.GetLocation()]))
			.ToList();
	}

	static string GetCreatorNameAsWritten(AttributeData attributeData)
	{
		var creatorArgument = attributeData.NamedArguments.FirstOrDefault(static argument => string.Equals(argument.Key, creatorArgumentName, StringComparison.Ordinal)).Value;
		return creatorArgument.Value is string creatorName ? creatorName.Trim() : string.Empty;
	}

	static Diagnostic CreateDiagnostic(IOperation sharedReference, string propertyName, string clause, Location location, IEnumerable<Location> additionalLocations)
	{
		var member = sharedReference is IFieldReferenceOperation fieldReference ? (ISymbol)fieldReference.Field : ((IPropertyReferenceOperation)sharedReference).Property;
		var kind = member is IFieldSymbol ? "field" : "property";
		return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.DefaultValueIsSharedStaticInstance, location, additionalLocations, properties: null, propertyName, kind, $"{member.ContainingType.Name}.{member.Name}", clause);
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
			IMethodSymbol method => FindReturnedValuesOfMethod(compilation, method.PartialImplementationPart ?? method, visitedCreators, cancellationToken),
			IFieldSymbol field => FindDelegateValuesOfDeclarations(compilation, field.DeclaringSyntaxReferences, visitedCreators, cancellationToken),
			IPropertySymbol property => FindDelegateValuesOfDeclarations(compilation, property.DeclaringSyntaxReferences, visitedCreators, cancellationToken),
			_ => []
		};
	}

	static IEnumerable<IOperation> FindReturnedValuesOfMethod(Compilation compilation, IMethodSymbol method, HashSet<ISymbol> visitedCreators, CancellationToken cancellationToken)
	{
		foreach (var reference in method.DeclaringSyntaxReferences)
		{
			var declaration = reference.GetSyntax(cancellationToken);
			if (compilation.GetSemanticModel(declaration.SyntaxTree).GetOperation(declaration, cancellationToken) is IMethodBodyOperation body)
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

	static IOperation? GetSharedStaticReferenceThroughParenthesesAndConversions(IOperation operation) =>
		IsSharedStaticReference(Unwrap(operation)) ? Unwrap(operation) : null;

	static bool IsSharedStaticReference(IOperation operation) => operation switch
	{
		IFieldReferenceOperation fieldReference => IsStaticMemberHoldingSharedInstance(fieldReference.Field, out _),
		IPropertyReferenceOperation propertyReference => IsStaticMemberHoldingSharedInstance(propertyReference.Property, out _),
		_ => false
	};

	// The returned expression can pick the static in only one branch, so every branch is searched.
	static IEnumerable<IOperation> FindSharedStaticReferences(IOperation returnedValue)
	{
		var operation = Unwrap(returnedValue);
		switch (operation)
		{
			case IConditionalOperation conditional:
				foreach (var reference in FindSharedStaticReferences(conditional.WhenTrue))
				{
					yield return reference;
				}

				if (conditional.WhenFalse is IOperation whenFalse)
				{
					foreach (var reference in FindSharedStaticReferences(whenFalse))
					{
						yield return reference;
					}
				}

				break;

			case ICoalesceOperation coalesce:
				foreach (var reference in FindSharedStaticReferences(coalesce.Value).Concat(FindSharedStaticReferences(coalesce.WhenNull)))
				{
					yield return reference;
				}

				break;

			case ISwitchExpressionOperation switchExpression:
				foreach (var reference in switchExpression.Arms.SelectMany(static arm => FindSharedStaticReferences(arm.Value)))
				{
					yield return reference;
				}

				break;

			default:
				if (IsSharedStaticReference(operation))
				{
					yield return operation;
				}

				break;
		}
	}
}
