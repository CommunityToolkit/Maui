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
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Simplification;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Fixes the members a developer declares next to a generated bindable property: the <c>{Name}Property</c> field, the attached accessors and the factory name.
/// The member can be in another file than the diagnostic, so every fix edits the solution.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(DeclaredMemberCodeFixProvider)), Shared]
public sealed class DeclaredMemberCodeFixProvider : CodeFixProvider
{
	public override ImmutableArray<string> FixableDiagnosticIds { get; } =
	[
		BindablePropertyGeneratorDiagnostics.DeclaredBindablePropertyFieldHasWrongShape.Id,
		BindablePropertyGeneratorDiagnostics.DeclaredAttachedAccessorSignatureMismatch.Id,
		BindablePropertyGeneratorDiagnostics.DeclaredBindablePropertyFieldInitializerIsNotTheFactory.Id,
		BindablePropertyGeneratorDiagnostics.AttributeSettingIgnoredForDeclaredMember.Id,
		BindablePropertyGeneratorDiagnostics.DeclaredFieldNeedsInitializerBecauseOfStaticConstructor.Id,
		BindablePropertyGeneratorDiagnostics.DeclaredFactoryNameIsReserved.Id,
	];

	public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

	public override async Task RegisterCodeFixesAsync(CodeFixContext context)
	{
		var solution = context.Document.Project.Solution;
		foreach (var diagnostic in context.Diagnostics)
		{
			foreach (var equivalenceKey in GetEquivalenceKeys(diagnostic.Id))
			{
				var plan = await CreatePlanAsync(solution, diagnostic, equivalenceKey, context.CancellationToken).ConfigureAwait(false);
				if (plan is not null)
				{
					context.RegisterCodeFix(CodeAction.Create(plan.Title, _ => Task.FromResult(plan.FixedSolution), equivalenceKey), diagnostic);
				}
			}
		}
	}

	static string[] GetEquivalenceKeys(string diagnosticId) => diagnosticId switch
	{
		"MCTSG030" => [BindablePropertyEquivalenceKeys.AddMissingFieldModifiers],
		"MCTSG031" => [BindablePropertyEquivalenceKeys.UseGeneratedAccessorSignature],
		"MCTSG032" => [BindablePropertyEquivalenceKeys.UseFactoryForDeclaredFieldInitializer, BindablePropertyEquivalenceKeys.RemoveDeclaredFieldInitializer],
		"MCTSG033" => [BindablePropertyEquivalenceKeys.RemoveIgnoredSetting, BindablePropertyEquivalenceKeys.MoveSettingToDeclaration],
		"MCTSG034" => [BindablePropertyEquivalenceKeys.UseFactoryForDeclaredFieldWithStaticConstructor],
		"MCTSG041" => [BindablePropertyEquivalenceKeys.RemoveReservedFactoryMember],
		_ => []
	};

	static async Task<FixPlan?> CreatePlanAsync(Solution solution, Diagnostic diagnostic, string equivalenceKey, CancellationToken cancellationToken)
	{
		if (!BindablePropertyEquivalenceKeys.IsKeyOfDiagnostic(equivalenceKey, diagnostic.Id))
		{
			return null;
		}

		var site = await FindDeclaredMemberAsync(solution, diagnostic, cancellationToken).ConfigureAwait(false);
		if (site is null)
		{
			return null;
		}

		return equivalenceKey switch
		{
			BindablePropertyEquivalenceKeys.AddMissingFieldModifiers => CreateAddMissingFieldModifiersPlan(site, cancellationToken),
			BindablePropertyEquivalenceKeys.UseGeneratedAccessorSignature => CreateUseGeneratedAccessorSignaturePlan(site, diagnostic),
			BindablePropertyEquivalenceKeys.UseFactoryForDeclaredFieldInitializer => CreateUseFactoryPlan(site, requireInitializer: true),
			BindablePropertyEquivalenceKeys.UseFactoryForDeclaredFieldWithStaticConstructor => CreateUseFactoryPlan(site, requireInitializer: false),
			BindablePropertyEquivalenceKeys.RemoveDeclaredFieldInitializer => CreateRemoveInitializerPlan(site),
			BindablePropertyEquivalenceKeys.RemoveReservedFactoryMember => await CreateRemoveReservedFactoryMemberPlanAsync(site, cancellationToken).ConfigureAwait(false),
			BindablePropertyEquivalenceKeys.RemoveIgnoredSetting => await CreateIgnoredSettingPlanAsync(site, diagnostic, shouldMoveSetting: false, cancellationToken).ConfigureAwait(false),
			BindablePropertyEquivalenceKeys.MoveSettingToDeclaration => await CreateIgnoredSettingPlanAsync(site, diagnostic, shouldMoveSetting: true, cancellationToken).ConfigureAwait(false),
			_ => null
		};
	}

