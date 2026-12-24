using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// Every MCTSG rule says what is wrong and how to fix it, and links to its documentation.
/// Each row marks the expected span with « and », and states the exact message a developer reads.
/// </summary>
public class DiagnosticMessageTests
{
	const string helpLinkPrefix = "https://learn.microsoft.com/dotnet/communitytoolkit/maui/source-generators/diagnostics#";
	const string changedSignature = "void (BindableObject bindable, object oldValue, object newValue)";
	const string coerceSignature = "object (BindableObject bindable, object value)";

	const string hostHeader =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Shared;

		""";

	static string CreateBindableHost(string members, string baseTypes = "View") =>
		$"{hostHeader}\npublic partial class Host : {baseTypes}\n{{\n{members}\n}}\n";

	static string CreateAttachedHost(string attributes, string declaration = "public partial class Host : View") =>
		$"{hostHeader}\n{attributes}\n{declaration}\n{{\n}}\n";

	static string CreateAttachedHostWithMembers(string attributes, string members, string declaration = "public static partial class Host") =>
		$"{hostHeader}\n{attributes}\n{declaration}\n{{\n\t{members}\n}}\n";

	static string CreateDeclaredFieldHost(string members) =>
		CreateBindableHost($"\t{members}\n\t[BindableProperty]\n\tpublic partial string «Caption» {{ get; set; }}", "BindableObject");

	static string CreateCallbackHost(string argument, string members = "") =>
		CreateBindableHost($"\t[BindableProperty(«{argument}»)]\n\tpublic partial string Text {{ get; set; }}\n{members}");

	static string CreateAttachedCallbackHost(string argument, string members = "") =>
		$"{hostHeader}\n[AttachedBindableProperty<int>(\"Count\", «{argument}»)]\npublic static partial class Host\n{{\n{members}\n}}\n";

	const string interfaceWithText = "\npublic interface IHasText\n{\n\tstring Text { get; set; }\n}\n";

	static readonly string overrideSource =
		/* language=C#-test */
		//lang=csharp
		$$"""
		{{hostHeader}}
		public partial class Base : View
		{
			[BindableProperty]
			public virtual partial string Text { get; set; }
		}

		public partial class Derived : Base
		{
			[BindableProperty]
			public override partial string «Text» { get; set; }
		}
		""";

	static readonly string fileLocalDocumentationMarkerSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using System;

		namespace Probe
		{
		    file sealed class FileLocalMarkerAttribute : Attribute
		    {
		    }

		    [AttachedBindableProperty<int>("A",
		        «GetterMethodXmlDocumentation = "/// <summary>Doc</summary>\n[FileLocalMarker]"»)]
		    public static partial class Host
		    {
		    }
		}
		""";

	static string CreateNonBindableObjectHost() =>
		$"{hostHeader}\npublic partial class MainViewModel\n{{\n\t[BindableProperty]\n\tpublic partial string «Name» {{ get; set; }}\n}}\n";

