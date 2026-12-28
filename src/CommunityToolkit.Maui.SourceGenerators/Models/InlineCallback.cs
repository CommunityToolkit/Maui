namespace CommunityToolkit.Maui.SourceGenerators.Models;

/// <summary>
/// A callback string that holds code instead of a name, for example "(b, o, n) => ((Card)b).Refresh()".
/// </summary>
/// <param name="MethodName">The generated method that returns the callback.</param>
/// <param name="DelegateTypeName">The delegate of BindableProperty that the callback converts to, for example BindingPropertyChangedDelegate.</param>
/// <param name="Code">The callback exactly as the developer wrote it.</param>
/// <param name="IsUnsafe">Whether the developer's declaration around the callback is unsafe.</param>
/// <param name="IsObsolete">Whether the property or its declared field is obsolete, so that the callback may use other obsolete members like they can.</param>
/// <param name="Scope">Where the developer wrote the callback.</param>
public record InlineCallback(string MethodName, string DelegateTypeName, string Code, bool IsUnsafe, bool IsObsolete, UsingDirectiveScope Scope);

/// <param name="Opening">The extern aliases, using directives and opened namespaces around a declaration, in the order of its file.</param>
/// <param name="NamespaceCount">The number of namespaces that <paramref name="Opening"/> leaves open.</param>
public record UsingDirectiveScope(string Opening, int NamespaceCount);