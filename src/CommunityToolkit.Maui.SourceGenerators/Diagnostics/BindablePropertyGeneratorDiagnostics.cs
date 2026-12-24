using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace CommunityToolkit.Maui.SourceGenerators;

static class BindablePropertyGeneratorDiagnostics
{
	const string category = "BindablePropertyGenerator";
	const string helpLinkUriPrefix = "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#";

	public static readonly DiagnosticDescriptor UnsupportedPropertyAccessibility = CreateDescriptor(
		"MCTSG005",
		"[BindableProperty] property has unsupported accessibility",
		"The [BindableProperty] property '{0}' is {1}, which the generator does not support; make it public, internal or protected internal",
		DiagnosticSeverity.Error,
		"The generator cannot write a private, protected or private protected bindable property. Make the property public, internal or protected internal; a private or protected setter still makes it a read-only bindable property.");

	public static readonly DiagnosticDescriptor ExplicitInterfaceImplementation = CreateDescriptor(
		"MCTSG006",
		"[BindableProperty] cannot be used on an explicit interface implementation",
		"The [BindableProperty] property '{0}' explicitly implements an interface member, which the generator does not support; declare it as a public property, which implements the interface member implicitly",
		DiagnosticSeverity.Error,
		"The generator cannot write an explicit interface implementation. Remove the interface name from the declaration and make the property public, so it implements the interface member implicitly.");

	public static readonly DiagnosticDescriptor UnsupportedSetterAccessibility = CreateDescriptor(
		"MCTSG007",
		"[BindableProperty] property has an unsupported setter",
		"The setter of the [BindableProperty] property '{0}' has an accessibility that is not supported; use public, internal, protected internal, protected, private protected or private",
		DiagnosticSeverity.Error,
		"The generator writes a setter only with an accessibility that C# had when this version of the toolkit shipped, so it cannot write a setter with an accessibility added later. Use public, internal, protected internal, protected, private protected or private for the setter, or update CommunityToolkit.Maui to a version that supports the new accessibility.");

	public static readonly DiagnosticDescriptor InvalidAttachedPropertyName = CreateDescriptor(
		"MCTSG008",
		"[AttachedBindableProperty] name is not valid",
		"The name {0} is not valid for an attached property; use a non-empty identifier that does not start with a lowercase letter",
		DiagnosticSeverity.Error,
		"The name becomes part of the generated members {Name}Property, Get{Name} and Set{Name}, so it must be a non-empty C# identifier that does not start with a lowercase letter, such as 'Count'.");

	public static readonly DiagnosticDescriptor InvalidAttachedPropertyAccessibility = CreateDescriptor(
		"MCTSG009",
		"[AttachedBindableProperty] accessibility is not valid",
		"{0} = {1} is not valid for the attached property '{2}'; use a defined AccessModifier ({3})",
		DiagnosticSeverity.Error,
		"The generated BindableProperty field must exist, so BindablePropertyAccessibility cannot be None, and every accessibility setting must be a defined AccessModifier value. Remove the setting to use the default Public, or choose another AccessModifier.");

	public static readonly DiagnosticDescriptor CallbackMethodNotFound = CreateDescriptor(
		"MCTSG010",
		"Callback method was not found",
		"{0} names '{1}', but no static method, field or property with that name can be found from '{2}'; correct the name, or add a static method with the signature {3}",
		DiagnosticSeverity.Error,
		"The generated code calls the callback by name, so the name must resolve to a static method of the declaring type, its base types or containing types, or be qualified with another type. Use nameof(...) so the compiler checks the name, and give the method the delegate's signature.");

	public static readonly DiagnosticDescriptor CallbackIsInaccessible = CreateDescriptor(
		"MCTSG039",
		"Callback is not accessible",
		"{0} names '{1}', which exists but is not accessible from '{2}'; make it internal or public",
		DiagnosticSeverity.Error,
		"The generated code is part of the declaring type, so it can call only callbacks that the declaring type can access. Make the callback internal or public.");

	public static readonly DiagnosticDescriptor CallbackMethodNotStatic = CreateDescriptor(
		"MCTSG011",
		"Callback method must be static",
		"{0} names '{1}', which is not static; declare it as a static method of '{2}'",
		DiagnosticSeverity.Error,
		"The generated code passes the callback to BindableProperty.Create in a static context, where no instance exists. Make the callback static and read the instance from its 'bindable' parameter.");

