using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// The [AttachedBindableProperty] rules, shared by the generator and the analyzer.
/// The generator skips an attribute for which <see cref="TryValidate"/> returns false; the analyzer reports the diagnostics it collected.
/// </summary>
static class AttachedBindablePropertyRules
{
	const int publicAccessModifierValue = 0;
	const int internalAccessModifierValue = 1;
	const int protectedInternalAccessModifierValue = 2;
	const int protectedAccessModifierValue = 3;
	const int privateProtectedAccessModifierValue = 4;
	const int privateAccessModifierValue = 5;
	const int noneAccessModifierValue = 6;
	const string bindablePropertyAccessibilityArgumentName = "BindablePropertyAccessibility";
	internal const string ValidBindablePropertyAccessModifierNames = "Public, Internal, ProtectedInternal, Protected, PrivateProtected, Private";
	internal const string ValidAccessModifierNames = ValidBindablePropertyAccessModifierNames + ", None";
	internal const string BindablePropertyFieldHostAlternatives = "Public, Internal or Private";
	internal const string AccessorHostAlternatives = "Public, Internal, Private or None";

	static readonly string[] ignoredSettingsForDeclaredField = ["BindablePropertyAccessibility", "BindablePropertyXmlDocumentation"];
	static readonly string[] getterSettingsIgnoredForDeclaredAccessor = ["GetterAccessibility", "GetterMethodXmlDocumentation"];
	static readonly string[] setterSettingsIgnoredForDeclaredAccessor = ["SetterMethodXmlDocumentation"];
	static readonly (string AccessibilityName, string DocumentationName, string MethodPrefix)[] accessorDocumentationSettings = [("GetterAccessibility", "GetterMethodXmlDocumentation", "Get"), ("SetterAccessibility", "SetterMethodXmlDocumentation", "Set")];
	internal static readonly string[] AccessibilityArgumentNames = ["GetterAccessibility", "SetterAccessibility", bindablePropertyAccessibilityArgumentName];
	static readonly ImmutableDictionary<string, string?> publicTypeNeededProperties = ImmutableDictionary<string, string?>.Empty.Add(DiagnosticPropertyNames.SuggestedAccessModifier, "Public");

	public static Diagnostic CreateNonPartialRecordHostDiagnostic(INamedTypeSymbol hostSymbol) =>
		Diagnostic.Create(BindablePropertyGeneratorDiagnostics.NonPartialAttachedPropertyRecordHost, hostSymbol.Locations.FirstOrDefault(), hostSymbol.Name);

