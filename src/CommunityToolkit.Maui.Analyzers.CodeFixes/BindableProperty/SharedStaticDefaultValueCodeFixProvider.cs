using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using CommunityToolkit.Maui.SourceGenerators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Fixes MCTSG043 by returning a copy of a static collection, <c>[.. Shared]</c>, so that every object gets its own instance.
/// The fix is offered only when the copy compiles, because the target type of the creator or property decides whether a collection expression fits.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(SharedStaticDefaultValueCodeFixProvider)), Shared]
public sealed class SharedStaticDefaultValueCodeFixProvider : CodeFixProvider
{
	public override ImmutableArray<string> FixableDiagnosticIds { get; } = [BindablePropertyGeneratorDiagnostics.DefaultValueIsSharedStaticInstance.Id];

	public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

	public override async Task RegisterCodeFixesAsync(CodeFixContext context)
	{
		foreach (var diagnostic in context.Diagnostics)
		{
			var sharedReferenceLocation = diagnostic.AdditionalLocations.FirstOrDefault() ?? diagnostic.Location;
			var sharedReferenceDocument = sharedReferenceLocation.SourceTree is SyntaxTree tree ? context.Document.Project.GetDocument(tree) : null;
			if (sharedReferenceDocument is null
				|| await sharedReferenceDocument.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false) is not SyntaxNode root
				|| root.FindNode(sharedReferenceLocation.SourceSpan, getInnermostNodeForTie: true) is not ExpressionSyntax sharedReference
				|| !await CanReturnCopyAsync(sharedReferenceDocument, sharedReference, context.CancellationToken).ConfigureAwait(false))
			{
				continue;
			}

			context.RegisterCodeFix(
				CodeAction.Create(
					string.Format(CultureInfo.CurrentCulture, CodeFixResources.ReturnCopyOfSharedStaticInstanceTitle, sharedReference.ToString()),
					cancellationToken => ReturnCopyAsync(sharedReferenceDocument, sharedReference.Span, cancellationToken),
					BindablePropertyEquivalenceKeys.ReturnCopyOfSharedStaticInstance),
				diagnostic);
		}
	}

	static async Task<Solution> ReturnCopyAsync(Document document, TextSpan sharedReferenceSpan, CancellationToken cancellationToken)
	{
		var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
		if (root?.FindNode(sharedReferenceSpan, getInnermostNodeForTie: true) is not ExpressionSyntax sharedReference)
		{
			return document.Project.Solution;
		}

		return document.WithSyntaxRoot(root.ReplaceNode(sharedReference, CreateCopy(sharedReference))).Project.Solution;
	}

	static ExpressionSyntax CreateCopy(ExpressionSyntax sharedReference)
	{
		var spreadElement = SpreadElement(Token(TriviaList(), SyntaxKind.DotDotToken, TriviaList(Space)), sharedReference.WithoutTrivia());
		var elements = SingletonSeparatedList<CollectionElementSyntax>(spreadElement);
		return CollectionExpression(Token(SyntaxKind.OpenBracketToken), elements, Token(SyntaxKind.CloseBracketToken)).WithTriviaFrom(sharedReference);
	}

	static async Task<bool> CanReturnCopyAsync(Document document, ExpressionSyntax sharedReference, CancellationToken cancellationToken)
	{
		var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
		if (semanticModel is null || !IsCollectionThatCanBeSpread(semanticModel.GetSymbolInfo(sharedReference, cancellationToken).Symbol))
		{
			return false;
		}

		if (!DoesCopyKeepTheCollectionType(semanticModel.GetTypeInfo(sharedReference, cancellationToken)))
		{
			return false;
		}

		// A copy of null would throw at run time, and 'x!' cannot be put after a collection expression.
		if (sharedReference.Parent is PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression })
		{
			return false;
		}

		return await DoesCopyCompileAsync(document, sharedReference, cancellationToken).ConfigureAwait(false);
	}

	static bool IsCollectionThatCanBeSpread(ISymbol? member)
	{
		var memberType = member switch
		{
			IFieldSymbol field => field.Type,
			IPropertySymbol property => property.Type,
			_ => null
		};

		return memberType is not null
			&& memberType.NullableAnnotation is not NullableAnnotation.Annotated
			&& (memberType is IArrayTypeSymbol || IsEnumerableOfT(memberType) || memberType.AllInterfaces.Any(IsEnumerableOfT));
	}

	// A collection expression builds the target type, so a copy of an ObservableCollection<T> that is returned as IList<T> would become a List<T> and stop raising change notifications.
	static bool DoesCopyKeepTheCollectionType(TypeInfo sharedReferenceTypeInfo) =>
		sharedReferenceTypeInfo.Type is ITypeSymbol declaredType
			&& (SymbolEqualityComparer.Default.Equals(declaredType, sharedReferenceTypeInfo.ConvertedType)
				|| declaredType is IArrayTypeSymbol
				|| declaredType.TypeKind is TypeKind.Interface
				|| declaredType.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.List<T>");

	static bool IsEnumerableOfT(ITypeSymbol type) => type.OriginalDefinition.SpecialType is SpecialType.System_Collections_Generic_IEnumerable_T;

	static async Task<bool> DoesCopyCompileAsync(Document document, ExpressionSyntax sharedReference, CancellationToken cancellationToken)
	{
		var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
		if (root is null)
		{
			return false;
		}

		var copy = CreateCopy(sharedReference);
		var copySpan = new TextSpan(sharedReference.SpanStart, copy.Span.Length);
		var copyDocument = document.WithSyntaxRoot(root.ReplaceNode(sharedReference, copy));
		var copySemanticModel = await copyDocument.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
		return copySemanticModel is not null && !copySemanticModel.GetDiagnostics(copySpan, cancellationToken).Any(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);
	}
}