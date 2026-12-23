using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Writes the text of the callback methods a fix adds. Each default body does what the generated code did before the callback existed.
/// </summary>
static class CallbackStubs
{
	const string validateArgumentName = "ValidateValueMethodName";
	const string coerceArgumentName = "CoerceValueMethodName";
	const string creatorArgumentName = "DefaultValueCreatorMethodName";

	static readonly SymbolDisplayFormat typeFormat = SymbolDisplayFormat.MinimallyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

	// 'object?' in a file where annotations are off is warning CS8632 in the developer's code.
	public static string FormatType(ITypeSymbol type, SemanticModel semanticModel, int position) =>
		type.ToMinimalDisplayString(semanticModel, position, semanticModel.GetNullableContext(position).AnnotationsEnabled() ? typeFormat : SymbolDisplayFormat.MinimallyQualifiedFormat);

	public static string FormatTypeWithoutNullability(ITypeSymbol type, SemanticModel semanticModel, int position) =>
		type.ToMinimalDisplayString(semanticModel, position, SymbolDisplayFormat.MinimallyQualifiedFormat);

	public static string FormatSignature(IMethodSymbol delegateInvoke, string modifiers, string name, SemanticModel semanticModel, int position)
	{
		var parameters = string.Join(", ", delegateInvoke.Parameters.Select(parameter => $"{FormatType(parameter.Type, semanticModel, position)} {parameter.Name}"));
		return $"{modifiers}{FormatType(delegateInvoke.ReturnType, semanticModel, position)} {name}({parameters})";
	}

	/// <summary>
	/// The lines that follow a method signature. A block for a callback that returns nothing, otherwise an expression body.
	/// </summary>
	public static IReadOnlyList<string> CreateBodyLines(string signature, string argumentName, string valueParameterName, string defaultValueExpression) => argumentName switch
	{
		validateArgumentName => [$"{signature} => true;"],
		coerceArgumentName => [$"{signature} => {valueParameterName};"],
		creatorArgumentName => [$"{signature} => {defaultValueExpression};"],
		_ => [signature, "{", "}"],
	};

	// 'default(T)' of a reference type, a type parameter or a nullable value type is null as far as the compiler's flow analysis goes, so it is suppressed as the callback's non-null object result.
	public static string CreateDefaultValueExpression(ITypeSymbol valueType, SemanticModel semanticModel, int position)
	{
		if (valueType.IsReferenceType && valueType.TypeKind is not TypeKind.TypeParameter)
		{
			return "null!";
		}

		var isNullableValueType = valueType.OriginalDefinition.SpecialType is SpecialType.System_Nullable_T;
		var suppression = valueType.TypeKind is TypeKind.TypeParameter || isNullableValueType ? "!" : string.Empty;
		return $"default({FormatTypeWithoutNullability(valueType, semanticModel, position)}){suppression}";
	}

	public static bool IsPlainIdentifier(string name) =>
		name.Length > 0 && SyntaxFacts.IsValidIdentifier(name) && SyntaxFacts.GetKeywordKind(name) is SyntaxKind.None;

	// Code in an inactive #if branch is not syntax here, yet the developer's other target frameworks still compile it, so its names count too.
	public static HashSet<string> CollectIdentifierNames(SyntaxNode node) =>
		new(node.DescendantTokens().Where(static token => token.IsKind(SyntaxKind.IdentifierToken)).Select(static token => token.ValueText).Concat(CollectDisabledTextIdentifierNames(node)), StringComparer.Ordinal);

	public static HashSet<string> CollectDisabledTextIdentifierNames(SyntaxNode node) =>
		new(node.DescendantTrivia(node.Span).Where(static trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia))
			.SelectMany(static trivia => SyntaxFactory.ParseTokens(trivia.ToString()))
			.Where(static token => token.IsKind(SyntaxKind.IdentifierToken))
			.Select(static token => token.ValueText), StringComparer.Ordinal);

	public static string CreateLocalName(string typeName, ISet<string> usedNames)
	{
		var baseName = char.ToLowerInvariant(typeName[0]) + typeName.Substring(1);
		if (SyntaxFacts.GetKeywordKind(baseName) is not SyntaxKind.None)
		{
			baseName = "@" + baseName;
		}

		var name = baseName;
		for (var suffix = 2; usedNames.Contains(name.TrimStart('@')); suffix++)
		{
			name = baseName + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
		}

		return name;
	}
}