using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Helpers;

namespace CommunityToolkit.Maui.SourceGenerators.Models;

public readonly record struct ClassInformation(string ClassName, string DeclaredAccessibility, string ContainingNamespace, string ContainingTypes = "", string GenericTypeParameters = "", EquatableArray<string> ContainingTypeKeywords = default, string TypeIdentity = "", string HostKeyword = "", bool IsFileLocalHost = false)
{
	public string EffectiveHostKeyword => string.IsNullOrEmpty(HostKeyword) ? "class" : HostKeyword;

	public IEnumerable<string> GetContainingTypeKeywords(int containingTypeCount) => ContainingTypeKeywords.AsImmutableArray().IsDefaultOrEmpty
		? Enumerable.Repeat("class", containingTypeCount)
		: ContainingTypeKeywords;

	/// <summary>
	/// The declarations that a further part of the host has to repeat, from the outermost containing type to the host itself, for example "class Outer" and "record Host&lt;T&gt;".
	/// </summary>
	public IEnumerable<string> GetTypeDeclarations()
	{
		var containingTypeNames = string.IsNullOrEmpty(ContainingTypes) ? [] : ContainingTypes.Split('.');
		var hostTypeParameters = string.IsNullOrEmpty(GenericTypeParameters) ? string.Empty : $"<{GenericTypeParameters}>";
		return GetContainingTypeKeywords(containingTypeNames.Length)
			.Zip(containingTypeNames, static (keyword, name) => $"{keyword} {name}")
			.Append($"{EffectiveHostKeyword} {GeneratedTypeNames.EscapeIdentifier(ClassName)}{hostTypeParameters}");
	}
}
public record BindablePropertyModel(string PropertyName, string ReturnTypeName, string NonNullableReturnTypeName, string DeclaringTypeName, string DefaultBindingMode, string ValidateValueMethodName, string PropertyChangedMethodName, string PropertyChangingMethodName, string CoerceValueMethodName, string DefaultValueCreatorMethodName, string NewKeywordText, bool IsReadOnlyBindableProperty, string? SetterAccessibility, bool HasInitializer, string? PropertyAccessibility, string? ResolvedInitializerExpression, bool IsObsolete = false, string ModifierText = "", bool IsInitOnly = false, string GetterAccessibility = "", bool IsOverridable = false, string ForwardedAttributes = "", bool IsDynamicReturnType = false, bool IsBindablePropertyFieldDeclared = false, bool IsDeclaredBindablePropertyFieldInitialized = false, EquatableArray<string> AttachedFieldNamesAssignedByStaticConstructor = default, bool IsDeclaredFieldObsolete = false, bool IsAnyAttachedFieldAssignedByStaticConstructorObsolete = false, bool IsBaseClassUnknown = false, EquatableArray<InlineCallback> InlineCallbacks = default)
{
	// When both a DefaultValueCreatorMethodName and an initializer are provided, we implement the DefaultValueCreator method and the ignore the partial Property initializer
	public bool ShouldUsePropertyInitializer => HasInitializer && DefaultValueCreatorMethodName is "null" && ResolvedInitializerExpression is null;
	public bool ShouldUseDirectDefaultValue => ResolvedInitializerExpression is not null;
	public string BindablePropertyName => $"{PropertyName}Property";
	public string BindablePropertyKeyName => BindablePropertyKeyNames.Create(PropertyName);
	public string EffectiveDefaultValueCreatorMethodName => ShouldUsePropertyInitializer ? $"CreateDefault{PropertyName}" : DefaultValueCreatorMethodName;
	public string InitializingPropertyName => $"__isInitializing{PropertyName}";
	public bool IsAssignedInStaticConstructor => IsBindablePropertyFieldDeclared && !IsDeclaredBindablePropertyFieldInitialized;
}

