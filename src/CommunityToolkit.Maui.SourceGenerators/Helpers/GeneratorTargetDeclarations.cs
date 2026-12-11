using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// The declarations whose attributes the generators turn into code. The generators' syntax predicates and the callback analyzer share these checks, so that analyzer never reports an attribute that the generators ignore.
/// </summary>
static class GeneratorTargetDeclarations
{
	// A [property: ...] attribute on a positional record parameter sits on a parameter, not a property declaration, and 17.0.0 ignored it.
	public static bool IsAttributedPropertyDeclaration(SyntaxNode node) => node is PropertyDeclarationSyntax { AttributeLists.Count: > 0 };

	// A primary constructor's [method: ...] attributes sit on its class or record declaration and are read with it. Structs and record structs were never read, so 17.0.0 built them without generating anything.
	public static bool IsAttributedAttachedHostTypeDeclaration(SyntaxNode node) =>
		node is ClassDeclarationSyntax { AttributeLists.Count: > 0 } or RecordDeclarationSyntax { RawKind: (int)SyntaxKind.RecordDeclaration, AttributeLists.Count: > 0 };

	public static bool IsAttributedConstructorDeclaration(SyntaxNode node) => node is ConstructorDeclarationSyntax { AttributeLists.Count: > 0 };

	public static bool DoesBindablePropertyGeneratorUse(AttributeData attributeData, CancellationToken cancellationToken) =>
		GetAttributedDeclaration(attributeData, cancellationToken) is SyntaxNode declaration && IsAttributedPropertyDeclaration(declaration);

	// Type-level attributes of a non-partial record built in 17.0.0 because no partial was generated for them (one would be CS0260), so they still generate nothing.
	// Constructor-level attributes on such a record already failed to build, so they keep generating and surface CS0260 on the user's declaration.
	public static bool DoesAttachedGeneratorUse(AttributeData attributeData, INamedTypeSymbol hostSymbol, CancellationToken cancellationToken) =>
		GetAttributedDeclaration(attributeData, cancellationToken) switch
		{
			SyntaxNode declaration when IsAttributedConstructorDeclaration(declaration) => true,
			SyntaxNode declaration when IsAttributedAttachedHostTypeDeclaration(declaration) => !GeneratedTypeNames.IsRecordWithNonPartialDeclaration(hostSymbol, cancellationToken),
			_ => false,
		};

	static SyntaxNode? GetAttributedDeclaration(AttributeData attributeData, CancellationToken cancellationToken) =>
		attributeData.ApplicationSyntaxReference?.GetSyntax(cancellationToken).Parent?.Parent;
}