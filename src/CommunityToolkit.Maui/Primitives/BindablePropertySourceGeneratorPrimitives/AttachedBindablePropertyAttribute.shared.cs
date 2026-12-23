namespace CommunityToolkit.Maui;

/// <summary>
/// Generates an attached <see cref="Microsoft.Maui.Controls.BindableProperty"/> and its <c>Get{PropertyName}</c> and <c>Set{PropertyName}</c> methods on a <see langword="partial"/> class.
/// </summary>
/// <typeparam name="T">The type of the attached property. It must not be a nullable type (<c>T : notnull</c>). Set <see cref="IsNullable"/> to <see langword="true"/> to allow <see langword="null"/>. T must be at least as accessible as the generated <c>Get{PropertyName}</c> and <c>Set{PropertyName}</c> methods (diagnostic <c>MCTSG036</c>). For an internal type on a public class, set <see cref="GetterAccessibility"/> and <see cref="SetterAccessibility"/> to <see cref="AccessModifier.Internal"/> or <see cref="AccessModifier.None"/>. Accessors you declare yourself are exempt.</typeparam>
/// <param name="propertyName">The name of the attached property. It must be a valid C# identifier that does not start with a lower case letter, such as <c>Rating</c>. Diagnostic <c>MCTSG008</c> reports any other name.</param>
/// <remarks>
/// <para>
/// Put the attribute on a <see langword="partial"/> class, or on one of its constructors. Repeat it to declare more properties. Each name can be declared once per class, and it cannot be the name of a <c>[BindableProperty]</c> property of the same class (diagnostic <c>MCTSG035</c>).
/// </para>
/// <para>
/// The generator writes these members into the class:
/// </para>
/// <list type="bullet">
/// <item><description>A <see langword="static"/> <see langword="readonly"/> <see cref="Microsoft.Maui.Controls.BindableProperty"/> field named <c>{PropertyName}Property</c>, created with <c>BindableProperty.CreateAttached</c>.</description></item>
/// <item><description><c>static T Get{PropertyName}(BindableObject bindable)</c></description></item>
/// <item><description><c>static void Set{PropertyName}(BindableObject bindable, T value)</c></description></item>
/// </list>
/// <para>
/// Both methods throw <see cref="System.ArgumentNullException"/> when <c>bindable</c> is <see langword="null"/>.
/// </para>
/// <para><b>Read-only properties</b></para>
/// <para>
/// When <see cref="SetterAccessibility"/> is <see cref="AccessModifier.Protected"/>, <see cref="AccessModifier.PrivateProtected"/>, <see cref="AccessModifier.Private"/> or <see cref="AccessModifier.None"/>, the property is read-only.
/// The generator then calls <c>BindableProperty.CreateAttachedReadOnly</c> and keeps a private <see cref="Microsoft.Maui.Controls.BindablePropertyKey"/> field named <c>{camelCasePropertyName}PropertyKey</c>.
/// The first letter of the name is lower case, so <c>Rating</c> gives <c>ratingPropertyKey</c>. This name does not change between releases.
/// With <see cref="AccessModifier.None"/> there is no <c>Set{PropertyName}</c> method. Set the value from the declaring class with <c>bindable.SetValue(ratingPropertyKey, value)</c>.
/// Read-only properties default to <see cref="Microsoft.Maui.Controls.BindingMode.OneWayToSource"/> unless <see cref="DefaultBindingMode"/> is set.
/// </para>
/// <para><b>Default value</b></para>
/// <para>
/// <see cref="DefaultValue"/> must be a value that C# allows as an attribute argument. For a type that has no constant form, such as a <c>Color</c>, <see langword="decimal"/> or <see cref="System.DateTime"/>, use <see cref="DefaultValueCreatorMethodName"/>.
/// </para>
/// <para><b>Callbacks</b></para>
/// <para>
/// Name each callback with a <see langword="static"/> method, or a <see langword="static"/> field or property that holds a delegate. Use <see langword="nameof"/> to avoid typos.
/// The name can be qualified, such as <c>Helpers.OnRatingChanged</c>. The member must be found from, and accessible from, the declaring class, and it must convert to the delegate type below.
/// A name that cannot be used is reported as an error on the attribute argument (<c>MCTSG010</c> to <c>MCTSG012</c>, <c>MCTSG023</c> to <c>MCTSG025</c>, <c>MCTSG039</c>). A method that another source generator writes is found too.
/// </para>
/// <para>
/// The string can also hold code, such as the lambda <c>"(bindable, oldValue, newValue) => ((VisualElement)bindable).InvalidateMeasure()"</c>.
/// The code can use what the file with the attribute can use, including its <see langword="using"/> directives, but not a <see langword="file"/>-local type.
/// Code that does not compile is reported as an error on the attribute argument (<c>MCTSG044</c>).
/// Prefer <see langword="nameof"/> and a method: the editor does not check, complete or refactor code inside a string, and it can call a <see langword="using"/> directive that only such code needs unnecessary (<c>IDE0005</c>). Keep that directive.
/// </para>
/// <list type="bullet">
/// <item><description><see cref="ValidateValueMethodName"/>: <c>static bool {MethodName}(BindableObject bindable, object value)</c></description></item>
/// <item><description><see cref="CoerceValueMethodName"/>: <c>static object {MethodName}(BindableObject bindable, object value)</c></description></item>
/// <item><description><see cref="PropertyChangedMethodName"/>: <c>static void {MethodName}(BindableObject bindable, object oldValue, object newValue)</c></description></item>
/// <item><description><see cref="PropertyChangingMethodName"/>: <c>static void {MethodName}(BindableObject bindable, object oldValue, object newValue)</c></description></item>
/// <item><description><see cref="DefaultValueCreatorMethodName"/>: <c>static object {MethodName}(BindableObject bindable)</c></description></item>
/// </list>
/// <para><b>XAML in the same project</b></para>
/// <para>
/// The XAML source generator of .NET MAUI 11 cannot see members that another source generator writes.
/// XAML in the project that contains the class then fails to build for the attached property (<c>MAUIX2002</c>, or <c>MAUIG1001</c> for an <c>{x:Static}</c> that names the field).
/// To avoid this, declare the field and the getter yourself, and the generator assigns the field and writes the getter body:
/// <c>public static readonly BindableProperty RatingProperty;</c> (or <c>= CreateRatingProperty();</c>) and <c>public static partial int GetRating(BindableObject bindable);</c>.
/// <c>Set{PropertyName}</c> may be declared the same way, and a getter or setter you write in full is left alone.
/// Diagnostics <c>MCTSG030</c> to <c>MCTSG032</c> and <c>MCTSG034</c> report a declaration that cannot work, and <c>MCTSG033</c> reports an attribute setting that the declaration makes useless.
/// Use <c>= Create{PropertyName}Property();</c> when the class has its own static constructor (<c>MCTSG034</c>) or a static field initializer later in the same file that reads the field.
/// The name <c>Create{PropertyName}Property</c> is reserved for the generated factory, so do not declare a member of that name (<c>MCTSG041</c>).
/// A class in another project, or a value set from C#, needs none of this.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
/// [AttachedBindableProperty&lt;int&gt;("Rating", DefaultValue = 3)]
/// public static partial class Stars
/// {
///     // Declare these two members when XAML in the same project sets Rating; see the remarks.
///     public static readonly BindableProperty RatingProperty;
///     public static partial int GetRating(BindableObject bindable);
/// }
///
/// // In XAML: &lt;Label local:Stars.Rating="5" /&gt;
/// // In C#:   int rating = Stars.GetRating(label);
/// </code>
/// </example>
[global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
[global::System.AttributeUsage(global::System.AttributeTargets.Class | global::System.AttributeTargets.Constructor, AllowMultiple = true, Inherited = false)]
public sealed partial class AttachedBindablePropertyAttribute<T>(string propertyName) : global::System.Attribute where T : notnull
{
	/// <summary>
	/// The name of the attached property. It must be a valid C# identifier that does not start with a lower case letter.
	/// </summary>
	public string PropertyName { get; } = propertyName;

	/// <summary>
	/// Allows <see langword="null"/> for the property.
	/// </summary>
	/// <remarks>
	/// For a reference type, this makes <c>Get{PropertyName}</c> and <c>Set{PropertyName}</c> use <c>T?</c>.
	/// For a value type, such as <see cref="int"/>, the property is registered as <c>int?</c>, its default is <see langword="null"/> unless <see cref="DefaultValue"/> is set, and <c>Set{PropertyName}(bindable, null)</c> stores <see langword="null"/>.
	/// <c>&lt;int?&gt;</c> works the same way, but because <c>T</c> is <c>notnull</c> the compiler warns (CS8714), so prefer <c>IsNullable = true</c>.
	/// </remarks>
	public bool IsNullable { get; init; }

	/// <summary>
	/// The default value of the property.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It must be a value C# allows as an attribute argument: a constant, a <see langword="typeof"/> expression, or a one-dimensional array of those. Use <see cref="DefaultValueCreatorMethodName"/> for any other value.
	/// </para>
	/// <para>
	/// A non-empty array is not shared: each target gets its own copy.
	/// </para>
	/// <para>
	/// When <see cref="DefaultValueCreatorMethodName"/> is also set, the creator decides the value and this one is ignored (diagnostic <c>MCTSG022</c>).
	/// </para>
	/// </remarks>
	public T? DefaultValue { get; init; }

	/// <summary>
	/// The default <see cref="Microsoft.Maui.Controls.BindingMode"/> of the generated <see cref="Microsoft.Maui.Controls.BindableProperty"/>.
	/// </summary>
	/// <remarks>
	/// When not set, read-only properties use <see cref="Microsoft.Maui.Controls.BindingMode.OneWayToSource"/>, like <c>BindableProperty.CreateAttachedReadOnly</c>.
	/// All other properties use <see cref="Microsoft.Maui.Controls.BindingMode.OneWay"/>.
	/// An explicit <see cref="Microsoft.Maui.Controls.BindingMode.Default"/> means <see cref="Microsoft.Maui.Controls.BindingMode.OneWay"/>.
	/// </remarks>
	public global::Microsoft.Maui.Controls.BindingMode DefaultBindingMode { get; init; } = global::Microsoft.Maui.Controls.BindingMode.Default;

	/// <summary>
	/// The name of the method that validates a new value. The method returns <see langword="false"/> to reject it.
	/// </summary>
	/// <remarks>
	/// The method must be <see langword="static"/> and have the signature <c>static bool {MethodName}(BindableObject bindable, object value)</c>.
	/// </remarks>
	public string? ValidateValueMethodName { get; init; }

	/// <summary>
	/// The name of the method that runs after the value changed.
	/// </summary>
	/// <remarks>
	/// The method must be <see langword="static"/> and have the signature <c>static void {MethodName}(BindableObject bindable, object oldValue, object newValue)</c>.
	/// </remarks>
	public string? PropertyChangedMethodName { get; init; }

	/// <summary>
	/// The name of the method that runs just before the value changes.
	/// </summary>
	/// <remarks>
	/// The method must be <see langword="static"/> and have the signature <c>static void {MethodName}(BindableObject bindable, object oldValue, object newValue)</c>.
	/// </remarks>
	public string? PropertyChangingMethodName { get; init; }

	/// <summary>
	/// The name of the method that coerces a new value, for example to keep it in a range.
	/// </summary>
	/// <remarks>
	/// The method must be <see langword="static"/> and have the signature <c>static object {MethodName}(BindableObject bindable, object value)</c>.
	/// </remarks>
	public string? CoerceValueMethodName { get; init; }

	/// <summary>
	/// The name of the method that creates the default value for each target.
	/// </summary>
	/// <remarks>
	/// The method must be <see langword="static"/> and have the signature <c>static object {MethodName}(BindableObject bindable)</c>.
	/// It must not return a static field or property that holds a mutable object, because every target would share it (diagnostic <c>MCTSG043</c>).
	/// </remarks>
	public string? DefaultValueCreatorMethodName { get; init; }

	/// <summary>
	/// Replaces the XML documentation of the generated <see cref="Microsoft.Maui.Controls.BindableProperty"/> field.
	/// </summary>
	/// <remarks>
	/// Give the whole XML text. A line that starts with <c>//</c>, <c>/*</c>, a preprocessor directive, or <c>[</c> followed by a letter, <c>_</c>, <c>@</c> or nothing stays as written; any other line gets <c>///</c>. Blank lines and lines inside a <c>/* */</c> block stay as written.
	/// Such a <c>[</c> line is read as an attribute list, also when it is prose such as a Markdown link, so start a prose line like that with <c>///</c>. The attribute list, including one that continues over several lines, becomes an attribute on the generated member, and its continuation lines get no <c>///</c>. Names in it resolve as in your file, and a name the generated file cannot reach is reported as <c>MCTSG040</c>.
	/// The setting is ignored when you declare the field yourself, because the declaration is yours (diagnostic <c>MCTSG033</c>).
	/// </remarks>
	public string? BindablePropertyXmlDocumentation { get; init; }

	/// <summary>
	/// Replaces the XML documentation of <c>Get{PropertyName}(BindableObject bindable)</c>.
	/// </summary>
	/// <remarks>
	/// Give the whole XML text. A line that starts with <c>//</c>, <c>/*</c>, a preprocessor directive, or <c>[</c> followed by a letter, <c>_</c>, <c>@</c> or nothing stays as written; any other line gets <c>///</c>. Blank lines and lines inside a <c>/* */</c> block stay as written.
	/// Such a <c>[</c> line is read as an attribute list, also when it is prose such as a Markdown link, so start a prose line like that with <c>///</c>. The attribute list, including one that continues over several lines, becomes an attribute on the generated member, and its continuation lines get no <c>///</c>. Names in it resolve as in your file, and a name the generated file cannot reach is reported as <c>MCTSG040</c>.
	/// The setting is ignored when you declare the getter yourself, as a <see langword="partial"/> method or in full, because the declaration is yours (diagnostic <c>MCTSG033</c>).
	/// It is also ignored when <see cref="GetterAccessibility"/> is <see cref="AccessModifier.None"/>, because no getter method is generated (diagnostic <c>MCTSG042</c>).
	/// </remarks>
	public string? GetterMethodXmlDocumentation { get; init; }

	/// <summary>
	/// Replaces the XML documentation of <c>Set{PropertyName}(BindableObject bindable, T value)</c>.
	/// </summary>
	/// <remarks>
	/// Give the whole XML text. A line that starts with <c>//</c>, <c>/*</c>, a preprocessor directive, or <c>[</c> followed by a letter, <c>_</c>, <c>@</c> or nothing stays as written; any other line gets <c>///</c>. Blank lines and lines inside a <c>/* */</c> block stay as written.
	/// Such a <c>[</c> line is read as an attribute list, also when it is prose such as a Markdown link, so start a prose line like that with <c>///</c>. The attribute list, including one that continues over several lines, becomes an attribute on the generated member, and its continuation lines get no <c>///</c>. Names in it resolve as in your file, and a name the generated file cannot reach is reported as <c>MCTSG040</c>.
	/// The setting is ignored when you declare the setter yourself, as a <see langword="partial"/> method or in full, because the declaration is yours (diagnostic <c>MCTSG033</c>).
	/// It is also ignored when <see cref="SetterAccessibility"/> is <see cref="AccessModifier.None"/>, because no setter method is generated (diagnostic <c>MCTSG042</c>).
	/// </remarks>
	public string? SetterMethodXmlDocumentation { get; init; }

	/// <summary>
	/// The accessibility of the generated <see cref="Microsoft.Maui.Controls.BindableProperty"/> field. The default is <see cref="AccessModifier.Public"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="AccessModifier.None"/> is not valid here (diagnostic <c>MCTSG009</c>).
	/// On a <see langword="static"/> class, <see cref="AccessModifier.ProtectedInternal"/>, <see cref="AccessModifier.Protected"/> and <see cref="AccessModifier.PrivateProtected"/> are not valid (diagnostic <c>MCTSG013</c>).
	/// The setting is ignored when you declare the field yourself, because the declaration is yours (diagnostic <c>MCTSG033</c>).
	/// </remarks>
	public global::CommunityToolkit.Maui.AccessModifier BindablePropertyAccessibility { get; init; } = global::CommunityToolkit.Maui.AccessModifier.Public;

	/// <summary>
	/// The accessibility of <c>Get{PropertyName}(BindableObject bindable)</c>. The default is <see cref="AccessModifier.Public"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="AccessModifier.None"/> generates no getter method.
	/// The setting is ignored when you declare the getter yourself, as a <see langword="partial"/> method or in full, because the declaration is yours (diagnostic <c>MCTSG033</c>).
	/// On a <see langword="static"/> class, <see cref="AccessModifier.ProtectedInternal"/>, <see cref="AccessModifier.Protected"/> and <see cref="AccessModifier.PrivateProtected"/> are not valid (diagnostic <c>MCTSG013</c>).
	/// </remarks>
	public global::CommunityToolkit.Maui.AccessModifier GetterAccessibility { get; init; } = global::CommunityToolkit.Maui.AccessModifier.Public;

	/// <summary>
	/// The accessibility of <c>Set{PropertyName}(BindableObject bindable, T value)</c>. The default is <see cref="AccessModifier.Public"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="AccessModifier.Protected"/>, <see cref="AccessModifier.PrivateProtected"/>, <see cref="AccessModifier.Private"/> and <see cref="AccessModifier.None"/> make the property read-only.
	/// <see cref="AccessModifier.None"/> generates no setter method.
	/// When you declare the setter yourself as a <see langword="partial"/> method, its own accessibility is used, but this setting still decides whether the property is read-only.
	/// On a <see langword="static"/> class, <see cref="AccessModifier.ProtectedInternal"/>, <see cref="AccessModifier.Protected"/> and <see cref="AccessModifier.PrivateProtected"/> are not valid (diagnostic <c>MCTSG013</c>).
	/// </remarks>
	public global::CommunityToolkit.Maui.AccessModifier SetterAccessibility { get; init; } = global::CommunityToolkit.Maui.AccessModifier.Public;
}