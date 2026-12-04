using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace CommunityToolkit.Maui.SourceGenerators;

static class BindablePropertyGeneratorDiagnostics
{
	const string category = "BindablePropertyGenerator";

	public static readonly DiagnosticDescriptor UnsupportedPropertyAccessibility = new(
		"MCTSG005",
		"[BindableProperty] property has unsupported accessibility",
		"The [BindableProperty] property '{0}' is {1}; only public, internal and protected internal properties are supported",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor ExplicitInterfaceImplementation = new(
		"MCTSG006",
		"[BindableProperty] cannot be used on an explicit interface implementation",
		"The [BindableProperty] property '{0}' explicitly implements an interface member; declare it as a public, internal or protected internal property instead",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor UnsupportedSetterAccessibility = new(
		"MCTSG007",
		"[BindableProperty] property has an unsupported setter",
		"The setter of the [BindableProperty] property '{0}' has an accessibility that is not supported",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor InvalidAttachedPropertyName = new(
		"MCTSG008",
		"[AttachedBindableProperty] name is not valid",
		"The name {0} is not valid for an attached property; use a non-empty identifier that does not start with a lowercase letter",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor InvalidAttachedPropertyAccessibility = new(
		"MCTSG009",
		"[AttachedBindableProperty] accessibility is not valid",
		"{0} = {1} is not valid for the attached property '{2}'; use a defined AccessModifier ({3})",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor CallbackMethodNotFound = new(
		"MCTSG010",
		"Callback method was not found",
		"{0} names '{1}', but no static method, field or property with that name can be found from '{2}'",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor CallbackIsInaccessible = new(
		"MCTSG039",
		"Callback is not accessible",
		"{0} names '{1}', which exists but is not accessible from '{2}'; make it internal or public",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor CallbackMethodNotStatic = new(
		"MCTSG011",
		"Callback method must be static",
		"{0} names '{1}', which is not static; declare it as a static method of '{2}'",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor CallbackMethodSignatureMismatch = new(
		"MCTSG012",
		"Callback method has the wrong signature",
		"{0} names '{1}', which cannot be converted to {2}; use the signature {3}",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor ProtectedAccessibilityOnStaticHost = new(
		"MCTSG013",
		"[AttachedBindableProperty] accessibility is not valid on a static class",
		"{0} = {1} is not valid for the attached property '{2}' because the host '{3}' is static and static classes cannot declare protected members; use {4}",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor DuplicateAttachedPropertyName = new(
		"MCTSG014",
		"[AttachedBindableProperty] name is declared twice",
		"The attached property '{0}' is already declared on '{1}'; declare each name once per host",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor ReadOnlyKeyNameCollision = new(
		"MCTSG015",
		"Read-only properties share a key name",
		"The read-only property '{0}' would use the key '{1}', which another read-only property of '{2}' already uses; rename one of them so that they differ by more than the case of the first letter",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor InitializerRequiresCSharp14 = new(
		"MCTSG016",
		"[BindableProperty] initializer requires C# 14",
		"The initializer of '{0}' needs C# 14 because the generated property reads the 'field' keyword; set LangVersion to 14 or later, or remove the initializer",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor StaticBindableProperty = new(
		"MCTSG017",
		"[BindableProperty] property cannot be static",
		"The [BindableProperty] property '{0}' is static; bindable properties store their values per instance, so declare an instance property",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor NonPartialBindableProperty = new(
		"MCTSG018",
		"[BindableProperty] property must be partial",
		"The [BindableProperty] property '{0}' must be a partial property; {1}",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor FileLocalAttachedPropertyHost = new(
		"MCTSG019",
		"[AttachedBindableProperty] host is file-local",
		"The host '{0}' is file-local, so the generated members are emitted into a separate internal type that the host's own code cannot call; declare the host without 'file'",
		category,
		DiagnosticSeverity.Info,
		true);

	public static readonly DiagnosticDescriptor SetOnlyBindableProperty = new(
		"MCTSG020",
		"[BindableProperty] property needs a getter",
		"The [BindableProperty] property '{0}' has no getter; add 'get;' so the generated property can return the bindable value",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor BindablePropertyOnIndexer = new(
		"MCTSG021",
		"[BindableProperty] cannot be used on an indexer",
		"[BindableProperty] is not supported on the indexer '{0}'; remove the attribute",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor InitializerIgnoredBecauseCreatorIsSet = new(
		"MCTSG022",
		"[BindableProperty] initializer is ignored",
		"The initializer '{2}' of '{0}' is ignored because DefaultValueCreatorMethodName is set to '{1}'; remove one of them",
		category,
		DiagnosticSeverity.Info,
		true);

	public static readonly DiagnosticDescriptor FileLocalCallbackType = new(
		"MCTSG023",
		"Callback type is file-local",
		"{0} names '{1}', which the generated code cannot reach because it cannot see the file-local type '{2}'; move the callback to, or name it through, a type that is not file-local",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor CallbackTypeIsUnboundGeneric = new(
		"MCTSG024",
		"Callback type is an unbound generic type",
		"{0} names '{1}' through an unbound generic type such as 'Other<>'; name a constructed type such as 'Other<int>'",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor CallbackMethodHasNoBody = new(
		"MCTSG025",
		"Callback method cannot be used as a delegate",
		"{0} names '{1}', which is a partial method without an implementation or has [Conditional]; C# cannot create a delegate from it, so use a regular static method",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor NonPartialAttachedPropertyRecordHost = new(
		"MCTSG026",
		"[AttachedBindableProperty] record host is not partial",
		"The record '{0}' or a type that contains it is not partial, so the [AttachedBindableProperty] attributes on the record itself generate nothing; add the 'partial' modifier",
		category,
		DiagnosticSeverity.Info,
		true);

	public static readonly DiagnosticDescriptor OverrideHidesBaseBindableProperty = new(
		"MCTSG027",
		"[BindableProperty] on an override hides the base BindableProperty",
		"'{0}' overrides a property that already has a BindableProperty, so [BindableProperty] registers a second '{2}Property' that hides '{1}.{2}Property'; remove both [BindableProperty] and 'partial' from the override and write accessors that call base.{2} (removing only the attribute leaves error CS9248)",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor FileLocalTypeInAttachedProperty = new(
		"MCTSG028",
		"Attached property uses a file-local type",
		"The attached property '{0}' uses the file-local type '{1}' as its type or DefaultValue; the generated code is in another file and cannot see it, so use a type that is not file-local",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor FileLocalBindablePropertyHost = new(
		"MCTSG029",
		"[BindableProperty] host is file-local",
		"The property '{0}' is declared in the file-local type '{1}'; the generated code is in another file and cannot see a file-local type, so declare '{1}' without 'file'",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor DeclaredBindablePropertyFieldHasWrongShape = new(
		"MCTSG030",
		"Declared bindable property field has the wrong shape",
		"The member '{0}' declared for the bindable property '{1}' must be a 'static readonly BindableProperty' field; the generator assigns it itself",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor DeclaredAttachedAccessorSignatureMismatch = new(
		"MCTSG031",
		"Declared attached property accessor does not match the property type",
		"The declared '{0}' for the attached property '{1}' must be 'static {2}'; the generated code is built for the attribute's type '{3}'",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor DeclaredBindablePropertyFieldInitializerIsNotTheFactory = new(
		"MCTSG032",
		"Declared bindable property field has an unexpected initializer",
		"The field '{0}' declared for the bindable property '{1}' has an initializer other than '{2}()'; the generator would not assign it, so declare it without an initializer or initialize it with '{2}()'",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor AttributeSettingIgnoredForDeclaredMember = new(
		"MCTSG033",
		"Attribute setting is ignored because the member is declared in source",
		"'{0}' on the attached property '{1}' is ignored: '{2}' is declared in source, so its accessibility and documentation are the declaration's own",
		category,
		DiagnosticSeverity.Info,
		true);

	public static readonly DiagnosticDescriptor DeclaredFieldNeedsInitializerBecauseOfStaticConstructor = new(
		"MCTSG034",
		"Declared bindable property field needs an initializer",
		"'{0}' declares its own static constructor, so the generator cannot assign '{1}'; initialize it with '= {2}()'",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor AttachedPropertyNameUsedByBindableProperty = new(
		"MCTSG035",
		"Attached property has the name of a [BindableProperty] property",
		"The attached property '{0}' has the same name as the [BindableProperty] property '{0}' of '{1}', so both would create '{0}Property'; rename one of them",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor AttachedPropertyTypeLessAccessibleThanAccessor = new(
		"MCTSG036",
		"Attached property type is less accessible than its generated accessor",
		"The type '{0}' used by the attached property '{1}' is less accessible than the generated {2}; set {3} to an accessibility no wider than '{0}', or to None, or make '{0}' more accessible",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor BindablePropertyHostIsNotBindableObject = new(
		"MCTSG037",
		"[BindableProperty] host must derive from BindableObject",
		"The property '{0}' is in '{1}', which does not derive from Microsoft.Maui.Controls.BindableObject; [BindableProperty] works only in a BindableObject such as a View, so use [ObservableProperty] for a view model property",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor BindablePropertyTypeCannotBeStoredAsObject = new(
		"MCTSG038",
		"[BindableProperty] type cannot be stored as object",
		"The property '{0}' cannot be a bindable property because a BindableProperty stores its value as object, and the type '{1}' cannot be stored as object",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor DocumentationAttributeLineNameIsUnreachable = new(
		"MCTSG040",
		"Attribute line in the documentation uses a name the generated file cannot reach",
		"The attribute line in {0} uses '{1}', which the generated file cannot reach, so the line is left out; declare the type as public or internal, or remove the line",
		category,
		DiagnosticSeverity.Error,
		true);

	public static readonly DiagnosticDescriptor DeclaredFactoryNameIsReserved = new(
		"MCTSG041",
		"Member uses the name reserved for the generated factory",
		"The member '{0}' uses the name that the generator reserves for the factory of the bindable property '{1}'; remove or rename it, because the generator writes '{0}()' itself",
		category,
		DiagnosticSeverity.Error,
		true);

	internal static readonly ImmutableDictionary<string, DiagnosticDescriptor> DescriptorsById = ImmutableDictionary.CreateRange(StringComparer.Ordinal,
	[
		CreateEntry(UnsupportedPropertyAccessibility),
		CreateEntry(ExplicitInterfaceImplementation),
		CreateEntry(UnsupportedSetterAccessibility),
		CreateEntry(InvalidAttachedPropertyName),
		CreateEntry(InvalidAttachedPropertyAccessibility),
		CreateEntry(CallbackMethodNotFound),
		CreateEntry(CallbackIsInaccessible),
		CreateEntry(CallbackMethodNotStatic),
		CreateEntry(CallbackMethodSignatureMismatch),
		CreateEntry(ProtectedAccessibilityOnStaticHost),
		CreateEntry(DuplicateAttachedPropertyName),
		CreateEntry(ReadOnlyKeyNameCollision),
		CreateEntry(InitializerRequiresCSharp14),
		CreateEntry(StaticBindableProperty),
		CreateEntry(NonPartialBindableProperty),
		CreateEntry(FileLocalAttachedPropertyHost),
		CreateEntry(SetOnlyBindableProperty),
		CreateEntry(BindablePropertyOnIndexer),
		CreateEntry(InitializerIgnoredBecauseCreatorIsSet),
		CreateEntry(FileLocalCallbackType),
		CreateEntry(CallbackTypeIsUnboundGeneric),
		CreateEntry(CallbackMethodHasNoBody),
		CreateEntry(NonPartialAttachedPropertyRecordHost),
		CreateEntry(OverrideHidesBaseBindableProperty),
		CreateEntry(FileLocalTypeInAttachedProperty),
		CreateEntry(FileLocalBindablePropertyHost),
		CreateEntry(DeclaredBindablePropertyFieldHasWrongShape),
		CreateEntry(DeclaredAttachedAccessorSignatureMismatch),
		CreateEntry(DeclaredBindablePropertyFieldInitializerIsNotTheFactory),
		CreateEntry(AttributeSettingIgnoredForDeclaredMember),
		CreateEntry(DeclaredFieldNeedsInitializerBecauseOfStaticConstructor),
		CreateEntry(DeclaredFactoryNameIsReserved),
		CreateEntry(AttachedPropertyNameUsedByBindableProperty),
		CreateEntry(AttachedPropertyTypeLessAccessibleThanAccessor),
		CreateEntry(BindablePropertyHostIsNotBindableObject),
		CreateEntry(BindablePropertyTypeCannotBeStoredAsObject),
		CreateEntry(DocumentationAttributeLineNameIsUnreachable),
	]);

	static KeyValuePair<string, DiagnosticDescriptor> CreateEntry(DiagnosticDescriptor descriptor) => new(descriptor.Id, descriptor);
}