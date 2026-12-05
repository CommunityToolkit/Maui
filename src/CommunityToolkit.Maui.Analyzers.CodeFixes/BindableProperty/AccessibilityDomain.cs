using Microsoft.CodeAnalysis;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Decides whether a member with a given accessibility can have a given type without error CS0053 (inconsistent accessibility).
/// </summary>
static class AccessibilityDomain
{
	[Flags]
	internal enum Domain
	{
		None = 0,
		DerivedTypesInAssembly = 1,
		DerivedTypesOutsideAssembly = 2,
		OtherTypesInAssembly = 4,
		OtherTypesOutsideAssembly = 8,
		Everywhere = DerivedTypesInAssembly | DerivedTypesOutsideAssembly | OtherTypesInAssembly | OtherTypesOutsideAssembly,
	}

	public static bool CanExposeType(INamedTypeSymbol containingType, Accessibility memberAccessibility, ITypeSymbol exposedType)
	{
		var memberDomain = GetDomain(memberAccessibility) & GetDomain(containingType);
		return (memberDomain & ~GetDomain(exposedType)) is Domain.None;
	}

	static Domain GetDomain(ITypeSymbol type) => type switch
	{
		INamedTypeSymbol namedType => GetDomain(namedType),
		IArrayTypeSymbol arrayType => GetDomain(arrayType.ElementType),
		IPointerTypeSymbol pointerType => GetDomain(pointerType.PointedAtType),
		_ => Domain.Everywhere
	};

	static Domain GetDomain(INamedTypeSymbol namedType)
	{
		var domain = GetDomain(namedType.DeclaredAccessibility);
		if (namedType.ContainingType is INamedTypeSymbol containingType)
		{
			domain &= GetDomain(containingType);
		}

		foreach (var typeArgument in namedType.TypeArguments)
		{
			domain &= GetDomain(typeArgument);
		}

		return domain;
	}

	internal static Domain GetDomain(Accessibility accessibility) => accessibility switch
	{
		Accessibility.Private => Domain.None,
		Accessibility.ProtectedAndInternal => Domain.DerivedTypesInAssembly,
		Accessibility.Protected => Domain.DerivedTypesInAssembly | Domain.DerivedTypesOutsideAssembly,
		Accessibility.Internal => Domain.DerivedTypesInAssembly | Domain.OtherTypesInAssembly,
		Accessibility.ProtectedOrInternal => Domain.DerivedTypesInAssembly | Domain.DerivedTypesOutsideAssembly | Domain.OtherTypesInAssembly,
		_ => Domain.Everywhere
	};
}