	static async Task<DeclaredMemberSite?> FindDeclaredMemberAsync(Solution solution, Diagnostic diagnostic, CancellationToken cancellationToken)
	{
		if (diagnostic.AdditionalLocations.FirstOrDefault() is not Location memberLocation
			|| memberLocation.SourceTree is not SyntaxTree memberTree
			|| solution.GetDocument(memberTree) is not Document memberDocument
			|| await memberDocument.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not SyntaxNode root
			|| await memberDocument.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not SemanticModel semanticModel
			|| root.FindToken(memberLocation.SourceSpan.Start).Parent is not SyntaxNode declaration
			|| semanticModel.GetDeclaredSymbol(declaration, cancellationToken) is not ISymbol symbol)
		{
			return null;
		}

		return new DeclaredMemberSite(solution, memberDocument, root, declaration, symbol);
	}

	static FixPlan? CreateAddMissingFieldModifiersPlan(DeclaredMemberSite site, CancellationToken cancellationToken)
	{
		if (site.Declaration is not VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables.Count: 1, Parent: FieldDeclarationSyntax fieldDeclaration } }
			|| site.Symbol is not IFieldSymbol field
			|| !DeclaredBindablePropertyFields.IsBindablePropertyType(field.Type)
			|| field.IsConst
			|| DeclaredBindablePropertyFields.HasExpectedShape(field)
			|| !DeclarationModifiers.IsStaticReadonlyFieldFixable(fieldDeclaration)
			|| DeclaredBindablePropertyFields.GetBlockingDiagnosticIgnoringShape(field.ContainingType, field, GetPropertyName(field), location: null, cancellationToken) is not null)
		{
			return null;
		}

		var fixedRoot = site.Root.ReplaceNode(fieldDeclaration, DeclarationModifiers.AddStaticReadonly(fieldDeclaration));
		return site.CreatePlan(string.Format(CultureInfo.CurrentCulture, CodeFixResources.MakeDeclaredFieldStaticReadonlyTitle, field.Name), fixedRoot);
	}

	static FixPlan? CreateUseGeneratedAccessorSignaturePlan(DeclaredMemberSite site, Diagnostic diagnostic)
	{
		if (site.Declaration is not MethodDeclarationSyntax { Body: null, ExpressionBody: null } method
			|| !method.Modifiers.Any(SyntaxKind.PartialKeyword)
			|| site.Symbol is not IMethodSymbol { PartialImplementationPart: null } accessor
			|| diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.ExpectedType) is not string expectedType
			|| method.ParameterList.Parameters.Count is not (1 or 2))
		{
			return null;
		}

		var fixedMethod = RewriteAccessorSignature(method, expectedType);
		return site.CreatePlan(string.Format(CultureInfo.CurrentCulture, CodeFixResources.UseGeneratedAccessorSignatureTitle, accessor.Name), site.Root.ReplaceNode(method, fixedMethod));
	}

	static MethodDeclarationSyntax RewriteAccessorSignature(MethodDeclarationSyntax method, string expectedType)
	{
		var isGetter = method.ParameterList.Parameters.Count is 1;
		var expectedTypeSyntax = ParseTypeName(expectedType).WithAdditionalAnnotations(Simplifier.Annotation);
		var returnType = isGetter ? expectedTypeSyntax : PredefinedType(Token(SyntaxKind.VoidKeyword));

		var parameters = method.ParameterList.Parameters;
		var fixedParameters = new List<ParameterSyntax>(parameters.Count);
		for (var index = 0; index < parameters.Count; index++)
		{
			var fixedParameter = parameters[index].WithModifiers(TokenList(parameters[index].Modifiers.Where(static modifier => modifier.IsKind(SyntaxKind.ThisKeyword))));
			if (!isGetter && index is 1 && fixedParameter.Type is TypeSyntax valueType)
			{
				fixedParameter = fixedParameter.WithType(expectedTypeSyntax.WithTriviaFrom(valueType));
			}
			else if (fixedParameter.Type is RefTypeSyntax refType)
			{
				fixedParameter = fixedParameter.WithType(refType.Type);
			}

			fixedParameters.Add(KeepLeadingTriviaOfFirstToken(parameters[index], fixedParameter));
		}

		var fixedReturnType = returnType.WithTriviaFrom(method.ReturnType);
		var fixedMethod = method
			.WithReturnType(fixedReturnType)
			.WithTypeParameterList(null)
			.WithConstraintClauses([])
			.WithParameterList(method.ParameterList.WithParameters(SeparatedList(fixedParameters, parameters.GetSeparators())));

		fixedMethod = RemoveTypeParameterTrivia(method, fixedMethod);
		return AddStaticBeforePartial(fixedMethod);
	}

	// Removing '<T>' and the 'where' clauses must not leave their whitespace behind, so the name and the parameter list take over the trivia that closed them.
	static MethodDeclarationSyntax RemoveTypeParameterTrivia(MethodDeclarationSyntax original, MethodDeclarationSyntax edited)
	{
		var identifier = edited.Identifier.WithTrailingTrivia(original.TypeParameterList is TypeParameterListSyntax typeParameters ? typeParameters.GetTrailingTrivia() : original.Identifier.TrailingTrivia);
		var withIdentifier = edited.WithIdentifier(identifier);
		if (original.ConstraintClauses.Count is 0)
		{
			return withIdentifier;
		}

		var lastClause = original.ConstraintClauses[original.ConstraintClauses.Count - 1];
		return withIdentifier.WithParameterList(withIdentifier.ParameterList.WithTrailingTrivia(lastClause.GetTrailingTrivia()));
	}

	static ParameterSyntax KeepLeadingTriviaOfFirstToken(ParameterSyntax original, ParameterSyntax edited) =>
		edited.GetFirstToken() == original.GetFirstToken() ? edited : edited.WithLeadingTrivia(original.GetLeadingTrivia());

	static MethodDeclarationSyntax AddStaticBeforePartial(MethodDeclarationSyntax method)
	{
		if (method.Modifiers.Any(SyntaxKind.StaticKeyword))
		{
			return method;
		}

		var partialIndex = method.Modifiers.IndexOf(SyntaxKind.PartialKeyword);
		var partialToken = method.Modifiers[partialIndex];
		var staticToken = Token(partialToken.LeadingTrivia, SyntaxKind.StaticKeyword, TriviaList(Space));
		var modifiers = method.Modifiers.Replace(partialToken, partialToken.WithLeadingTrivia(TriviaList())).Insert(partialIndex, staticToken);
		return method.WithModifiers(modifiers);
	}

	static FixPlan? CreateUseFactoryPlan(DeclaredMemberSite site, bool requireInitializer)
	{
		if (site.Declaration is not VariableDeclaratorSyntax declarator
			|| site.Symbol is not IFieldSymbol field
			|| !DeclaredBindablePropertyFields.HasExpectedShape(field)
			|| (declarator.Initializer is not null) != requireInitializer)
		{
			return null;
		}

		var factoryName = DeclaredBindablePropertyFields.GetFactoryName(field);
		var factoryCall = InvocationExpression(IdentifierName(factoryName));
		var fixedDeclarator = declarator.Initializer is EqualsValueClauseSyntax initializer
			? declarator.WithInitializer(initializer.WithValue(factoryCall.WithTriviaFrom(initializer.Value)))
			: declarator.WithInitializer(EqualsValueClause(Token(TriviaList(Space), SyntaxKind.EqualsToken, TriviaList(Space)), factoryCall));

		var title = string.Format(CultureInfo.CurrentCulture, CodeFixResources.UseGeneratedFactoryTitle, field.Name, factoryName);
		return site.CreatePlan(title, site.Root.ReplaceNode(declarator, fixedDeclarator));
	}

	static FixPlan? CreateRemoveInitializerPlan(DeclaredMemberSite site)
	{
		if (site.Declaration is not VariableDeclaratorSyntax { Initializer: EqualsValueClauseSyntax initializer } declarator
			|| site.Symbol is not IFieldSymbol field
			|| !DeclaredBindablePropertyFields.HasExpectedShape(field)
			|| DeclaredBindablePropertyFields.HasStaticConstructorWrittenByUser(field.ContainingType))
		{
			return null;
		}

		var fixedDeclarator = declarator.WithInitializer(null).WithIdentifier(declarator.Identifier.WithTrailingTrivia(initializer.GetTrailingTrivia()));
		return site.CreatePlan(string.Format(CultureInfo.CurrentCulture, CodeFixResources.RemoveDeclaredFieldInitializerTitle, field.Name), site.Root.ReplaceNode(declarator, fixedDeclarator));
	}

	// Removing the member is only safe when the generated factory takes its place, or nothing calls the member.
	static async Task<FixPlan?> CreateRemoveReservedFactoryMemberPlanAsync(DeclaredMemberSite site, CancellationToken cancellationToken)
	{
		if (GetRemovableMember(site) is not MemberDeclarationSyntax member
			|| site.Symbol.DeclaringSyntaxReferences.Length is not 1
			|| site.Symbol is IMethodSymbol { PartialImplementationPart: not null } or IMethodSymbol { PartialDefinitionPart: not null }
			|| site.Symbol.ContainingType is not INamedTypeSymbol host
			|| !site.Symbol.Name.StartsWith("Create", StringComparison.Ordinal))
		{
			return null;
		}

		var fieldName = site.Symbol.Name.Substring("Create".Length);
		var field = host.GetMembers(fieldName).OfType<IFieldSymbol>().FirstOrDefault(static candidate => !DeclaredBindablePropertyFields.IsDeclaredInGeneratorOutput(candidate));
		if (field is null || !await IsSafeToRemoveAsync(site, field, cancellationToken).ConfigureAwait(false))
		{
			return null;
		}

		var rootWithoutMember = site.Root.RemoveNode(member, SyntaxRemoveOptions.KeepNoTrivia);
		return rootWithoutMember is null ? null : site.CreatePlan(string.Format(CultureInfo.CurrentCulture, CodeFixResources.RemoveReservedFactoryMemberTitle, site.Symbol.Name), rootWithoutMember);
	}

	static MemberDeclarationSyntax? GetRemovableMember(DeclaredMemberSite site) => site.Declaration switch
	{
		MethodDeclarationSyntax method => method,
		PropertyDeclarationSyntax property => property,
		BaseTypeDeclarationSyntax type => type,
		VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables.Count: 1, Parent: BaseFieldDeclarationSyntax field } } => field,
		_ => null
	};

	static async Task<bool> IsSafeToRemoveAsync(DeclaredMemberSite site, IFieldSymbol field, CancellationToken cancellationToken)
	{
		if (DeclaredBindablePropertyFields.IsInitialized(field, cancellationToken))
		{
			return !DeclaredBindablePropertyFields.HasInitializerOtherThanFactoryCall(field, cancellationToken);
		}

		if (DeclaredBindablePropertyFields.HasStaticConstructorWrittenByUser(field.ContainingType))
		{
			return false;
		}

		var references = await SymbolFinder.FindReferencesAsync(site.Symbol, site.Solution, cancellationToken).ConfigureAwait(false);
		return references.All(static reference => reference.Locations.Count() is 0);
	}

	static async Task<FixPlan?> CreateIgnoredSettingPlanAsync(DeclaredMemberSite site, Diagnostic diagnostic, bool shouldMoveSetting, CancellationToken cancellationToken)
	{
		if (diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.SettingName) is not string settingName
			|| diagnostic.Location.SourceTree is not SyntaxTree attributeTree
			|| site.Solution.GetDocument(attributeTree) is not Document attributeDocument
			|| await attributeDocument.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not SyntaxNode attributeRoot
			|| await attributeDocument.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not SemanticModel attributeSemanticModel
			|| attributeRoot.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<AttributeSyntax>() is not AttributeSyntax attribute
			|| !AttributeEditing.TryRemoveNamedArgument(attribute, settingName, out var attributeWithoutSetting))
		{
			return null;
		}

		if (!shouldMoveSetting)
		{
			var removalTitle = string.Format(CultureInfo.CurrentCulture, CodeFixResources.RemoveIgnoredAttributeSettingTitle, settingName);
			return new FixPlan(removalTitle, site.Solution.WithDocumentSyntaxRoot(attributeDocument.Id, attributeRoot.ReplaceNode(attribute, attributeWithoutSetting)));
		}

		if (!TryCreateDeclarationWithSetting(site, attribute, attributeSemanticModel, settingName, cancellationToken, out var memberDeclaration, out var declarationWithSetting))
		{
			return null;
		}

		var moveTitle = string.Format(CultureInfo.CurrentCulture, CodeFixResources.MoveAttributeSettingToDeclarationTitle, settingName, site.Symbol.Name);
		return new FixPlan(moveTitle, CreateSolutionWithMovedSetting(site, attributeDocument, attributeRoot, attribute, attributeWithoutSetting, memberDeclaration, declarationWithSetting));
	}

	static Solution CreateSolutionWithMovedSetting(DeclaredMemberSite site, Document attributeDocument, SyntaxNode attributeRoot, AttributeSyntax attribute, AttributeSyntax attributeWithoutSetting, MemberDeclarationSyntax memberDeclaration, MemberDeclarationSyntax declarationWithSetting)
	{
		if (attributeDocument.Id == site.Document.Id)
		{
			var editedRoot = attributeRoot.ReplaceNodes<SyntaxNode, SyntaxNode>([attribute, memberDeclaration], (original, _) => original == attribute ? attributeWithoutSetting : declarationWithSetting);
			return site.Solution.WithDocumentSyntaxRoot(attributeDocument.Id, editedRoot);
		}

		return site.Solution
			.WithDocumentSyntaxRoot(attributeDocument.Id, attributeRoot.ReplaceNode(attribute, attributeWithoutSetting))
			.WithDocumentSyntaxRoot(site.Document.Id, site.Root.ReplaceNode(memberDeclaration, declarationWithSetting));
	}

	static MemberDeclarationSyntax? GetMemberDeclarationToEdit(DeclaredMemberSite site) => site.Declaration switch
	{
		MethodDeclarationSyntax method => method,
		VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables.Count: 1, Parent: FieldDeclarationSyntax field } } => field,
		_ => null
	};

	static bool TryCreateDeclarationWithSetting(DeclaredMemberSite site, AttributeSyntax attribute, SemanticModel attributeSemanticModel, string settingName, CancellationToken cancellationToken, out MemberDeclarationSyntax memberDeclaration, out MemberDeclarationSyntax declarationWithSetting)
	{
		memberDeclaration = null!;
		declarationWithSetting = null!;
		var editableDeclaration = GetMemberDeclarationToEdit(site);
		var argument = attribute.ArgumentList?.Arguments.FirstOrDefault(argument => string.Equals(argument.NameEquals?.Name.Identifier.ValueText, settingName, StringComparison.Ordinal));
		if (editableDeclaration is null || argument is null)
		{
			return false;
		}

		memberDeclaration = editableDeclaration;

		if (settingName.EndsWith("Accessibility", StringComparison.Ordinal))
		{
			return TryCreateDeclarationWithAccessibility(site, memberDeclaration, argument, attributeSemanticModel, cancellationToken, out declarationWithSetting);
		}

		return settingName.EndsWith("XmlDocumentation", StringComparison.Ordinal)
			&& TryCreateDeclarationWithDocumentation(memberDeclaration, argument, attributeSemanticModel, cancellationToken, out declarationWithSetting);
	}

	static bool TryCreateDeclarationWithAccessibility(DeclaredMemberSite site, MemberDeclarationSyntax memberDeclaration, AttributeArgumentSyntax argument, SemanticModel attributeSemanticModel, CancellationToken cancellationToken, out MemberDeclarationSyntax declarationWithAccessibility)
	{
		declarationWithAccessibility = null!;
		if (attributeSemanticModel.GetConstantValue(argument.Expression, cancellationToken).Value is not int modifierValue
			|| AttachedBindablePropertyRules.IsNoneAccessModifier(modifierValue)
			|| (site.Symbol.ContainingType.IsStatic && AttachedBindablePropertyRules.IsProtectedFamily(modifierValue)))
		{
			return false;
		}

		declarationWithAccessibility = DeclarationModifiers.SetAccessibility(memberDeclaration, AttachedBindablePropertyRules.GetAccessibility(modifierValue));
		return true;
	}

	static bool TryCreateDeclarationWithDocumentation(MemberDeclarationSyntax memberDeclaration, AttributeArgumentSyntax argument, SemanticModel attributeSemanticModel, CancellationToken cancellationToken, out MemberDeclarationSyntax declarationWithDocumentation)
	{
		declarationWithDocumentation = null!;
		var leadingTrivia = memberDeclaration.GetLeadingTrivia();
		if (argument.Expression is not LiteralExpressionSyntax literal
			|| !literal.IsKind(SyntaxKind.StringLiteralExpression)
			|| leadingTrivia.Any(static trivia => trivia.Kind() is SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia)
			|| !TryGetDocumentationLines(literal.Token.ValueText, out var documentationLines))
		{
			return false;
		}

		var indentation = leadingTrivia.Count > 0 && leadingTrivia[leadingTrivia.Count - 1].IsKind(SyntaxKind.WhitespaceTrivia) ? leadingTrivia[leadingTrivia.Count - 1].ToString() : string.Empty;
		var endOfLine = FindEndOfLine(memberDeclaration);
		var documentationText = string.Concat(documentationLines.Select(line => indentation + line + endOfLine));
		var triviaBeforeIndentation = indentation.Length > 0 ? leadingTrivia.Take(leadingTrivia.Count - 1) : leadingTrivia;
		var newLeadingTrivia = TriviaList(triviaBeforeIndentation).AddRange(ParseLeadingTrivia(documentationText)).AddRange(indentation.Length > 0 ? TriviaList(Whitespace(indentation)) : TriviaList());
		declarationWithDocumentation = memberDeclaration.WithLeadingTrivia(newLeadingTrivia);
		return true;
	}

	// A line that is not already a '///' comment would be an attribute list, a directive or a block comment, which the generator copies in other ways, so no edit here can repeat them exactly.
	static bool TryGetDocumentationLines(string documentation, out List<string> documentationLines)
	{
		documentationLines = [];
		if (XmlDocumentationLines.FindAttributeLists(documentation).Count > 0 || XmlDocumentationLines.Prefix(documentation, static attributeList => attributeList) is not string prefixedDocumentation)
		{
			return false;
		}

		foreach (var line in prefixedDocumentation.Split('\n'))
		{
			var trimmedLine = line.Trim();
			if (trimmedLine.Length is 0)
			{
				continue;
			}

			if (!trimmedLine.StartsWith("///", StringComparison.Ordinal))
			{
				return false;
			}

			documentationLines.Add(trimmedLine);
		}

		return documentationLines.Count > 0;
	}

	static string FindEndOfLine(SyntaxNode node)
	{
		var endOfLine = node.SyntaxTree.GetRoot().DescendantTrivia().FirstOrDefault(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia));
		return endOfLine.IsKind(SyntaxKind.EndOfLineTrivia) ? endOfLine.ToString() : "\n";
	}

	static string GetPropertyName(IFieldSymbol field) =>
		field.Name.EndsWith("Property", StringComparison.Ordinal) ? field.Name.Substring(0, field.Name.Length - "Property".Length) : field.Name;

	sealed class DeclaredMemberSite(Solution solution, Document document, SyntaxNode root, SyntaxNode declaration, ISymbol symbol)
	{
		public Solution Solution { get; } = solution;

		public Document Document { get; } = document;

		public SyntaxNode Root { get; } = root;

		public SyntaxNode Declaration { get; } = declaration;

		public ISymbol Symbol { get; } = symbol;

		public FixPlan CreatePlan(string title, SyntaxNode fixedRoot) => new(title, Solution.WithDocumentSyntaxRoot(Document.Id, fixedRoot));
	}

	sealed class FixPlan(string title, Solution fixedSolution)
	{
		public string Title { get; } = title;

		public Solution FixedSolution { get; } = fixedSolution;
	}
}