	// An attribute the compiler already rejects (missing argument or type) yields no diagnostic of ours, because the compiler error is the better message.
	public static bool TryValidate(AttributeData attributeData, INamedTypeSymbol hostSymbol, ImmutableArray<AttachedAttributeIdentity> allHostAttributes, CancellationToken cancellationToken, Func<bool> canCallbacksBeGenerated, List<Diagnostic> diagnostics, [NotNullWhen(true)] out string? propertyName, [NotNullWhen(true)] out ITypeSymbol? typeArgument)
	{
		propertyName = null;
		typeArgument = null;
		if (attributeData.AttributeClass is null || attributeData.ConstructorArguments.Length is 0)
		{
			return false;
		}

		var attributeLocation = attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation();

		propertyName = attributeData.ConstructorArguments[0].Value as string;
		if (propertyName is null || !IsValidAttachedPropertyName(propertyName))
		{
			diagnostics.Add(Diagnostic.Create(BindablePropertyGeneratorDiagnostics.InvalidAttachedPropertyName, attributeLocation, propertyName is null ? "null" : $"'{propertyName}'"));
			return false;
		}

		if (TryFindInvalidAccessibilityArgument(attributeData, out var invalidArgumentName, out var invalidArgumentValue))
		{
			var validNames = invalidArgumentName is bindablePropertyAccessibilityArgumentName ? ValidBindablePropertyAccessModifierNames : ValidAccessModifierNames;
			var properties = ImmutableDictionary<string, string?>.Empty.Add(DiagnosticPropertyNames.ArgumentName, invalidArgumentName);
			diagnostics.Add(Diagnostic.Create(BindablePropertyGeneratorDiagnostics.InvalidAttachedPropertyAccessibility, attributeLocation, additionalLocations: null, properties, invalidArgumentName, invalidArgumentValue, propertyName, validNames));
			return false;
		}

		if (hostSymbol.IsStatic)
		{
			foreach (var name in AccessibilityArgumentNames)
			{
				if (IsProtectedFamily(attributeData, name, out var modifierValue))
				{
					diagnostics.Add(Diagnostic.Create(BindablePropertyGeneratorDiagnostics.ProtectedAccessibilityOnStaticHost, attributeLocation, name, GetAccessModifierName(modifierValue), propertyName, hostSymbol.Name, name is bindablePropertyAccessibilityArgumentName ? BindablePropertyFieldHostAlternatives : AccessorHostAlternatives));
					return false;
				}
			}
		}

		if (TryCreateNameCollisionDiagnostic(attributeData, allHostAttributes, propertyName, hostSymbol.Name, attributeLocation, out var collisionDiagnostic))
		{
			diagnostics.Add(collisionDiagnostic);
			return false;
		}

		// The regular generator writes {Name}Property too: without a declared field the two clash, and with one the attached property would silently replace the regular one in the shared static constructor.
		if (IsNameOfBindablePropertyOfHost(hostSymbol, propertyName))
		{
			diagnostics.Add(Diagnostic.Create(BindablePropertyGeneratorDiagnostics.AttachedPropertyNameUsedByBindableProperty, attributeLocation, propertyName, hostSymbol.Name));
			return false;
		}

		// A callback that cannot be generated is reported by its own rule; the rules below would only repeat the same attribute.
		if (!canCallbacksBeGenerated())
		{
			return false;
		}

		if (GeneratedTypeNames.FindFileLocalType(hostSymbol) is INamedTypeSymbol fileLocalHostOrContainer)
		{
			var fileLocalDescription = SymbolEqualityComparer.Default.Equals(fileLocalHostOrContainer, hostSymbol) ? "file-local" : $"nested in the file-local type '{fileLocalHostOrContainer.Name}'";
			diagnostics.Add(Diagnostic.Create(BindablePropertyGeneratorDiagnostics.FileLocalAttachedPropertyHost, attributeLocation, GeneratedTypeNames.GetDeclarationLocations(fileLocalHostOrContainer), properties: null, hostSymbol.Name, fileLocalDescription, fileLocalHostOrContainer.Name));
		}

		typeArgument = attributeData.AttributeClass.TypeArguments.FirstOrDefault();
		if (typeArgument is null)
		{
			return false;
		}

		var defaultValueArgument = attributeData.NamedArguments.FirstOrDefault(static argument => argument.Key is "DefaultValue").Value;
		var fileLocalTypeInPropertyType = GeneratedTypeNames.FindFileLocalType(typeArgument);
		var fileLocalType = fileLocalTypeInPropertyType ?? (defaultValueArgument.IsNull ? null : FindFileLocalType(defaultValueArgument));
		if (fileLocalType is not null)
		{
			var isPublicTypeNeeded = fileLocalTypeInPropertyType is not null && IsPublicPropertyTypeNeeded(attributeData, hostSymbol, propertyName, typeArgument);
			var howToFix = isPublicTypeNeeded ? $"declare '{fileLocalType.Name}' as public, without 'file'" : $"declare '{fileLocalType.Name}' without 'file'";
			diagnostics.Add(Diagnostic.Create(BindablePropertyGeneratorDiagnostics.FileLocalTypeInAttachedProperty, attributeLocation, GeneratedTypeNames.GetDeclarationLocations(fileLocalType), isPublicTypeNeeded ? publicTypeNeededProperties : null, propertyName, fileLocalType.Name, howToFix));
			return false;
		}

		if (DeclaredBindablePropertyFields.GetNonFieldMemberDiagnostic(hostSymbol, propertyName, attributeLocation) is Diagnostic nonFieldMemberDiagnostic)
		{
			diagnostics.Add(nonFieldMemberDiagnostic);
			return false;
		}

		var declaredField = DeclaredBindablePropertyFields.Find(hostSymbol, propertyName);
		if (declaredField is not null && DeclaredBindablePropertyFields.GetBlockingDiagnostic(hostSymbol, declaredField, propertyName, attributeLocation, cancellationToken) is Diagnostic fieldDiagnostic)
		{
			diagnostics.Add(fieldDiagnostic);
			return false;
		}

		if (!AreDeclaredAccessorsValid(attributeData, hostSymbol, propertyName, typeArgument, attributeLocation, diagnostics))
		{
			return false;
		}

		if (!IsTypeAsAccessibleAsTheGeneratedAccessors(attributeData, hostSymbol, propertyName, typeArgument, attributeLocation, diagnostics))
		{
			return false;
		}

		ReportIgnoredSettings(attributeData, hostSymbol, declaredField, propertyName, typeArgument, attributeLocation, diagnostics);
		ReportDefaultValueIgnoredBecauseCreatorIsSet(attributeData, attributeLocation, propertyName, cancellationToken, diagnostics);
		return true;
	}

	static bool IsGetterDeclaredByUser(INamedTypeSymbol hostSymbol, string propertyName, ITypeSymbol typeArgument, bool isNullable) =>
		FindDeclaredPartialAccessorCandidates(hostSymbol, "Get" + propertyName, parameterCount: 1).Any()
		|| FindMethodsWrittenInFull(hostSymbol, "Get" + propertyName).Any(method => IsGetterSignatureValid(method, typeArgument, isNullable));

	static bool IsSetterDeclaredByUser(INamedTypeSymbol hostSymbol, string propertyName, ITypeSymbol typeArgument, bool isNullable) =>
		FindDeclaredPartialAccessorCandidates(hostSymbol, "Set" + propertyName, parameterCount: 2).Any()
		|| FindMethodsWrittenInFull(hostSymbol, "Set" + propertyName).Any(method => IsSetterSignatureValid(method, typeArgument, isNullable));

