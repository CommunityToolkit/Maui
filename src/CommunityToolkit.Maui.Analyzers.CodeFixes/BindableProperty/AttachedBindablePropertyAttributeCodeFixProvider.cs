using System.Collections.Immutable;
using System.Composition;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using CommunityToolkit.Maui.SourceGenerators;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Simplification;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(AttachedBindablePropertyAttributeCodeFixProvider)), Shared]
public sealed class AttachedBindablePropertyAttributeCodeFixProvider : CodeFixProvider
{
	const string accessModifierMetadataName = "CommunityToolkit.Maui.AccessModifier";
	const int protectedInternalValue = 2;

	public override ImmutableArray<string> FixableDiagnosticIds { get; } =
	[
		BindablePropertyGeneratorDiagnostics.InvalidAttachedPropertyName.Id,
		BindablePropertyGeneratorDiagnostics.InvalidAttachedPropertyAccessibility.Id,
		BindablePropertyGeneratorDiagnostics.ProtectedAccessibilityOnStaticHost.Id,
		BindablePropertyGeneratorDiagnostics.DuplicateAttachedPropertyName.Id,
		BindablePropertyGeneratorDiagnostics.NonPartialAttachedPropertyRecordHost.Id,
		BindablePropertyGeneratorDiagnostics.AttachedPropertyTypeLessAccessibleThanAccessor.Id,
		BindablePropertyGeneratorDiagnostics.DocumentationIgnoredBecauseAccessorIsNone.Id,
	];

