using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using CommunityToolkit.Maui.SourceGenerators;
using CommunityToolkit.Maui.SourceGenerators.Generators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Fixes MCTSG019, MCTSG023, MCTSG028 and MCTSG029 by removing 'file' from the type that the generated code cannot see, or by making it public when the generated public accessors of an attached property use it. A file-local type exists in one file only, so the type is always in the document of the diagnostic.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(FileLocalTypeCodeFixProvider)), Shared]
public sealed class FileLocalTypeCodeFixProvider : CodeFixProvider
{
	static readonly Func<SyntaxNode, SyntaxGenerator, SyntaxNode> removeFile = static (declaration, _) => DeclarationModifiers.RemoveModifier((MemberDeclarationSyntax)declaration, SyntaxKind.FileKeyword);
	static readonly Func<SyntaxNode, SyntaxGenerator, SyntaxNode> replaceFileWithPublic = static (declaration, _) => DeclarationModifiers.ReplaceModifier((MemberDeclarationSyntax)declaration, SyntaxKind.FileKeyword, SyntaxKind.PublicKeyword);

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
			if (GetEquivalenceKey(diagnostic) is not string equivalenceKey)
			{
				continue;
			}

			var declarations = FindDeclarationsToEdit(root, semanticModel, diagnostic, equivalenceKey, context.CancellationToken);
			if (declarations.Count is 0)
			{
				continue;
			}