	public static readonly DiagnosticDescriptor CallbackMethodSignatureMismatch = CreateDescriptor(
		"MCTSG012",
		"Callback method has the wrong signature",
		"{0} names '{1}', which cannot be converted to {2}; use the signature {3}",
		DiagnosticSeverity.Error,
		"C# must convert the callback to the BindableProperty delegate, which takes object values. Change the parameters to the signature in the message and cast the values inside the method.");

	public static readonly DiagnosticDescriptor ProtectedAccessibilityOnStaticHost = CreateDescriptor(
		"MCTSG013",
		"[AttachedBindableProperty] accessibility is not valid on a static class",
		"{0} = {1} is not valid for the attached property '{2}' because the host '{3}' is static and static classes cannot declare protected members; use {4}",
		DiagnosticSeverity.Error,
		"A static class cannot declare protected members, so Protected, ProtectedInternal and PrivateProtected cannot be used for the generated members of a static host. Use Private instead of Protected or PrivateProtected, and Internal instead of ProtectedInternal, which give the same access in a static class.");

	public static readonly DiagnosticDescriptor DuplicateAttachedPropertyName = CreateDescriptor(
		"MCTSG014",
		"[AttachedBindableProperty] name is declared twice",
		"The attached property '{0}' is already declared on '{1}'; remove this attribute, or give it another name",
		DiagnosticSeverity.Error,
		"Each attached property name creates {Name}Property, Get{Name} and Set{Name}, so a host can declare each name once, across the class and its constructors.");

	public static readonly DiagnosticDescriptor ReadOnlyKeyNameCollision = CreateDescriptor(
		"MCTSG015",
		"Read-only properties share a key name",
		"The read-only property '{0}' would use the key '{1}', which another read-only property of '{2}' already uses; rename one of them so that they differ by more than the case of the first letter",
		DiagnosticSeverity.Error,
		"A read-only bindable property stores its BindablePropertyKey in a private field named after the property with a lowercase first letter, so two read-only properties whose names differ only in the case of the first letter would share that field. Rename one of them.");

	public static readonly DiagnosticDescriptor InitializerRequiresCSharp14 = CreateDescriptor(
		"MCTSG016",
		"[BindableProperty] initializer requires C# 14",
		"The initializer of '{0}' needs C# 14 because the generated property reads the 'field' keyword; set LangVersion to 14 or later, or remove the initializer",
		DiagnosticSeverity.Error,
		"The generated property reads the initializer through the 'field' keyword, which needs C# 14 or later. Set LangVersion to 14 or later, or remove the initializer.");

	public static readonly DiagnosticDescriptor StaticBindableProperty = CreateDescriptor(
		"MCTSG017",
		"[BindableProperty] property cannot be static",
		"The [BindableProperty] property '{0}' is static, but a bindable property stores a value for each instance; remove 'static', or use [AttachedBindableProperty<T>] on the class for an attached property",
		DiagnosticSeverity.Error,
		"BindableObject stores bindable property values per instance, so a [BindableProperty] property cannot be static. Remove 'static', or declare an attached property with [AttachedBindableProperty<T>] on the class.");

	public static readonly DiagnosticDescriptor NonPartialBindableProperty = CreateDescriptor(
		"MCTSG018",
		"[BindableProperty] property must be partial",
		"The [BindableProperty] property '{0}' {1}; {2}",
		DiagnosticSeverity.Error,
		"The generator writes the implementation of a partial property, so the property and every type that contains it must be partial. Add the 'partial' modifier, and put [BindableProperty] on the declaration without accessor bodies.");

	public static readonly DiagnosticDescriptor FileLocalAttachedPropertyHost = CreateDescriptor(
		"MCTSG019",
		"[AttachedBindableProperty] host is file-local",
		"The host '{0}' is {1}, so the generated members are emitted into a separate internal type that the host's own code cannot call; declare '{2}' as a partial type without 'file'",
		DiagnosticSeverity.Info,
		"A generated file cannot add members to a file-local type or to a type nested in one, so the generator writes them into a separate internal type that the host's own code cannot call. Declare the file-local type as a partial type without 'file' to get the members on the host itself.");

	public static readonly DiagnosticDescriptor SetOnlyBindableProperty = CreateDescriptor(
		"MCTSG020",
		"[BindableProperty] property needs a getter",
		"The [BindableProperty] property '{0}' has no getter; add 'get;' so the generated property can return the bindable value",
		DiagnosticSeverity.Error,
		"A bindable property must return its value, so the generated property needs a getter. Add 'get;' to the declaration.");

