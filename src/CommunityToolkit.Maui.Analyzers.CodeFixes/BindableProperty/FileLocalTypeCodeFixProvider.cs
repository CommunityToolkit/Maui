using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using CommunityToolkit.Maui.SourceGenerators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Fixes MCTSG019, MCTSG023, MCTSG028 and MCTSG029 by removing 'file' from the type that the generated code cannot see. A file-local type exists in one file only, so the type is always in the document of the diagnostic.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(FileLocalTypeCodeFixProvider)), Shared]
public sealed class FileLocalTypeCodeFixProvider : CodeFixProvider
{
	public override ImmutableArray<string> FixableDiagnosticIds { get; } =
	[
		BindablePropertyGeneratorDiagnostics.FileLocalAttachedPropertyHost.Id,
		BindablePropertyGeneratorDiagnostics.FileLocalCallbackType.Id,
		BindablePropertyGeneratorDiagnostics.FileLocalTypeInAttachedProperty.Id,
		BindablePropertyGeneratorDiagnostics.FileLocalBindablePropertyHost.Id,
	];

	public override FixAllProvider GetFixAllProvider() => SyntaxEditorFixAllProvider.Create(ApplyFix);

	public override async Task RegisterCodeFixesAsync(CodeFixContext context)
	{
		var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
		var semanticModel = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
		if (root is null || semanticModel is null)
		{
			return;
		}

		foreach (var diagnostic in context.Diagnostics)
		{
			var declarations = FindFileLocalDeclarations(root, semanticModel, diagnostic, context.CancellationToken);
			if (GetEquivalenceKey(diagnostic.Id) is not string equivalenceKey || declarations.Count is 0)
			{
				continue;
			}

			var title = string.Format(CultureInfo.CurrentCulture, CodeFixResources.RemoveFileFromTypeTitle, GetTypeName(declarations[0]));
			context.RegisterCodeFix(
				CodeAction.Create(
					title,
					cancellationToken => SyntaxEditorFixAllProvider.EditDocumentAsync(context.Document, [diagnostic], equivalenceKey, ApplyFix, cancellationToken),
					equivalenceKey),
				diagnostic);
		}
	}

	static string? GetEquivalenceKey(string diagnosticId) => diagnosticId switch
	{
		"MCTSG019" => BindablePropertyEquivalenceKeys.RemoveFileFromHost,
		"MCTSG023" => BindablePropertyEquivalenceKeys.RemoveFileFromCallbackType,
		"MCTSG028" => BindablePropertyEquivalenceKeys.RemoveFileFromAttachedPropertyType,
		"MCTSG029" => BindablePropertyEquivalenceKeys.RemoveFileFromBindablePropertyHost,
		_ => null
	};

	static void ApplyFix(DocumentFixSession session, Diagnostic diagnostic)
	{
		if (!BindablePropertyEquivalenceKeys.IsKeyOfDiagnostic(session.EquivalenceKey, diagnostic.Id))
		{
			return;
		}

		foreach (var declaration in FindFileLocalDeclarations(session.OriginalRoot, session.SemanticModel, diagnostic, session.CancellationToken))
		{
			if (session.TryMarkEdited(declaration))
			{
				session.Editor.ReplaceNode(declaration, static (node, _) => DeclarationModifiers.RemoveModifier((MemberDeclarationSyntax)node, SyntaxKind.FileKeyword));
			}
		}
	}

	/// <summary>
	/// Finds every declaration of the file-local type, or none when the fix is unsafe: the type has another declaration outside this document, or another type of the same name and arity would clash once the type is no longer file-local.
	/// </summary>
	static List<MemberDeclarationSyntax> FindFileLocalDeclarations(SyntaxNode root, SemanticModel semanticModel, Diagnostic diagnostic, CancellationToken cancellationToken)
	{
		var declarations = new List<MemberDeclarationSyntax>();
		foreach (var location in diagnostic.AdditionalLocations)
		{
			if (location.SourceTree != root.SyntaxTree
				|| root.FindNode(location.SourceSpan, getInnermostNodeForTie: true) is not MemberDeclarationSyntax declaration
				|| declaration is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
				|| !declaration.Modifiers.Any(SyntaxKind.FileKeyword)
				|| semanticModel.GetDeclaredSymbol(declaration, cancellationToken) is not INamedTypeSymbol type
				|| type.DeclaringSyntaxReferences.Length != diagnostic.AdditionalLocations.Count
				|| !IsNameFreeOutsideFile(type, semanticModel.Compilation))
			{
				return [];
			}

			declarations.Add(declaration);
		}

		return declarations;
	}

	static bool IsNameFreeOutsideFile(INamedTypeSymbol type, Compilation compilation)
	{
		var containingNamespace = type.ContainingNamespace;
		if (containingNamespace.GetTypeMembers(type.Name, type.Arity).Any(other => !SymbolEqualityComparer.Default.Equals(other, type)))
		{
			return false;
		}

		var namespacePrefix = containingNamespace.IsGlobalNamespace ? string.Empty : containingNamespace.ToDisplayString() + ".";
		var aritySuffix = type.Arity is 0 ? string.Empty : "`" + type.Arity.ToString(CultureInfo.InvariantCulture);

		// MetadataName of a file-local type carries a file-specific prefix, so the name is rebuilt from the plain identifier.
		return compilation.GetTypeByMetadataName($"{namespacePrefix}{type.Name}{aritySuffix}") is null;
	}

	static string GetTypeName(MemberDeclarationSyntax declaration) => declaration switch
	{
		BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
		DelegateDeclarationSyntax delegateDeclaration => delegateDeclaration.Identifier.ValueText,
		_ => string.Empty
	};
}