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
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Simplification;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Fixes MCTSG037 for a view model that uses the MVVM Toolkit by replacing [BindableProperty] with its [ObservableProperty].
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ObservablePropertyCodeFixProvider)), Shared]
public sealed class ObservablePropertyCodeFixProvider : CodeFixProvider
{
	const string mvvmNamespace = "CommunityToolkit.Mvvm.ComponentModel";
	const string observablePropertyMetadataName = mvvmNamespace + ".ObservablePropertyAttribute";
	const string observableObjectMetadataName = mvvmNamespace + ".ObservableObject";
	const string observableObjectAttributeMetadataName = mvvmNamespace + ".ObservableObjectAttribute";
	const string notifyPropertyChangedAttributeMetadataName = mvvmNamespace + ".INotifyPropertyChangedAttribute";
	const AttributeTargets propertyAttributeTarget = AttributeTargets.Property;

	static readonly SyntaxAnnotation observablePropertyNameAnnotation = new("MCTSG037:ObservablePropertyName");

	public override ImmutableArray<string> FixableDiagnosticIds { get; } = [BindablePropertyGeneratorDiagnostics.BindablePropertyHostIsNotBindableObject.Id];

	public override FixAllProvider GetFixAllProvider() => SyntaxEditorFixAllProvider.Create(ApplyFix, AddImportAndSimplifyNamesAsync);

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
			if (FindProperty(root, diagnostic) is not PropertyDeclarationSyntax property || !IsFixApplicable(property, semanticModel, context.CancellationToken))
			{
				continue;
			}

			var title = string.Format(CultureInfo.CurrentCulture, CodeFixResources.UseObservablePropertyTitle, property.Identifier.ValueText);
			context.RegisterCodeFix(
				CodeAction.Create(
					title,
					cancellationToken => SyntaxEditorFixAllProvider.EditDocumentAsync(context.Document, [diagnostic], BindablePropertyEquivalenceKeys.UseObservableProperty, ApplyFix, cancellationToken, AddImportAndSimplifyNamesAsync),
					BindablePropertyEquivalenceKeys.UseObservableProperty),
				diagnostic);
		}
	}

	static PropertyDeclarationSyntax? FindProperty(SyntaxNode root, Diagnostic diagnostic) =>
		root.FindToken(diagnostic.Location.SourceSpan.Start).Parent as PropertyDeclarationSyntax;

	static void ApplyFix(DocumentFixSession session, Diagnostic diagnostic)
	{
		if (!BindablePropertyEquivalenceKeys.IsKeyOfDiagnostic(session.EquivalenceKey, diagnostic.Id)
			|| FindProperty(session.OriginalRoot, diagnostic) is not PropertyDeclarationSyntax property
			|| !IsFixApplicable(property, session.SemanticModel, session.CancellationToken)
			|| FindBindablePropertyAttribute(property, session.SemanticModel, session.CancellationToken) is not AttributeSyntax attribute)
		{
			return;
		}

		session.Editor.ReplaceNode(attribute, static (node, _) => ReplaceName((AttributeSyntax)node));
	}

	static AttributeSyntax ReplaceName(AttributeSyntax attribute)
	{
		var observablePropertyName = ParseName($"{mvvmNamespace}.ObservableProperty")
			.WithTriviaFrom(attribute.Name)
			.WithAdditionalAnnotations(observablePropertyNameAnnotation, Simplifier.Annotation);
		return attribute.WithName(observablePropertyName);
	}

	// The code action does not run the Simplifier's import step itself for names that carry no symbol annotation, so the using directive is added here.
	static async Task<Document> AddImportAndSimplifyNamesAsync(Document document, CancellationToken cancellationToken)
	{
		var documentWithImport = await ImportAdder.AddImportsAsync(document, observablePropertyNameAnnotation, cancellationToken: cancellationToken).ConfigureAwait(false);
		return await Simplifier.ReduceAsync(documentWithImport, Simplifier.Annotation, cancellationToken: cancellationToken).ConfigureAwait(false);
	}

	static bool IsFixApplicable(PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		// [ObservableProperty] on a non-partial property is not a feature of the MVVM Toolkit, and it has no equivalent for the attribute's options.
		if (!property.Modifiers.Any(SyntaxKind.PartialKeyword)
			|| !IsPropertyShapeSupportedByObservableProperty(property)
			|| semanticModel.GetDeclaredSymbol(property, cancellationToken) is not IPropertySymbol propertySymbol
			|| FindBindablePropertyAttribute(property, semanticModel, cancellationToken) is not AttributeSyntax attribute
			|| attribute.ArgumentList?.Arguments.Count > 0)
		{
			return false;
		}

		return CanObservablePropertyBeAppliedToProperties(semanticModel.Compilation) && IsObservableObject(propertySymbol.ContainingType);
	}

	// The MVVM Toolkit generator needs a non-static partial property with a plain getter and a settable setter, on C# 14 or newer, and writes no implementing part otherwise.
	static bool IsPropertyShapeSupportedByObservableProperty(PropertyDeclarationSyntax property)
	{
		if (property.Modifiers.Any(SyntaxKind.StaticKeyword)
			|| property.AccessorList is not AccessorListSyntax accessorList
			|| accessorList.Accessors.Count != 2
			|| accessorList.Accessors.Any(static accessor => accessor.Body is not null || accessor.ExpressionBody is not null))
		{
			return false;
		}

		return accessorList.Accessors.Any(SyntaxKind.GetAccessorDeclaration)
			&& accessorList.Accessors.Any(SyntaxKind.SetAccessorDeclaration)
			&& BindablePropertyRules.IsCSharp14OrNewer(property.SyntaxTree);
	}

	// Before MVVM Toolkit 8.4 the attribute is for fields only.
	static bool CanObservablePropertyBeAppliedToProperties(Compilation compilation)
	{
		if (compilation.GetTypeByMetadataName(observablePropertyMetadataName) is not INamedTypeSymbol observablePropertyType)
		{
			return false;
		}

		var attributeUsage = observablePropertyType.GetAttributes().FirstOrDefault(static attribute => SymbolMatching.IsNamedType(attribute.AttributeClass, "System.AttributeUsageAttribute"));
		return attributeUsage?.ConstructorArguments.FirstOrDefault().Value is not int validTargets || ((AttributeTargets)validTargets & propertyAttributeTarget) is propertyAttributeTarget;
	}

	static bool IsObservableObject(INamedTypeSymbol host)
	{
		for (var current = host; current is not null; current = current.BaseType)
		{
			if (SymbolMatching.IsNamedType(current, observableObjectMetadataName)
				|| SymbolMatching.HasAttribute(current, observableObjectAttributeMetadataName)
				|| SymbolMatching.HasAttribute(current, notifyPropertyChangedAttributeMetadataName))
			{
				return true;
			}
		}

		return false;
	}

	static AttributeSyntax? FindBindablePropertyAttribute(PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken)
	{
		foreach (var attribute in property.AttributeLists.SelectMany(static list => list.Attributes))
		{
			if (semanticModel.GetSymbolInfo(attribute, cancellationToken).Symbol?.ContainingType is INamedTypeSymbol attributeType && SymbolMatching.IsNamedType(attributeType, SymbolMatching.BindablePropertyAttributeMetadataName))
			{
				return attribute;
			}
		}

		return null;
	}
}