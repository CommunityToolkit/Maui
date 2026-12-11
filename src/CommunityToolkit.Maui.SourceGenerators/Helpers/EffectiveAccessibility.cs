using Microsoft.CodeAnalysis;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// C# accessibility domains: Internal and Protected cannot be ordered against each other, so a plain comparison of <see cref="Accessibility"/> would give wrong results.
/// </summary>
static class EffectiveAccessibility
{
	public static bool IsAtLeastAsAccessibleAs(Accessibility candidate, Accessibility other)
	{
		if (candidate == other || candidate is Accessibility.Public || other is Accessibility.Private)
		{
			return true;
		}

		return candidate switch
		{
			Accessibility.ProtectedOrInternal => other is Accessibility.Internal or Accessibility.Protected or Accessibility.ProtectedAndInternal,
			Accessibility.Internal or Accessibility.Protected => other is Accessibility.ProtectedAndInternal,
			_ => false
		};
	}

	public static Accessibility GetLeastAccessible(Accessibility first, Accessibility second)
	{
		if (IsAtLeastAsAccessibleAs(first, second))
		{
			return second;
		}

		return IsAtLeastAsAccessibleAs(second, first) ? first : Accessibility.ProtectedAndInternal;
	}

	public static Accessibility GetForTypeAndContainers(INamedTypeSymbol type)
	{
		var accessibility = Accessibility.Public;
		for (var current = type; current is not null; current = current.ContainingType)
		{
			accessibility = GetLeastAccessible(accessibility, current.DeclaredAccessibility);
		}

		return accessibility;
	}

	// Every type argument and array element counts, because the compiler checks them all (List<Mode> is only as accessible as Mode).
	public static Accessibility GetForTypeIncludingTypeArguments(ITypeSymbol type, out ITypeSymbol leastAccessibleType)
	{
		leastAccessibleType = type;
		switch (type)
		{
			case IArrayTypeSymbol arrayType:
				return GetForTypeIncludingTypeArguments(arrayType.ElementType, out leastAccessibleType);

			case INamedTypeSymbol namedType when namedType.TypeKind is not TypeKind.Error:
				var accessibility = GetForTypeAndContainers(namedType);
				var leastAccessible = (ITypeSymbol)namedType;
				// Box<Mode>.Kind keeps Mode in the containing type's type arguments, not in its own.
				for (var current = namedType; current is not null; current = current.ContainingType)
				{
					foreach (var typeArgument in current.TypeArguments)
					{
						var argumentAccessibility = GetForTypeIncludingTypeArguments(typeArgument, out var argumentType);
						if (!IsAtLeastAsAccessibleAs(argumentAccessibility, accessibility))
						{
							leastAccessible = argumentType;
						}

						accessibility = GetLeastAccessible(accessibility, argumentAccessibility);
					}
				}

				leastAccessibleType = leastAccessible;
				return accessibility;

			default:
				return Accessibility.Public;
		}
	}
}