	public static readonly DiagnosticDescriptor BindablePropertyOnIndexer = CreateDescriptor(
		"MCTSG021",
		"[BindableProperty] cannot be used on an indexer",
		"[BindableProperty] is not supported on the indexer '{0}'; remove the attribute and write the indexer's implementation",
		DiagnosticSeverity.Error,
		"A bindable property holds one value per object, so an indexer cannot be one. Remove [BindableProperty] and implement the indexer's accessors yourself.");

	public static readonly DiagnosticDescriptor InitializerIgnoredBecauseCreatorIsSet = CreateDescriptor(
		"MCTSG022",
		"[BindableProperty] initializer or [AttachedBindableProperty] DefaultValue is ignored",
		"The {3} '{2}' of '{0}' is ignored because DefaultValueCreatorMethodName is set to '{1}'; remove one of them",
		DiagnosticSeverity.Info,
		"When DefaultValueCreatorMethodName is set, the creator supplies each instance's default value, so the property initializer or the DefaultValue setting is never used. Remove the initializer or DefaultValue to keep the current behavior, or remove DefaultValueCreatorMethodName to use it.");

	public static readonly DiagnosticDescriptor FileLocalCallbackType = CreateDescriptor(
		"MCTSG023",
		"Callback type is file-local",
		"{0} names '{1}', which the generated code cannot reach because it cannot see the file-local type '{2}'; move the callback to, or name it through, a type that is not file-local",
		DiagnosticSeverity.Error,
		"The generated code is in another file, where a file-local type is not visible, so it cannot call a callback through one. Declare the type without 'file', or move the callback to a type that is not file-local.");

	public static readonly DiagnosticDescriptor CallbackTypeIsUnboundGeneric = CreateDescriptor(
		"MCTSG024",
		"Callback type is an unbound generic type",
		"{0} names '{1}' through an unbound generic type such as 'Other<>'; name a constructed type such as 'Other<int>'",
		DiagnosticSeverity.Error,
		"nameof accepts an unbound generic type such as 'Other<>', but the generated code must call the callback through a constructed type. Name a constructed type such as 'Other<int>'.");

	public static readonly DiagnosticDescriptor CallbackMethodHasNoBody = CreateDescriptor(
		"MCTSG025",
		"Callback method cannot be used as a delegate",
		"{0} names '{1}', which is a partial method without an implementation or has [Conditional], so C# cannot create a delegate from it; implement the partial method, or name a method without [Conditional]",
		DiagnosticSeverity.Error,
		"C# cannot create a delegate from a partial method that has no implementation, or from a method marked [Conditional]. Implement the partial method, or use a method without [Conditional].");

	public static readonly DiagnosticDescriptor NonPartialAttachedPropertyRecordHost = CreateDescriptor(
		"MCTSG026",
		"[AttachedBindableProperty] record host is not partial",
		"The record '{0}' or a type that contains it is not partial, so the [AttachedBindableProperty] attributes on the record itself generate nothing; add the 'partial' modifier",
		DiagnosticSeverity.Info,
		"The generator adds the attached property's members to a partial declaration of the record, so a record that is not partial, or that is inside a type that is not partial, gets nothing. Add 'partial' to the record and to every type that contains it.");

	public static readonly DiagnosticDescriptor OverrideHidesBaseBindableProperty = CreateDescriptor(
		"MCTSG027",
		"[BindableProperty] on an override hides the base BindableProperty",
		"'{0}' overrides a property that already has a BindableProperty, so [BindableProperty] registers a second '{2}Property' that hides '{1}.{2}Property'; remove both [BindableProperty] and 'partial' from the override and write accessors that call base.{2} (removing only the attribute leaves error CS9248)",
		DiagnosticSeverity.Error,
		"The base property already has a BindableProperty, and a second one with the same name would hide it, so bindings and styles would set a different property than the base class reads. Remove [BindableProperty] and 'partial' from the override, and implement its accessors by calling the base property.");

	public static readonly DiagnosticDescriptor FileLocalTypeInAttachedProperty = CreateDescriptor(
		"MCTSG028",
		"Attached property uses a file-local type",
		"The attached property '{0}' uses the file-local type '{1}' as its type or DefaultValue, but the generated code is in another file and cannot see it; {2}",
		DiagnosticSeverity.Error,
		"The generated members use the attached property's type and DefaultValue in another file, where a file-local type is not visible. Declare the type without 'file', and make it public when the generated getter or setter is public.");

	public static readonly DiagnosticDescriptor FileLocalBindablePropertyHost = CreateDescriptor(
		"MCTSG029",
		"[BindableProperty] host is file-local",
		"The property '{0}' is declared in the file-local type '{1}'; the generated code is in another file and cannot see a file-local type, so declare '{1}' without 'file'",
		DiagnosticSeverity.Error,
		"The generated partial declaration is in another file, where a file-local type is not visible. Declare the type without 'file'.");