	public static TheoryData<string, DiagnosticSeverity, string, string> Rules => new()
	{
		{ "MCTSG005", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tprotected partial string «Text» { get; set; }"), "The [BindableProperty] property 'Text' is protected, which the generator does not support; make it public, internal or protected internal" },
		{ "MCTSG005", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tprivate partial string «Text» { get; set; }"), "The [BindableProperty] property 'Text' is private, which the generator does not support; make it public, internal or protected internal" },
		{ "MCTSG005", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tprivate protected partial string «Text» { get; set; }"), "The [BindableProperty] property 'Text' is private protected, which the generator does not support; make it public, internal or protected internal" },
		{ "MCTSG006", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpartial string IHasText.«Text» { get; set; }", "View, IHasText") + interfaceWithText, "The [BindableProperty] property 'Shared.IHasText.Text' explicitly implements an interface member, which the generator does not support; declare it as a public property, which implements the interface member implicitly" },
		{ "MCTSG008", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(\"count\")»]"), "The name 'count' is not valid for an attached property; use a non-empty identifier that does not start with a lowercase letter" },
		{ "MCTSG008", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(null!)»]"), "The name null is not valid for an attached property; use a non-empty identifier that does not start with a lowercase letter" },
		{ "MCTSG009", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(\"Count\", BindablePropertyAccessibility = AccessModifier.None)»]"), "BindablePropertyAccessibility = AccessModifier.None is not valid for the attached property 'Count'; use a defined AccessModifier (Public, Internal, ProtectedInternal, Protected, PrivateProtected, Private)" },
		{ "MCTSG009", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(\"Count\", GetterAccessibility = (AccessModifier)99)»]"), "GetterAccessibility = 99 is not valid for the attached property 'Count'; use a defined AccessModifier (Public, Internal, ProtectedInternal, Protected, PrivateProtected, Private, None)" },

		// MCTSG010 includes the signature of the delegate, so the developer can write the missing method.
		{ "MCTSG010", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = \"OnTextChangd\""), $"PropertyChangedMethodName names 'OnTextChangd', but no static method, field or property with that name can be found from 'Host'; correct the name, or add a static method with the signature {changedSignature}" },
		{ "MCTSG010", DiagnosticSeverity.Error, CreateCallbackHost("CoerceValueMethodName = \"Missing.Coerce\"", "\npublic static class Missing\n{\n}\n"), $"CoerceValueMethodName names 'Missing.Coerce', but no static method, field or property with that name can be found from 'Host'; correct the name, or add a static method with the signature {coerceSignature}" },
		{ "MCTSG010", DiagnosticSeverity.Error, CreateCallbackHost("ValidateValueMethodName = \"Not valid(\""), "ValidateValueMethodName names 'Not valid(', but no static method, field or property with that name can be found from 'Host'; correct the name, or add a static method with the signature bool (BindableObject bindable, object value)" },
		{ "MCTSG010", DiagnosticSeverity.Error, CreateAttachedCallbackHost("DefaultValueCreatorMethodName = \"CreateDefault\""), "DefaultValueCreatorMethodName names 'CreateDefault', but no static method, field or property with that name can be found from 'Host'; correct the name, or add a static method with the signature object (BindableObject bindable)" },
		{ "MCTSG010", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangingMethodName = \"Missing\""), "PropertyChangingMethodName names 'Missing', but no static method, field or property with that name can be found from 'Host'; correct the name, or add a static method with the signature void (BindableObject bindable, object oldValue, object newValue)" },
		{ "MCTSG044", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = \"(bindable, oldValue, newValue) => Missing(newValue)\""), "The code in PropertyChangedMethodName does not compile: CS0103: The name 'Missing' does not exist in the current context; correct the code, or move it to a static method and name that method with nameof" },
		{ "MCTSG044", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = \"(bindable, oldValue, newValue) => bindable.ClearValue(\""), "The code in PropertyChangedMethodName does not compile: CS1026: ) expected; correct the code, or move it to a static method and name that method with nameof" },
		{ "MCTSG039", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = \"Helpers.OnChanged\"", "\npublic static class Helpers\n{\n\tstatic void OnChanged(BindableObject bindable, object oldValue, object newValue) { }\n}\n"), "PropertyChangedMethodName names 'Helpers.OnChanged', which exists but is not accessible from 'Host'; make it internal or public" },
		{ "MCTSG011", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tvoid OnTextChanged(BindableObject bindable, object oldValue, object newValue) { }"), "PropertyChangedMethodName names 'OnTextChanged', which is not static; declare it as a static method of 'Host'" },
		{ "MCTSG011", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = nameof(Callbacks.OnChanged)", "\n}\n\npublic class Callbacks\n{\n\tpublic void OnChanged(BindableObject bindable, object oldValue, object newValue) { }"), "PropertyChangedMethodName names 'OnChanged', which is not static; declare it as a static method of 'Callbacks'" },
		{ "MCTSG011", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = nameof(OnTextChanged)").Replace("public partial class Host : View", "public partial class Host : BaseView", StringComparison.Ordinal) + "\npublic class BaseView : View\n{\n\tprotected void OnTextChanged(BindableObject bindable, object oldValue, object newValue) { }\n}\n", "PropertyChangedMethodName names 'OnTextChanged', which is not static; declare it as a static method of 'BaseView'" },
		{ "MCTSG012", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(BindableObject bindable, string oldValue, string newValue) { }"), $"PropertyChangedMethodName names 'OnTextChanged', which cannot be converted to BindingPropertyChangedDelegate; use the signature {changedSignature}" },
		{ "MCTSG012", DiagnosticSeverity.Error, CreateCallbackHost("ValidateValueMethodName = nameof(Validate)", "\tstatic void Validate(BindableObject bindable, object value) { }"), "ValidateValueMethodName names 'Validate', which cannot be converted to ValidateValueDelegate; use the signature bool (BindableObject bindable, object value)" },
		{ "MCTSG013", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.Protected)»]", "public static partial class Host"), "SetterAccessibility = Protected is not valid for the attached property 'Count' because the host 'Host' is static and static classes cannot declare protected members; use Public, Internal, Private or None" },
		{ "MCTSG013", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.ProtectedInternal)»]", "public static partial class Host"), "GetterAccessibility = ProtectedInternal is not valid for the attached property 'Count' because the host 'Host' is static and static classes cannot declare protected members; use Public, Internal, Private or None" },
		{ "MCTSG013", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(\"Count\", BindablePropertyAccessibility = AccessModifier.Protected)»]", "public static partial class Host"), "BindablePropertyAccessibility = Protected is not valid for the attached property 'Count' because the host 'Host' is static and static classes cannot declare protected members; use Public, Internal or Private" },
		{ "MCTSG013", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.PrivateProtected)»]", "public static partial class Host"), "SetterAccessibility = PrivateProtected is not valid for the attached property 'Count' because the host 'Host' is static and static classes cannot declare protected members; use Public, Internal, Private or None" },
		{ "MCTSG014", DiagnosticSeverity.Error, CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]\n[«AttachedBindableProperty<string>(\"Rank\")»]"), "The attached property 'Rank' is already declared on 'Host'; remove this attribute, or give it another name" },
		{ "MCTSG015", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic partial string Item { get; private set; }\n\n\t[BindableProperty]\n\tpublic partial string «item» { get; private set; }"), "The read-only property 'item' would use the key 'itemPropertyKey', which another read-only property of 'Host' already uses; rename one of them so that they differ by more than the case of the first letter" },
		{ "MCTSG017", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic static partial int «Number» { get; set; }"), "The [BindableProperty] property 'Number' is static, but a bindable property stores a value for each instance; remove 'static', or use [AttachedBindableProperty<T>] on the class for an attached property" },
		{ "MCTSG018", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic int «Number» { get; set; }"), "The [BindableProperty] property 'Number' is not partial; add the 'partial' modifier" },
		{ "MCTSG018", DiagnosticSeverity.Error, CreateBindableHost("\tpublic partial int Number { get; set; }\n\n\t[BindableProperty]\n\tpublic partial int «Number» { get => field; set => field = value; }"), "The [BindableProperty] property 'Number' is on the implementing declaration of a partial property; put [BindableProperty] on the defining declaration instead" },
		{ "MCTSG019", DiagnosticSeverity.Info, CreateAttachedHost("[«AttachedBindableProperty<int>(\"Count\")»]", "file partial class Host : View"), "The host 'Host' is file-local, so the generated members are emitted into a separate internal type that the host's own code cannot call; declare 'Host' as a partial type without 'file'" },
		{ "MCTSG019", DiagnosticSeverity.Info, $"{hostHeader}\nfile partial class Outer\n{{\n\t[«AttachedBindableProperty<int>(\"Count\")»]\n\tpublic partial class Host : View\n\t{{\n\t}}\n}}\n", "The host 'Host' is nested in the file-local type 'Outer', so the generated members are emitted into a separate internal type that the host's own code cannot call; declare 'Outer' as a partial type without 'file'" },
		{ "MCTSG020", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic partial int «Number» { set; }"), "The [BindableProperty] property 'Number' has no getter; add 'get;' so the generated property can return the bindable value" },
		{ "MCTSG021", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic partial int «this»[int index] { get; set; }"), "[BindableProperty] is not supported on the indexer 'Shared.Host.this[int]'; remove the attribute and write the indexer's implementation" },
		{ "MCTSG022", DiagnosticSeverity.Info, CreateBindableHost("\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber))]\n\tpublic partial int «Number» { get; set; } = 5;\n\n\tstatic object CreateNumber(BindableObject bindable) => 1;"), "The initializer '5' of 'Number' is ignored because DefaultValueCreatorMethodName is set to 'CreateNumber'; remove one of them" },
		{ "MCTSG023", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = nameof(Callbacks.OnChanged)") + "\nfile static class Callbacks\n{\n\tpublic static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }\n}\n", "PropertyChangedMethodName names 'OnChanged', which the generated code cannot reach because it cannot see the file-local type 'Callbacks'; move the callback to, or name it through, a type that is not file-local" },
		{ "MCTSG023", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = \"Helpers.Changed<Secret>\"") + "\nfile class Secret\n{\n}\n\npublic static class Helpers\n{\n\tpublic static void Changed<T>(BindableObject bindable, object oldValue, object newValue) { }\n}\n", "PropertyChangedMethodName names 'Helpers.Changed<Secret>', which the generated code cannot reach because it cannot see the file-local type 'Secret'; move the callback to, or name it through, a type that is not file-local" },
		{ "MCTSG023", DiagnosticSeverity.Error, $"{hostHeader}\n[AttachedBindableProperty<int>(\"Count\", «PropertyChangedMethodName = nameof(OnChanged)»)]\nfile static partial class Host\n{{\n\tpublic static void OnChanged(BindableObject bindable, object oldValue, object newValue) {{ }}\n}}\n", "PropertyChangedMethodName names 'OnChanged', which the generated code cannot reach because it cannot see the file-local type 'Host'; move the callback to, or name it through, a type that is not file-local" },
		{ "MCTSG024", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = nameof(Callbacks<>.OnChanged)", "\npublic static class Callbacks<T>\n{\n\tpublic static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }\n}\n"), "PropertyChangedMethodName names 'OnChanged' through an unbound generic type such as 'Other<>'; name a constructed type such as 'Other<int>'" },
		{ "MCTSG025", DiagnosticSeverity.Error, CreateCallbackHost("PropertyChangedMethodName = nameof(OnChanged)", "\tstatic partial void OnChanged(BindableObject bindable, object oldValue, object newValue);"), "PropertyChangedMethodName names 'OnChanged', which is a partial method without an implementation or has [Conditional], so C# cannot create a delegate from it; implement the partial method, or name a method without [Conditional]" },
		{ "MCTSG026", DiagnosticSeverity.Info, CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "public record «Host»"), "The record 'Host' or a type that contains it is not partial, so the [AttachedBindableProperty] attributes on the record itself generate nothing; add the 'partial' modifier" },
		{ "MCTSG027", DiagnosticSeverity.Error, overrideSource, "'Shared.Derived.Text' overrides a property that already has a BindableProperty, so [BindableProperty] registers a second 'TextProperty' that hides 'Shared.Base.TextProperty'; remove both [BindableProperty] and 'partial' from the override and write accessors that call base.Text (removing only the attribute leaves error CS9248)" },
		{ "MCTSG028", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<Secret>(\"Value\")»]") + "\nfile class Secret\n{\n}\n", "The attached property 'Value' uses the file-local type 'Secret' as its type or DefaultValue, but the generated code is in another file and cannot see it; declare 'Secret' as public, without 'file'" },
		{ "MCTSG028", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<Secret>(\"Value\", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)»]") + "\nfile class Secret\n{\n}\n", "The attached property 'Value' uses the file-local type 'Secret' as its type or DefaultValue, but the generated code is in another file and cannot see it; declare 'Secret' without 'file'" },
		{ "MCTSG029", DiagnosticSeverity.Error, $"{hostHeader}\nfile partial class Host : View\n{{\n\t[BindableProperty]\n\tpublic partial string «Text» {{ get; set; }}\n}}\n", "The property 'Text' is declared in the file-local type 'Host'; the generated code is in another file and cannot see a file-local type, so declare 'Host' without 'file'" },
		{ "MCTSG030", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static BindableProperty CaptionProperty;"), "The member 'CaptionProperty' has the name of the field that holds the bindable property 'Caption', but it is not a 'static readonly BindableProperty' field; make it a 'static readonly BindableProperty' field, or rename it" },
		{ "MCTSG030", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static BindableProperty CaptionProperty { get; }"), "The member 'CaptionProperty' has the name of the field that holds the bindable property 'Caption', but it is not a 'static readonly BindableProperty' field; make it a 'static readonly BindableProperty' field, or rename it" },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial string GetLevel(BindableObject bindable);"), "The declared 'GetLevel' for the attached property 'Level' does not have the signature that the generator writes for the attribute's type 'int'; declare it as 'static int GetLevel(BindableObject bindable)'" },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial void SetLevel(BindableObject bindable, string value);"), "The declared 'SetLevel' for the attached property 'Level' does not have the signature that the generator writes for the attribute's type 'int'; declare it as 'static void SetLevel(BindableObject bindable, int value)'" },
		{ "MCTSG031", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", IsNullable = true)»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel(BindableObject bindable);"), "The declared 'GetLevel' for the attached property 'Level' does not have the signature that the generator writes for the attribute's type 'int'; declare it as 'static int? GetLevel(BindableObject bindable)'" },
		{ "MCTSG032", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty = null!;"), "The field 'CaptionProperty' declared for the bindable property 'Caption' has an initializer other than 'CreateCaptionProperty()'; the generator would not assign it, so declare it without an initializer or initialize it with 'CreateCaptionProperty()'" },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", BindablePropertyAccessibility = AccessModifier.Internal)»]", "public static readonly BindableProperty LevelProperty;"), "'BindablePropertyAccessibility' on the attached property 'Level' is ignored because 'LevelProperty' is declared in source; remove 'BindablePropertyAccessibility', and set the accessibility or documentation on 'LevelProperty' itself" },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\")»]", "public static int GetLevel(BindableObject bindable) => (int)bindable.GetValue(LevelProperty);"), "'GetterMethodXmlDocumentation' on the attached property 'Level' is ignored because 'GetLevel' is declared in source; remove 'GetterMethodXmlDocumentation', and set the accessibility or documentation on 'GetLevel' itself" },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.Internal)»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel(BindableObject bindable);"), "'GetterAccessibility' on the attached property 'Level' is ignored because 'GetLevel' is declared in source; remove 'GetterAccessibility', and set the accessibility or documentation on 'GetLevel' itself" },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")»]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial void SetLevel(BindableObject bindable, int value);"), "'SetterMethodXmlDocumentation' on the attached property 'Level' is ignored because 'SetLevel' is declared in source; remove 'SetterMethodXmlDocumentation', and set the accessibility or documentation on 'SetLevel' itself" },
		{ "MCTSG033", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", BindablePropertyXmlDocumentation = \"/// <summary>Level.</summary>\")»]", "public static readonly BindableProperty LevelProperty;"), "'BindablePropertyXmlDocumentation' on the attached property 'Level' is ignored because 'LevelProperty' is declared in source; remove 'BindablePropertyXmlDocumentation', and set the accessibility or documentation on 'LevelProperty' itself" },
		{ "MCTSG034", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty;\n\tstatic Host() { }"), "'Host' declares its own static constructor, so the generator cannot assign 'CaptionProperty'; initialize it with '= CreateCaptionProperty()'" },
		{ "MCTSG035", DiagnosticSeverity.Error, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\")»]", "[BindableProperty]\n\tpublic partial int Level { get; set; }", "public partial class Host : BindableObject"), "The attached property 'Level' has the same name as the [BindableProperty] property 'Level' of 'Host', so both would create 'LevelProperty'; rename one of them" },
		{ "MCTSG036", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<Hidden>(\"Value\")»]") + "\ninternal enum Hidden\n{\n\tA\n}\n", "The type 'Shared.Hidden' used by the attached property 'Value' is less accessible than the generated GetValue and SetValue methods; set GetterAccessibility and SetterAccessibility to an accessibility no wider than 'Shared.Hidden', or to None, or make 'Shared.Hidden' more accessible" },
		{ "MCTSG036", DiagnosticSeverity.Error, CreateAttachedHost("[«AttachedBindableProperty<Hidden>(\"Value\", SetterAccessibility = AccessModifier.Internal)»]") + "\ninternal enum Hidden\n{\n\tA\n}\n", "The type 'Shared.Hidden' used by the attached property 'Value' is less accessible than the generated GetValue method; set GetterAccessibility to an accessibility no wider than 'Shared.Hidden', or to None, or make 'Shared.Hidden' more accessible" },
		{ "MCTSG037", DiagnosticSeverity.Error, CreateNonBindableObjectHost(), "The property 'Name' is in 'Shared.MainViewModel', which does not derive from Microsoft.Maui.Controls.BindableObject; [BindableProperty] works only in a BindableObject, so derive 'Shared.MainViewModel' from a BindableObject such as ContentView, or use [ObservableProperty] for a view model property" },
		{ "MCTSG038", DiagnosticSeverity.Error, CreateBindableHost("\t[BindableProperty]\n\tpublic partial System.Span<char> «Text» { get; set; }"), "The property 'Text' cannot be a bindable property because a BindableProperty stores its value as object, and 'System.Span<char>' cannot be stored as object; use a type that is not a ref struct or pointer, and do not return it by reference" },
		{ "MCTSG040", DiagnosticSeverity.Error, fileLocalDocumentationMarkerSource, "The attribute line in GetterMethodXmlDocumentation uses 'FileLocalMarker', which the generated file cannot reach, so the line is left out; declare the type as public or internal, or remove the line" },
		{ "MCTSG041", DiagnosticSeverity.Error, CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\tstatic BindableProperty CreateCaptionProperty() => BindableProperty.Create(\"Caption\", typeof(string), typeof(Host), null);"), "The member 'CreateCaptionProperty' uses the name that the generator reserves for the factory of the bindable property 'Caption'; remove or rename it, because the generator writes 'CreateCaptionProperty()' itself" },
		{ "MCTSG042", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.None, GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\")»]", "// no members"), "'GetterMethodXmlDocumentation' on the attached property 'Level' is ignored because GetterAccessibility is None, so the generator writes no 'GetLevel' method; remove 'GetterMethodXmlDocumentation', or set GetterAccessibility to an accessibility that generates the method" },
		{ "MCTSG042", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", SetterAccessibility = AccessModifier.None, SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")»]", "// no members"), "'SetterMethodXmlDocumentation' on the attached property 'Level' is ignored because SetterAccessibility is None, so the generator writes no 'SetLevel' method; remove 'SetterMethodXmlDocumentation', or set SetterAccessibility to an accessibility that generates the method" },
		{ "MCTSG043", DiagnosticSeverity.Warning, CreateBindableHost("\t[BindableProperty(«DefaultValueCreatorMethodName = nameof(CreateViews)»)]\n\tpublic partial IList<View> Views { get; set; }\n\n\tstatic readonly IList<View> SharedViews = new List<View>();\n\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;").Replace("using Microsoft.Maui.Controls;", "using System.Collections.Generic;\nusing Microsoft.Maui.Controls;", StringComparison.Ordinal), "The default value of 'Views' is the static field 'Host.SharedViews', returned by the creator 'CreateViews', so every object shares one instance; return a new instance instead" },
		{ "MCTSG043", DiagnosticSeverity.Warning, CreateBindableHost("\tstatic IList<View> SharedViews { get; } = new List<View>();\n\n\t[BindableProperty]\n\tpublic partial IList<View> Views { get; set; } = «SharedViews»;").Replace("using Microsoft.Maui.Controls;", "using System.Collections.Generic;\nusing Microsoft.Maui.Controls;", StringComparison.Ordinal), "The default value of 'Views' is the static property 'Host.SharedViews', used as its initializer, so every object shares one instance; give each object its own instance instead" },
		{ "MCTSG022", DiagnosticSeverity.Info, CreateAttachedHostWithMembers("[«AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))»]", "static object CreateLevel(BindableObject bindable) => 1;"), "The DefaultValue '5' of 'Level' is ignored because DefaultValueCreatorMethodName is set to 'CreateLevel'; remove one of them" },
	};

	// Each row is the corrected form of a rule's example. It must build with no MCTSG diagnostic.
	public static TheoryData<string, string> ValidNeighbors => new()
	{
		{ "MCTSG044", CreateCallbackHost("PropertyChangedMethodName = \"(bindable, oldValue, newValue) => Refresh(newValue)\"", "\tstatic void Refresh(object value) { }").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG005", CreateBindableHost("\t[BindableProperty]\n\tprotected internal partial string Text { get; set; }") },
		{ "MCTSG006", CreateBindableHost("\t[BindableProperty]\n\tpublic partial string Text { get; set; }", "View, IHasText") + interfaceWithText },
		{ "MCTSG008", CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]") },
		{ "MCTSG009", CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", BindablePropertyAccessibility = AccessModifier.Internal)]") },
		{ "MCTSG010", CreateCallbackHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValue) { }").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG039", CreateCallbackHost("PropertyChangedMethodName = \"Helpers.OnChanged\"", "\npublic static class Helpers\n{\n\tinternal static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }\n}\n").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG011", CreateCallbackHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValue) { }").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG012", CreateCallbackHost("PropertyChangedMethodName = nameof(OnTextChanged)", "\tstatic void OnTextChanged(BindableObject bindable, object oldValue, object newValue) { var host = (Host)bindable; _ = (string)newValue; }").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG013", CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.Private)]", "public static partial class Host") },
		{ "MCTSG014", CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]\n[AttachedBindableProperty<string>(\"Title\")]") },
		{ "MCTSG015", CreateBindableHost("\t[BindableProperty]\n\tpublic partial string Item { get; private set; }\n\n\t[BindableProperty]\n\tpublic partial string Other { get; private set; }") },
		{ "MCTSG017", CreateBindableHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }") },
		{ "MCTSG018", CreateBindableHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }") },
		{ "MCTSG019", CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "public partial class Host : View") },
		{ "MCTSG020", CreateBindableHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }") },
		{ "MCTSG021", CreateBindableHost("\tpublic int this[int index] { get => index; set { } }") },
		{ "MCTSG022", CreateBindableHost("\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber))]\n\tpublic partial int Number { get; set; }\n\n\tstatic object CreateNumber(BindableObject bindable) => 1;") },
		{ "MCTSG023", CreateCallbackHost("PropertyChangedMethodName = nameof(Callbacks.OnChanged)", "\npublic static class Callbacks\n{\n\tpublic static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }\n}\n").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG024", CreateCallbackHost("PropertyChangedMethodName = nameof(Callbacks<int>.OnChanged)", "\npublic static class Callbacks<T>\n{\n\tpublic static void OnChanged(BindableObject bindable, object oldValue, object newValue) { }\n}\n").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG025", CreateCallbackHost("PropertyChangedMethodName = nameof(OnChanged)", "\tstatic partial void OnChanged(BindableObject bindable, object oldValue, object newValue);\n\tstatic partial void OnChanged(BindableObject bindable, object oldValue, object newValue) { }").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG026", $"{hostHeader}\n[AttachedBindableProperty<int>(\"Count\")]\npublic partial record Host;\n" },
		{ "MCTSG027", $"{hostHeader}\npublic partial class Base : View\n{{\n\t[BindableProperty]\n\tpublic virtual partial string Text {{ get; set; }}\n}}\n\npublic class Derived : Base\n{{\n\tpublic override string Text {{ get => base.Text; set => base.Text = value; }}\n}}\n" },
		{ "MCTSG028", CreateAttachedHost("[AttachedBindableProperty<Secret>(\"Value\")]") + "\npublic class Secret\n{\n}\n" },
		{ "MCTSG029", $"{hostHeader}\npartial class Host : View\n{{\n\t[BindableProperty]\n\tpublic partial string Text {{ get; set; }}\n}}\n" },
		{ "MCTSG030", CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty;").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG031", CreateAttachedHostWithMembers("[AttachedBindableProperty<int>(\"Level\")]", "public static readonly BindableProperty LevelProperty;\n\tpublic static partial int GetLevel(BindableObject bindable);") },
		{ "MCTSG032", CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty = CreateCaptionProperty();").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG033", CreateAttachedHostWithMembers("[AttachedBindableProperty<int>(\"Level\")]", "internal static readonly BindableProperty LevelProperty;") },
		{ "MCTSG034", CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\tstatic Host() { }").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG035", CreateAttachedHostWithMembers("[AttachedBindableProperty<int>(\"Rank\")]", "[BindableProperty]\n\tpublic partial int Level { get; set; }", "public partial class Host : BindableObject") },
		{ "MCTSG036", CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)]") + "\ninternal enum Hidden\n{\n\tA\n}\n" },
		{ "MCTSG037", $"{hostHeader}\npublic partial class MainViewModel : View\n{{\n\t[BindableProperty]\n\tpublic partial string Name {{ get; set; }}\n}}\n" },
		{ "MCTSG038", CreateBindableHost("\t[BindableProperty]\n\tpublic partial string[] Text { get; set; }") },
		{ "MCTSG040", fileLocalDocumentationMarkerSource.Replace("file sealed class", "internal sealed class", StringComparison.Ordinal).Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG041", CreateDeclaredFieldHost("public static readonly BindableProperty CaptionProperty = CreateCaptionProperty();").Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal) },
		{ "MCTSG042", CreateAttachedHostWithMembers("[AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.None)]", "// no members") },
		{ "MCTSG043", CreateBindableHost("\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateViews))]\n\tpublic partial IList<View> Views { get; set; }\n\n\tstatic readonly IList<View> SharedViews = new List<View>();\n\tstatic IList<View> CreateViews(BindableObject bindable) => [.. SharedViews];").Replace("using Microsoft.Maui.Controls;", "using System.Collections.Generic;\nusing Microsoft.Maui.Controls;", StringComparison.Ordinal) },
		{ "MCTSG022", CreateAttachedHostWithMembers("[AttachedBindableProperty<int>(\"Level\", DefaultValue = 5)]", "// no creator") },
	};

	[Theory]
	[CultureMemberData(nameof(Rules))]
	public void Rule_ReportsTheExactSpanSeverityMessageAndHelpLink(string cultureName, string ruleId, DiagnosticSeverity expectedSeverity, string markedSource, string expectedMessage)
	{
		var (source, expectedSpan) = ExtractMarkedSpan(markedSource);

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		var diagnostic = Assert.Single(result.AllDiagnostics, diagnostic => diagnostic.Id == ruleId);
		Assert.Equal(expectedSeverity, diagnostic.Severity);
		Assert.Equal(GeneratedCodeCompilation.DefaultSourceFilePath, diagnostic.FilePath);
		Assert.Equal(expectedSpan, diagnostic.LineSpan);
		Assert.Equal(expectedMessage, diagnostic.Message);
		Assert.Equal(helpLinkPrefix + ruleId.ToLowerInvariant(), diagnostic.HelpLinkUri);
	}

	[Theory]
	[CultureMemberData(nameof(ValidNeighbors))]
	public void FixedForm_BuildsWithoutAnyMctsgDiagnostic(string cultureName, string ruleId, string source)
	{
		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
		Assert.False(result.AllDiagnostics.Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error), $"{ruleId}: the fixed form has errors: {string.Join(Environment.NewLine, result.AllDiagnostics.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error).Select(static diagnostic => diagnostic.Text))}");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void InitializerNeedingCSharp14_ReportsTheExactSpanSeverityMessageAndHelpLink(string cultureName)
	{
		var (source, expectedSpan) = ExtractMarkedSpan(CreateBindableHost("\t[BindableProperty]\n\tpublic partial int «Number» { get; set; } = 5;"));

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, languageVersion: LanguageVersion.CSharp13);

		var diagnostic = Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG016");
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal(expectedSpan, diagnostic.LineSpan);
		Assert.Equal("The initializer of 'Number' needs C# 14 because the generated property reads the 'field' keyword; set LangVersion to 14 or later, or remove the initializer", diagnostic.Message);
		Assert.Equal(helpLinkPrefix + "mctsg016", diagnostic.HelpLinkUri);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void InitializerWithCSharp14_BuildsWithoutAnyMctsgDiagnostic(string cultureName)
	{
		var (source, _) = ExtractMarkedSpan(CreateBindableHost("\t[BindableProperty]\n\tpublic partial int «Number» { get; set; } = 5;"));

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, languageVersion: LanguageVersion.Preview);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));
	}

	// MCTSG007 cannot fire and MCTSG016 needs an older LangVersion, so they have their own tests; every other ID needs a row in both tables.
	[Fact]
	public void EveryDescriptorHasAFiringRowAndAValidNeighbor()
	{
		var allIds = BindablePropertyGeneratorDiagnostics.DescriptorsById.Keys.ToHashSet(StringComparer.Ordinal);
		var idsWithoutRows = new[] { "MCTSG007", "MCTSG016" };

		var firingIds = Rules.Select(static row => (string)((ITheoryDataRow)row).GetData()[0]!).ToHashSet(StringComparer.Ordinal);
		var neighborIds = ValidNeighbors.Select(static row => (string)((ITheoryDataRow)row).GetData()[0]!).ToHashSet(StringComparer.Ordinal);

		Assert.Empty(allIds.Except(firingIds, StringComparer.Ordinal).Except(idsWithoutRows, StringComparer.Ordinal));
		Assert.Empty(allIds.Except(neighborIds, StringComparer.Ordinal).Except(idsWithoutRows, StringComparer.Ordinal));
	}

	// C# cannot declare a setter accessibility that the generator rejects, so no source triggers MCTSG007; its text is checked on the descriptor.
	[Fact]
	public void UnsupportedSetterAccessibility_RendersItsMessageAndPointsToItsHelpLink()
	{
		var descriptor = BindablePropertyGeneratorDiagnostics.UnsupportedSetterAccessibility;

		var message = string.Format(CultureInfo.InvariantCulture, descriptor.MessageFormat.ToString(CultureInfo.InvariantCulture), "Text");

		Assert.Equal("The setter of the [BindableProperty] property 'Text' has an accessibility that is not supported; use public, internal, protected internal, protected, private protected or private", message);
		Assert.Equal(helpLinkPrefix + "mctsg007", descriptor.HelpLinkUri);
	}

	static (string Source, LinePositionSpan Span) ExtractMarkedSpan(string markedSource)
	{
		var start = markedSource.IndexOf('«', StringComparison.Ordinal);
		var end = markedSource.IndexOf('»', StringComparison.Ordinal);
		var source = markedSource.Replace("«", string.Empty, StringComparison.Ordinal).Replace("»", string.Empty, StringComparison.Ordinal);
		var lines = SourceText.From(source).Lines;
		return (source, lines.GetLinePositionSpan(TextSpan.FromBounds(start, end - 1)));
	}
}