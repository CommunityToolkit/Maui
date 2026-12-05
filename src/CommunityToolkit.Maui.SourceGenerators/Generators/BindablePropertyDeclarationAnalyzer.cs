using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace CommunityToolkit.Maui.SourceGenerators;

/// <summary>
/// Reports the declaration rules of [BindableProperty] and [AttachedBindableProperty] (every MCTSG005 to MCTSG043 rule except the callback rules, which <see cref="BindablePropertyCallbackAnalyzer"/> reports).
/// The generators skip the declarations these rules reject and report nothing themselves, so the diagnostics carry real source locations and honor #pragma, [SuppressMessage] and .editorconfig.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BindablePropertyDeclarationAnalyzer : DiagnosticAnalyzer
{
	static readonly ImmutableArray<DiagnosticDescriptor> supportedDiagnostics =
	[
		BindablePropertyGeneratorDiagnostics.UnsupportedPropertyAccessibility,
		BindablePropertyGeneratorDiagnostics.ExplicitInterfaceImplementation,
		BindablePropertyGeneratorDiagnostics.UnsupportedSetterAccessibility,
		BindablePropertyGeneratorDiagnostics.InvalidAttachedPropertyName,
		BindablePropertyGeneratorDiagnostics.InvalidAttachedPropertyAccessibility,
		BindablePropertyGeneratorDiagnostics.ProtectedAccessibilityOnStaticHost,
		BindablePropertyGeneratorDiagnostics.DuplicateAttachedPropertyName,
		BindablePropertyGeneratorDiagnostics.ReadOnlyKeyNameCollision,
		BindablePropertyGeneratorDiagnostics.InitializerRequiresCSharp14,
		BindablePropertyGeneratorDiagnostics.StaticBindableProperty,
		BindablePropertyGeneratorDiagnostics.NonPartialBindableProperty,
		BindablePropertyGeneratorDiagnostics.FileLocalAttachedPropertyHost,
		BindablePropertyGeneratorDiagnostics.SetOnlyBindableProperty,
		BindablePropertyGeneratorDiagnostics.BindablePropertyOnIndexer,
		BindablePropertyGeneratorDiagnostics.InitializerIgnoredBecauseCreatorIsSet,
		BindablePropertyGeneratorDiagnostics.NonPartialAttachedPropertyRecordHost,
		BindablePropertyGeneratorDiagnostics.OverrideHidesBaseBindableProperty,
		BindablePropertyGeneratorDiagnostics.FileLocalTypeInAttachedProperty,
		BindablePropertyGeneratorDiagnostics.FileLocalBindablePropertyHost,
		BindablePropertyGeneratorDiagnostics.DeclaredBindablePropertyFieldHasWrongShape,
		BindablePropertyGeneratorDiagnostics.DeclaredAttachedAccessorSignatureMismatch,
		BindablePropertyGeneratorDiagnostics.DeclaredBindablePropertyFieldInitializerIsNotTheFactory,
		BindablePropertyGeneratorDiagnostics.AttributeSettingIgnoredForDeclaredMember,
		BindablePropertyGeneratorDiagnostics.DeclaredFieldNeedsInitializerBecauseOfStaticConstructor,
		BindablePropertyGeneratorDiagnostics.AttachedPropertyNameUsedByBindableProperty,
		BindablePropertyGeneratorDiagnostics.AttachedPropertyTypeLessAccessibleThanAccessor,
		BindablePropertyGeneratorDiagnostics.BindablePropertyHostIsNotBindableObject,
		BindablePropertyGeneratorDiagnostics.BindablePropertyTypeCannotBeStoredAsObject,
		BindablePropertyGeneratorDiagnostics.DeclaredFactoryNameIsReserved,
		BindablePropertyGeneratorDiagnostics.DocumentationIgnoredBecauseAccessorIsNone,
		BindablePropertyGeneratorDiagnostics.DefaultValueIsSharedStaticInstance,
	];

	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => supportedDiagnostics;

	public override void Initialize(AnalysisContext context)
	{
		// A user file may look generated (*.g.cs, an auto-generated header) and still carry the attributes; the generators read it, so its diagnostics must not vanish.
		context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
		context.EnableConcurrentExecution();
		context.RegisterCompilationStartAction(static compilationContext =>
		{
			var compilation = compilationContext.Compilation;
			if (compilation.GetTypeByMetadataName(SymbolMatching.BindablePropertyAttributeMetadataName) is not null)
			{
				compilationContext.RegisterSyntaxNodeAction(AnalyzePropertyDeclaration, SyntaxKind.PropertyDeclaration);
				compilationContext.RegisterSyntaxNodeAction(AnalyzeIndexerDeclaration, SyntaxKind.IndexerDeclaration);
			}

			if (compilation.GetTypeByMetadataName(SymbolMatching.AttachedBindablePropertyAttributeMetadataName) is not null)
			{
				compilationContext.RegisterSyntaxNodeAction(AnalyzeAttachedHostDeclaration, SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration);
				compilationContext.RegisterSyntaxNodeAction(AnalyzeAttachedConstructorDeclaration, SyntaxKind.ConstructorDeclaration);
			}
		});
	}

	static void AnalyzePropertyDeclaration(SyntaxNodeAnalysisContext context)
	{
		var propertyDeclaration = (PropertyDeclarationSyntax)context.Node;
		if (propertyDeclaration.AttributeLists.Count is 0 || context.SemanticModel.GetDeclaredSymbol(propertyDeclaration, context.CancellationToken) is not IPropertySymbol propertySymbol)
		{
			return;
		}

		// A duplicated attribute is already a compiler error (CS0579); the generator uses the first one, so does this analyzer.
		var attributeData = GetAttributesOnDeclaration(propertySymbol.GetAttributes(), propertyDeclaration, SymbolMatching.BindablePropertyAttributeMetadataName).FirstOrDefault();
		if (attributeData is null)
		{
			return;
		}

		var blockingDiagnostic = BindablePropertyRules.GetBlockingDiagnostic(propertySymbol, propertyDeclaration, context.CancellationToken);
		if (blockingDiagnostic is not null)
		{
			context.ReportDiagnostic(blockingDiagnostic);
			return;
		}

		var overrideDiagnostic = BindablePropertyRules.GetOverrideHidesBaseDiagnostic(propertySymbol, propertyDeclaration);
		var hasCreatorNamed = attributeData.NamedArguments.Any(static argument => argument.Key is "DefaultValueCreatorMethodName");
		if (overrideDiagnostic is null && !hasCreatorNamed && propertyDeclaration.Initializer is null)
		{
			return;
		}

		// The generator emits nothing for a property whose callbacks cannot be generated, so these rules are only true when it does.
		var callbacks = CallbackMethodResolver.ResolveAll(context.SemanticModel, attributeData, propertySymbol.ContainingType.Name, fileLocalHost: null, needsExpressions: true, context.CancellationToken);
		if (!callbacks.CanBeGenerated)
		{
			return;
		}

		var creatorExpression = callbacks.GetExpression("DefaultValueCreatorMethodName");
		var isCreatorUsed = hasCreatorNamed && creatorExpression is not "null";
		if (isCreatorUsed && propertyDeclaration.Initializer is not null && BindablePropertyRules.GetInitializerIgnoredDiagnostic(propertySymbol, propertyDeclaration, attributeData) is Diagnostic initializerIgnoredDiagnostic)
		{
			context.ReportDiagnostic(initializerIgnoredDiagnostic);
		}

		if (overrideDiagnostic is not null)
		{
			context.ReportDiagnostic(overrideDiagnostic);
		}

		ReportSharedStaticDefaultValue(context, propertyDeclaration, propertySymbol.Name, attributeData, isCreatorUsed ? creatorExpression : null);
	}

	// An initializer is not used when a creator is set (MCTSG022), so only one of the two can hand every object the same instance.
	static void ReportSharedStaticDefaultValue(SyntaxNodeAnalysisContext context, PropertyDeclarationSyntax propertyDeclaration, string propertyName, AttributeData attributeData, string? creatorExpression)
	{
		if (creatorExpression is not null)
		{
			foreach (var diagnostic in SharedStaticDefaultValueRules.GetCreatorDiagnostics(context.SemanticModel, attributeData, propertyName, creatorExpression, context.CancellationToken))
			{
				context.ReportDiagnostic(diagnostic);
			}

			return;
		}

		if (SharedStaticDefaultValueRules.GetInitializerDiagnostic(context.SemanticModel, propertyDeclaration, propertyName, context.CancellationToken) is Diagnostic initializerDiagnostic)
		{
			context.ReportDiagnostic(initializerDiagnostic);
		}
	}

	static void AnalyzeIndexerDeclaration(SyntaxNodeAnalysisContext context)
	{
		var indexerDeclaration = (IndexerDeclarationSyntax)context.Node;
		if (indexerDeclaration.AttributeLists.Count is 0 || context.SemanticModel.GetDeclaredSymbol(indexerDeclaration, context.CancellationToken) is not IPropertySymbol indexerSymbol)
		{
			return;
		}

		if (GetAttributesOnDeclaration(indexerSymbol.GetAttributes(), indexerDeclaration, SymbolMatching.BindablePropertyAttributeMetadataName).Any() && BindablePropertyRules.GetIndexerDiagnostic(indexerSymbol, indexerDeclaration) is Diagnostic diagnostic)
		{
			context.ReportDiagnostic(diagnostic);
		}
	}

	static void AnalyzeAttachedHostDeclaration(SyntaxNodeAnalysisContext context)
	{
		var typeDeclaration = (TypeDeclarationSyntax)context.Node;
		if (typeDeclaration.AttributeLists.Count is 0 || context.SemanticModel.GetDeclaredSymbol(typeDeclaration, context.CancellationToken) is not INamedTypeSymbol hostSymbol)
		{
			return;
		}

		var attributes = GetAttributesOnDeclaration(GetTypeAndPrimaryConstructorAttributes(hostSymbol, typeDeclaration), typeDeclaration, SymbolMatching.AttachedBindablePropertyAttributeMetadataName);
		if (attributes.IsEmpty)
		{
			return;
		}

		if (GeneratedTypeNames.IsRecordWithNonPartialDeclaration(hostSymbol, context.CancellationToken))
		{
			context.ReportDiagnostic(AttachedBindablePropertyRules.CreateNonPartialRecordHostDiagnostic(hostSymbol));
			return;
		}

		ReportAttachedAttributeDiagnostics(context, hostSymbol, attributes);
	}

	// A primary constructor's [method: ...] attributes sit on the type declaration but belong to the constructor symbol; the generator reads them together with the type's own.
	static ImmutableArray<AttributeData> GetTypeAndPrimaryConstructorAttributes(INamedTypeSymbol hostSymbol, TypeDeclarationSyntax typeDeclaration)
	{
		if (typeDeclaration.ParameterList is null)
		{
			return hostSymbol.GetAttributes();
		}

		var primaryConstructor = hostSymbol.InstanceConstructors.FirstOrDefault(constructor => constructor.DeclaringSyntaxReferences.Any(reference => reference.SyntaxTree == typeDeclaration.SyntaxTree && reference.Span == typeDeclaration.Span));
		return primaryConstructor is null ? hostSymbol.GetAttributes() : hostSymbol.GetAttributes().AddRange(primaryConstructor.GetAttributes());
	}

	static void AnalyzeAttachedConstructorDeclaration(SyntaxNodeAnalysisContext context)
	{
		var constructorDeclaration = (ConstructorDeclarationSyntax)context.Node;
		if (constructorDeclaration.AttributeLists.Count is 0 || context.SemanticModel.GetDeclaredSymbol(constructorDeclaration, context.CancellationToken) is not IMethodSymbol { ContainingType: INamedTypeSymbol hostSymbol } constructorSymbol)
		{
			return;
		}

		var attributes = GetAttributesOnDeclaration(constructorSymbol.GetAttributes(), constructorDeclaration, SymbolMatching.AttachedBindablePropertyAttributeMetadataName);
		if (!attributes.IsEmpty)
		{
			ReportAttachedAttributeDiagnostics(context, hostSymbol, attributes);
		}
	}

	static void ReportAttachedAttributeDiagnostics(SyntaxNodeAnalysisContext context, INamedTypeSymbol hostSymbol, ImmutableArray<AttributeData> attributes)
	{
		var allHostAttributes = AttachedBindablePropertyRules.GetAllAttachedAttributesOfHost(hostSymbol, context.CancellationToken);
		var diagnostics = new List<Diagnostic>();
		foreach (var attributeData in attributes)
		{
			var isValid = AttachedBindablePropertyRules.TryValidate(attributeData, hostSymbol, allHostAttributes, context.CancellationToken, () => CanCallbacksBeGenerated(context, hostSymbol, attributeData), diagnostics, out var propertyName, out _);
			if (isValid && propertyName is not null)
			{
				diagnostics.AddRange(GetSharedStaticDefaultValueDiagnostics(context, hostSymbol, attributeData, propertyName));
			}
		}

		foreach (var diagnostic in diagnostics)
		{
			context.ReportDiagnostic(diagnostic);
		}
	}

	static IEnumerable<Diagnostic> GetSharedStaticDefaultValueDiagnostics(SyntaxNodeAnalysisContext context, INamedTypeSymbol hostSymbol, AttributeData attributeData, string propertyName)
	{
		var callbacks = CallbackMethodResolver.ResolveAll(context.SemanticModel, attributeData, hostSymbol.Name, GeneratedTypeNames.FindFileLocalType(hostSymbol), needsExpressions: true, context.CancellationToken);
		var creatorExpression = callbacks.GetExpression("DefaultValueCreatorMethodName");
		return creatorExpression is "null" ? [] : SharedStaticDefaultValueRules.GetCreatorDiagnostics(context.SemanticModel, attributeData, propertyName, creatorExpression, context.CancellationToken);
	}

	static bool CanCallbacksBeGenerated(SyntaxNodeAnalysisContext context, INamedTypeSymbol hostSymbol, AttributeData attributeData) =>
		CallbackMethodResolver.ResolveAll(context.SemanticModel, attributeData, hostSymbol.Name, GeneratedTypeNames.FindFileLocalType(hostSymbol), needsExpressions: false, context.CancellationToken).CanBeGenerated;

	// The generators see only the attributes written on the declaration they were asked about, never those of another part of a partial type.
	static ImmutableArray<AttributeData> GetAttributesOnDeclaration(ImmutableArray<AttributeData> symbolAttributes, SyntaxNode declaration, string attributeMetadataName)
	{
		var attributes = ImmutableArray.CreateBuilder<AttributeData>();
		foreach (var attributeData in symbolAttributes)
		{
			if (SymbolMatching.IsAttribute(attributeData, attributeMetadataName) && attributeData.ApplicationSyntaxReference is SyntaxReference reference && reference.SyntaxTree == declaration.SyntaxTree && declaration.Span.Contains(reference.Span) && IsDirectAttributeOf(reference, declaration))
			{
				attributes.Add(attributeData);
			}
		}

		return attributes.ToImmutable();
	}

	static bool IsDirectAttributeOf(SyntaxReference reference, SyntaxNode declaration) =>
		reference.GetSyntax().Parent?.Parent == declaration;
}