public record AttachedBindablePropertyModel(string PropertyName, string FormattedReturnTypeName, string NonNullableTypeOfName, string DefaultValue, string DefaultBindingMode, string ValidateValueMethodName, string PropertyChangedMethodName, string PropertyChangingMethodName, string CoerceValueMethodName, string DefaultValueCreatorMethodName, string? GetterAccessibility, string? SetterAccessibility, string BindablePropertyAccessibility, string? BindablePropertyXmlDocumentation, string? GetterMethodXmlDocumentation, string? SetterMethodXmlDocumentation, bool IsReadOnlyBindableProperty, bool IsBindablePropertyFieldDeclared = false, bool IsDeclaredBindablePropertyFieldInitialized = false, string? DeclaredGetterAccessibility = null, string? DeclaredSetterAccessibility = null, bool IsGetterImplementedByUser = false, bool IsSetterImplementedByUser = false, bool DoRegularPropertiesOwnStaticConstructor = false, bool IsDeclaredGetterAnExtension = false, bool IsDeclaredSetterAnExtension = false, string DeclaredGetterTypeName = "", string DeclaredSetterTypeName = "", string DeclaredGetterNewKeywordText = "", string DeclaredSetterNewKeywordText = "", bool IsDeclaredFieldObsolete = false, EquatableArray<InlineCallback> InlineCallbacks = default)
{
	public bool ShouldUseFactoryForDeclaredField => IsBindablePropertyFieldDeclared && (IsDeclaredBindablePropertyFieldInitialized || DoRegularPropertiesOwnStaticConstructor);
	public bool IsAssignedInStaticConstructor => IsBindablePropertyFieldDeclared && !ShouldUseFactoryForDeclaredField;
	public string BindablePropertyName => $"{PropertyName}Property";
	public string BindablePropertyKeyName => BindablePropertyKeyNames.Create(PropertyName);

	public string EffectiveBindablePropertyXmlDocumentation => BindablePropertyXmlDocumentation ??
														/* language=C#-test */
														//lang=csharp
														$"""
	                                                     /// <summary>
	                                                     /// Attached BindableProperty for the {PropertyName} property.
	                                                     /// </summary>
	                                                     """;

	public string EffectiveGetterMethodXmlDocumentation => GetterMethodXmlDocumentation ??
													/* language=C#-test */
													//lang=csharp
													$"""
	                                                 /// <summary>
	                                                 /// Gets {PropertyName} for the <paramref name = "bindable"/> child element.
	                                                 /// </summary>
	                                                 /// <param name = "bindable">The element to read {PropertyName} from.</param>
	                                                 /// <returns>The current {PropertyName} value of <paramref name = "bindable"/>.</returns>
	                                                 """;

	public string EffectiveSetterMethodXmlDocumentation => SetterMethodXmlDocumentation ??
														   /* language=C#-test */
														   //lang=csharp
														   $"""
	                                                        /// <summary>
	                                                        /// Sets {PropertyName} for the <paramref name = "bindable"/> child element.
	                                                        /// </summary>
	                                                        /// <param name = "bindable">The element to set {PropertyName} on.</param>
	                                                        /// <param name = "value">The new {PropertyName} value.</param>
	                                                        """;
}

public record BindablePropertySemanticValues(ClassInformation ClassInformation, EquatableArray<BindablePropertyModel> BindableProperties, EquatableArray<SkippedPropertyStub> SkippedPropertyStubs)
{
	public BindablePropertySemanticValues(ClassInformation classInformation, EquatableArray<BindablePropertyModel> bindableProperties)
		: this(classInformation, bindableProperties, ImmutableArray<SkippedPropertyStub>.Empty)
	{
	}
}

/// <param name="Declaration">The implementation part of a skipped partial property or partial accessor method.</param>
/// <param name="NeedsUnsafeHost">Whether the generated part of the host must be declared unsafe, because the user made the whole host unsafe instead of the property.</param>
public record SkippedPropertyStub(string Declaration, bool NeedsUnsafeHost);

public record BindablePropertyTypeOutput(string HintName, BindablePropertySemanticValues SemanticValues);

public record AttachedBindablePropertySemanticValues(ClassInformation ClassInformation, EquatableArray<AttachedBindablePropertyModel> BindableProperties, EquatableArray<SkippedPropertyStub> SkippedAccessorStubs)
{
	public AttachedBindablePropertySemanticValues(ClassInformation classInformation, EquatableArray<AttachedBindablePropertyModel> bindableProperties)
		: this(classInformation, bindableProperties, ImmutableArray<SkippedPropertyStub>.Empty)
	{
	}
}

public record AttachedBindablePropertyTypeOutput(string HintName, AttachedBindablePropertySemanticValues SemanticValues);