			var titleFormat = equivalenceKey is BindablePropertyEquivalenceKeys.MakeFileLocalAttachedPropertyTypePublic ? CodeFixResources.MakeAttachedPropertyTypePublicTitle : CodeFixResources.RemoveFileFromTypeTitle;
			var title = string.Format(CultureInfo.CurrentCulture, titleFormat, GetTypeName(declarations[0]));
			context.RegisterCodeFix(
				CodeAction.Create(
					title,
					cancellationToken => SyntaxEditorFixAllProvider.EditDocumentAsync(context.Document, [diagnostic], equivalenceKey, ApplyFix, cancellationToken),
					equivalenceKey),
				diagnostic);
		}
	}

	static string? GetEquivalenceKey(Diagnostic diagnostic) => diagnostic.Id switch
	{
		"MCTSG019" => BindablePropertyEquivalenceKeys.RemoveFileFromHost,
		"MCTSG023" => BindablePropertyEquivalenceKeys.RemoveFileFromCallbackType,
		"MCTSG028" when IsPublicTypeNeeded(diagnostic) => BindablePropertyEquivalenceKeys.MakeFileLocalAttachedPropertyTypePublic,
		"MCTSG028" => BindablePropertyEquivalenceKeys.RemoveFileFromAttachedPropertyType,
		"MCTSG029" => BindablePropertyEquivalenceKeys.RemoveFileFromBindablePropertyHost,
		_ => null
	};

	static bool IsPublicTypeNeeded(Diagnostic diagnostic) =>
		diagnostic.Properties.TryGetValue(DiagnosticPropertyNames.SuggestedAccessModifier, out var accessModifier) && accessModifier is "Public";

	static void ApplyFix(DocumentFixSession session, Diagnostic diagnostic)
	{
		// An MCTSG028 diagnostic gets only the fix that suits it, so Fix All under one key skips the diagnostics that need the other fix.
		if (!string.Equals(GetEquivalenceKey(diagnostic), session.EquivalenceKey, StringComparison.Ordinal))
		{
			return;
		}

		var isTypeMadePublic = session.EquivalenceKey is BindablePropertyEquivalenceKeys.MakeFileLocalAttachedPropertyTypePublic;
		foreach (var declaration in FindDeclarationsToEdit(session.OriginalRoot, session.SemanticModel, diagnostic, session.EquivalenceKey, session.CancellationToken))
		{
			if (session.TryMarkEdited(declaration))
			{
				session.Editor.ReplaceNode(declaration, isTypeMadePublic ? replaceFileWithPublic : removeFile);
			}

			AddPartialToTypesThatHoldTheDiagnostic(session, diagnostic, declaration);
		}
	}

	static List<MemberDeclarationSyntax> FindDeclarationsToEdit(SyntaxNode root, SemanticModel semanticModel, Diagnostic diagnostic, string equivalenceKey, CancellationToken cancellationToken)
	{
		var declarations = FindFileLocalDeclarations(root, semanticModel, diagnostic, cancellationToken);
		if (equivalenceKey is not BindablePropertyEquivalenceKeys.MakeFileLocalAttachedPropertyTypePublic || declarations.Count is 0)
		{
			return declarations;
		}

		return semanticModel.GetDeclaredSymbol(declarations[0], cancellationToken) is INamedTypeSymbol fileLocalType
			&& PublicTypeExposure.FindAttachedPropertyType(root, semanticModel, diagnostic, cancellationToken) is ITypeSymbol attachedPropertyType
			&& PublicTypeExposure.CanBeMadePublicForAttachedProperty(fileLocalType, attachedPropertyType)
				? declarations
				: [];
	}

	// The generator writes a partial declaration of the host and of each type around it, and C# rejects that (CS0260) when one of them is not partial.
	static void AddPartialToTypesThatHoldTheDiagnostic(DocumentFixSession session, Diagnostic diagnostic, MemberDeclarationSyntax fileLocalDeclaration)
	{
		if (diagnostic.Location.SourceTree != session.OriginalRoot.SyntaxTree || !fileLocalDeclaration.FullSpan.Contains(diagnostic.Location.SourceSpan))
		{
			return;
		}

		foreach (var type in session.OriginalRoot.FindNode(diagnostic.Location.SourceSpan).AncestorsAndSelf().OfType<TypeDeclarationSyntax>())
		{
			session.AddPartialIfMissing(type);
			if (type == fileLocalDeclaration)
			{
				return;
			}
		}
	}

	/// <summary>
	/// Finds every declaration of the file-local type, or none when the fix is unsafe: the type has another declaration outside this document, another type of the same name and arity would clash once the type is no longer file-local, or the type would then expose another file-local type in its signatures.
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
				|| !IsNameFreeOutsideFile(type, semanticModel.Compilation)
				|| ExposesOtherFileLocalType(type, type))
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
		if (containingNamespace.GetTypeMembers(type.Name, type.Arity).Any(other => !SymbolEqualityComparer.Default.Equals(other, type) && !IsCompanionOfFileLocalHost(other)))
		{
			return false;
		}

		var namespacePrefix = containingNamespace.IsGlobalNamespace ? string.Empty : containingNamespace.ToDisplayString() + ".";
		var aritySuffix = type.Arity is 0 ? string.Empty : "`" + type.Arity.ToString(CultureInfo.InvariantCulture);

		// MetadataName of a file-local type carries a file-specific prefix, so the name is rebuilt from the plain identifier.
		return compilation.GetTypesByMetadataName($"{namespacePrefix}{type.Name}{aritySuffix}")
			.All(other => SymbolEqualityComparer.Default.Equals(other.ContainingAssembly, compilation.Assembly) || IsCompanionOfFileLocalHost(other));
	}

	// An IDE compilation includes generator output. The companion type of a file-local attached host merges into the host once 'file' is gone, so it is no clash.
	static bool IsCompanionOfFileLocalHost(INamedTypeSymbol type) =>
		type.DeclaringSyntaxReferences.Length > 0 && type.DeclaringSyntaxReferences.All(static reference => IsWrittenByAttachedPropertyGenerator(reference.SyntaxTree));

	static bool IsWrittenByAttachedPropertyGenerator(SyntaxTree tree) =>
		tree.FilePath.Split('/', '\\').Contains(typeof(AttachedBindablePropertyAttributeSourceGenerator).FullName ?? string.Empty, StringComparer.Ordinal);

	// Without 'file' the type is visible outside its file, and C# rejects a visible signature that names a file-local type (CS9051, CS9053), private members included.
	static bool ExposesOtherFileLocalType(INamedTypeSymbol type, INamedTypeSymbol fixedType)
	{
		if (type.BaseType is not null && ContainsOtherFileLocalType(type.BaseType, fixedType))
		{
			return true;
		}

		if (type.Interfaces.Any(@interface => ContainsOtherFileLocalType(@interface, fixedType))
			|| type.TypeParameters.Any(typeParameter => typeParameter.ConstraintTypes.Any(constraint => ContainsOtherFileLocalType(constraint, fixedType)))
			|| (type.DelegateInvokeMethod is IMethodSymbol invokeMethod && ExposesOtherFileLocalType(invokeMethod, fixedType)))
		{
			return true;
		}

		foreach (var member in type.GetMembers())
		{
			if (member is INamedTypeSymbol nestedType)
			{
				if (ExposesOtherFileLocalType(nestedType, fixedType))
				{
					return true;
				}

				continue;
			}

			if (!member.IsImplicitlyDeclared && ExposesOtherFileLocalType(member, fixedType))
			{
				return true;
			}
		}

		return false;
	}

	static bool ExposesOtherFileLocalType(ISymbol member, INamedTypeSymbol fixedType) => member switch
	{
		IFieldSymbol field => ContainsOtherFileLocalType(field.Type, fixedType),
		IPropertySymbol property => ContainsOtherFileLocalType(property.Type, fixedType) || property.Parameters.Any(parameter => ContainsOtherFileLocalType(parameter.Type, fixedType)),
		IEventSymbol eventSymbol => ContainsOtherFileLocalType(eventSymbol.Type, fixedType),
		IMethodSymbol method => ContainsOtherFileLocalType(method.ReturnType, fixedType)
			|| method.Parameters.Any(parameter => ContainsOtherFileLocalType(parameter.Type, fixedType))
			|| method.TypeParameters.Any(typeParameter => typeParameter.ConstraintTypes.Any(constraint => ContainsOtherFileLocalType(constraint, fixedType))),
		_ => false
	};

	static bool ContainsOtherFileLocalType(ITypeSymbol? type, INamedTypeSymbol fixedType)
	{
		switch (type)
		{
			case IArrayTypeSymbol arrayType:
				return ContainsOtherFileLocalType(arrayType.ElementType, fixedType);
			case IPointerTypeSymbol pointerType:
				return ContainsOtherFileLocalType(pointerType.PointedAtType, fixedType);
			case INamedTypeSymbol namedType:
				for (var current = namedType; current is not null; current = current.ContainingType)
				{
					if (SymbolEqualityComparer.Default.Equals(current, fixedType))
					{
						return false;
					}

					if (current.IsFileLocal || current.TypeArguments.Any(typeArgument => ContainsOtherFileLocalType(typeArgument, fixedType)))
					{
						return true;
					}
				}

				return false;
			default:
				return false;
		}
	}

	static string GetTypeName(MemberDeclarationSyntax declaration) => declaration switch
	{
		BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
		DelegateDeclarationSyntax delegateDeclaration => delegateDeclaration.Identifier.ValueText,
		_ => string.Empty
	};
}