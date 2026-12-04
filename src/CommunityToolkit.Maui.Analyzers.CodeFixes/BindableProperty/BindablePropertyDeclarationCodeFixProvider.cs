using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using CommunityToolkit.Maui.SourceGenerators;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BindablePropertyDeclarationCodeFixProvider)), Shared]
public sealed class BindablePropertyDeclarationCodeFixProvider : CodeFixProvider
{
	const string defaultValueCreatorArgumentName = "DefaultValueCreatorMethodName";

	public override ImmutableArray<string> FixableDiagnosticIds { get; } =
	[
		BindablePropertyGeneratorDiagnostics.StaticBindableProperty.Id,
		BindablePropertyGeneratorDiagnostics.NonPartialBindableProperty.Id,
		BindablePropertyGeneratorDiagnostics.SetOnlyBindableProperty.Id,
		BindablePropertyGeneratorDiagnostics.InitializerIgnoredBecauseCreatorIsSet.Id,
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
			if (FindProperty(root, diagnostic) is not PropertyDeclarationSyntax property)
			{
				continue;
			}

			foreach (var equivalenceKey in GetEquivalenceKeys(diagnostic.Id))
			{
				if (!IsFixApplicable(equivalenceKey, property, semanticModel))
				{
					continue;
				}

				var title = string.Format(CultureInfo.CurrentCulture, GetTitleFormat(equivalenceKey, property), property.Identifier.ValueText);
				context.RegisterCodeFix(
					CodeAction.Create(
						title,
						cancellationToken => SyntaxEditorFixAllProvider.EditDocumentAsync(context.Document, [diagnostic], equivalenceKey, ApplyFix, cancellationToken),
						equivalenceKey),
					diagnostic);
			}
		}
	}

	static string[] GetEquivalenceKeys(string diagnosticId) => diagnosticId switch
	{
		"MCTSG017" => [BindablePropertyEquivalenceKeys.RemoveStatic],
		"MCTSG018" => [BindablePropertyEquivalenceKeys.AddPartial],
		"MCTSG020" => [BindablePropertyEquivalenceKeys.AddGetter],
		"MCTSG022" => [BindablePropertyEquivalenceKeys.RemoveInitializer, BindablePropertyEquivalenceKeys.RemoveCreator],
		_ => []
	};

	static string GetTitleFormat(string equivalenceKey, PropertyDeclarationSyntax property) => equivalenceKey switch
	{
		BindablePropertyEquivalenceKeys.RemoveStatic when property.Modifiers.Any(SyntaxKind.PartialKeyword) => CodeFixResources.RemoveStaticFromBindablePropertyTitle,
		BindablePropertyEquivalenceKeys.RemoveStatic => CodeFixResources.RemoveStaticAndMakeBindablePropertyPartialTitle,
		BindablePropertyEquivalenceKeys.AddPartial => CodeFixResources.MakeBindablePropertyPartialTitle,
		BindablePropertyEquivalenceKeys.AddGetter => CodeFixResources.AddGetterToBindablePropertyTitle,
		BindablePropertyEquivalenceKeys.RemoveInitializer => CodeFixResources.RemoveInitializerOfBindablePropertyTitle,
		BindablePropertyEquivalenceKeys.RemoveCreator => CodeFixResources.RemoveCreatorOfBindablePropertyTitle,
		_ => "{0}"
	};

	static PropertyDeclarationSyntax? FindProperty(SyntaxNode root, Diagnostic diagnostic) =>
		root.FindToken(diagnostic.Location.SourceSpan.Start).Parent as PropertyDeclarationSyntax;

	static bool IsFixApplicable(string equivalenceKey, PropertyDeclarationSyntax property, SemanticModel semanticModel) => equivalenceKey switch
	{
		BindablePropertyEquivalenceKeys.RemoveStatic => IsRemoveStaticApplicable(property),
		BindablePropertyEquivalenceKeys.AddPartial => IsAddPartialApplicable(property),
		BindablePropertyEquivalenceKeys.AddGetter => IsAddGetterApplicable(property),
		BindablePropertyEquivalenceKeys.RemoveInitializer => property.Initializer is not null && property.AccessorList is not null,
		BindablePropertyEquivalenceKeys.RemoveCreator => FindBindablePropertyAttributeWithCreator(property, semanticModel) is not null,
		_ => false
	};

	// Without 'partial' the property would still be reported as MCTSG018 after 'static' is gone, so the fix adds it when it can.
	static bool IsRemoveStaticApplicable(PropertyDeclarationSyntax property) =>
		property.Modifiers.Any(SyntaxKind.StaticKeyword) && (property.Modifiers.Any(SyntaxKind.PartialKeyword) || IsAddPartialApplicable(property));

	static bool IsAddPartialApplicable(PropertyDeclarationSyntax property)
	{
		if (property.Modifiers.Any(SyntaxKind.PartialKeyword)
			|| property.Modifiers.Any(SyntaxKind.AbstractKeyword)
			|| property.Modifiers.Any(SyntaxKind.ExternKeyword)
			|| property.Modifiers.Any(SyntaxKind.OverrideKeyword)
			|| property.ExpressionBody is not null
			|| property.AccessorList is not AccessorListSyntax accessorList)
		{
			return false;
		}

		// A body would turn the user's logic into a partial implementation that the generator then also tries to write.
		var hasOnlyBodylessAccessors = accessorList.Accessors.All(static accessor => accessor.Body is null && accessor.ExpressionBody is null);

		// Without a getter the partial property would still be reported as MCTSG020.
		var hasGetter = accessorList.Accessors.Any(SyntaxKind.GetAccessorDeclaration);
		return hasOnlyBodylessAccessors && hasGetter && IsLanguageVersionSufficientForPartialProperty(property);
	}

	// Partial properties need C# 13, and an initializer on one needs C# 14 (MCTSG016).
	static bool IsLanguageVersionSufficientForPartialProperty(PropertyDeclarationSyntax property)
	{
		if (property.Initializer is not null)
		{
			return BindablePropertyRules.IsCSharp14OrNewer(property.SyntaxTree);
		}

		return property.SyntaxTree.Options is not CSharpParseOptions parseOptions || parseOptions.LanguageVersion.MapSpecifiedToEffectiveVersion() >= LanguageVersion.CSharp13;
	}

	static bool IsAddGetterApplicable(PropertyDeclarationSyntax property) =>
		property.AccessorList is AccessorListSyntax { Accessors.Count: 1 } accessorList
		&& accessorList.Accessors[0].Kind() is SyntaxKind.SetAccessorDeclaration or SyntaxKind.InitAccessorDeclaration;

	static void ApplyFix(DocumentFixSession session, Diagnostic diagnostic)
	{
		if (!BindablePropertyEquivalenceKeys.IsKeyOfDiagnostic(session.EquivalenceKey, diagnostic.Id)
			|| FindProperty(session.OriginalRoot, diagnostic) is not PropertyDeclarationSyntax property
			|| !IsFixApplicable(session.EquivalenceKey, property, session.SemanticModel))
		{
			return;
		}

		switch (session.EquivalenceKey)
		{
			case BindablePropertyEquivalenceKeys.RemoveStatic:
				RemoveStaticAndMakePartial(session, property);
				break;

			case BindablePropertyEquivalenceKeys.AddPartial:
				AddPartialToPropertyAndContainingTypes(session, property);
				break;

			case BindablePropertyEquivalenceKeys.AddGetter:
				session.Editor.ReplaceNode(property, static (node, _) => InsertGetter((PropertyDeclarationSyntax)node));
				break;

			case BindablePropertyEquivalenceKeys.RemoveInitializer:
				session.Editor.ReplaceNode(property, static (node, _) => RemoveInitializer((PropertyDeclarationSyntax)node));
				break;

			case BindablePropertyEquivalenceKeys.RemoveCreator:
				RemoveCreatorArgument(session, property);
				break;
		}
	}

	static void RemoveStaticAndMakePartial(DocumentFixSession session, PropertyDeclarationSyntax property)
	{
		if (property.Modifiers.Any(SyntaxKind.PartialKeyword))
		{
			session.Editor.ReplaceNode(property, static (node, _) => DeclarationModifiers.RemoveModifier((PropertyDeclarationSyntax)node, SyntaxKind.StaticKeyword));
			return;
		}

		AddPartialToPropertyAndContainingTypes(session, property, static node => DeclarationModifiers.AddPartial(DeclarationModifiers.RemoveModifier(node, SyntaxKind.StaticKeyword)));
	}

	static void AddPartialToPropertyAndContainingTypes(DocumentFixSession session, PropertyDeclarationSyntax property) =>
		AddPartialToPropertyAndContainingTypes(session, property, static node => DeclarationModifiers.AddPartial(node));

	static void AddPartialToPropertyAndContainingTypes(DocumentFixSession session, PropertyDeclarationSyntax property, Func<PropertyDeclarationSyntax, PropertyDeclarationSyntax> editProperty)
	{
		session.Editor.ReplaceNode(property, (node, _) => editProperty((PropertyDeclarationSyntax)node));

		foreach (var containingType in property.Ancestors().OfType<TypeDeclarationSyntax>())
		{
			if (!containingType.Modifiers.Any(SyntaxKind.PartialKeyword) && session.TryMarkEdited(containingType))
			{
				session.Editor.ReplaceNode(containingType, static (node, _) => DeclarationModifiers.AddPartial((TypeDeclarationSyntax)node));
			}
		}
	}

	static PropertyDeclarationSyntax InsertGetter(PropertyDeclarationSyntax property)
	{
		if (property.AccessorList is not AccessorListSyntax accessorList)
		{
			return property;
		}

		var existingAccessor = accessorList.Accessors[0];
		var isEachAccessorOnItsOwnLine = accessorList.OpenBraceToken.TrailingTrivia.Any(SyntaxKind.EndOfLineTrivia);

		// A one-line list `{ set; }` becomes `{ get; set; }`; a list with one accessor per line keeps that layout.
		var getterSeparator = isEachAccessorOnItsOwnLine ? TriviaList(accessorList.OpenBraceToken.TrailingTrivia.Last(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia))) : TriviaList(Space);
		var getterIndentation = isEachAccessorOnItsOwnLine ? GetIndentationOfLastLine(existingAccessor.GetLeadingTrivia()) : existingAccessor.GetLeadingTrivia();
		var getter = AccessorDeclaration(
			SyntaxKind.GetAccessorDeclaration,
			List<AttributeListSyntax>(),
			TokenList(),
			Token(getterIndentation, SyntaxKind.GetKeyword, TriviaList()),
			body: null,
			expressionBody: null,
			Token(TriviaList(), SyntaxKind.SemicolonToken, getterSeparator));

		var accessorWithoutLeadingSeparator = isEachAccessorOnItsOwnLine ? existingAccessor : existingAccessor.WithLeadingTrivia(TriviaList());
		var accessors = accessorList.Accessors.Replace(existingAccessor, accessorWithoutLeadingSeparator).Insert(0, getter);
		return property.WithAccessorList(accessorList.WithAccessors(accessors));
	}

	// Comments above the setter describe the setter, so the getter only copies the indentation.
	static SyntaxTriviaList GetIndentationOfLastLine(SyntaxTriviaList leadingTrivia)
	{
		var lastLineBreakIndex = -1;
		for (var index = 0; index < leadingTrivia.Count; index++)
		{
			if (leadingTrivia[index].IsKind(SyntaxKind.EndOfLineTrivia))
			{
				lastLineBreakIndex = index;
			}
		}

		return TriviaList(leadingTrivia.Skip(lastLineBreakIndex + 1).Where(static trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia)));
	}

	static PropertyDeclarationSyntax RemoveInitializer(PropertyDeclarationSyntax property)
	{
		if (property.AccessorList is not AccessorListSyntax accessorList)
		{
			return property;
		}

		// The semicolon's trailing trivia (the line break or a comment) now ends the accessor list.
		var closeBrace = accessorList.CloseBraceToken.WithTrailingTrivia(property.SemicolonToken.TrailingTrivia);
		return property
			.WithAccessorList(accessorList.WithCloseBraceToken(closeBrace))
			.WithInitializer(null)
			.WithSemicolonToken(default);
	}

	static void RemoveCreatorArgument(DocumentFixSession session, PropertyDeclarationSyntax property)
	{
		if (FindBindablePropertyAttributeWithCreator(property, session.SemanticModel) is not AttributeSyntax attribute)
		{
			return;
		}

		session.Editor.ReplaceNode(attribute, static (node, _) => AttributeEditing.TryRemoveNamedArgument((AttributeSyntax)node, defaultValueCreatorArgumentName, out var attributeWithoutCreator) ? attributeWithoutCreator : node);
	}

	static AttributeSyntax? FindBindablePropertyAttributeWithCreator(PropertyDeclarationSyntax property, SemanticModel semanticModel)
	{
		foreach (var attribute in property.AttributeLists.SelectMany(static list => list.Attributes))
		{
			var hasCreatorArgument = attribute.ArgumentList?.Arguments.Any(static argument => string.Equals(argument.NameEquals?.Name.Identifier.ValueText, defaultValueCreatorArgumentName, StringComparison.Ordinal)) is true;
			if (hasCreatorArgument && semanticModel.GetSymbolInfo(attribute).Symbol?.ContainingType is INamedTypeSymbol attributeType && SymbolMatching.IsNamedType(attributeType, SymbolMatching.BindablePropertyAttributeMetadataName))
			{
				return attribute;
			}
		}

		return null;
	}
}