	public static readonly DiagnosticDescriptor DeclaredBindablePropertyFieldHasWrongShape = CreateDescriptor(
		"MCTSG030",
		"Declared bindable property field has the wrong shape",
		"The member '{0}' has the name of the field that holds the bindable property '{1}', but it is not a 'static readonly BindableProperty' field; make it a 'static readonly BindableProperty' field, or rename it",
		DiagnosticSeverity.Error,
		"The generator assigns a {Name}Property field that you declare, which XAML source generation needs, so a member with that name must be a static readonly BindableProperty field. Declare it as 'public static readonly BindableProperty {Name}Property;', or rename the member if it is not meant to be that field.");

	public static readonly DiagnosticDescriptor DeclaredAttachedAccessorSignatureMismatch = CreateDescriptor(
		"MCTSG031",
		"Declared attached property accessor does not match the property type",
		"The declared '{0}' for the attached property '{1}' does not have the signature that the generator writes for the attribute's type '{3}'; declare it as 'static {2}'",
		DiagnosticSeverity.Error,
		"When you declare Get{Name} or Set{Name} yourself, the generator implements it for the attribute's type, so the declaration must match exactly, including IsNullable for value types. Change the declaration to the signature in the message, or change the attribute's type argument.");

	public static readonly DiagnosticDescriptor DeclaredBindablePropertyFieldInitializerIsNotTheFactory = CreateDescriptor(
		"MCTSG032",
		"Declared bindable property field has an unexpected initializer",
		"The field '{0}' declared for the bindable property '{1}' has an initializer other than '{2}()'; the generator would not assign it, so declare it without an initializer or initialize it with '{2}()'",
		DiagnosticSeverity.Error,
		"The generator assigns a declared field only when it has no initializer or calls the generated factory Create{Name}Property(), so any other initializer would bypass the attribute's settings. Initialize the field with Create{Name}Property(), or remove the initializer.");

	public static readonly DiagnosticDescriptor AttributeSettingIgnoredForDeclaredMember = CreateDescriptor(
		"MCTSG033",
		"Attribute setting is ignored because the member is declared in source",
		"'{0}' on the attached property '{1}' is ignored because '{2}' is declared in source; remove '{0}', and set the accessibility or documentation on '{2}' itself",
		DiagnosticSeverity.Info,
		"A member you declare keeps its own accessibility and documentation, so this attribute setting has no effect. Remove the setting, and put the accessibility or XML documentation on the declaration.");

	public static readonly DiagnosticDescriptor DeclaredFieldNeedsInitializerBecauseOfStaticConstructor = CreateDescriptor(
		"MCTSG034",
		"Declared bindable property field needs an initializer",
		"'{0}' declares its own static constructor, so the generator cannot assign '{1}'; initialize it with '= {2}()'",
		DiagnosticSeverity.Error,
		"A class has only one static constructor, and when you write it, the generator cannot add its own to assign the declared field. Initialize the field with '= Create{Name}Property();', the factory the generator writes.");

	public static readonly DiagnosticDescriptor AttachedPropertyNameUsedByBindableProperty = CreateDescriptor(
		"MCTSG035",
		"Attached property has the name of a [BindableProperty] property",
		"The attached property '{0}' has the same name as the [BindableProperty] property '{0}' of '{1}', so both would create '{0}Property'; rename one of them",
		DiagnosticSeverity.Error,
		"Both generators create a static field named {Name}Property on the class, so the names must differ. Rename the attached property or the bindable property.");

	public static readonly DiagnosticDescriptor AttachedPropertyTypeLessAccessibleThanAccessor = CreateDescriptor(
		"MCTSG036",
		"Attached property type is less accessible than its generated accessor",
		"The type '{0}' used by the attached property '{1}' is less accessible than the generated {2}; set {3} to an accessibility no wider than '{0}', or to None, or make '{0}' more accessible",
		DiagnosticSeverity.Error,
		"The generated Get{Name} and Set{Name} methods use the property type in their signatures, so they cannot be more accessible than that type. Lower GetterAccessibility and SetterAccessibility, set them to None, or make the type more accessible.");

