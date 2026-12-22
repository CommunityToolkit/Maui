using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// The [BindableProperty] rules, shared by the generator and the analyzer.
/// The generator skips a property for which <see cref="CanBeGenerated"/> is false; the analyzer reports what <see cref="GetBlockingDiagnostic(IPropertySymbol, PropertyDeclarationSyntax, CancellationToken)"/> returns for it.
/// </summary>
static class BindablePropertyRules
{
	public static Diagnostic? GetBlockingDiagnostic(IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax, CancellationToken cancellationToken) =>
		GetBlockingDiagnostic(propertySymbol, propertyDeclarationSyntax, includeAccessModifierChecks: true, includeBaseClassCheck: true, cancellationToken);

	/// <summary>
	/// Whether the generator writes the property. A base class that another generator may still add does not block it: the analyzer sees that generator's output and reports MCTSG037 when the class is still no BindableObject.
	/// </summary>
	public static bool CanBeGenerated(IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax, CancellationToken cancellationToken)
	{
		// Next to an implementation part of the user, a generated one is CS9251, a declaration error that hides MCTSG037 from `dotnet build`.
		var isImplementedByUser = propertySymbol.PartialImplementationPart is not null;
		var includeBaseClassCheck = isImplementedByUser || !CanAnotherGeneratorAddBaseClass(propertySymbol.ContainingType, cancellationToken);
		return GetBlockingDiagnostic(propertySymbol, propertyDeclarationSyntax, includeAccessModifierChecks: true, includeBaseClassCheck, cancellationToken) is null;
	}

	// XAML code-behind may leave out its base class, because the XAML source generator writes it in another part of the class, which no other generator sees.
	public static bool CanAnotherGeneratorAddBaseClass(INamedTypeSymbol host, CancellationToken cancellationToken)
	{
		if (DerivesFromBindableObject(host))
		{
			return false;
		}

		var rootClass = host;
		while (rootClass.BaseType is INamedTypeSymbol baseClass && baseClass.SpecialType is not SpecialType.System_Object)
		{
			rootClass = baseClass;
		}

		// A record can only derive from another record and a static class from nothing, so neither becomes a BindableObject.
		return rootClass is { TypeKind: TypeKind.Class, IsRecord: false, IsStatic: false } && GeneratedTypeNames.CanOtherCodeAddMembers(rootClass, cancellationToken);
	}

	/// <summary>
	/// What would still block the property once the explicit interface specifier and the accessibility are fixed, so a code fix for MCTSG005 or MCTSG006 is only offered when its result is clean.
	/// </summary>
	internal static Diagnostic? GetBlockingDiagnosticIgnoringAccessModifiers(IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax, CancellationToken cancellationToken) =>
		GetBlockingDiagnostic(propertySymbol, propertyDeclarationSyntax, includeAccessModifierChecks: false, includeBaseClassCheck: true, cancellationToken);

	static Diagnostic? GetBlockingDiagnostic(IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax, bool includeAccessModifierChecks, bool includeBaseClassCheck, CancellationToken cancellationToken)
	{
		var hasInitializer = propertyDeclarationSyntax.Initializer is not null;
		var declarationDiagnostic = GetDeclarationDiagnostic(propertySymbol, propertyDeclarationSyntax, hasInitializer, includeAccessModifierChecks, includeBaseClassCheck);
		if (declarationDiagnostic is not null)
		{
			return declarationDiagnostic;
		}

		var (isReadOnlyBindableProperty, _) = GetSetterAccessibility(propertySymbol);
		if (isReadOnlyBindableProperty && TryCreateReadOnlyKeyNameCollisionDiagnostic(propertySymbol, propertyDeclarationSyntax, out var keyNameCollisionDiagnostic))
		{
			return keyNameCollisionDiagnostic;
		}

		var nonFieldMemberDiagnostic = DeclaredBindablePropertyFields.GetNonFieldMemberDiagnostic(propertySymbol.ContainingType, propertySymbol.Name, propertyDeclarationSyntax.Identifier.GetLocation());
		if (nonFieldMemberDiagnostic is not null)
		{
			return nonFieldMemberDiagnostic;
		}

		return DeclaredBindablePropertyFields.Find(propertySymbol.ContainingType, propertySymbol.Name) is IFieldSymbol declaredField
			? DeclaredBindablePropertyFields.GetBlockingDiagnostic(propertySymbol.ContainingType, declaredField, propertySymbol.Name, propertyDeclarationSyntax.Identifier.GetLocation(), cancellationToken)
			: null;
	}