	// Without 'file' a type is internal, so removing 'file' alone would leave this property with an MCTSG036 error when its generated accessors are wider than internal.
	static bool IsPublicPropertyTypeNeeded(AttributeData attributeData, INamedTypeSymbol hostSymbol, string propertyName, ITypeSymbol typeArgument) =>
		FindGeneratedAccessorsMoreAccessibleThanType(attributeData, hostSymbol, propertyName, typeArgument, EffectiveAccessibility.GetForTypeIncludingTypeArguments(typeArgument, out _)).Count > 0;

	static List<(string Name, string SettingName)> FindGeneratedAccessorsMoreAccessibleThanType(AttributeData attributeData, INamedTypeSymbol hostSymbol, string propertyName, ITypeSymbol typeArgument, Accessibility typeAccessibility)
	{
		var hostAccessibility = EffectiveAccessibility.GetForTypeAndContainers(hostSymbol);
		var isNullable = IsNullableArgumentSet(attributeData);

		var generatedAccessors = new[]
		{
			(Name: "Get" + propertyName, SettingName: "GetterAccessibility", IsDeclaredByUser: IsGetterDeclaredByUser(hostSymbol, propertyName, typeArgument, isNullable)),
			(Name: "Set" + propertyName, SettingName: "SetterAccessibility", IsDeclaredByUser: IsSetterDeclaredByUser(hostSymbol, propertyName, typeArgument, isNullable))
		};

		var accessorsMoreAccessibleThanTheType = new List<(string Name, string SettingName)>();
		foreach (var accessor in generatedAccessors)
		{
			if (accessor.IsDeclaredByUser || IsAccessibilityNone(attributeData, accessor.SettingName))
			{
				continue;
			}

			var accessorAccessibility = EffectiveAccessibility.GetLeastAccessible(hostAccessibility, GetAccessorAccessibility(attributeData, accessor.SettingName));
			if (!EffectiveAccessibility.IsAtLeastAsAccessibleAs(typeAccessibility, accessorAccessibility))
			{
				accessorsMoreAccessibleThanTheType.Add((accessor.Name, accessor.SettingName));
			}
		}

		return accessorsMoreAccessibleThanTheType;
	}

	// The compiler reports CS0050 and CS0051 inside the generated file otherwise, where the user would not look for the cause.
	static bool IsTypeAsAccessibleAsTheGeneratedAccessors(AttributeData attributeData, INamedTypeSymbol hostSymbol, string propertyName, ITypeSymbol typeArgument, Location? attributeLocation, List<Diagnostic> diagnostics)
	{
		var typeAccessibility = EffectiveAccessibility.GetForTypeIncludingTypeArguments(typeArgument, out var leastAccessibleType);
		var accessorsMoreAccessibleThanTheType = FindGeneratedAccessorsMoreAccessibleThanType(attributeData, hostSymbol, propertyName, typeArgument, typeAccessibility);
		if (accessorsMoreAccessibleThanTheType.Count == 0)
		{
			return true;
		}

		var properties = ImmutableDictionary<string, string?>.Empty
			.Add(DiagnosticPropertyNames.SettingNames, string.Join(DiagnosticPropertyNames.SettingNameSeparator.ToString(), accessorsMoreAccessibleThanTheType.Select(static accessor => accessor.SettingName)))
			.Add(DiagnosticPropertyNames.SuggestedAccessModifier, GetSuggestedAccessModifierName(typeAccessibility, hostSymbol.IsStatic));

		diagnostics.Add(Diagnostic.Create(
			BindablePropertyGeneratorDiagnostics.AttachedPropertyTypeLessAccessibleThanAccessor,
			attributeLocation,
			GetTypeDeclarationLocations(leastAccessibleType, hostSymbol),
			properties,
			leastAccessibleType.ToDisplayString(),
			propertyName,
			DescribeGeneratedMethods(accessorsMoreAccessibleThanTheType.Select(accessor => accessor.Name).ToList()),
			string.Join(" and ", accessorsMoreAccessibleThanTheType.Select(accessor => accessor.SettingName))));
		return false;
	}

	// A static class has no derived types, so its protected family collapses to private or internal.
	static string GetSuggestedAccessModifierName(Accessibility typeAccessibility, bool isHostStatic) => typeAccessibility switch
	{
		Accessibility.Internal => "Internal",
		Accessibility.ProtectedOrInternal => isHostStatic ? "Internal" : "ProtectedInternal",
		Accessibility.Protected => isHostStatic ? "Private" : "Protected",
		Accessibility.ProtectedAndInternal => isHostStatic ? "Private" : "PrivateProtected",
		Accessibility.Private => "Private",
		_ => "Public"
	};

	// Only a type with one declaration in the host's own assembly can be edited by a fix, because a partial type's parts may disagree about its accessibility.
	// A type from a sibling project is a source symbol in the IDE, but Roslyn rejects a diagnostic location in a tree outside the analyzed compilation (AD0001).
	static Location[] GetTypeDeclarationLocations(ITypeSymbol type, INamedTypeSymbol hostSymbol) =>
		type is INamedTypeSymbol { DeclaringSyntaxReferences.Length: 1 } namedType
		&& SymbolEqualityComparer.Default.Equals(namedType.ContainingAssembly, hostSymbol.ContainingAssembly)
		&& namedType.Locations.FirstOrDefault(static location => location.IsInSource) is Location location ? [location] : [];

