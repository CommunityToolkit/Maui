using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Decides whether making a type public is safe: C# rejects a public type whose base type, interfaces or externally visible members use a type that is less accessible (CS0050, CS0051, CS0052, CS0053, CS0060, CS0061).
/// </summary>
static class PublicTypeExposure
{
	/// <summary>
	/// Making <paramref name="type"/> public lets the generated public accessors use the attached property type only when every other type in it is public already.
	/// </summary>
	public static bool CanBeMadePublicForAttachedProperty(INamedTypeSymbol type, ITypeSymbol attachedPropertyType) =>
		CanBeMadePublic(type) && IsPublicAfterChange(attachedPropertyType, type);

	public static ITypeSymbol? FindAttachedPropertyType(SyntaxNode root, SemanticModel semanticModel, Diagnostic attributeDiagnostic, CancellationToken cancellationToken) =>
		root.FindNode(attributeDiagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<AttributeSyntax>() is AttributeSyntax attribute
		&& semanticModel.GetSymbolInfo(attribute, cancellationToken).Symbol is IMethodSymbol { ContainingType.TypeArguments.Length: 1 } constructor
			? constructor.ContainingType.TypeArguments[0]
			: null;

	static bool CanBeMadePublic(INamedTypeSymbol type)
	{
		if (type.DeclaredAccessibility is Accessibility.Public
			|| type.DeclaringSyntaxReferences.Length is not 1
			|| type.ContainingType is INamedTypeSymbol containingType && !IsPublicTypeAndContainers(containingType))
		{
			return false;
		}

		if (type.BaseType is INamedTypeSymbol baseType && !IsPublicAfterChange(baseType, type))
		{
			return false;
		}

		// A public class may implement an internal interface; only an interface's own base interfaces must be as accessible (CS0061).
		return (type.TypeKind is not TypeKind.Interface || type.Interfaces.All(interfaceType => IsPublicAfterChange(interfaceType, type)))
			&& type.GetMembers().All(member => !IsVisibleOutsideType(member) || GetExposedTypes(member).All(exposedType => IsPublicAfterChange(exposedType, type)));
	}

	static bool IsPublicTypeAndContainers(INamedTypeSymbol type)
	{
		for (var current = type; current is not null; current = current.ContainingType)
		{
			if (current.DeclaredAccessibility is not Accessibility.Public)
			{
				return false;
			}
		}

		return true;
	}

	static bool IsVisibleOutsideType(ISymbol member) =>
		member.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal;

	static IEnumerable<ITypeSymbol> GetExposedTypes(ISymbol member)
	{
		switch (member)
		{
			case IFieldSymbol field:
				yield return field.Type;
				break;

			case IPropertySymbol property:
				yield return property.Type;
				foreach (var parameter in property.Parameters)
				{
					yield return parameter.Type;
				}

				break;

			case IEventSymbol eventSymbol:
				yield return eventSymbol.Type;
				break;

			case IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.Constructor or MethodKind.UserDefinedOperator or MethodKind.Conversion } method:
				yield return method.ReturnType;
				foreach (var parameter in method.Parameters)
				{
					yield return parameter.Type;
				}

				break;
		}
	}

	// The type being changed counts as public because the edit makes it so.
	static bool IsPublicAfterChange(ITypeSymbol exposedType, INamedTypeSymbol changedType)
	{
		switch (exposedType)
		{
			case IArrayTypeSymbol arrayType:
				return IsPublicAfterChange(arrayType.ElementType, changedType);

			case IPointerTypeSymbol pointerType:
				return IsPublicAfterChange(pointerType.PointedAtType, changedType);

			case INamedTypeSymbol namedType:
				for (var current = namedType; current is not null; current = current.ContainingType)
				{
					var isChangedType = SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, changedType);
					if (!isChangedType && current.DeclaredAccessibility is not Accessibility.Public)
					{
						return false;
					}

					if (current.TypeArguments.Any(typeArgument => !IsPublicAfterChange(typeArgument, changedType)))
					{
						return false;
					}

					if (isChangedType)
					{
						break;
					}
				}

				return true;

			default:
				return true;
		}
	}
}