	public static readonly DiagnosticDescriptor BindablePropertyHostIsNotBindableObject = CreateDescriptor(
		"MCTSG037",
		"[BindableProperty] host must derive from BindableObject",
		"The property '{0}' is in '{1}', which does not derive from Microsoft.Maui.Controls.BindableObject; [BindableProperty] works only in a BindableObject, so derive '{1}' from a BindableObject such as ContentView, or use [ObservableProperty] for a view model property",
		DiagnosticSeverity.Error,
		"[BindableProperty] generates a BindableProperty, which only a BindableObject such as a View can store. Move the property to a BindableObject, or use [ObservableProperty] from CommunityToolkit.Mvvm for a view model property.");

	public static readonly DiagnosticDescriptor BindablePropertyTypeCannotBeStoredAsObject = CreateDescriptor(
		"MCTSG038",
		"[BindableProperty] type cannot be stored as object",
		"The property '{0}' cannot be a bindable property because a BindableProperty stores its value as object, and '{1}' cannot be stored as object; use a type that is not a ref struct or pointer, and do not return it by reference",
		DiagnosticSeverity.Error,
		"BindableObject stores every value as object, which a ref struct such as Span<T>, a pointer or a by-reference return cannot be. Use another type, such as an array or Memory<T>, or remove [BindableProperty].");

	public static readonly DiagnosticDescriptor DocumentationAttributeLineNameIsUnreachable = CreateDescriptor(
		"MCTSG040",
		"Attribute line in the documentation uses a name the generated file cannot reach",
		"The attribute line in {0} uses '{1}', which the generated file cannot reach, so the line is left out; declare the type as public or internal, or remove the line",
		DiagnosticSeverity.Error,
		"An attribute line in an XML documentation option is copied onto the generated member in another file, so every name it uses must be reachable from there. Declare the type public or internal, or remove the line.");

	public static readonly DiagnosticDescriptor DeclaredFactoryNameIsReserved = CreateDescriptor(
		"MCTSG041",
		"Member uses the name reserved for the generated factory",
		"The member '{0}' uses the name that the generator reserves for the factory of the bindable property '{1}'; remove or rename it, because the generator writes '{0}()' itself",
		DiagnosticSeverity.Error,
		"The generator writes Create{Name}Property() for every declared {Name}Property field, so a parameterless member with that name would clash with it. Remove or rename the member; a field initializer '= Create{Name}Property();' then calls the generated factory.");

	public static readonly DiagnosticDescriptor DocumentationIgnoredBecauseAccessorIsNone = CreateDescriptor(
		"MCTSG042",
		"Documentation is ignored because the accessor is not generated",
		"'{0}' on the attached property '{1}' is ignored because {2} is None, so the generator writes no '{3}' method; remove '{0}', or set {2} to an accessibility that generates the method",
		DiagnosticSeverity.Info,
		"GetterAccessibility or SetterAccessibility set to None asks for no Get{Name} or Set{Name} method, so documentation for that method goes nowhere. Remove the documentation setting, or give the accessor an accessibility other than None.");

	public static readonly DiagnosticDescriptor DefaultValueIsSharedStaticInstance = CreateDescriptor(
		"MCTSG043",
		"Default value is a shared static instance",
		"The default value of '{0}' is the static {1} '{2}', {3}, so every object shares one instance; {4}",
		DiagnosticSeverity.Warning,
		"A static field or property holds one instance, so every object that uses it as the default value shares it, and a change made through one object shows up in all of them. Create a new instance for each object, for example by copying a collection with [.. source].");

	public static readonly DiagnosticDescriptor CallbackCodeDoesNotCompile = CreateDescriptor(
		"MCTSG044",
		"Callback code does not compile",
		"The code in {0} does not compile: {1}; correct the code, or move it to a static method and name that method with nameof",
		DiagnosticSeverity.Error,
		"A callback string can hold code, such as a lambda. The generator copies it unchanged into a generated file that repeats the using directives of your file, and the compiler checks it there. Correct the code, or move it to a static method and name that method with nameof, so that the editor checks, completes and refactors it like any other code.");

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
		CreateEntry(DocumentationIgnoredBecauseAccessorIsNone),
		CreateEntry(DefaultValueIsSharedStaticInstance),
		CreateEntry(CallbackCodeDoesNotCompile),
	]);

	static DiagnosticDescriptor CreateDescriptor(string id, string title, string messageFormat, DiagnosticSeverity severity, string description) => new(
		id,
		title,
		messageFormat,
		category,
		severity,
		isEnabledByDefault: true,
		description: description,
		helpLinkUri: helpLinkUriPrefix + id.ToLowerInvariant());

	static KeyValuePair<string, DiagnosticDescriptor> CreateEntry(DiagnosticDescriptor descriptor) => new(descriptor.Id, descriptor);
}