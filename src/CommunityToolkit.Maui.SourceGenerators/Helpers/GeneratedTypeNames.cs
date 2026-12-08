using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

static class GeneratedTypeNames
{
	public static bool IsRecordWithNonPartialDeclaration(INamedTypeSymbol hostSymbol, CancellationToken cancellationToken) =>
		hostSymbol.IsRecord && HasNonPartialDeclarationOutward(hostSymbol, cancellationToken);

	// A type from a referenced assembly has no declaration that a generated file could extend.
	public static bool CanOtherCodeAddMembers(INamedTypeSymbol type, CancellationToken cancellationToken) =>
		!type.DeclaringSyntaxReferences.IsEmpty && !HasNonPartialDeclarationOutward(type, cancellationToken);

	// A containing type that is not partial gets a second, partial declaration from the generated file, which is CS0260 on the user's own type.
	static bool HasNonPartialDeclarationOutward(INamedTypeSymbol type, CancellationToken cancellationToken)
	{
		for (var current = type; current is not null; current = current.ContainingType)
		{
			foreach (var reference in current.DeclaringSyntaxReferences)
			{
				if (reference.GetSyntax(cancellationToken) is TypeDeclarationSyntax declaration && !declaration.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.PartialKeyword)))
				{
					return true;
				}
			}
		}

		return false;
	}

	public static string GetNameWithTypeParameters(INamedTypeSymbol type) =>
		type.TypeParameters.IsEmpty ? type.Name : $"{type.Name}<{string.Join(", ", type.TypeParameters.Select(static typeParameter => typeParameter.Name))}>";

	// The generated file cannot name a file-local type, wherever it appears in a type's name.
	public static INamedTypeSymbol? FindFileLocalType(ITypeSymbol? type)
	{
		switch (type)
		{
			case IArrayTypeSymbol arrayType:
				return FindFileLocalType(arrayType.ElementType);
			case IPointerTypeSymbol pointerType:
				return FindFileLocalType(pointerType.PointedAtType);
			case INamedTypeSymbol namedType:
				for (var current = namedType; current is not null; current = current.ContainingType)
				{
					if (current.IsFileLocal)
					{
						return current;
					}

					var fileLocalTypeArgument = current.TypeArguments.Select(FindFileLocalType).FirstOrDefault(static found => found is not null);
					if (fileLocalTypeArgument is not null)
					{
						return fileLocalTypeArgument;
					}
				}

				return null;
			default:
				return null;
		}
	}

	public static List<Location> GetDeclarationLocations(INamedTypeSymbol type) =>
		[.. type.DeclaringSyntaxReferences.Select(static reference => Location.Create(reference.SyntaxTree, reference.Span))];

	// A generic callback string such as "Changed<Secret>" is pasted into the generated file with its type arguments, so a file-local type argument breaks the build like a file-local containing type does.
	public static INamedTypeSymbol? FindFileLocalTypeNamedByMethod(IMethodSymbol method) =>
		FindFileLocalType(method.ContainingType) ?? method.TypeArguments.Select(FindFileLocalType).FirstOrDefault(static found => found is not null);

	// ISymbol.Name never carries the '@' of a verbatim identifier, so a name that is a keyword must be re-escaped wherever it is written as code. Contextual keywords are escaped too because C# rejects file, required and scoped as type names unless they are written with '@'.
	public static string EscapeIdentifier(string name) => SyntaxFacts.GetKeywordKind(name) is SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(name) is SyntaxKind.None ? name : $"@{name}";

	public static string GetEscapedNameWithTypeParameters(INamedTypeSymbol type) =>
		type.TypeParameters.IsEmpty ? EscapeIdentifier(type.Name) : $"{EscapeIdentifier(type.Name)}<{GetEscapedTypeParameterNames(type)}>";

	public static string GetEscapedTypeParameterNames(INamedTypeSymbol type) =>
		string.Join(", ", type.TypeParameters.Select(static typeParameter => EscapeIdentifier(typeParameter.Name)));

	public static EquatableArray<string> GetContainingTypeKeywords(INamedTypeSymbol type)
	{
		var keywords = new List<string>();
		for (var current = type.ContainingType; current is not null; current = current.ContainingType)
		{
			keywords.Insert(0, GetKeyword(current));
		}

		return ImmutableArray.CreateRange(keywords);
	}

	// The exact name of a type: the namespace tells same-named types apart, '+' nests like metadata names and '-' (never part of an identifier) marks the number of type parameters.
	public static string GetTypeIdentity(INamedTypeSymbol type)
	{
		var segments = new List<string>();
		for (var current = type; current is not null; current = current.ContainingType)
		{
			segments.Insert(0, current.Arity is 0 ? current.Name : $"{current.Name}-{current.Arity}");
		}

		var namespacePrefix = type.ContainingNamespace is null || type.ContainingNamespace.IsGlobalNamespace ? string.Empty : $"{type.ContainingNamespace.ToDisplayString()}.";
		return namespacePrefix + string.Join("+", segments);
	}

	// Roslyn compares hint names without regard to case, so Foo and foo (or two identities that sanitize alike) need a suffix; only these get one, which keeps ordinary names readable.
	public static IReadOnlyDictionary<string, string> GetUniqueHintNames(IEnumerable<string> typeIdentities)
	{
		var sanitizedByIdentity = typeIdentities.Distinct(StringComparer.Ordinal).ToDictionary(static identity => identity, GetSanitizedHintName, StringComparer.Ordinal);
		var collidingNames = new HashSet<string>(
			sanitizedByIdentity.Values
				.GroupBy(static name => name, StringComparer.OrdinalIgnoreCase)
				.Where(static group => group.Count() > 1)
				.Select(static group => group.Key),
			StringComparer.OrdinalIgnoreCase);

		return sanitizedByIdentity.ToDictionary(
			static pair => pair.Key,
			pair => collidingNames.Contains(pair.Value) ? $"{pair.Value}-{GetStableHash(pair.Key)}" : pair.Value,
			StringComparer.Ordinal);
	}

	static string GetSanitizedHintName(string typeIdentity) =>
		new(typeIdentity.Select(static character => SyntaxFacts.IsIdentifierPartCharacter(character) || character is '.' or '+' or '-' ? character : '_').ToArray());

	// FNV-1a, because string.GetHashCode is randomized per process and generated names must not change between builds.
	public static string GetStableHash(string value)
	{
		const uint offsetBasis = 2166136261;
		const uint prime = 16777619;

		var hash = offsetBasis;
		foreach (var character in value)
		{
			hash = (hash ^ character) * prime;
		}

		return hash.ToString("x8", CultureInfo.InvariantCulture);
	}

	public static string GetKeyword(INamedTypeSymbol type) => type.TypeKind switch
	{
		TypeKind.Struct => type.IsRecord ? "record struct" : "struct",
		TypeKind.Interface => "interface",
		_ => type.IsRecord ? "record" : "class",
	};
}