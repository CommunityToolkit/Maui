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
	const string defaultValueArgumentName = "DefaultValue";

	public override ImmutableArray<string> FixableDiagnosticIds { get; } =
	[
		BindablePropertyGeneratorDiagnostics.UnsupportedPropertyAccessibility.Id,
		BindablePropertyGeneratorDiagnostics.ExplicitInterfaceImplementation.Id,
		BindablePropertyGeneratorDiagnostics.OverrideHidesBaseBindableProperty.Id,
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
				RegisterAttachedDefaultValueFixes(context, diagnostic, root, semanticModel);
				continue;
			}

			foreach (var equivalenceKey in GetEquivalenceKeys(diagnostic.Id))
			{
				if (!IsFixApplicable(equivalenceKey, property, semanticModel, context.CancellationToken)
					|| IsRepeatOfClosestAccessibilityAction(equivalenceKey, GetDeclaredAccessibility(property, semanticModel, context.CancellationToken)))
				{
					continue;
				}

				var title = GetTitle(equivalenceKey, property, semanticModel, context.CancellationToken);
				context.RegisterCodeFix(
					CodeAction.Create(
						title,
						cancellationToken => SyntaxEditorFixAllProvider.EditDocumentAsync(context.Document, [diagnostic], equivalenceKey, ApplyFix, cancellationToken),
						equivalenceKey),
					diagnostic);
			}
		}
	}

	// MCTSG022 on an attached property is reported at its attribute, because no property declaration exists to carry an initializer.
	static void RegisterAttachedDefaultValueFixes(CodeFixContext context, Diagnostic diagnostic, SyntaxNode root, SemanticModel semanticModel)
	{
		if (diagnostic.Id is not "MCTSG022" || FindAttachedAttribute(root, diagnostic, semanticModel, context.CancellationToken) is not AttributeSyntax attribute)
		{
			return;
		}

		var propertyName = GetAttachedPropertyName(attribute, semanticModel, context.CancellationToken);
		foreach (var equivalenceKey in GetAttachedDefaultValueEquivalenceKeys())
		{
			var argumentName = GetAttachedArgumentName(equivalenceKey);
			if (!HasNamedArgument(attribute, argumentName))
			{
				continue;
			}

			var titleFormat = equivalenceKey is BindablePropertyEquivalenceKeys.RemoveDefaultValue ? CodeFixResources.RemoveDefaultValueOfAttachedPropertyTitle : CodeFixResources.RemoveCreatorOfAttachedPropertyTitle;
			context.RegisterCodeFix(
				CodeAction.Create(
					string.Format(CultureInfo.CurrentCulture, titleFormat, propertyName),
					cancellationToken => SyntaxEditorFixAllProvider.EditDocumentAsync(context.Document, [diagnostic], equivalenceKey, ApplyFix, cancellationToken),
					equivalenceKey),
				diagnostic);
		}
	}

	static string[] GetAttachedDefaultValueEquivalenceKeys() => [BindablePropertyEquivalenceKeys.RemoveDefaultValue, BindablePropertyEquivalenceKeys.RemoveCreator];

	static string GetAttachedArgumentName(string equivalenceKey) => equivalenceKey is BindablePropertyEquivalenceKeys.RemoveDefaultValue ? defaultValueArgumentName : defaultValueCreatorArgumentName;

	static bool HasNamedArgument(AttributeSyntax attribute, string argumentName) =>
		attribute.ArgumentList?.Arguments.Any(argument => string.Equals(argument.NameEquals?.Name.Identifier.ValueText, argumentName, StringComparison.Ordinal)) is true;

	static AttributeSyntax? FindAttachedAttribute(SyntaxNode root, Diagnostic diagnostic, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		var attribute = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<AttributeSyntax>();
		return attribute is not null && SymbolMatching.IsNamedType(semanticModel.GetSymbolInfo(attribute, cancellationToken).Symbol?.ContainingType?.OriginalDefinition, SymbolMatching.AttachedBindablePropertyAttributeMetadataName) ? attribute : null;
	}

	static string GetAttachedPropertyName(AttributeSyntax attribute, SemanticModel semanticModel, CancellationToken cancellationToken) =>
		attribute.ArgumentList?.Arguments.FirstOrDefault() is AttributeArgumentSyntax { Expression: ExpressionSyntax nameExpression } && semanticModel.GetConstantValue(nameExpression, cancellationToken).Value is string name ? name : string.Empty;

	static void ApplyAttachedDefaultValueFix(DocumentFixSession session, Diagnostic diagnostic)
	{
		if (!GetAttachedDefaultValueEquivalenceKeys().Contains(session.EquivalenceKey)
			|| FindAttachedAttribute(session.OriginalRoot, diagnostic, session.SemanticModel, session.CancellationToken) is not AttributeSyntax attribute)
		{
			return;
		}

		var argumentName = GetAttachedArgumentName(session.EquivalenceKey);
		session.Editor.ReplaceNode(attribute, (node, _) => AttributeEditing.TryRemoveNamedArgument((AttributeSyntax)node, argumentName, out var attributeWithoutArgument) ? attributeWithoutArgument : node);
	}

	static string[] GetEquivalenceKeys(string diagnosticId) => diagnosticId switch
	{
		"MCTSG005" => [BindablePropertyEquivalenceKeys.MakeClosestSupportedAccessibility, BindablePropertyEquivalenceKeys.MakePublic, BindablePropertyEquivalenceKeys.MakeInternal, BindablePropertyEquivalenceKeys.MakeProtectedInternal],
		"MCTSG006" => [BindablePropertyEquivalenceKeys.ImplementImplicitly],
		"MCTSG017" => [BindablePropertyEquivalenceKeys.RemoveStatic],
		"MCTSG018" => [BindablePropertyEquivalenceKeys.AddPartial],
		"MCTSG020" => [BindablePropertyEquivalenceKeys.AddGetter],
		"MCTSG022" => [BindablePropertyEquivalenceKeys.RemoveInitializer, BindablePropertyEquivalenceKeys.RemoveCreator],
		"MCTSG027" => [BindablePropertyEquivalenceKeys.CallBase],
		_ => []
	};

	static string GetTitle(string equivalenceKey, PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		var propertyName = property.Identifier.ValueText;
		if (GetTargetAccessibility(equivalenceKey, GetDeclaredAccessibility(property, semanticModel, cancellationToken)) is Accessibility targetAccessibility and not Accessibility.NotApplicable)
		{
			return string.Format(CultureInfo.CurrentCulture, CodeFixResources.MakeBindablePropertyAccessibleTitle, propertyName, BindablePropertyRules.GetAccessibilityDisplayText(targetAccessibility));
		}

		return string.Format(CultureInfo.CurrentCulture, GetTitleFormat(equivalenceKey, property), propertyName);
	}

	static string GetTitleFormat(string equivalenceKey, PropertyDeclarationSyntax property) => equivalenceKey switch
	{
		BindablePropertyEquivalenceKeys.ImplementImplicitly => CodeFixResources.ImplementBindablePropertyImplicitlyTitle,
		BindablePropertyEquivalenceKeys.CallBase => CodeFixResources.CallBaseFromBindablePropertyOverrideTitle,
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

	static bool IsFixApplicable(string equivalenceKey, PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken) => equivalenceKey switch
	{
		BindablePropertyEquivalenceKeys.MakeClosestSupportedAccessibility or BindablePropertyEquivalenceKeys.MakePublic or BindablePropertyEquivalenceKeys.MakeInternal or BindablePropertyEquivalenceKeys.MakeProtectedInternal => IsMakeAccessibleApplicable(equivalenceKey, property, semanticModel, cancellationToken),
		BindablePropertyEquivalenceKeys.ImplementImplicitly => IsImplementImplicitlyApplicable(property, semanticModel, cancellationToken),
		BindablePropertyEquivalenceKeys.CallBase => IsCallBaseApplicable(property, semanticModel, cancellationToken),
		BindablePropertyEquivalenceKeys.RemoveStatic => IsRemoveStaticApplicable(property),
		BindablePropertyEquivalenceKeys.AddPartial => IsAddPartialApplicable(property),
		BindablePropertyEquivalenceKeys.AddGetter => IsAddGetterApplicable(property),
		BindablePropertyEquivalenceKeys.RemoveInitializer => property.Initializer is not null && property.AccessorList is not null,
		BindablePropertyEquivalenceKeys.RemoveCreator => FindBindablePropertyAttributeWithCreator(property, semanticModel, cancellationToken) is not null,
		_ => false
	};

	static Accessibility GetDeclaredAccessibility(PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken) =>
		semanticModel.GetDeclaredSymbol(property, cancellationToken)?.DeclaredAccessibility ?? Accessibility.NotApplicable;

	static Accessibility GetClosestSupportedAccessibility(Accessibility accessibility) => accessibility switch
	{
		Accessibility.Protected => Accessibility.ProtectedOrInternal,
		_ => Accessibility.Internal
	};

	static Accessibility GetTargetAccessibility(string equivalenceKey, Accessibility currentAccessibility) => equivalenceKey switch
	{
		BindablePropertyEquivalenceKeys.MakeClosestSupportedAccessibility => GetClosestSupportedAccessibility(currentAccessibility),
		BindablePropertyEquivalenceKeys.MakePublic => Accessibility.Public,
		BindablePropertyEquivalenceKeys.MakeInternal => Accessibility.Internal,
		BindablePropertyEquivalenceKeys.MakeProtectedInternal => Accessibility.ProtectedOrInternal,
		_ => Accessibility.NotApplicable
	};

	// The first action already offers the closest accessibility, so the others don't repeat it. Fix All still applies the chosen key to every property.
	static bool IsRepeatOfClosestAccessibilityAction(string equivalenceKey, Accessibility currentAccessibility) =>
		equivalenceKey is not BindablePropertyEquivalenceKeys.MakeClosestSupportedAccessibility
		&& GetTargetAccessibility(equivalenceKey, currentAccessibility) is Accessibility targetAccessibility and not Accessibility.NotApplicable
		&& targetAccessibility == GetClosestSupportedAccessibility(currentAccessibility);

	static bool IsMakeAccessibleApplicable(string equivalenceKey, PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		var currentAccessibility = GetDeclaredAccessibility(property, semanticModel, cancellationToken);
		var isUnsupportedAccessibility = currentAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal;

		// An override must keep the accessibility of the member it overrides (CS0507).
		var targetAccessibility = GetTargetAccessibility(equivalenceKey, currentAccessibility);
		if (!isUnsupportedAccessibility || property.Modifiers.Any(SyntaxKind.OverrideKeyword) || targetAccessibility is Accessibility.NotApplicable)
		{
			return false;
		}

		return semanticModel.GetDeclaredSymbol(property, cancellationToken) is IPropertySymbol propertySymbol
			&& AccessibilityDomain.CanExposeType(propertySymbol.ContainingType, targetAccessibility, propertySymbol.Type)
			&& BindablePropertyRules.GetBlockingDiagnosticIgnoringAccessModifiers(propertySymbol, property, cancellationToken) is null;
	}

	static bool IsImplementImplicitlyApplicable(PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		if (property.ExplicitInterfaceSpecifier is null || semanticModel.GetDeclaredSymbol(property, cancellationToken) is not IPropertySymbol propertySymbol)
		{
			return false;
		}

		// A second member with the same name would be a duplicate once the interface name is gone.
		var hasMemberWithSameName = HasMemberWithSameNameInTypeOrBaseTypes(propertySymbol.ContainingType, property.Identifier.ValueText);
		return !hasMemberWithSameName
			&& AccessibilityDomain.CanExposeType(propertySymbol.ContainingType, Accessibility.Public, propertySymbol.Type)
			&& BindablePropertyRules.GetBlockingDiagnosticIgnoringAccessModifiers(propertySymbol, property, cancellationToken) is null;
	}

	// A base member with the name would be hidden by the implicit property (CS0108), and XAML would then set the new property instead of the base one.
	static bool HasMemberWithSameNameInTypeOrBaseTypes(INamedTypeSymbol containingType, string name)
	{
		for (var current = containingType; current is not null; current = current.BaseType)
		{
			if (current.GetMembers(name).Any())
			{
				return true;
			}
		}

		return false;
	}

	static bool IsCallBaseApplicable(PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken) =>
		property.Modifiers.Any(SyntaxKind.OverrideKeyword)
		&& property.Initializer is null
		&& property.ExpressionBody is null
		&& property.AccessorList is AccessorListSyntax accessorList
		&& accessorList.Accessors.All(static accessor => accessor.Body is null && accessor.ExpressionBody is null && accessor.Kind() is SyntaxKind.GetAccessorDeclaration or SyntaxKind.SetAccessorDeclaration or SyntaxKind.InitAccessorDeclaration)
		&& FindBindablePropertyAttribute(property, semanticModel, cancellationToken) is not null
		&& semanticModel.GetDeclaredSymbol(property, cancellationToken) is IPropertySymbol { OverriddenProperty: IPropertySymbol overriddenProperty }
		&& !overriddenProperty.IsAbstract;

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
		if (!BindablePropertyEquivalenceKeys.IsKeyOfDiagnostic(session.EquivalenceKey, diagnostic.Id))
		{
			return;
		}

		if (FindProperty(session.OriginalRoot, diagnostic) is not PropertyDeclarationSyntax property)
		{
			ApplyAttachedDefaultValueFix(session, diagnostic);
			return;
		}

		if (!IsFixApplicable(session.EquivalenceKey, property, session.SemanticModel, session.CancellationToken))
		{
			return;
		}

		switch (session.EquivalenceKey)
		{
			case BindablePropertyEquivalenceKeys.MakeClosestSupportedAccessibility or BindablePropertyEquivalenceKeys.MakePublic or BindablePropertyEquivalenceKeys.MakeInternal or BindablePropertyEquivalenceKeys.MakeProtectedInternal:
				MakeAccessible(session, property);
				break;

			case BindablePropertyEquivalenceKeys.ImplementImplicitly:
				session.Editor.ReplaceNode(property, static (node, _) => DeclarationModifiers.SetAccessibility(((PropertyDeclarationSyntax)node).WithExplicitInterfaceSpecifier(null), Accessibility.Public));
				break;

			case BindablePropertyEquivalenceKeys.CallBase:
				ReplaceWithBaseCalls(session, property);
				break;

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

	static void MakeAccessible(DocumentFixSession session, PropertyDeclarationSyntax property)
	{
		if (GetTargetAccessibility(session.EquivalenceKey, GetDeclaredAccessibility(property, session.SemanticModel, session.CancellationToken)) is Accessibility targetAccessibility and not Accessibility.NotApplicable)
		{
			session.Editor.ReplaceNode(property, (node, _) => DeclarationModifiers.SetAccessibility((PropertyDeclarationSyntax)node, targetAccessibility));
		}
	}

	static void ReplaceWithBaseCalls(DocumentFixSession session, PropertyDeclarationSyntax property)
	{
		if (FindBindablePropertyAttribute(property, session.SemanticModel, session.CancellationToken) is not (int attributeListIndex, int attributeIndex))
		{
			return;
		}

		session.Editor.ReplaceNode(property, (node, _) =>
		{
			var propertyWithoutPartial = DeclarationModifiers.RemoveModifier((PropertyDeclarationSyntax)node, SyntaxKind.PartialKeyword);
			return AttributeEditing.RemoveAttribute(ConvertAccessorsToBaseCalls(propertyWithoutPartial), attributeListIndex, attributeIndex);
		});
	}

	static PropertyDeclarationSyntax ConvertAccessorsToBaseCalls(PropertyDeclarationSyntax property)
	{
		if (property.AccessorList is not AccessorListSyntax accessorList)
		{
			return property;
		}

		var baseProperty = MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, BaseExpression(), IdentifierName(property.Identifier.WithoutTrivia()));
		var accessors = accessorList.Accessors.Select(accessor => ConvertAccessorToBaseCall(accessor, baseProperty));
		return property.WithAccessorList(accessorList.WithAccessors(List(accessors)));
	}

	static AccessorDeclarationSyntax ConvertAccessorToBaseCall(AccessorDeclarationSyntax accessor, MemberAccessExpressionSyntax baseProperty)
	{
		ExpressionSyntax expression = accessor.IsKind(SyntaxKind.GetAccessorDeclaration)
			? baseProperty
			: AssignmentExpression(SyntaxKind.SimpleAssignmentExpression, baseProperty, Token(TriviaList(Space), SyntaxKind.EqualsToken, TriviaList(Space)), IdentifierName("value"));
		var arrow = ArrowExpressionClause(Token(TriviaList(Space), SyntaxKind.EqualsGreaterThanToken, TriviaList(Space)), expression);
		return accessor.WithExpressionBody(arrow);
	}

	static (int AttributeListIndex, int AttributeIndex)? FindBindablePropertyAttribute(PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		for (var listIndex = 0; listIndex < property.AttributeLists.Count; listIndex++)
		{
			var attributes = property.AttributeLists[listIndex].Attributes;
			for (var attributeIndex = 0; attributeIndex < attributes.Count; attributeIndex++)
			{
				if (semanticModel.GetSymbolInfo(attributes[attributeIndex], cancellationToken).Symbol?.ContainingType is INamedTypeSymbol attributeType && SymbolMatching.IsNamedType(attributeType, SymbolMatching.BindablePropertyAttributeMetadataName))
				{
					return (listIndex, attributeIndex);
				}
			}
		}

		return null;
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
		session.AddPartialToContainingTypes(property);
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
		if (FindBindablePropertyAttributeWithCreator(property, session.SemanticModel, session.CancellationToken) is not AttributeSyntax attribute)
		{
			return;
		}

		session.Editor.ReplaceNode(attribute, static (node, _) => AttributeEditing.TryRemoveNamedArgument((AttributeSyntax)node, defaultValueCreatorArgumentName, out var attributeWithoutCreator) ? attributeWithoutCreator : node);
	}

	static AttributeSyntax? FindBindablePropertyAttributeWithCreator(PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		foreach (var attribute in property.AttributeLists.SelectMany(static list => list.Attributes))
		{
			var hasCreatorArgument = attribute.ArgumentList?.Arguments.Any(static argument => string.Equals(argument.NameEquals?.Name.Identifier.ValueText, defaultValueCreatorArgumentName, StringComparison.Ordinal)) is true;
			if (hasCreatorArgument && semanticModel.GetSymbolInfo(attribute, cancellationToken).Symbol?.ContainingType is INamedTypeSymbol attributeType && SymbolMatching.IsNamedType(attributeType, SymbolMatching.BindablePropertyAttributeMetadataName))
			{
				return attribute;
			}
		}

		return null;
	}
}