	public static Diagnostic? GetInitializerIgnoredDiagnostic(IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax, AttributeData attributeData) =>
		propertyDeclarationSyntax.Initializer is null
			? null
			: Diagnostic.Create(BindablePropertyGeneratorDiagnostics.InitializerIgnoredBecauseCreatorIsSet, propertyDeclarationSyntax.Identifier.GetLocation(), propertySymbol.Name, GetCreatorMethodNameAsWritten(attributeData), propertyDeclarationSyntax.Initializer.Value.ToString().Trim(), "initializer");

	// Reported but not skipped: the override can still be generated, and the Error keeps later support for overrides additive.
	public static Diagnostic? GetOverrideHidesBaseDiagnostic(IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax) =>
		OverridesBindableProperty(propertySymbol)
			? Diagnostic.Create(BindablePropertyGeneratorDiagnostics.OverrideHidesBaseBindableProperty, propertyDeclarationSyntax.Identifier.GetLocation(), propertySymbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), propertySymbol.OverriddenProperty?.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ?? string.Empty, propertySymbol.Name)
			: null;

	public static Diagnostic? GetIndexerDiagnostic(IPropertySymbol indexerSymbol, IndexerDeclarationSyntax indexerDeclarationSyntax)
	{
		if (!indexerSymbol.IsPartialDefinition)
		{
			return null;
		}

		// With a user-written implementation part the code builds (17.0.0 ignored the attribute), so an Error would break it.
		return indexerSymbol.PartialImplementationPart is not null
			? null
			: Diagnostic.Create(BindablePropertyGeneratorDiagnostics.BindablePropertyOnIndexer, indexerDeclarationSyntax.ThisKeyword.GetLocation(), indexerSymbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static (bool IsReadOnlyBindableProperty, string? SetterAccessibility) GetSetterAccessibility(IPropertySymbol propertySymbol)
	{
		if (propertySymbol.SetMethod is null)
		{
			return (true, null);
		}

		return GetSetterAccessibility(propertySymbol.DeclaredAccessibility, propertySymbol.SetMethod.DeclaredAccessibility);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static (bool IsReadOnlyBindableProperty, string? SetterAccessibility) GetSetterAccessibility(Accessibility propertyAccessibility, Accessibility setterAccessibility)
	{
		return (propertyAccessibility, setterAccessibility) switch
		{
			(_, Accessibility.Private) => (true, "private "),
			(_, Accessibility.ProtectedAndInternal) => (true, "private protected "),
			(_, Accessibility.Protected) => (true, "protected "),
			(Accessibility.Internal, Accessibility.Internal) => (false, " "), // Keep the SetterAccessibility empty because the Property is Internal and the setter will inherit that accessbility modified, e.g. `internal string Test { get; set; }`
			(_, Accessibility.Internal) => (false, "internal "),
			(Accessibility.ProtectedOrInternal, Accessibility.ProtectedOrInternal) => (false, " "), // Keep the SetterAccessibility empty because the Property is protected internal and the setter will inherit that accessbility modified, e.g. `protected internal string Test { get; set; }`
			(_, Accessibility.ProtectedOrInternal) => (false, "protected internal "),
			(_, Accessibility.Public) => (false, " "), // Keep the SetterAccessibility empty because the Property is public and the setter will inherit that accessbility modified, e.g. `public string Test { get; set; }`
			_ => (false, " ") // Unreachable: GetDeclarationDiagnostic rejects every other setter accessibility before this runs.
		};
	}

	static string GetCreatorMethodNameAsWritten(AttributeData attributeData)
	{
		var creatorArgument = attributeData.NamedArguments.FirstOrDefault(static argument => argument.Key is "DefaultValueCreatorMethodName").Value;
		return creatorArgument.Value is string creatorMethodName ? creatorMethodName.Trim() : string.Empty;
	}

	// The base's attribute counts even when its own property was skipped and has no generated field; a compiled base exposes the field itself.
	static bool OverridesBindableProperty(IPropertySymbol propertySymbol)
	{
		for (var current = propertySymbol.OverriddenProperty; current is not null; current = current.OverriddenProperty)
		{
			if (HasBindablePropertyAttribute(current) || current.ContainingType.GetMembers(string.Concat(current.Name, "Property")).Any(IsStaticBindablePropertyField))
			{
				return true;
			}
		}

		return false;
	}

	static bool IsStaticBindablePropertyField(ISymbol member) =>
		member is IFieldSymbol { IsStatic: true, Type: INamedTypeSymbol fieldType } && IsMauiBindablePropertyType(fieldType);

	static bool IsMauiBindablePropertyType(INamedTypeSymbol type) => SymbolMatching.IsNamedType(type, "Microsoft.Maui.Controls.BindableProperty");

	// Of two read-only properties with the same key name, the one declared later (file path, then position) is reported, so the result does not depend on the order the compiler visits them in.
	static bool TryCreateReadOnlyKeyNameCollisionDiagnostic(IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax, [NotNullWhen(true)] out Diagnostic? diagnostic)
	{
		diagnostic = null;
		var keyName = BindablePropertyKeyNames.Create(propertySymbol.Name);

		foreach (var otherProperty in propertySymbol.ContainingType.GetMembers().OfType<IPropertySymbol>())
		{
			if (SymbolEqualityComparer.Default.Equals(otherProperty, propertySymbol) || !IsDeclaredBefore(otherProperty, propertyDeclarationSyntax) || !HasBindablePropertyAttribute(otherProperty) || !otherProperty.IsPartialDefinition || otherProperty.Name.Length is 0)
			{
				continue;
			}

			var isOtherReadOnly = GetSetterAccessibility(otherProperty).IsReadOnlyBindableProperty;
			if (isOtherReadOnly && BindablePropertyKeyNames.Create(otherProperty.Name).Equals(keyName, StringComparison.Ordinal))
			{
				diagnostic = Diagnostic.Create(BindablePropertyGeneratorDiagnostics.ReadOnlyKeyNameCollision, propertyDeclarationSyntax.Identifier.GetLocation(), propertySymbol.Name, keyName, propertySymbol.ContainingType.Name);
				return true;
			}
		}

		return false;
	}

	static bool HasBindablePropertyAttribute(IPropertySymbol propertySymbol) => SymbolMatching.HasAttribute(propertySymbol, SymbolMatching.BindablePropertyAttributeMetadataName);

	static bool IsDeclaredBefore(IPropertySymbol otherProperty, PropertyDeclarationSyntax propertyDeclarationSyntax)
	{
		var otherReference = otherProperty.DeclaringSyntaxReferences.FirstOrDefault();
		if (otherReference is null)
		{
			return false;
		}

		var pathComparison = string.CompareOrdinal(otherReference.SyntaxTree.FilePath, propertyDeclarationSyntax.SyntaxTree.FilePath);
		return pathComparison < 0 || (pathComparison is 0 && otherReference.Span.Start < propertyDeclarationSyntax.Span.Start);
	}

	static Diagnostic? GetDeclarationDiagnostic(IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax, bool hasInitializer, bool includeAccessModifierChecks, bool includeBaseClassCheck)
	{
		var location = propertyDeclarationSyntax.Identifier.GetLocation();

		if (includeAccessModifierChecks && (propertyDeclarationSyntax.ExplicitInterfaceSpecifier is not null || !propertySymbol.ExplicitInterfaceImplementations.IsDefaultOrEmpty))
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.ExplicitInterfaceImplementation, location, propertySymbol.Name);
		}

		if (includeAccessModifierChecks && !IsSupportedPropertyAccessibility(propertySymbol.DeclaredAccessibility))
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.UnsupportedPropertyAccessibility, location, propertySymbol.Name, GetAccessibilityDisplayText(propertySymbol.DeclaredAccessibility));
		}

		if (includeAccessModifierChecks && propertySymbol.SetMethod is not null && !IsSupportedSetterAccessibility(propertySymbol.SetMethod.DeclaredAccessibility))
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.UnsupportedSetterAccessibility, location, propertySymbol.Name);
		}

		var fileLocalHost = GeneratedTypeNames.FindFileLocalType(propertySymbol.ContainingType);
		if (fileLocalHost is not null)
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.FileLocalBindablePropertyHost, location, GeneratedTypeNames.GetDeclarationLocations(fileLocalHost), properties: null, propertySymbol.Name, fileLocalHost.Name);
		}

		if (includeBaseClassCheck && !DerivesFromBindableObject(propertySymbol.ContainingType))
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.BindablePropertyHostIsNotBindableObject, location, propertySymbol.Name, propertySymbol.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat));
		}

		if (propertySymbol.IsStatic)
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.StaticBindableProperty, location, propertySymbol.Name);
		}

		if (!propertySymbol.IsPartialDefinition)
		{
			var (problem, howToFix) = propertySymbol.PartialDefinitionPart is not null
				? ("is on the implementing declaration of a partial property", "put [BindableProperty] on the defining declaration instead")
				: ("is not partial", "add the 'partial' modifier");
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.NonPartialBindableProperty, location, propertySymbol.Name, problem, howToFix);
		}

		if (propertySymbol.GetMethod is null)
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.SetOnlyBindableProperty, location, propertySymbol.Name);
		}

		if (!CanBeStoredAsObject(propertySymbol))
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.BindablePropertyTypeCannotBeStoredAsObject, location, propertySymbol.Name, propertySymbol.Type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat));
		}

		if (hasInitializer && !IsCSharp14OrNewer(propertyDeclarationSyntax.SyntaxTree))
		{
			return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.InitializerRequiresCSharp14, location, propertySymbol.Name);
		}

		return null;
	}

	// An unresolved base type counts as a match because the compiler already reports it; a second error would only add noise.
	static bool DerivesFromBindableObject(INamedTypeSymbol host)
	{
		for (var current = host; current is not null; current = current.BaseType)
		{
			if (current.TypeKind is TypeKind.Error || SymbolMatching.IsNamedType(current, "Microsoft.Maui.Controls.BindableObject"))
			{
				return true;
			}
		}

		return false;
	}

	static bool CanBeStoredAsObject(IPropertySymbol propertySymbol) =>
		propertySymbol.RefKind is RefKind.None
		&& propertySymbol.Type.TypeKind is not (TypeKind.Pointer or TypeKind.FunctionPointer)
		&& !propertySymbol.Type.IsRefLikeType
		&& propertySymbol.Type is not ITypeParameterSymbol { AllowsRefLikeType: true };

	internal static bool IsCSharp14OrNewer(SyntaxTree syntaxTree) =>
		syntaxTree.Options is not CSharpParseOptions parseOptions || parseOptions.LanguageVersion.MapSpecifiedToEffectiveVersion() >= LanguageVersion.CSharp14;

	internal static bool IsSupportedPropertyAccessibility(Accessibility accessibility) =>
		accessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal;

	internal static bool IsSupportedSetterAccessibility(Accessibility accessibility) =>
		accessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal or Accessibility.Protected or Accessibility.ProtectedAndInternal or Accessibility.Private;

	internal static string GetAccessibilityDisplayText(Accessibility accessibility) => accessibility switch
	{
		Accessibility.Private => "private",
		Accessibility.Protected => "protected",
		Accessibility.ProtectedAndInternal => "private protected",
		Accessibility.Internal => "internal",
		Accessibility.ProtectedOrInternal => "protected internal",
		Accessibility.Public => "public",
		_ => accessibility.ToString().ToLowerInvariant()
	};
}