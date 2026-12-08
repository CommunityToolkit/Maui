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
/// The fix is offered only when the copy compiles and builds the same kind of collection as the original, because the target type of the creator or property decides what a collection expression builds.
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
		var member = semanticModel?.GetSymbolInfo(sharedReference, cancellationToken).Symbol;
		if (semanticModel is null || !IsCollectionThatCanBeSpread(member))
		{
			return false;
		}

		if (!DoesCopyKeepTheCollectionType(semanticModel, semanticModel.GetTypeInfo(sharedReference, cancellationToken), member, cancellationToken))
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

	// A collection expression builds the target type, so the copy must build the shared instance's type: an ObservableCollection<T> returned as IList<T> would become a List<T> and stop raising change notifications.
	// An interface-declared static says nothing about its runtime type, so its own initializer decides.
	static bool DoesCopyKeepTheCollectionType(SemanticModel semanticModel, TypeInfo sharedReferenceTypeInfo, ISymbol? member, CancellationToken cancellationToken)
	{
		if (member is null
			|| sharedReferenceTypeInfo.Type is not ITypeSymbol declaredType
			|| sharedReferenceTypeInfo.ConvertedType is not ITypeSymbol targetType)
		{
			return false;
		}

		var initializer = FindSingleInitializer(semanticModel.Compilation, member, cancellationToken);
		var sharedInstanceType = declaredType.TypeKind is TypeKind.Interface
			? FindTypeBuiltBy(semanticModel.Compilation, initializer, declaredType, cancellationToken)
			: declaredType;

		return sharedInstanceType is not null
			&& CanCopyBuildTheTarget(sharedInstanceType, targetType)
			&& (!IsHashSetOrSortedSet(sharedInstanceType) || IsSetBuiltWithoutConstructorArguments(initializer));
	}

	static bool CanCopyBuildTheTarget(ITypeSymbol sharedInstanceType, ITypeSymbol targetType)
	{
		if (SymbolEqualityComparer.Default.Equals(sharedInstanceType, targetType))
		{
			return true;
		}

		return IsListOfT(sharedInstanceType)
			&& sharedInstanceType is INamedTypeSymbol { TypeArguments.Length: 1 } list
			&& targetType is INamedTypeSymbol { TypeArguments.Length: 1 } target
			&& target.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IList<T>" or "System.Collections.Generic.ICollection<T>"
			&& SymbolEqualityComparer.Default.Equals(list.TypeArguments[0], target.TypeArguments[0]);
	}

	// The copy runs the parameterless constructor, so a set keeps its comparer only when its own initializer passes no constructor arguments either.
	static bool IsSetBuiltWithoutConstructorArguments(ExpressionSyntax? initializer) => UnwrapParentheses(initializer) switch
	{
		BaseObjectCreationExpressionSyntax creation => creation.ArgumentList is null || creation.ArgumentList.Arguments.Count is 0,
		CollectionExpressionSyntax collection => collection.Elements.All(static element => element is ExpressionElementSyntax or SpreadElementSyntax),
		_ => false
	};

	static bool IsHashSetOrSortedSet(ITypeSymbol type) => type.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.HashSet<T>" or "System.Collections.Generic.SortedSet<T>";

	static ExpressionSyntax? UnwrapParentheses(ExpressionSyntax? expression)
	{
		while (expression is ParenthesizedExpressionSyntax parenthesized)
		{
			expression = parenthesized.Expression;
		}

		return expression;
	}

	static ExpressionSyntax? FindSingleInitializer(Compilation compilation, ISymbol member, CancellationToken cancellationToken)
	{
		var initializers = member.DeclaringSyntaxReferences
			.Select(reference => reference.GetSyntax(cancellationToken))
			.Select(static declaration => declaration switch
			{
				VariableDeclaratorSyntax variable => variable.Initializer?.Value,
				PropertyDeclarationSyntax property => property.Initializer?.Value,
				_ => null
			})
			.ToList();

		return initializers.Count is 1 && initializers[0] is ExpressionSyntax initializer && compilation.ContainsSyntaxTree(initializer.SyntaxTree)
			? initializer
			: null;
	}

	static ITypeSymbol? FindTypeBuiltBy(Compilation compilation, ExpressionSyntax? initializer, ITypeSymbol declaredType, CancellationToken cancellationToken)
	{
		return initializer is null ? null : FindTypeBuiltByExpression(compilation.GetSemanticModel(initializer.SyntaxTree), initializer);

		ITypeSymbol? FindTypeBuiltByExpression(SemanticModel semanticModel, ExpressionSyntax expression) => expression switch
		{
			ArrayCreationExpressionSyntax or ImplicitArrayCreationExpressionSyntax => semanticModel.GetTypeInfo(expression, cancellationToken).Type,
			CollectionExpressionSyntax => declaredType,
			ObjectCreationExpressionSyntax creation when semanticModel.GetTypeInfo(creation, cancellationToken).Type is ITypeSymbol createdType && IsListOfT(createdType) => createdType,
			ParenthesizedExpressionSyntax parenthesized => FindTypeBuiltByExpression(semanticModel, parenthesized.Expression),
			_ => null
		};
	}

	static bool IsListOfT(ITypeSymbol type) => type.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.List<T>";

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