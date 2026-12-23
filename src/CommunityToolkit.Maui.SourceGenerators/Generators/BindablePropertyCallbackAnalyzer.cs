using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace CommunityToolkit.Maui.SourceGenerators;

/// <summary>
/// Reports the callback rules (MCTSG010, MCTSG011, MCTSG012, MCTSG023, MCTSG024, MCTSG025, MCTSG039, MCTSG044) of [BindableProperty] and [AttachedBindableProperty], and the attribute-line rule MCTSG040 of [AttachedBindableProperty].
/// An analyzer runs after every source generator, so a callback that another generator writes resolves, and #pragma, [SuppressMessage] and .editorconfig work.
/// It reads the same declarations as the generators, including user files that look generated (*.g.cs, *.designer.cs or an auto-generated header).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BindablePropertyCallbackAnalyzer : DiagnosticAnalyzer
{
	static readonly ImmutableArray<DiagnosticDescriptor> supportedDiagnostics =
	[
		BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound,
		BindablePropertyGeneratorDiagnostics.CallbackIsInaccessible,
		BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic,
		BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch,
		BindablePropertyGeneratorDiagnostics.FileLocalCallbackType,
		BindablePropertyGeneratorDiagnostics.CallbackTypeIsUnboundGeneric,
		BindablePropertyGeneratorDiagnostics.CallbackMethodHasNoBody,
		BindablePropertyGeneratorDiagnostics.CallbackCodeDoesNotCompile,
		BindablePropertyGeneratorDiagnostics.DocumentationAttributeLineNameIsUnreachable,
	];

	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => supportedDiagnostics;

	public override void Initialize(AnalysisContext context)
	{
		// The generators read user files that look generated, so their attributes must be analyzed and reported there too.
		context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
		context.EnableConcurrentExecution();
		context.RegisterCompilationStartAction(static compilationContext =>
		{
			var compilation = compilationContext.Compilation;
			if (compilation.GetTypeByMetadataName(SymbolMatching.BindablePropertyAttributeMetadataName) is null && compilation.GetTypeByMetadataName(SymbolMatching.AttachedBindablePropertyAttributeMetadataName) is null)
			{
				return;
			}

			compilationContext.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
			compilationContext.RegisterSymbolAction(AnalyzeType, SymbolKind.NamedType);
			compilationContext.RegisterSymbolAction(AnalyzeConstructor, SymbolKind.Method);
		});
	}

	static void AnalyzeProperty(SymbolAnalysisContext context)
	{
		var property = (IPropertySymbol)context.Symbol;

		// The generated implementation part of a partial property carries the same attributes as its definition, which is analyzed instead.
		if (property.IsIndexer || property.PartialDefinitionPart is not null)
		{
			return;
		}

		// A duplicated attribute is already a compiler error (CS0579); the generator uses the first one, so does this analyzer.
		var attributeData = property.GetAttributes().FirstOrDefault(static attribute => SymbolMatching.IsAttribute(attribute, SymbolMatching.BindablePropertyAttributeMetadataName));
		if (attributeData is not null && GeneratorTargetDeclarations.DoesBindablePropertyGeneratorUse(attributeData, context.CancellationToken))
		{
			ReportCallbackDiagnostics(context, attributeData, property.ContainingType.Name, fileLocalHost: null, attachedHostType: null);
		}
	}

	static void AnalyzeType(SymbolAnalysisContext context)
	{
		var type = (INamedTypeSymbol)context.Symbol;
		ReportAttachedCallbackDiagnostics(context, type, type.GetAttributes());
	}

	// A primary constructor's [method: ...] attributes belong to the constructor symbol, so they arrive here, not in AnalyzeType.
	static void AnalyzeConstructor(SymbolAnalysisContext context)
	{
		var method = (IMethodSymbol)context.Symbol;
		if (method.MethodKind is MethodKind.Constructor or MethodKind.StaticConstructor)
		{
			ReportAttachedCallbackDiagnostics(context, method.ContainingType, method.GetAttributes());
		}
	}

	static void ReportAttachedCallbackDiagnostics(SymbolAnalysisContext context, INamedTypeSymbol hostSymbol, ImmutableArray<AttributeData> attributes)
	{
		foreach (var attributeData in attributes)
		{
			if (SymbolMatching.IsAttribute(attributeData, SymbolMatching.AttachedBindablePropertyAttributeMetadataName)
				&& attributeData.ConstructorArguments.Length is not 0
				&& GeneratorTargetDeclarations.DoesAttachedGeneratorUse(attributeData, hostSymbol, context.CancellationToken))
			{
				ReportCallbackDiagnostics(context, attributeData, hostSymbol.Name, GeneratedTypeNames.FindFileLocalType(hostSymbol), hostSymbol);
			}
		}
	}

	static void ReportCallbackDiagnostics(SymbolAnalysisContext context, AttributeData attributeData, string declaringTypeName, INamedTypeSymbol? fileLocalHost, INamedTypeSymbol? attachedHostType)
	{
		if (attributeData.ApplicationSyntaxReference is not SyntaxReference attributeReference || attributeReference.GetSyntax(context.CancellationToken) is not AttributeSyntax attributeSyntax)
		{
			return;
		}

		// A symbol action has no semantic model, and the analyzer driver already serves the shared cached model through Compilation.GetSemanticModel.
#pragma warning disable RS1030
		var semanticModel = context.Compilation.GetSemanticModel(attributeSyntax.SyntaxTree);
#pragma warning restore RS1030
		var resolution = CallbackMethodResolver.ResolveAll(semanticModel, attributeData, declaringTypeName, fileLocalHost, context.CancellationToken);
		var diagnostics = resolution.Diagnostics.ToBuilder();
		diagnostics.AddRange(FindErrorsInCallbackCode(context, attributeData, attributeSyntax, attachedHostType, resolution));
		if (attachedHostType is not null)
		{
			ReportUnreachableDocumentationAttributeNames(semanticModel, attributeData, attachedHostType, diagnostics, context.CancellationToken);
		}

		foreach (var diagnosticInfo in diagnostics)
		{
			var location = diagnosticInfo.FilePath.Length is 0 ? attributeSyntax.GetLocation() : Location.Create(attributeSyntax.SyntaxTree, diagnosticInfo.TextSpan);
			var descriptor = BindablePropertyGeneratorDiagnostics.DescriptorsById[diagnosticInfo.DescriptorId];
			var additionalLocations = CreateAdditionalLocations(context.Compilation, diagnosticInfo);
			context.ReportDiagnostic(Diagnostic.Create(descriptor, location, additionalLocations, properties: null, diagnosticInfo.MessageArguments.AsImmutableArray().Cast<object?>().ToArray()));
		}
	}

	// Only the compiler can judge a callback that holds code, and its own error is in a file that the developer did not write.
	static IEnumerable<DiagnosticInfo> FindErrorsInCallbackCode(SymbolAnalysisContext context, AttributeData attributeData, AttributeSyntax attributeSyntax, INamedTypeSymbol? attachedHostType, CallbackResolution resolution)
	{
		var hostType = attachedHostType ?? context.Symbol.ContainingType;
		var propertyName = attachedHostType is null ? context.Symbol.Name : attributeData.ConstructorArguments[0].Value as string ?? string.Empty;
		foreach (var argument in attributeSyntax.ArgumentList?.Arguments ?? default)
		{
			var argumentName = argument.NameEquals?.Name.Identifier.ValueText ?? string.Empty;
			if (!resolution.Expressions.TryGetValue(argumentName, out var expression) || !expression.IsCode
				|| resolution.Diagnostics.Any(diagnostic => diagnostic.TextSpan == argument.Span)
				|| hostType.GetMembers(InlineCallbackSources.GetMethodName(propertyName, argumentName)) is not [IMethodSymbol { DeclaringSyntaxReferences: [SyntaxReference reference] }]
				|| !HoldsCode(reference, expression.Text, context.CancellationToken))
			{
				continue;
			}

#pragma warning disable RS1030
			var error = context.Compilation.GetSemanticModel(reference.SyntaxTree).GetMethodBodyDiagnostics(reference.Span, context.CancellationToken).FirstOrDefault(static diagnostic => diagnostic.DefaultSeverity is DiagnosticSeverity.Error);
#pragma warning restore RS1030
			if (error is not null)
			{
				yield return CallbackMethodResolver.CreateCodeDoesNotCompileDiagnostic(argument.GetLocation(), argumentName, error);
			}
		}
	}

	// An IDE runs the generators only on save by default, so until then the generated method can hold the code of the previous save.
	static bool HoldsCode(SyntaxReference methodReference, string code, CancellationToken cancellationToken) =>
		methodReference.GetSyntax(cancellationToken) is MethodDeclarationSyntax { ExpressionBody: ArrowExpressionClauseSyntax body } method
		&& string.Equals(methodReference.SyntaxTree.GetText(cancellationToken).ToString(TextSpan.FromBounds(body.ArrowToken.Span.End, method.SemicolonToken.SpanStart)).Trim(), code, StringComparison.Ordinal);

	static List<Location> CreateAdditionalLocations(Compilation compilation, DiagnosticInfo diagnosticInfo)
	{
		var locations = new List<Location>();
		var additionalLocations = diagnosticInfo.AdditionalLocations.AsImmutableArray();
		if (additionalLocations.IsDefaultOrEmpty)
		{
			return locations;
		}

		foreach (var additionalLocation in additionalLocations)
		{
			var syntaxTree = compilation.SyntaxTrees.FirstOrDefault(tree => string.Equals(tree.FilePath, additionalLocation.FilePath, StringComparison.Ordinal));
			if (syntaxTree is not null)
			{
				locations.Add(Location.Create(syntaxTree, additionalLocation.TextSpan));
			}
		}

		return locations;
	}

	static void ReportUnreachableDocumentationAttributeNames(SemanticModel semanticModel, AttributeData attributeData, INamedTypeSymbol hostType, ImmutableArray<DiagnosticInfo>.Builder diagnostics, CancellationToken cancellationToken)
	{
		foreach (var optionName in DocumentationAttributeLineResolver.OptionNames)
		{
			var documentation = attributeData.NamedArguments.FirstOrDefault(argument => argument.Key == optionName).Value;
			if (documentation.IsNull || documentation.Value is not string documentationText)
			{
				continue;
			}

			foreach (var attributeList in XmlDocumentationLines.FindAttributeLists(documentationText))
			{
				DocumentationAttributeLineResolver.QualifyNames(attributeList, semanticModel, attributeData, hostType, optionName, diagnostics, cancellationToken);
			}
		}
	}
}