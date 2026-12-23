namespace CommunityToolkit.Maui;

/// <summary>
/// Generates a <see cref="Microsoft.Maui.Controls.BindableProperty"/> for a <see langword="partial"/> property.
/// </summary>
/// <remarks>
/// <para>
/// Put the attribute on a <see langword="partial"/> property of a <see langword="partial"/> type that derives from <see cref="Microsoft.Maui.Controls.BindableObject"/> (diagnostic <c>MCTSG037</c>).
/// The property type must be storable as <see cref="object"/>: no pointer, <see langword="ref"/> or <see langword="ref"/> <see langword="struct"/> types (<c>MCTSG038</c>).
/// The generator writes the property body and a <see langword="static"/> <see cref="Microsoft.Maui.Controls.BindableProperty"/> field named <c>{PropertyName}Property</c>.
/// <c>[Obsolete]</c> and <c>[Experimental]</c> on the property are copied to that field, so code that uses the field gets the same diagnostic as code that uses the property.
/// </para>
/// <para>
/// The property must be an instance property with a getter. Its accessibility must be <see langword="public"/>, <see langword="internal"/> or <see langword="protected"/> <see langword="internal"/>.
/// </para>
/// <para><b>Read-only properties</b></para>
/// <para>
/// A property with no setter, or a <see langword="private"/>, <see langword="protected"/> or <see langword="private"/> <see langword="protected"/> setter, is read-only.
/// The generator then calls <c>BindableProperty.CreateReadOnly</c> and keeps a private <see cref="Microsoft.Maui.Controls.BindablePropertyKey"/> field named <c>{camelCasePropertyName}PropertyKey</c>.
/// The first letter of the name is lower case, so <c>Count</c> gives <c>countPropertyKey</c>. This name does not change between releases.
/// A <see langword="private"/>, <see langword="protected"/> or <see langword="private"/> <see langword="protected"/> setter sets the value through the key. A get-only property has no setter, so set it from the declaring type with <c>SetValue(countPropertyKey, value)</c>.
/// Read-only properties default to <see cref="Microsoft.Maui.Controls.BindingMode.OneWayToSource"/> unless <see cref="DefaultBindingMode"/> is set.
/// </para>
/// <para><b>Default value</b></para>
/// <para>
/// The property initializer is the default value. Initializers need C# 14 (diagnostic <c>MCTSG016</c> reports an older language version).
/// An initializer that the generator can evaluate once and share becomes the <c>defaultValue</c> of <c>{PropertyName}Property</c>.
/// Examples: a constant, an enum value, <see langword="null"/>, <see langword="default"/>, a <see langword="static"/> <see langword="readonly"/> field such as <c>TimeSpan.Zero</c>, or a struct constructor such as <c>new Thickness(4)</c>.
/// A <see langword="static"/> field or property that holds a mutable object, such as a <c>List&lt;T&gt;</c>, is shared the same way, so every instance would use one object (diagnostic <c>MCTSG043</c>). Use <c>new List&lt;T&gt;()</c> or <c>[]</c> instead.
/// A <see langword="static"/> <see langword="readonly"/> field of the declaring class that its static constructor assigns, or that is declared after (or in another file or another partial declaration than) a <c>= Create{PropertyName}Property()</c> field, or another type's <see langword="static"/> <see langword="readonly"/> field that reads one of these, is not assigned yet when the property is created. Such an initializer runs once for each instance instead.
/// Any other initializer runs once for each instance through a generated creator, and <c>{PropertyName}Property.DefaultValue</c> is then <see langword="default"/> for the property type.
/// Examples: <c>new List&lt;string&gt;()</c>, <c>DateTime.Now</c>, or a value that needs a user-defined conversion, such as <c>"a.png"</c> or <c>(ImageSource)"a.png"</c> for an <c>ImageSource</c> property.
/// <c>ClearValue</c> returns the property to the object the initializer made for that instance, including any changes made to it since, as it does for any default value creator.
/// When <see cref="DefaultValueCreatorMethodName"/> is set, the initializer is ignored (diagnostic <c>MCTSG022</c>).
/// </para>
/// <para><b>Callbacks</b></para>
/// <para>
/// Name each callback with a <see langword="static"/> method, or a <see langword="static"/> field or property that holds a delegate. Use <see langword="nameof"/> to avoid typos.
/// The name can be qualified, such as <c>Helpers.OnCountChanged</c>. The member must be found from, and accessible from, the declaring type, and it must convert to the delegate type below.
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
/// XAML in the project that contains the class then fails to build for some uses of the property: <c>{DynamicResource}</c> (<c>CS0030</c>), <c>{x:Static}</c> naming the property field (<c>MAUIG1001</c>) and a <c>VisualState</c> setter (<c>MAUIX2002</c>).
/// Setting the property with a literal, a binding or a style setter works without any change.
/// To avoid the failures, declare the field yourself and the generator assigns it: <c>public static readonly BindableProperty CountProperty;</c> (or <c>= CreateCountProperty();</c>).
/// The generator still writes the property body. A read-only property is assigned from its key, so <c>{camelCasePropertyName}PropertyKey</c> keeps working.
/// Use <c>= Create{PropertyName}Property();</c> when the class has its own static constructor (<c>MCTSG034</c>) or a static field initializer later in the same file that reads the field.
/// The name <c>Create{PropertyName}Property</c> is reserved for the generated factory, so do not declare a member of that name (<c>MCTSG041</c>).
/// <c>[Obsolete]</c> and <c>[Experimental]</c> are not copied onto your field: put them on it yourself.
/// Diagnostics <c>MCTSG030</c>, <c>MCTSG032</c> and <c>MCTSG034</c> report a declaration that cannot work.
/// A class in another project, or a value set from C#, needs none of this.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
/// public partial class Counter : BindableObject
/// {
///     // Declare the field when XAML in the same project uses {DynamicResource}, {x:Static} or a VisualState setter for Count; see the remarks.
///     public static readonly BindableProperty CountProperty;
///
///     [BindableProperty(PropertyChangedMethodName = nameof(OnCountChanged))]
///     public partial int Count { get; set; } = 1;
///
///     static void OnCountChanged(BindableObject bindable, object oldValue, object newValue)
///     {
///         // React to the new value
///     }
/// }
/// </code>
/// </example>
[global::System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
[global::System.AttributeUsage(global::System.AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
public sealed partial class BindablePropertyAttribute : global::System.Attribute
{
	/// <summary>
	/// The default <see cref="Microsoft.Maui.Controls.BindingMode"/> of the generated <see cref="Microsoft.Maui.Controls.BindableProperty"/>.
	/// </summary>
	/// <remarks>
	/// When not set, read-only properties use <see cref="Microsoft.Maui.Controls.BindingMode.OneWayToSource"/>, like <c>BindableProperty.CreateReadOnly</c>.
	/// All other properties use <see cref="Microsoft.Maui.Controls.BindingMode.OneWay"/>.
	/// An explicit <see cref="Microsoft.Maui.Controls.BindingMode.Default"/> means <see cref="Microsoft.Maui.Controls.BindingMode.OneWay"/>.
	/// </remarks>
	public global::Microsoft.Maui.Controls.BindingMode DefaultBindingMode { get; init; }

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
	/// The name of the method that creates the default value of each instance.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The method must be <see langword="static"/> and have the signature <c>static object {MethodName}(BindableObject bindable)</c>.
	/// </para>
	/// <para>
	/// When this is set, the property initializer is ignored (diagnostic <c>MCTSG022</c>).
	/// </para>
	/// <para>
	/// The method must not return a static field or property that holds a mutable object, because every instance would share it (diagnostic <c>MCTSG043</c>).
	/// </para>
	/// </remarks>
	public string? DefaultValueCreatorMethodName { get; init; }
}