	static string DescribeGeneratedMethods(IReadOnlyList<string> methodNames) =>
		methodNames.Count is 1 ? methodNames[0] + " method" : string.Join(" and ", methodNames) + " methods";

	static Accessibility GetAccessorAccessibility(AttributeData attributeData, string accessibilityArgumentName)
	{
		var argument = attributeData.NamedArguments.FirstOrDefault(namedArgument => namedArgument.Key.Equals(accessibilityArgumentName, StringComparison.Ordinal)).Value;
		return argument.IsNull || argument.Value is not int modifierValue ? Accessibility.Public : GetAccessibility(modifierValue);
	}

	internal static Accessibility GetAccessibility(int accessModifierValue)
	{
		return accessModifierValue switch
		{
			internalAccessModifierValue => Accessibility.Internal,
			protectedInternalAccessModifierValue => Accessibility.ProtectedOrInternal,
			protectedAccessModifierValue => Accessibility.Protected,
			privateProtectedAccessModifierValue => Accessibility.ProtectedAndInternal,
			privateAccessModifierValue => Accessibility.Private,
			_ => Accessibility.Public
		};
	}

	internal static bool IsNameOfBindablePropertyOfHost(INamedTypeSymbol hostSymbol, string propertyName) =>
		hostSymbol.GetMembers(propertyName).OfType<IPropertySymbol>().Any(static property => SymbolMatching.HasAttribute(property, SymbolMatching.BindablePropertyAttributeMetadataName));

	// A partial getter or setter asks the generator to implement it, with or without a declared field.
	// A method written in full is left alone when it has the generated types; with the generated C# signature but another return type or modifiers it would clash with the generated method (CS0111).
	static bool AreDeclaredAccessorsValid(AttributeData attributeData, INamedTypeSymbol hostSymbol, string propertyName, ITypeSymbol typeArgument, Location? attributeLocation, List<Diagnostic> diagnostics)
	{
		var isNullable = IsNullableArgumentSet(attributeData);
		var displayType = typeArgument.ToDisplayString();
		var expectedType = typeArgument.IsValueType && isNullable && !IsNullableValueType(typeArgument) ? displayType + "?" : displayType;
		var getterName = "Get" + propertyName;
		var mismatchedGetter = FindDeclaredPartialAccessorCandidates(hostSymbol, getterName, parameterCount: 1).FirstOrDefault(method => !IsGetterSignatureValid(method, typeArgument, isNullable))
			?? FindMethodsWrittenInFullThatClashWithGeneratedAccessor(attributeData, hostSymbol, getterName, "GetterAccessibility", HasGeneratedGetterSignature).FirstOrDefault(method => !IsGetterSignatureValid(method, typeArgument, isNullable));
		if (mismatchedGetter is not null)
		{
			diagnostics.Add(CreateAccessorSignatureMismatchDiagnostic(mismatchedGetter, attributeLocation, propertyName, $"{expectedType} Get{propertyName}(BindableObject bindable)", expectedType, displayType));
		}

		var setterName = "Set" + propertyName;
		var mismatchedSetter = FindDeclaredPartialAccessorCandidates(hostSymbol, setterName, parameterCount: 2).FirstOrDefault(method => !IsSetterSignatureValid(method, typeArgument, isNullable))
			?? FindMethodsWrittenInFullThatClashWithGeneratedAccessor(attributeData, hostSymbol, setterName, "SetterAccessibility", method => HasGeneratedSetterSignature(method, typeArgument, isNullable)).FirstOrDefault(method => !IsSetterSignatureValid(method, typeArgument, isNullable));
		if (mismatchedSetter is not null)
		{
			diagnostics.Add(CreateAccessorSignatureMismatchDiagnostic(mismatchedSetter, attributeLocation, propertyName, $"void Set{propertyName}(BindableObject bindable, {expectedType} value)", expectedType, displayType));
		}

		return mismatchedGetter is null && mismatchedSetter is null;
	}

