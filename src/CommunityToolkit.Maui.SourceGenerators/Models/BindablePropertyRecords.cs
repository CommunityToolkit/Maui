using CommunityToolkit.Maui.SourceGenerators.Helpers;

namespace CommunityToolkit.Maui.SourceGenerators.Models;

public readonly record struct ClassInformation(string ClassName, string DeclaredAccessibility, string ContainingNamespace, string ContainingTypes = "", string GenericTypeParameters = "", EquatableArray<string> ContainingTypeKeywords = default, string TypeIdentity = "", string HostKeyword = "")
{
	public string EffectiveHostKeyword => string.IsNullOrEmpty(HostKeyword) ? "class" : HostKeyword;

	public IEnumerable<string> GetContainingTypeKeywords(int containingTypeCount) => ContainingTypeKeywords.AsImmutableArray().IsDefaultOrEmpty
		? Enumerable.Repeat("class", containingTypeCount)
		: ContainingTypeKeywords;
}
public record BindablePropertyModel(string PropertyName, string ReturnTypeName, string NonNullableReturnTypeName, string DeclaringTypeName, string DefaultBindingMode, string ValidateValueMethodName, string PropertyChangedMethodName, string PropertyChangingMethodName, string CoerceValueMethodName, string DefaultValueCreatorMethodName, string NewKeywordText, bool IsReadOnlyBindableProperty, string? SetterAccessibility, bool HasInitializer, string? PropertyAccessibility, string? ResolvedInitializerExpression, bool IsObsolete = false, string ModifierText = "", bool IsInitOnly = false, string GetterAccessibility = "", bool IsOverridable = false, string ForwardedAttributes = "", bool IsDynamicReturnType = false, bool DeclaresBindablePropertyField = false, bool InitializesDeclaredBindablePropertyField = false, EquatableArray<string> AttachedFieldNamesAssignedByStaticConstructor = default)
{
	// When both a DefaultValueCreatorMethodName and an initializer are provided, we implement the DefaultValueCreator method and the ignore the partial Property initializer
	public bool ShouldUsePropertyInitializer => HasInitializer && DefaultValueCreatorMethodName is "null" && ResolvedInitializerExpression is null;
	public bool ShouldUseDirectDefaultValue => ResolvedInitializerExpression is not null;
	public string BindablePropertyName => $"{PropertyName}Property";
	public string BindablePropertyKeyName => BindablePropertyKeyNames.Create(PropertyName);
	public string EffectiveDefaultValueCreatorMethodName => ShouldUsePropertyInitializer ? $"CreateDefault{PropertyName}" : DefaultValueCreatorMethodName;
	public string InitializingPropertyName => $"__isInitializing{PropertyName}";
	public bool IsAssignedInStaticConstructor => DeclaresBindablePropertyField && !InitializesDeclaredBindablePropertyField;
}

public record AttachedBindablePropertyModel(string PropertyName, string FormattedReturnTypeName, string NonNullableTypeOfName, string DefaultValue, string DefaultBindingMode, string ValidateValueMethodName, string PropertyChangedMethodName, string PropertyChangingMethodName, string CoerceValueMethodName, string DefaultValueCreatorMethodName, string? GetterAccessibility, string? SetterAccessibility, string BindablePropertyAccessibility, string? BindablePropertyXmlDocumentation, string? GetterMethodXmlDocumentation, string? SetterMethodXmlDocumentation, bool IsReadOnlyBindableProperty, bool DeclaresBindablePropertyField = false, bool InitializesDeclaredBindablePropertyField = false, string? DeclaredGetterAccessibility = null, string? DeclaredSetterAccessibility = null, bool UserImplementsGetter = false, bool UserImplementsSetter = false, bool RegularPropertiesOwnStaticConstructor = false, bool DeclaredGetterIsExtension = false, bool DeclaredSetterIsExtension = false)
{
	public bool UsesFactoryForDeclaredField => DeclaresBindablePropertyField && (InitializesDeclaredBindablePropertyField || RegularPropertiesOwnStaticConstructor);
	public bool IsAssignedInStaticConstructor => DeclaresBindablePropertyField && !UsesFactoryForDeclaredField;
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

public record BindablePropertySemanticValues(ClassInformation ClassInformation, EquatableArray<BindablePropertyModel> BindableProperties);

public record BindablePropertyTypeOutput(string HintName, BindablePropertySemanticValues SemanticValues);

public record AttachedBindablePropertySemanticValues(ClassInformation ClassInformation, EquatableArray<AttachedBindablePropertyModel> BindableProperties);

public record AttachedBindablePropertyTypeOutput(string HintName, AttachedBindablePropertySemanticValues SemanticValues);