	public override FixAllProvider GetFixAllProvider() =>
		new AttachedAttributeFixAllProvider(SyntaxEditorFixAllProvider.Create(ApplyFix, SimplifyAccessModifierNamesAsync));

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
			foreach (var equivalenceKey in GetEquivalenceKeys(diagnostic.Id))
			{
				if (equivalenceKey is BindablePropertyEquivalenceKeys.MakeAttachedPropertyTypePublic)
				{
					await RegisterMakeTypePublicAsync(context, diagnostic, equivalenceKey).ConfigureAwait(false);
					continue;
				}

				if (!IsFixApplicable(equivalenceKey, diagnostic, root, semanticModel, context.CancellationToken))
				{
					continue;
				}

				context.RegisterCodeFix(
					CodeAction.Create(
						GetTitle(equivalenceKey, diagnostic, root, semanticModel, context.CancellationToken),
						cancellationToken => SyntaxEditorFixAllProvider.EditDocumentAsync(context.Document, [diagnostic], equivalenceKey, ApplyFix, cancellationToken, SimplifyAccessModifierNamesAsync),
						equivalenceKey),
					diagnostic);
			}
		}
	}

	static string[] GetEquivalenceKeys(string diagnosticId) => diagnosticId switch
	{
		"MCTSG008" => [BindablePropertyEquivalenceKeys.CapitalizeAttachedPropertyName],
		"MCTSG009" => [BindablePropertyEquivalenceKeys.RemoveInvalidAccessibilitySetting],
		"MCTSG013" => [BindablePropertyEquivalenceKeys.UseEquivalentAccessibilityOnStaticHost],
		"MCTSG014" => [BindablePropertyEquivalenceKeys.RemoveDuplicateAttachedProperty],
		"MCTSG026" => [BindablePropertyEquivalenceKeys.AddPartialToRecordHost],
		"MCTSG036" => [BindablePropertyEquivalenceKeys.LowerAccessorAccessibility, BindablePropertyEquivalenceKeys.MakeAttachedPropertyTypePublic],
		"MCTSG042" => [BindablePropertyEquivalenceKeys.RemoveDocumentationOfAccessorThatIsNotGenerated],
		_ => []
	};

	static string GetTitle(string equivalenceKey, Diagnostic diagnostic, SyntaxNode root, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		var attribute = FindAttribute(root, diagnostic);
		return equivalenceKey switch
		{
			BindablePropertyEquivalenceKeys.CapitalizeAttachedPropertyName when attribute is not null && TryGetCapitalizedName(attribute, semanticModel, cancellationToken, out var capitalizedName) =>
				string.Format(CultureInfo.CurrentCulture, CodeFixResources.CapitalizeAttachedPropertyNameTitle, capitalizedName),
			BindablePropertyEquivalenceKeys.RemoveInvalidAccessibilitySetting =>
				string.Format(CultureInfo.CurrentCulture, CodeFixResources.RemoveInvalidAttachedPropertySettingTitle, diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.ArgumentName)),
			BindablePropertyEquivalenceKeys.RemoveDocumentationOfAccessorThatIsNotGenerated =>
				string.Format(CultureInfo.CurrentCulture, CodeFixResources.RemoveIgnoredAttributeSettingTitle, diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.ArgumentName)),
			BindablePropertyEquivalenceKeys.UseEquivalentAccessibilityOnStaticHost => CodeFixResources.UseEquivalentStaticHostAccessibilityTitle,
			BindablePropertyEquivalenceKeys.RemoveDuplicateAttachedProperty =>
				string.Format(CultureInfo.CurrentCulture, CodeFixResources.RemoveDuplicateAttachedPropertyTitle, attribute is null ? null : GetPropertyName(attribute, semanticModel, cancellationToken)),
			BindablePropertyEquivalenceKeys.AddPartialToRecordHost =>
				string.Format(CultureInfo.CurrentCulture, CodeFixResources.MakeAttachedPropertyRecordHostPartialTitle, FindRecord(root, diagnostic)?.Identifier.ValueText),
			BindablePropertyEquivalenceKeys.LowerAccessorAccessibility =>
				string.Format(CultureInfo.CurrentCulture, CodeFixResources.LowerAttachedAccessorAccessibilityTitle, string.Join(" and ", GetSettingNames(diagnostic)), diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.SuggestedAccessModifier)),
			_ => "{0}"
		};
	}

	static AttributeSyntax? FindAttribute(SyntaxNode root, Diagnostic diagnostic) =>
		root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<AttributeSyntax>();

	static RecordDeclarationSyntax? FindRecord(SyntaxNode root, Diagnostic diagnostic) =>
		root.FindToken(diagnostic.Location.SourceSpan.Start).Parent as RecordDeclarationSyntax;

	static string[] GetSettingNames(Diagnostic diagnostic) =>
		diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.SettingNames)?.Split(DiagnosticPropertyNames.SettingNameSeparator) ?? [];

	static bool IsFixApplicable(string equivalenceKey, Diagnostic diagnostic, SyntaxNode root, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		if (equivalenceKey is BindablePropertyEquivalenceKeys.AddPartialToRecordHost)
		{
			return FindRecord(root, diagnostic) is RecordDeclarationSyntax record && IsAnyDeclarationOutwardNonPartial(record);
		}

		if (FindAttribute(root, diagnostic) is not AttributeSyntax attribute)
		{
			return false;
		}

		return equivalenceKey switch
		{
			BindablePropertyEquivalenceKeys.CapitalizeAttachedPropertyName => TryGetCapitalizedName(attribute, semanticModel, cancellationToken, out _),
			BindablePropertyEquivalenceKeys.RemoveInvalidAccessibilitySetting or BindablePropertyEquivalenceKeys.RemoveDocumentationOfAccessorThatIsNotGenerated => FindNamedArgument(attribute, diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.ArgumentName)) is not null,
			BindablePropertyEquivalenceKeys.UseEquivalentAccessibilityOnStaticHost => GetProtectedFamilyReplacements(attribute, semanticModel, cancellationToken).Count > 0,
			BindablePropertyEquivalenceKeys.RemoveDuplicateAttachedProperty => FindEarlierEquivalentAttribute(attribute, semanticModel, cancellationToken) is not null,
			BindablePropertyEquivalenceKeys.LowerAccessorAccessibility => GetSettingNames(diagnostic).Length > 0 && diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.SuggestedAccessModifier) is string,
			_ => false
		};
	}

	static bool IsAnyDeclarationOutwardNonPartial(TypeDeclarationSyntax type) =>
		type.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().Any(static declaration => !declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

	static void ApplyFix(DocumentFixSession session, Diagnostic diagnostic)
	{
		if (!BindablePropertyEquivalenceKeys.IsKeyOfDiagnostic(session.EquivalenceKey, diagnostic.Id)
			|| !IsFixApplicable(session.EquivalenceKey, diagnostic, session.OriginalRoot, session.SemanticModel, session.CancellationToken))
		{
			return;
		}

		if (session.EquivalenceKey is BindablePropertyEquivalenceKeys.AddPartialToRecordHost)
		{
			if (FindRecord(session.OriginalRoot, diagnostic) is RecordDeclarationSyntax record)
			{
				session.AddPartialIfMissing(record);
				session.AddPartialToContainingTypes(record);
			}

			return;
		}

		if (FindAttribute(session.OriginalRoot, diagnostic) is not AttributeSyntax attribute)
		{
			return;
		}

		switch (session.EquivalenceKey)
		{
			case BindablePropertyEquivalenceKeys.CapitalizeAttachedPropertyName:
				CapitalizeName(session, attribute);
				break;

			case BindablePropertyEquivalenceKeys.RemoveInvalidAccessibilitySetting:
			case BindablePropertyEquivalenceKeys.RemoveDocumentationOfAccessorThatIsNotGenerated:
				RemoveSetting(session, attribute, diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.ArgumentName));
				break;

			case BindablePropertyEquivalenceKeys.UseEquivalentAccessibilityOnStaticHost:
				ReplaceProtectedFamilySettings(session, attribute);
				break;

			case BindablePropertyEquivalenceKeys.RemoveDuplicateAttachedProperty:
				RemoveDuplicate(session, attribute);
				break;

			case BindablePropertyEquivalenceKeys.LowerAccessorAccessibility:
				SetAccessibilitySettings(session, attribute, GetSettingNames(diagnostic), diagnostic.Properties.GetValueOrDefault(DiagnosticPropertyNames.SuggestedAccessModifier));
				break;
		}
	}

	static AttributeArgumentSyntax? FindNamedArgument(AttributeSyntax attribute, string? argumentName) =>
		argumentName is null ? null : attribute.ArgumentList?.Arguments.FirstOrDefault(argument => string.Equals(argument.NameEquals?.Name.Identifier.ValueText, argumentName, StringComparison.Ordinal));

	static AttributeArgumentSyntax? FindNameArgument(AttributeSyntax attribute) =>
		attribute.ArgumentList?.Arguments.FirstOrDefault(static argument => argument.NameEquals is null);

	static string? GetPropertyName(AttributeSyntax attribute, SemanticModel semanticModel, CancellationToken cancellationToken) =>
		FindNameArgument(attribute) is AttributeArgumentSyntax nameArgument ? semanticModel.GetConstantValue(nameArgument.Expression, cancellationToken).Value as string : null;

	// An uppercase first letter is only a fix for a literal that C# can read back as a name, and only when no other member would then use that name.
	static bool TryGetCapitalizedName(AttributeSyntax attribute, SemanticModel semanticModel, CancellationToken cancellationToken, [NotNullWhen(true)] out string? capitalizedName)
	{
		capitalizedName = null;
		if (FindNameArgument(attribute)?.Expression is not LiteralExpressionSyntax literal || !literal.IsKind(SyntaxKind.StringLiteralExpression))
		{
			return false;
		}

		var name = literal.Token.ValueText;
		if (name.Length is 0 || !char.IsLower(name[0]))
		{
			return false;
		}

		var candidate = char.ToUpperInvariant(name[0]) + name.Substring(1);
		if (!AttachedBindablePropertyRules.IsValidAttachedPropertyName(candidate) || FindHost(attribute, semanticModel, cancellationToken) is not INamedTypeSymbol host)
		{
			return false;
		}

		var isNameTaken = GetAttachedAttributes(host).Any(other => other.ConstructorArguments.Length > 0 && string.Equals(other.ConstructorArguments[0].Value as string, candidate, StringComparison.Ordinal))
			|| AttachedBindablePropertyRules.IsNameOfBindablePropertyOfHost(host, candidate);
		if (isNameTaken)
		{
			return false;
		}

		capitalizedName = candidate;
		return true;
	}

	static void CapitalizeName(DocumentFixSession session, AttributeSyntax attribute)
	{
		if (!TryGetCapitalizedName(attribute, session.SemanticModel, session.CancellationToken, out var capitalizedName) || FindNameArgument(attribute) is not AttributeArgumentSyntax nameArgument)
		{
			return;
		}

		session.Editor.ReplaceNode(nameArgument.Expression, (node, _) => LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(capitalizedName)).WithTriviaFrom(node));
	}

	static void RemoveSetting(DocumentFixSession session, AttributeSyntax attribute, string? argumentName)
	{
		if (argumentName is null)
		{
			return;
		}

		session.Editor.ReplaceNode(attribute, (node, _) => AttributeEditing.TryRemoveNamedArgument((AttributeSyntax)node, argumentName, out var editedAttribute) ? editedAttribute : node);
	}

	static Dictionary<string, string> GetProtectedFamilyReplacements(AttributeSyntax attribute, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var settingName in AttachedBindablePropertyRules.AccessibilityArgumentNames)
		{
			if (FindNamedArgument(attribute, settingName) is AttributeArgumentSyntax argument
				&& semanticModel.GetConstantValue(argument.Expression, cancellationToken).Value is int modifierValue
				&& AttachedBindablePropertyRules.IsProtectedFamily(modifierValue))
			{
				replacements[settingName] = modifierValue is protectedInternalValue ? "Internal" : "Private";
			}
		}

		return replacements;
	}

	static void ReplaceProtectedFamilySettings(DocumentFixSession session, AttributeSyntax attribute)
	{
		var replacements = GetProtectedFamilyReplacements(attribute, session.SemanticModel, session.CancellationToken);
		session.Editor.ReplaceNode(attribute, (node, _) =>
		{
			var editedAttribute = (AttributeSyntax)node;
			foreach (var replacement in replacements)
			{
				editedAttribute = AttributeEditing.SetNamedArgument(editedAttribute, replacement.Key, CreateAccessModifierValue(replacement.Value));
			}

			return editedAttribute;
		});
	}

	static void SetAccessibilitySettings(DocumentFixSession session, AttributeSyntax attribute, string[] settingNames, string? accessModifierName)
	{
		if (accessModifierName is null)
		{
			return;
		}

		session.Editor.ReplaceNode(attribute, (node, _) =>
		{
			var editedAttribute = (AttributeSyntax)node;
			foreach (var settingName in settingNames)
			{
				editedAttribute = AttributeEditing.SetNamedArgument(editedAttribute, settingName, CreateAccessModifierValue(accessModifierName));
			}

			return editedAttribute;
		});
	}

	// The qualified name is reduced to 'AccessModifier' only when the file already imports the namespace, so the fix never adds a using directive.
	static ExpressionSyntax CreateAccessModifierValue(string accessModifierName) =>
		ParseExpression($"{accessModifierMetadataName}.{accessModifierName}").WithAdditionalAnnotations(Simplifier.Annotation);

	static async Task<Document> SimplifyAccessModifierNamesAsync(Document document, CancellationToken cancellationToken) =>
		await Simplifier.ReduceAsync(document, Simplifier.Annotation, cancellationToken: cancellationToken).ConfigureAwait(false);

	static INamedTypeSymbol? FindHost(AttributeSyntax attribute, SemanticModel semanticModel, CancellationToken cancellationToken) => attribute.Parent?.Parent switch
	{
		TypeDeclarationSyntax typeDeclaration => semanticModel.GetDeclaredSymbol(typeDeclaration, cancellationToken),
		ConstructorDeclarationSyntax constructorDeclaration => semanticModel.GetDeclaredSymbol(constructorDeclaration, cancellationToken)?.ContainingType,
		_ => null
	};

	static IEnumerable<AttributeData> GetAttachedAttributes(INamedTypeSymbol host) =>
		host.GetAttributes().Concat(host.Constructors.SelectMany(static constructor => constructor.GetAttributes()))
			.Where(static attributeData => SymbolMatching.IsAttribute(attributeData, SymbolMatching.AttachedBindablePropertyAttributeMetadataName));

	// The analyzer reports the attribute that comes later by file path and then position, so the kept one is the earlier of an equal pair.
	static AttributeSyntax? FindEarlierEquivalentAttribute(AttributeSyntax attribute, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		if (FindHost(attribute, semanticModel, cancellationToken) is not INamedTypeSymbol host || GetPropertyName(attribute, semanticModel, cancellationToken) is not string propertyName)
		{
			return null;
		}

		foreach (var other in GetAttachedAttributes(host))
		{
			if (!string.Equals(other.ConstructorArguments.FirstOrDefault().Value as string, propertyName, StringComparison.Ordinal)
				|| other.ApplicationSyntaxReference is not SyntaxReference reference
				|| reference.GetSyntax(cancellationToken) is not AttributeSyntax otherAttribute
				|| otherAttribute == attribute
				|| !IsDeclaredBefore(reference, attribute)
				|| !AreEquivalent(otherAttribute, attribute, topLevel: false))
			{
				continue;
			}

			return otherAttribute;
		}

		return null;
	}

	static bool IsDeclaredBefore(SyntaxReference otherReference, AttributeSyntax attribute)
	{
		var pathComparison = string.CompareOrdinal(otherReference.SyntaxTree.FilePath, attribute.SyntaxTree.FilePath);
		return pathComparison < 0 || (pathComparison is 0 && otherReference.Span.Start < attribute.SpanStart);
	}

	static void RemoveDuplicate(DocumentFixSession session, AttributeSyntax attribute)
	{
		if (attribute.Parent?.Parent is not MemberDeclarationSyntax member)
		{
			return;
		}

		session.Editor.ReplaceNode(member, (node, _) => RemoveLastEquivalentAttribute((MemberDeclarationSyntax)node, attribute));
	}

	// Earlier edits of the same member shift the positions, so the duplicate is found again by its text; removing the last equal one keeps the first.
	static MemberDeclarationSyntax RemoveLastEquivalentAttribute(MemberDeclarationSyntax member, AttributeSyntax duplicate)
	{
		for (var listIndex = member.AttributeLists.Count - 1; listIndex >= 0; listIndex--)
		{
			var attributes = member.AttributeLists[listIndex].Attributes;
			for (var attributeIndex = attributes.Count - 1; attributeIndex >= 0; attributeIndex--)
			{
				if (AreEquivalent(attributes[attributeIndex], duplicate, topLevel: false))
				{
					return AttributeEditing.RemoveAttribute(member, listIndex, attributeIndex);
				}
			}
		}

		return member;
	}

	static async Task RegisterMakeTypePublicAsync(CodeFixContext context, Diagnostic diagnostic, string equivalenceKey)
	{
		if (diagnostic.AdditionalLocations.FirstOrDefault() is not Location typeLocation
			|| typeLocation.SourceTree is not SyntaxTree typeTree
			|| context.Document.Project.Solution.GetDocument(typeTree) is not Document typeDocument
			|| await typeDocument.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false) is not SyntaxNode typeRoot
			|| await typeDocument.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false) is not SemanticModel typeSemanticModel
			|| FindTypeDeclaration(typeRoot, typeLocation) is not MemberDeclarationSyntax typeDeclaration
			|| typeSemanticModel.GetDeclaredSymbol(typeDeclaration, context.CancellationToken) is not INamedTypeSymbol typeSymbol
			|| await GetAttachedPropertyTypeAsync(context, diagnostic).ConfigureAwait(false) is not ITypeSymbol attachedPropertyType
			|| !PublicTypeExposure.CanBeMadePublicForAttachedProperty(typeSymbol, attachedPropertyType))
		{
			return;
		}

		var typeSpan = typeDeclaration.Span;
		context.RegisterCodeFix(
			CodeAction.Create(
				string.Format(CultureInfo.CurrentCulture, CodeFixResources.MakeAttachedPropertyTypePublicTitle, typeSymbol.Name),
				cancellationToken => MakeTypePublicAsync(typeDocument, typeSpan, cancellationToken),
				equivalenceKey),
			diagnostic);
	}

	static async Task<ITypeSymbol?> GetAttachedPropertyTypeAsync(CodeFixContext context, Diagnostic diagnostic)
	{
		var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
		var semanticModel = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
		return root is null || semanticModel is null ? null : PublicTypeExposure.FindAttachedPropertyType(root, semanticModel, diagnostic, context.CancellationToken);
	}

	static MemberDeclarationSyntax? FindTypeDeclaration(SyntaxNode root, Location typeLocation) => root.FindToken(typeLocation.SourceSpan.Start).Parent switch
	{
		BaseTypeDeclarationSyntax typeDeclaration => typeDeclaration,
		DelegateDeclarationSyntax delegateDeclaration => delegateDeclaration,
		_ => null
	};

	static async Task<Solution> MakeTypePublicAsync(Document typeDocument, Microsoft.CodeAnalysis.Text.TextSpan typeSpan, CancellationToken cancellationToken)
	{
		var root = await typeDocument.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
		if (root?.FindNode(typeSpan) is not MemberDeclarationSyntax typeDeclaration)
		{
			return typeDocument.Project.Solution;
		}

		var editedRoot = root.ReplaceNode(typeDeclaration, DeclarationModifiers.SetAccessibility(typeDeclaration, Accessibility.Public));
		return typeDocument.WithSyntaxRoot(editedRoot).Project.Solution;
	}
}