	static Diagnostic CreateAccessorSignatureMismatchDiagnostic(IMethodSymbol accessor, Location? attributeLocation, string propertyName, string expectedSignature, string expectedType, string displayType)
	{
		var properties = ImmutableDictionary<string, string?>.Empty.Add(DiagnosticPropertyNames.ExpectedType, expectedType);
		return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.DeclaredAttachedAccessorSignatureMismatch, attributeLocation, DeclaredBindablePropertyFields.GetSourceLocations(accessor), properties, accessor.Name, propertyName, expectedSignature, displayType);
	}

	// None asks for no generated accessor, so no method of that name can clash.
	static IEnumerable<IMethodSymbol> FindMethodsWrittenInFullThatClashWithGeneratedAccessor(AttributeData attributeData, INamedTypeSymbol hostSymbol, string accessorName, string accessibilityArgumentName, Func<IMethodSymbol, bool> hasGeneratedSignature) =>
		IsAccessibilityNone(attributeData, accessibilityArgumentName) ? [] : FindMethodsWrittenInFull(hostSymbol, accessorName).Where(hasGeneratedSignature);

	// A C# signature is the name, type parameters and parameters, not the return type or modifiers, so a method that differs only in those clashes with the generated accessor.
	static bool HasGeneratedGetterSignature(IMethodSymbol method) =>
		method.Arity is 0 && method.Parameters.Length is 1 && method.Parameters[0].RefKind is RefKind.None && IsBindableObject(method.Parameters[0].Type);

	static bool HasGeneratedSetterSignature(IMethodSymbol method, ITypeSymbol typeArgument, bool isNullable) =>
		method.Arity is 0 && method.Parameters.Length is 2 && method.Parameters.All(static parameter => parameter.RefKind is RefKind.None) && IsBindableObject(method.Parameters[0].Type) && IsTypeTheGeneratorWrites(method.Parameters[1].Type, typeArgument, isNullable);

	static IEnumerable<IMethodSymbol> FindMethodsWrittenInFull(INamedTypeSymbol hostSymbol, string methodName) =>
		hostSymbol.GetMembers(methodName).OfType<IMethodSymbol>().Where(static method => !method.IsPartialDefinition && !DeclaredBindablePropertyFields.IsDeclaredInGeneratorOutput(method));

	static bool IsAccessibilityNone(AttributeData attributeData, string accessibilityArgumentName) =>
		attributeData.NamedArguments.FirstOrDefault(argument => argument.Key.Equals(accessibilityArgumentName, StringComparison.Ordinal)).Value.Value is int modifierValue && IsNoneAccessModifier(modifierValue);

	internal static bool IsNoneAccessModifier(int modifierValue) => modifierValue is noneAccessModifierValue;

	static void ReportIgnoredSettings(AttributeData attributeData, INamedTypeSymbol hostSymbol, IFieldSymbol? declaredField, string propertyName, ITypeSymbol typeArgument, Location? attributeLocation, List<Diagnostic> diagnostics)
	{
		if (declaredField is not null)
		{
			foreach (var ignoredSettingName in ignoredSettingsForDeclaredField)
			{
				if (HasNamedArgument(attributeData, ignoredSettingName))
				{
					diagnostics.Add(CreateIgnoredSettingDiagnostic(ignoredSettingName, propertyName, declaredField, attributeLocation));
				}
			}
		}

		var isNullable = IsNullableArgumentSet(attributeData);
		var getterName = "Get" + propertyName;
		var setterName = "Set" + propertyName;
		var declaredGetter = FindDeclaredAccessor(hostSymbol, getterName, parameterCount: 1, method => IsGetterSignatureValid(method, typeArgument, isNullable));
		var declaredSetter = FindDeclaredAccessor(hostSymbol, setterName, parameterCount: 2, method => IsSetterSignatureValid(method, typeArgument, isNullable));
		var isGetterDeclaredPartial = FindDeclaredPartialAccessorCandidates(hostSymbol, getterName, parameterCount: 1).Any();
		var isSetterDeclaredPartial = FindDeclaredPartialAccessorCandidates(hostSymbol, setterName, parameterCount: 2).Any();
		var isGetterWrittenInFull = !isGetterDeclaredPartial && IsGetterDeclaredByUser(hostSymbol, propertyName, typeArgument, isNullable);
		var isSetterWrittenInFull = !isSetterDeclaredPartial && IsSetterDeclaredByUser(hostSymbol, propertyName, typeArgument, isNullable);
		ReportIgnoredAccessorSettings(attributeData, declaredGetter, isGetterDeclaredPartial, isGetterWrittenInFull, getterSettingsIgnoredForDeclaredAccessor, propertyName, attributeLocation, diagnostics);
		ReportIgnoredAccessorSettings(attributeData, declaredSetter, isSetterDeclaredPartial, isSetterWrittenInFull, setterSettingsIgnoredForDeclaredAccessor, propertyName, attributeLocation, diagnostics);
		ReportDocumentationForAccessorsThatAreNotGenerated(attributeData, propertyName, attributeLocation, diagnostics);
	}

	// BindableObject.GetValue and CreateContext read DefaultValueCreator first and BindableProperty.DefaultValue only when there is none, so with both set DefaultValue never reaches an object.
	static void ReportDefaultValueIgnoredBecauseCreatorIsSet(AttributeData attributeData, Location? attributeLocation, string propertyName, CancellationToken cancellationToken, List<Diagnostic> diagnostics)
	{
		var creatorArgument = attributeData.NamedArguments.FirstOrDefault(static argument => argument.Key is "DefaultValueCreatorMethodName").Value;
		if (creatorArgument.Value is not string creatorName || creatorName.Trim() is "" or "null" or "default" || !HasNamedArgument(attributeData, "DefaultValue"))
		{
			return;
		}

		var defaultValueText = (attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken) as AttributeSyntax)?.ArgumentList?.Arguments
			.FirstOrDefault(static argument => argument.NameEquals?.Name.Identifier.ValueText is "DefaultValue")?.Expression.ToString().Trim() ?? string.Empty;
		diagnostics.Add(Diagnostic.Create(BindablePropertyGeneratorDiagnostics.InitializerIgnoredBecauseCreatorIsSet, attributeLocation, propertyName, creatorName.Trim(), defaultValueText, "DefaultValue"));
	}

	// A declared accessor already gets MCTSG033 for the same documentation setting, so only the accessors that neither the generator nor the user writes are left.
	static void ReportDocumentationForAccessorsThatAreNotGenerated(AttributeData attributeData, string propertyName, Location? attributeLocation, List<Diagnostic> diagnostics)
	{
		foreach (var (accessibilityName, documentationName, methodPrefix) in accessorDocumentationSettings)
		{
			if (!IsAccessibilityNone(attributeData, accessibilityName) || !HasNamedArgument(attributeData, documentationName) || IsReportedAsIgnoredForDeclaredMember(diagnostics, documentationName))
			{
				continue;
			}

			var properties = ImmutableDictionary<string, string?>.Empty.Add(DiagnosticPropertyNames.ArgumentName, documentationName);
			diagnostics.Add(Diagnostic.Create(BindablePropertyGeneratorDiagnostics.DocumentationIgnoredBecauseAccessorIsNone, attributeLocation, properties, documentationName, propertyName, accessibilityName, methodPrefix + propertyName));
		}
	}

	static bool IsReportedAsIgnoredForDeclaredMember(List<Diagnostic> diagnostics, string settingName) =>
		diagnostics.Any(diagnostic => diagnostic.Id.Equals(BindablePropertyGeneratorDiagnostics.AttributeSettingIgnoredForDeclaredMember.Id, StringComparison.Ordinal) && string.Equals(diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.SettingName), settingName, StringComparison.Ordinal));

	static bool HasNamedArgument(AttributeData attributeData, string name) =>
		attributeData.NamedArguments.Any(argument => argument.Key.Equals(name, StringComparison.Ordinal));

	static IMethodSymbol? FindDeclaredAccessor(INamedTypeSymbol hostSymbol, string accessorName, int parameterCount, Func<IMethodSymbol, bool> isSignatureValid) =>
		FindDeclaredPartialAccessorCandidates(hostSymbol, accessorName, parameterCount).FirstOrDefault()
		?? FindMethodsWrittenInFull(hostSymbol, accessorName).FirstOrDefault(isSignatureValid);

	static Diagnostic CreateIgnoredSettingDiagnostic(string settingName, string propertyName, ISymbol declaredMember, Location? attributeLocation)
	{
		var properties = ImmutableDictionary<string, string?>.Empty
			.Add(DiagnosticPropertyNames.SettingName, settingName)
			.Add(DiagnosticPropertyNames.MemberName, declaredMember.Name);
		return Diagnostic.Create(BindablePropertyGeneratorDiagnostics.AttributeSettingIgnoredForDeclaredMember, attributeLocation, DeclaredBindablePropertyFields.GetSourceLocations(declaredMember), properties, settingName, propertyName, declaredMember.Name);
	}

	static void ReportIgnoredAccessorSettings(AttributeData attributeData, IMethodSymbol? declaredAccessor, bool isDeclaredPartial, bool isWrittenInFull, string[] settingNames, string propertyName, Location? attributeLocation, List<Diagnostic> diagnostics)
	{
		if (declaredAccessor is null || (!isDeclaredPartial && !isWrittenInFull))
		{
			return;
		}

		foreach (var settingName in settingNames)
		{
			// None asks for no generated accessor, which a method written in full already gives; only a partial declaration is implemented regardless.
			var isSettingHonored = !isDeclaredPartial && IsAccessibilityNone(attributeData, settingName);
			if (HasNamedArgument(attributeData, settingName) && !isSettingHonored)
			{
				diagnostics.Add(CreateIgnoredSettingDiagnostic(settingName, propertyName, declaredAccessor, attributeLocation));
			}
		}
	}

	internal static bool IsNullableArgumentSet(AttributeData attributeData) =>
		attributeData.NamedArguments.FirstOrDefault(static argument => argument.Key is "IsNullable").Value.Value is true;

	// A partial method of the same name whose first parameter is not a BindableObject is the user's own overload, not one the generator implements.
	internal static IEnumerable<IMethodSymbol> FindDeclaredPartialAccessorCandidates(INamedTypeSymbol hostSymbol, string accessorName, int parameterCount) =>
		hostSymbol.GetMembers(accessorName).OfType<IMethodSymbol>().Where(method => method.IsPartialDefinition && method.Parameters.Length == parameterCount && IsBindableObject(method.Parameters[0].Type));

	internal static bool IsGetterSignatureValid(IMethodSymbol method, ITypeSymbol typeArgument, bool isNullable) =>
		method.IsStatic && method.Arity is 0 && method.RefKind is RefKind.None && method.Parameters.Length is 1 && method.Parameters[0].RefKind is RefKind.None && IsBindableObject(method.Parameters[0].Type) && IsTypeTheGeneratorWrites(method.ReturnType, typeArgument, isNullable);

	internal static bool IsSetterSignatureValid(IMethodSymbol method, ITypeSymbol typeArgument, bool isNullable) =>
		method.IsStatic && method.Arity is 0 && method.ReturnsVoid && method.Parameters.Length is 2 && method.Parameters.All(static parameter => parameter.RefKind is RefKind.None) && IsBindableObject(method.Parameters[0].Type) && IsTypeTheGeneratorWrites(method.Parameters[1].Type, typeArgument, isNullable);

	static bool IsBindableObject(ITypeSymbol type) => SymbolMatching.IsNamedType(type, "Microsoft.Maui.Controls.BindableObject");

	// A nullable reference annotation only warns when it differs, but 'int' against 'int?' is a different type, so the nullable value type must agree.
	static bool IsTypeTheGeneratorWrites(ITypeSymbol actual, ITypeSymbol typeArgument, bool isNullable)
	{
		var expectedIsNullableValueType = typeArgument.IsValueType && (isNullable || IsNullableValueType(typeArgument));
		return IsNullableValueType(actual) == expectedIsNullableValueType && SymbolEqualityComparer.Default.Equals(ConvertToNonNullableTypeSymbol(actual), ConvertToNonNullableTypeSymbol(typeArgument));
	}

	static bool IsNullableValueType(ITypeSymbol type) => type.OriginalDefinition.SpecialType is SpecialType.System_Nullable_T;

	internal static ITypeSymbol ConvertToNonNullableTypeSymbol(ITypeSymbol typeSymbol)
	{
		if (typeSymbol is INamedTypeSymbol { IsGenericType: true, ConstructedFrom.SpecialType: SpecialType.System_Nullable_T } nullableType)
		{
			return nullableType.TypeArguments[0];
		}

		return typeSymbol.NullableAnnotation is NullableAnnotation.Annotated ? typeSymbol.WithNullableAnnotation(NullableAnnotation.None) : typeSymbol;
	}

	// The attributes of the class and of all its constructors end up in one generated file, so names must be unique across all of them.
	// File-local hosts of the same name in other files share that generated file too, because the generated name does not tell them apart.
	internal static ImmutableArray<AttachedAttributeIdentity> GetAllAttachedAttributesOfHost(INamedTypeSymbol hostSymbol, CancellationToken cancellationToken)
	{
		var identities = ImmutableArray.CreateBuilder<AttachedAttributeIdentity>();

		foreach (var host in FindHostsSharingGeneratedType(hostSymbol))
		{
			AddAttachedAttributeIdentities(host, host.Equals(hostSymbol, SymbolEqualityComparer.Default), identities, cancellationToken);
		}

		return identities.ToImmutable();
	}

	static List<INamedTypeSymbol> FindHostsSharingGeneratedType(INamedTypeSymbol hostSymbol)
	{
		var nestingPath = new List<INamedTypeSymbol>();
		for (var current = hostSymbol; current is not null; current = current.ContainingType)
		{
			nestingPath.Insert(0, current);
		}

		IEnumerable<INamedTypeSymbol> candidates = hostSymbol.ContainingNamespace.GetTypeMembers(nestingPath[0].Name, nestingPath[0].Arity);
		foreach (var nestedType in nestingPath.Skip(1))
		{
			candidates = candidates.SelectMany(candidate => candidate.GetTypeMembers(nestedType.Name, nestedType.Arity));
		}

		var hostIdentity = GeneratedTypeNames.GetTypeIdentity(hostSymbol);
		var hosts = candidates.Where(candidate => GeneratedTypeNames.GetTypeIdentity(candidate).Equals(hostIdentity, StringComparison.Ordinal)).ToList();
		if (!hosts.Contains(hostSymbol, SymbolEqualityComparer.Default))
		{
			hosts.Add(hostSymbol);
		}

		return hosts;
	}

	static void AddAttachedAttributeIdentities(INamedTypeSymbol hostSymbol, bool isHostBeingAnalyzed, ImmutableArray<AttachedAttributeIdentity>.Builder identities, CancellationToken cancellationToken)
	{
		foreach (var attributeData in hostSymbol.GetAttributes().Concat(hostSymbol.Constructors.SelectMany(static constructor => constructor.GetAttributes())))
		{
			if (!IsAttachedBindablePropertyAttribute(attributeData) || attributeData.ApplicationSyntaxReference is not SyntaxReference reference || attributeData.ConstructorArguments.Length is 0 || attributeData.ConstructorArguments[0].Value is not string name || !IsValidAttachedPropertyName(name))
			{
				continue;
			}

			if (!isHostBeingAnalyzed && !GeneratorTargetDeclarations.DoesAttachedGeneratorUse(attributeData, hostSymbol, cancellationToken))
			{
				continue;
			}

			identities.Add(new AttachedAttributeIdentity(reference.SyntaxTree.FilePath, reference.Span.Start, name, BindablePropertyKeyNames.Create(name), GetIsReadOnlyBindableProperty(attributeData)));
		}
	}

	internal static bool GetIsReadOnlyBindableProperty(AttributeData attributeData)
	{
		var accessibility = attributeData.NamedArguments
			.FirstOrDefault(x => x.Key == "SetterAccessibility")
			.Value;

		// IsNull comes first because reading Value of a null array constant throws.
		if (accessibility.IsNull || accessibility.Value is not int enumValue)
		{
			return false;
		}

		return IsReadOnlySetterAccessModifier(enumValue);
	}

	internal static bool IsReadOnlySetterAccessModifier(int modifierValue) =>
		modifierValue is not (publicAccessModifierValue or internalAccessModifierValue or protectedInternalAccessModifierValue);

	static bool IsAttachedBindablePropertyAttribute(AttributeData attributeData) =>
		SymbolMatching.IsAttribute(attributeData, SymbolMatching.AttachedBindablePropertyAttributeMetadataName);

	static bool IsProtectedFamily(AttributeData attributeData, string argumentName, out int modifierValue)
	{
		var argument = attributeData.NamedArguments.FirstOrDefault(namedArgument => namedArgument.Key == argumentName).Value;
		modifierValue = argument.Value is int value ? value : -1;
		return IsProtectedFamily(modifierValue);
	}

	internal static bool IsProtectedFamily(int modifierValue) =>
		modifierValue is protectedInternalAccessModifierValue or protectedAccessModifierValue or privateProtectedAccessModifierValue;

	internal static string GetAccessModifierName(int modifierValue) => modifierValue switch
	{
		protectedInternalAccessModifierValue => "ProtectedInternal",
		protectedAccessModifierValue => "Protected",
		_ => "PrivateProtected"
	};

	// Of two attributes with the same name, or two read-only ones with the same key name, the one declared later (file path, then position) is reported, so the result does not depend on visiting order.
	static bool TryCreateNameCollisionDiagnostic(AttributeData attributeData, ImmutableArray<AttachedAttributeIdentity> allHostAttributes, string propertyName, string hostName, Location? attributeLocation, [NotNullWhen(true)] out Diagnostic? diagnostic)
	{
		diagnostic = null;
		if (attributeData.ApplicationSyntaxReference is not SyntaxReference reference)
		{
			return false;
		}

		var keyName = BindablePropertyKeyNames.Create(propertyName);
		var isReadOnly = GetIsReadOnlyBindableProperty(attributeData);

		foreach (var other in allHostAttributes)
		{
			var pathComparison = string.CompareOrdinal(other.FilePath, reference.SyntaxTree.FilePath);
			var isDeclaredBefore = pathComparison < 0 || (pathComparison is 0 && other.SpanStart < reference.Span.Start);
			if (!isDeclaredBefore)
			{
				continue;
			}

			if (other.Name.Equals(propertyName, StringComparison.Ordinal))
			{
				diagnostic = Diagnostic.Create(BindablePropertyGeneratorDiagnostics.DuplicateAttachedPropertyName, attributeLocation, propertyName, hostName);
				return true;
			}

			if (isReadOnly && other.IsReadOnly && other.KeyName.Equals(keyName, StringComparison.Ordinal))
			{
				diagnostic = Diagnostic.Create(BindablePropertyGeneratorDiagnostics.ReadOnlyKeyNameCollision, attributeLocation, propertyName, keyName, hostName);
				return true;
			}
		}

		return false;
	}

	internal static bool IsValidAttachedPropertyName(string propertyName) =>
		propertyName.Length > 0 && !char.IsLower(propertyName[0]) && SyntaxFacts.IsValidIdentifier(propertyName);

	internal static bool IsValidAccessModifier(int modifierValue, bool isBindablePropertyField)
	{
		var isInRange = modifierValue is >= 0 and <= noneAccessModifierValue;
		return isInRange && !(isBindablePropertyField && IsNoneAccessModifier(modifierValue));
	}

	// None is only invalid for the property field itself: a getter or setter set to None is how the attribute asks for no such method.
	static bool TryFindInvalidAccessibilityArgument(AttributeData attributeData, [NotNullWhen(true)] out string? argumentName, [NotNullWhen(true)] out string? argumentValue)
	{
		foreach (var name in AccessibilityArgumentNames)
		{
			var namedArgument = attributeData.NamedArguments.FirstOrDefault(argument => argument.Key == name).Value;
			if (namedArgument.IsNull || namedArgument.Value is not int enumValue)
			{
				continue;
			}

			if (!IsValidAccessModifier(enumValue, name is bindablePropertyAccessibilityArgumentName))
			{
				var isOutOfRange = enumValue is < 0 or > noneAccessModifierValue;
				argumentName = name;
				argumentValue = isOutOfRange ? enumValue.ToString(CultureInfo.InvariantCulture) : "AccessModifier.None";
				return true;
			}
		}

		argumentName = null;
		argumentValue = null;
		return false;
	}

	static INamedTypeSymbol? FindFileLocalType(TypedConstant constant)
	{
		if (constant.Kind is TypedConstantKind.Array)
		{
			var fileLocalArrayType = GeneratedTypeNames.FindFileLocalType(constant.Type);
			return fileLocalArrayType ?? constant.Values.Select(FindFileLocalType).FirstOrDefault(static type => type is not null);
		}

		var isTypeOrEnum = constant.Kind is TypedConstantKind.Type or TypedConstantKind.Enum;
		var referencedType = constant.Kind is TypedConstantKind.Type ? constant.Value as ITypeSymbol : constant.Type;
		return isTypeOrEnum ? GeneratedTypeNames.FindFileLocalType(referencedType) : null;
	}

	internal readonly record struct AttachedAttributeIdentity(string FilePath, int SpanStart, string Name, string KeyName, bool IsReadOnly);
}