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

				var title = string.Format(CultureInfo.CurrentCulture, GetTitleFormat(equivalenceKey), property.Identifier.ValueText);
				var diagnosticToFix = diagnostic;
				var keyToApply = equivalenceKey;
				context.RegisterCodeFix(
					CodeAction.Create(
						title,
						cancellationToken => SyntaxEditorFixAllProvider.EditDocumentAsync(context.Document, [diagnosticToFix], keyToApply, ApplyFix, cancellationToken),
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

	static string GetTitleFormat(string equivalenceKey) => equivalenceKey switch
	{
		BindablePropertyEquivalenceKeys.RemoveStatic => CodeFixResources.RemoveStaticFromBindablePropertyTitle,
		BindablePropertyEquivalenceKeys.AddPartial => CodeFixResources.MakeBindablePropertyPartialTitle,
		BindablePropertyEquivalenceKeys.AddGetter => CodeFixResources.AddGetterToBindablePropertyTitle,
		BindablePropertyEquivalenceKeys.RemoveInitializer => CodeFixResources.RemoveInitializerOfBindablePropertyTitle,
		_ => CodeFixResources.RemoveCreatorOfBindablePropertyTitle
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

	// Without 'partial' the property would still be reported as MCTSG018 after 'static' is gone.
	static bool IsRemoveStaticApplicable(PropertyDeclarationSyntax property) =>
		property.Modifiers.Any(SyntaxKind.StaticKeyword) && property.Modifiers.Any(SyntaxKind.PartialKeyword);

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
		return hasOnlyBodylessAccessors && IsLanguageVersionSufficientForPartialProperty(property);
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
				session.Editor.ReplaceNode(property, static (node, _) => DeclarationModifiers.RemoveModifier((PropertyDeclarationSyntax)node, SyntaxKind.StaticKeyword));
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

	static void AddPartialToPropertyAndContainingTypes(DocumentFixSession session, PropertyDeclarationSyntax property)
	{
		session.Editor.ReplaceNode(property, static (node, _) => DeclarationModifiers.AddPartial((PropertyDeclarationSyntax)node));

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
		var accessorList = property.AccessorList ?? throw new InvalidOperationException("The fix is only applicable to a property with an accessor list.");
		var existingAccessor = accessorList.Accessors[0];
		var opensOnOwnLine = accessorList.OpenBraceToken.TrailingTrivia.Any(SyntaxKind.EndOfLineTrivia);

		// A one-line list `{ set; }` becomes `{ get; set; }`; a list with one accessor per line keeps that layout.
		var getterSeparator = opensOnOwnLine ? TriviaList(accessorList.OpenBraceToken.TrailingTrivia.Last(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia))) : TriviaList(Space);
		var getter = AccessorDeclaration(
			SyntaxKind.GetAccessorDeclaration,
			List<AttributeListSyntax>(),
			TokenList(),
			Token(existingAccessor.GetLeadingTrivia(), SyntaxKind.GetKeyword, TriviaList()),
			body: null,
			expressionBody: null,
			Token(TriviaList(), SyntaxKind.SemicolonToken, getterSeparator));

		var accessorWithoutLeadingSeparator = opensOnOwnLine ? existingAccessor : existingAccessor.WithLeadingTrivia(TriviaList());
		var accessors = accessorList.Accessors.Replace(existingAccessor, accessorWithoutLeadingSeparator).Insert(0, getter);
		return property.WithAccessorList(accessorList.WithAccessors(accessors));
	}

	static PropertyDeclarationSyntax RemoveInitializer(PropertyDeclarationSyntax property)
	{
		var accessorList = property.AccessorList ?? throw new InvalidOperationException("The fix is only applicable to a property with an accessor list.");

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
