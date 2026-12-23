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
using Microsoft.CodeAnalysis.FindSymbols;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Fixes the callbacks named by [BindableProperty] and [AttachedBindableProperty]. The callback can be in another file than the attribute, so every fix edits the solution.
/// A fix is offered only when its result builds without an MCTSG diagnostic; otherwise the developer decides.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CallbackCodeFixProvider)), Shared]
public sealed class CallbackCodeFixProvider : CodeFixProvider
{
	const string conditionalAttributeMetadataName = "System.Diagnostics.ConditionalAttribute";
	const string creatorArgumentName = "DefaultValueCreatorMethodName";

	public override ImmutableArray<string> FixableDiagnosticIds { get; } =
	[
		BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound.Id,
		BindablePropertyGeneratorDiagnostics.CallbackMethodNotStatic.Id,
		BindablePropertyGeneratorDiagnostics.CallbackMethodSignatureMismatch.Id,
		BindablePropertyGeneratorDiagnostics.CallbackMethodHasNoBody.Id,
		BindablePropertyGeneratorDiagnostics.CallbackIsInaccessible.Id,
	];

	public override FixAllProvider GetFixAllProvider() => CallbackFixAllProvider.Instance;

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
		"MCTSG010" => [BindablePropertyEquivalenceKeys.GenerateCallbackMethod],
		"MCTSG011" => [BindablePropertyEquivalenceKeys.MakeCallbackStatic, BindablePropertyEquivalenceKeys.MakeCallbackStaticAndUseBindable],
		"MCTSG012" => [BindablePropertyEquivalenceKeys.UseDelegateSignature],
		"MCTSG025" => [BindablePropertyEquivalenceKeys.AddPartialCallbackImplementation],
		"MCTSG039" => [BindablePropertyEquivalenceKeys.MakeCallbackInternal],
		_ => []
	};

	static async Task<FixPlan?> CreatePlanAsync(Solution solution, Diagnostic diagnostic, string equivalenceKey, CancellationToken cancellationToken)
	{
		if (!BindablePropertyEquivalenceKeys.IsKeyOfDiagnostic(equivalenceKey, diagnostic.Id)
			|| await FindAttributeSiteAsync(solution, diagnostic, cancellationToken).ConfigureAwait(false) is not AttributeSite site)
		{
			return null;
		}

		if (equivalenceKey is BindablePropertyEquivalenceKeys.GenerateCallbackMethod)
		{
			return CreateGenerateMethodPlan(site);
		}

		if (await FindCallbackAsync(solution, diagnostic, cancellationToken).ConfigureAwait(false) is not CallbackMember callback)
		{
			return null;
		}

		return equivalenceKey switch
		{
			BindablePropertyEquivalenceKeys.MakeCallbackStatic => await CreateMakeStaticPlanAsync(site, callback, shouldReadInstanceFromBindable: false, cancellationToken).ConfigureAwait(false),
			BindablePropertyEquivalenceKeys.MakeCallbackStaticAndUseBindable => await CreateMakeStaticPlanAsync(site, callback, shouldReadInstanceFromBindable: true, cancellationToken).ConfigureAwait(false),
			BindablePropertyEquivalenceKeys.UseDelegateSignature => await CreateUseDelegateSignaturePlanAsync(site, callback, cancellationToken).ConfigureAwait(false),
			BindablePropertyEquivalenceKeys.AddPartialCallbackImplementation => CreateAddImplementationPlan(site, callback),
			BindablePropertyEquivalenceKeys.MakeCallbackInternal => CreateMakeInternalPlan(site, callback),
			_ => null
		};
	}

	static async Task<AttributeSite?> FindAttributeSiteAsync(Solution solution, Diagnostic diagnostic, CancellationToken cancellationToken)
	{
		if (diagnostic.Location.SourceTree is not SyntaxTree tree
			|| solution.GetDocument(tree) is not Document document
			|| document is SourceGeneratedDocument
			|| await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not SyntaxNode root
			|| await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not SemanticModel semanticModel
			|| root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<AttributeArgumentSyntax>() is not AttributeArgumentSyntax argument
			|| argument.NameEquals?.Name.Identifier.ValueText is not string argumentName
			|| !CallbackMethodResolver.TryGetCallbackKind(argumentName, out var callbackKind)
			|| argument.FirstAncestorOrSelf<AttributeSyntax>() is not AttributeSyntax attribute
			|| attribute.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not TypeDeclarationSyntax hostDeclaration
			|| semanticModel.GetDeclaredSymbol(hostDeclaration, cancellationToken) is not INamedTypeSymbol host
			|| CallbackMethodResolver.GetDelegateType(semanticModel.Compilation, callbackKind) is not INamedTypeSymbol delegateType
			|| delegateType.DelegateInvokeMethod is not IMethodSymbol delegateInvoke)
		{
			return null;
		}

		var defaultIndentationUnit = await SourceLayout.GetDefaultIndentationUnitAsync(document, cancellationToken).ConfigureAwait(false);
		return new AttributeSite(solution, document, root, semanticModel, argument, attribute, callbackKind, hostDeclaration, host, delegateType, delegateInvoke, defaultIndentationUnit);
	}

	static async Task<CallbackMember?> FindCallbackAsync(Solution solution, Diagnostic diagnostic, CancellationToken cancellationToken)
	{
		if (diagnostic.AdditionalLocations.FirstOrDefault() is not Location memberLocation
			|| memberLocation.SourceTree is not SyntaxTree memberTree
			|| solution.GetDocument(memberTree) is not Document memberDocument
			|| memberDocument is SourceGeneratedDocument
			|| await memberDocument.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not SyntaxNode root
			|| await memberDocument.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not SemanticModel semanticModel
			|| root.FindNode(memberLocation.SourceSpan) is not SyntaxNode declaration
			|| semanticModel.GetDeclaredSymbol(declaration, cancellationToken) is not ISymbol symbol)
		{
			return null;
		}

		var defaultIndentationUnit = await SourceLayout.GetDefaultIndentationUnitAsync(memberDocument, cancellationToken).ConfigureAwait(false);
		return new CallbackMember(memberDocument, root, semanticModel, declaration, symbol, defaultIndentationUnit);
	}

	static FixPlan? CreateGenerateMethodPlan(AttributeSite site)
	{
		if (CreateGenerateMethodEdit(site) is not GenerateMethodEdit edit)
		{
			return null;
		}

		var declarationWithNameof = site.HostDeclaration.ReplaceNode(site.Argument, edit.ArgumentWithNameof);
		if (SourceLayout.AddMemberAtEnd(declarationWithNameof, edit.MethodLines, site.DefaultIndentationUnit) is not TypeDeclarationSyntax fixedDeclaration)
		{
			return null;
		}

		var title = string.Format(CultureInfo.CurrentCulture, CodeFixResources.GenerateCallbackMethodTitle, edit.MethodName);
		return new FixPlan(title, site.Solution.WithDocumentSyntaxRoot(site.Document.Id, site.Root.ReplaceNode(site.HostDeclaration, fixedDeclaration)));
	}

	static GenerateMethodEdit? CreateGenerateMethodEdit(AttributeSite site)
	{
		if (site.Argument.Expression is not LiteralExpressionSyntax literal
			|| !literal.IsKind(SyntaxKind.StringLiteralExpression)
			|| literal.Token.ValueText is not string methodName
			|| !CallbackStubs.IsPlainIdentifier(methodName)
			|| site.Host.GetMembers(methodName).Length is not 0)
		{
			return null;
		}

		var position = site.HostDeclaration.OpenBraceToken.IsKind(SyntaxKind.None) ? site.HostDeclaration.SpanStart : site.HostDeclaration.OpenBraceToken.Span.End;
		if (CreateBodyLines(site, site.DelegateInvoke, "private static ", methodName, site.SemanticModel, position) is not IReadOnlyList<string> lines)
		{
			return null;
		}

		var nameofCall = ParseExpression($"nameof({methodName})").WithTriviaFrom(site.Argument.Expression);
		return new GenerateMethodEdit(methodName, lines, site.Argument.WithExpression(nameofCall));
	}

	/// <summary>
	/// Adds the generated methods of every diagnostic of a document in one edit, because two methods added at the end of the same type would overlap if each fix were applied on its own.
	/// Properties that name the same missing method share one method, added where the first of them is written; <paramref name="scopeDiagnostics"/> holds the diagnostics of every document that the fix covers, so a partial type split over several documents still gets one method.
	/// </summary>
	internal static async Task<Document> GenerateMethodsAsync(Document document, IEnumerable<Diagnostic> diagnostics, ImmutableArray<Diagnostic> scopeDiagnostics, CancellationToken cancellationToken)
	{
		var solution = document.Project.Solution;
		var generatedMethodOwners = await FindGeneratedMethodOwnersAsync(solution, scopeDiagnostics, cancellationToken).ConfigureAwait(false);
		var documentPath = GetDocumentPath(document);
		var editor = await DocumentEditor.CreateAsync(document, cancellationToken).ConfigureAwait(false);
		foreach (var diagnostic in diagnostics.OrderBy(static diagnostic => diagnostic.Location.SourceSpan.Start))
		{
			if (await FindAttributeSiteAsync(solution, diagnostic, cancellationToken).ConfigureAwait(false) is not AttributeSite site
				|| CreateGenerateMethodEdit(site) is not GenerateMethodEdit edit
				|| GetGeneratedMethodOwner(generatedMethodOwners, site.Host, edit.MethodName) is not GeneratedMethodOwner generatedMethodOwner)
			{
				continue;
			}

			editor.ReplaceNode(site.Argument, edit.ArgumentWithNameof);
			if (generatedMethodOwner.DocumentPath == documentPath && generatedMethodOwner.ArgumentStart == site.Argument.SpanStart)
			{
				editor.ReplaceNode(site.HostDeclaration, (current, _) => current is TypeDeclarationSyntax currentHost ? SourceLayout.AddMemberAtEnd(currentHost, edit.MethodLines, site.DefaultIndentationUnit) ?? current : current);
			}
		}

		return editor.GetChangedDocument();
	}

	static string GetDocumentPath(Document document) => document.FilePath ?? document.Name;

	static GeneratedMethodOwner? GetGeneratedMethodOwner(IReadOnlyList<GeneratedMethodOwner> generatedMethodOwners, INamedTypeSymbol host, string methodName) =>
		generatedMethodOwners
			.Where(generatedMethodOwner => string.Equals(generatedMethodOwner.MethodName, methodName, StringComparison.Ordinal) && SymbolEqualityComparer.Default.Equals(generatedMethodOwner.Host, host))
			.OrderBy(static generatedMethodOwner => generatedMethodOwner.DocumentPath, StringComparer.Ordinal)
			.ThenBy(static generatedMethodOwner => generatedMethodOwner.ArgumentStart)
			.FirstOrDefault();

	// Only a diagnostic whose type can take the new method may own it, otherwise the other properties would call a method that nobody added.
	static async Task<IReadOnlyList<GeneratedMethodOwner>> FindGeneratedMethodOwnersAsync(Solution solution, ImmutableArray<Diagnostic> scopeDiagnostics, CancellationToken cancellationToken)
	{
		List<GeneratedMethodOwner> generatedMethodOwners = [];
		foreach (var diagnostic in scopeDiagnostics)
		{
			if (await FindAttributeSiteAsync(solution, diagnostic, cancellationToken).ConfigureAwait(false) is AttributeSite site
				&& CreateGenerateMethodEdit(site) is GenerateMethodEdit edit
				&& SourceLayout.AddMemberAtEnd(site.HostDeclaration, edit.MethodLines, site.DefaultIndentationUnit) is not null)
			{
				generatedMethodOwners.Add(new GeneratedMethodOwner(site.Host, edit.MethodName, GetDocumentPath(site.Document), site.Argument.SpanStart));
			}
		}

		return generatedMethodOwners;
	}

	// The lines of a method with the delegate's signature whose body keeps what the generated code did before the callback existed.
	static IReadOnlyList<string>? CreateBodyLines(AttributeSite site, IMethodSymbol signatureSource, string modifiers, string methodName, SemanticModel semanticModel, int position)
	{
		var defaultValue = string.Empty;
		if (site.ArgumentName is creatorArgumentName)
		{
			if (site.FindValueType() is not ITypeSymbol valueType)
			{
				return null;
			}

			defaultValue = CallbackStubs.CreateDefaultValueExpression(valueType, semanticModel, position);
		}

		var signature = CallbackStubs.FormatSignature(signatureSource, modifiers, methodName, semanticModel, position);
		var valueParameterName = signatureSource.Parameters.Length > 1 ? signatureSource.Parameters[1].Name : string.Empty;
		return CallbackStubs.CreateBodyLines(signature, site.ArgumentName, valueParameterName, defaultValue);
	}

	static async Task<FixPlan?> CreateMakeStaticPlanAsync(AttributeSite site, CallbackMember callback, bool shouldReadInstanceFromBindable, CancellationToken cancellationToken)
	{
		if (callback.Declaration is not MethodDeclarationSyntax method
			|| callback.Symbol is not IMethodSymbol { IsStatic: false } symbol
			|| !IsFixableMethod(symbol)
			|| symbol.ContainingType.TypeKind is not (TypeKind.Class or TypeKind.Struct)
			|| (method.Body ?? (SyntaxNode?)method.ExpressionBody) is not SyntaxNode body
			|| !CallbackMethodResolver.HasShapeOfDelegate(callback.SemanticModel.Compilation, symbol, site.DelegateType)
			|| symbol.Parameters[0].RefKind is not RefKind.None)
		{
			return null;
		}

		var uses = InstanceMemberUses.Find(callback.SemanticModel, body);
		if (uses.UsesBase || uses.UsesInstance != shouldReadInstanceFromBindable)
		{
			return null;
		}

		if (shouldReadInstanceFromBindable && !(site.IsRegularBindableProperty && IsHostOrBaseOfHost(symbol.ContainingType, site.Host)))
		{
			return null;
		}

		if (await HasCallThroughInstanceAsync(symbol, site.Solution, cancellationToken).ConfigureAwait(false))
		{
			return null;
		}

		MethodDeclarationSyntax? staticMethod;
		string title;
		if (shouldReadInstanceFromBindable)
		{
			var bindableName = symbol.Parameters[0].Name;
			staticMethod = ReadInstanceFromBindable(method, uses, symbol, bindableName, callback.SemanticModel, callback.DefaultIndentationUnit);
			title = string.Format(CultureInfo.CurrentCulture, CodeFixResources.MakeCallbackStaticAndUseBindableTitle, symbol.Name, bindableName);
		}
		else
		{
			staticMethod = AddStatic(method);
			title = string.Format(CultureInfo.CurrentCulture, CodeFixResources.MakeCallbackStaticTitle, symbol.Name);
		}

		return staticMethod is null ? null : new FixPlan(title, site.Solution.WithDocumentSyntaxRoot(callback.Document.Id, callback.Root.ReplaceNode(method, staticMethod)));
	}

	static bool IsFixableMethod(IMethodSymbol method) =>
		method is { MethodKind: MethodKind.Ordinary, IsGenericMethod: false, IsAbstract: false, IsVirtual: false, IsOverride: false, IsExtern: false, IsPartialDefinition: false, PartialImplementationPart: null, PartialDefinitionPart: null }
		&& method.ExplicitInterfaceImplementations.IsEmpty
		&& !SymbolMatching.HasAttribute(method, conditionalAttributeMetadataName);

	static bool IsHostOrBaseOfHost(INamedTypeSymbol type, INamedTypeSymbol host)
	{
		for (var current = host; current is not null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, type.OriginalDefinition))
			{
				return true;
			}
		}

		return false;
	}

	// 'instance.Callback(...)' would no longer compile once the method is static.
	static async Task<bool> HasCallThroughInstanceAsync(IMethodSymbol method, Solution solution, CancellationToken cancellationToken)
	{
		foreach (var reference in await SymbolFinder.FindReferencesAsync(method, solution, cancellationToken).ConfigureAwait(false))
		{
			foreach (var location in reference.Locations)
			{
				if (await IsInGeneratorOutputAsync(location.Document, cancellationToken).ConfigureAwait(false))
				{
					continue;
				}

				if (await location.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not SyntaxNode root
					|| await location.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not SemanticModel semanticModel
					|| root.FindNode(location.Location.SourceSpan) is not SimpleNameSyntax name
					|| NameofSyntax.IsInsideNameof(name))
				{
					continue;
				}

				if (name.Parent is MemberBindingExpressionSyntax
					|| (name.Parent is MemberAccessExpressionSyntax memberAccess && memberAccess.Name == name && semanticModel.GetSymbolInfo(memberAccess.Expression, cancellationToken).Symbol is not INamedTypeSymbol))
				{
					return true;
				}
			}
		}

		return false;
	}

	static MethodDeclarationSyntax AddStatic(MethodDeclarationSyntax method)
	{
		var modifiers = method.Modifiers;
		var insertIndex = 0;
		while (insertIndex < modifiers.Count && modifiers[insertIndex].Kind() is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.InternalKeyword or SyntaxKind.NewKeyword)
		{
			insertIndex++;
		}

		if (insertIndex > 0)
		{
			return method.WithModifiers(modifiers.Insert(insertIndex, Token(TriviaList(), SyntaxKind.StaticKeyword, TriviaList(Space))));
		}

		// The first token of a declaration carries its indentation and comments, which stay on whichever token is now first.
		var firstToken = modifiers.Count > 0 ? modifiers[0] : method.ReturnType.GetFirstToken();
		var staticToken = Token(firstToken.LeadingTrivia, SyntaxKind.StaticKeyword, TriviaList(Space));
		var methodWithTrimmedFirstToken = method.ReplaceToken(firstToken, firstToken.WithLeadingTrivia(TriviaList()));
		return methodWithTrimmedFirstToken.WithModifiers(methodWithTrimmedFirstToken.Modifiers.Insert(0, staticToken));
	}

	static MethodDeclarationSyntax? ReadInstanceFromBindable(MethodDeclarationSyntax method, InstanceMemberUses uses, IMethodSymbol symbol, string bindableName, SemanticModel semanticModel, string defaultIndentationUnit)
	{
		var usedNames = CallbackStubs.CollectIdentifierNames(method);
		var localName = CallbackStubs.CreateLocalName(symbol.ContainingType.Name, usedNames);
		var hostTypeText = CallbackStubs.FormatTypeWithoutNullability(symbol.ContainingType, semanticModel, method.SpanStart);
		var rewrittenMethod = AddStatic(method.ReplaceNodes(uses.NodesToRewrite, (original, _) => CreateInstanceAccess(original, localName)));

		return InsertDeclarationsAtStart(rewrittenMethod, [$"var {localName} = ({hostTypeText}){bindableName};"], symbol.ReturnsVoid, SourceLayout.GetIndentationUnit(method, defaultIndentationUnit));
	}

	/// <summary>
	/// Writes the declarations as the first statements of the method, turning an expression body into a block, or returns null for a method with neither.
	/// </summary>
	static MethodDeclarationSyntax? InsertDeclarationsAtStart(MethodDeclarationSyntax method, IReadOnlyList<string> declarationTexts, bool returnsVoid, string indentationUnit)
	{
		var endOfLine = SourceLayout.GetEndOfLine(method);
		if (method.Body is BlockSyntax block && block.Statements.Count > 0)
		{
			var opensOnOwnLine = block.OpenBraceToken.TrailingTrivia.Any(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia));
			var declarations = declarationTexts.Select(declarationText => ParseStatement(declarationText)
				.WithLeadingTrivia(TriviaList(Whitespace(SourceLayout.GetIndentation(block.Statements[0]))))
				.WithTrailingTrivia(opensOnOwnLine ? TriviaList(EndOfLine(endOfLine)) : TriviaList(Space)));
			return method.WithBody(block.WithStatements(block.Statements.InsertRange(0, declarations)));
		}

		if (method.ExpressionBody is not ArrowExpressionClauseSyntax arrow)
		{
			return null;
		}

		var methodIndentation = SourceLayout.GetIndentation(method);
		var bodyIndentation = methodIndentation + indentationUnit;
		var expression = MoveContinuationLines(arrow, bodyIndentation);
		var statementText = expression is ThrowExpressionSyntax throwExpression
			? $"throw {throwExpression.Expression.WithoutTrivia()};"
			: returnsVoid ? $"{expression};" : $"return {expression};";
		// The block is written as text, so trivia around the arrow is not carried over: a comment there moves into the block, and a #if there would leave its #endif behind.
		var triviaAroundArrow = method.ParameterList.GetTrailingTrivia().Concat(arrow.ArrowToken.LeadingTrivia).Concat(arrow.ArrowToken.TrailingTrivia)
			.Concat(arrow.Expression.GetLeadingTrivia()).Concat(arrow.Expression.GetTrailingTrivia()).Concat(method.SemicolonToken.LeadingTrivia)
			.ToList();
		if (triviaAroundArrow.Any(static trivia => trivia.IsDirective || trivia.IsKind(SyntaxKind.DisabledTextTrivia)))
		{
			return null;
		}

		var commentTexts = triviaAroundArrow.Where(static trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia)).Select(static trivia => trivia.ToString());
		var statementLines = declarationTexts.Concat(commentTexts).Append(statementText).Select(line => $"{bodyIndentation}{line}{endOfLine}");
		var blockText = $"{{{endOfLine}{string.Concat(statementLines)}{methodIndentation}}}";
		var newBlock = ((BlockSyntax)ParseStatement(blockText)).WithTrailingTrivia(method.SemicolonToken.TrailingTrivia);
		var parameterList = method.ParameterList.WithTrailingTrivia(TriviaList(EndOfLine(endOfLine), Whitespace(methodIndentation)));
		return method.WithParameterList(parameterList).WithExpressionBody(null).WithSemicolonToken(Token(SyntaxKind.None)).WithBody(newBlock);
	}

	// The lines after the first keep their old indentation otherwise, which leaves a switch expression's or lambda's braces at the method's own level inside the new body.
	static ExpressionSyntax MoveContinuationLines(ArrowExpressionClauseSyntax arrow, string bodyIndentation)
	{
		var expression = arrow.Expression;
		var firstLineIndentation = GetLeadingWhitespace(arrow.SyntaxTree.GetText().Lines.GetLineFromPosition(expression.SpanStart).ToString());
		var movedTrivia = new Dictionary<SyntaxTrivia, SyntaxTrivia>();
		var previousToken = expression.GetFirstToken();
		foreach (var token in expression.DescendantTokens().Skip(1))
		{
			var leadingTrivia = token.LeadingTrivia;
			for (var index = 0; index < leadingTrivia.Count; index++)
			{
				var startsLine = index is 0 ? previousToken.TrailingTrivia.LastOrDefault().IsKind(SyntaxKind.EndOfLineTrivia) : leadingTrivia[index - 1].IsKind(SyntaxKind.EndOfLineTrivia);
				var lineIndentation = leadingTrivia[index].ToString();
				if (startsLine && leadingTrivia[index].IsKind(SyntaxKind.WhitespaceTrivia) && lineIndentation.StartsWith(firstLineIndentation, StringComparison.Ordinal))
				{
					movedTrivia[leadingTrivia[index]] = Whitespace(bodyIndentation + lineIndentation.Substring(firstLineIndentation.Length));
				}
			}

			previousToken = token;
		}

		return expression.ReplaceTrivia(movedTrivia.Keys, (original, _) => movedTrivia[original]).WithoutTrivia();
	}

	static string GetLeadingWhitespace(string line) => line.Substring(0, line.Length - line.TrimStart(' ', '\t').Length);

	// Nodes from SyntaxFactory carry elastic trivia, which the code fix pipeline formats with the workspace's options and so would re-indent the developer's line; parsed text has none.
	static ExpressionSyntax CreateInstanceAccess(SyntaxNode original, string localName) => original is ThisExpressionSyntax
		? ParseExpression(localName).WithTriviaFrom(original)
		: ParseExpression($"{localName}.{((SimpleNameSyntax)original).WithoutTrivia()}").WithTriviaFrom(original);

	static async Task<FixPlan?> CreateUseDelegateSignaturePlanAsync(AttributeSite site, CallbackMember callback, CancellationToken cancellationToken)
	{
		if (callback.Declaration is not MethodDeclarationSyntax method
			|| callback.Symbol is not IMethodSymbol { IsStatic: true, ReturnsByRef: false } symbol
			|| !IsFixableMethod(symbol)
			|| symbol.ContainingType.TypeKind is not (TypeKind.Class or TypeKind.Struct)
			|| (method.Body ?? (SyntaxNode?)method.ExpressionBody) is not SyntaxNode body
			|| symbol.Parameters.Any(static parameter => parameter.RefKind is not RefKind.None || parameter.IsParams)
			|| HasMissingOrDuplicateParameterNames(method))
		{
			return null;
		}

		var compilation = callback.SemanticModel.Compilation;
		var delegateParameters = site.DelegateInvoke.Parameters;
		var isBindableMissing = symbol.Parameters.Length == delegateParameters.Length - 1;
		if (!isBindableMissing && symbol.Parameters.Length != delegateParameters.Length)
		{
			return null;
		}

		var offset = isBindableMissing ? 1 : 0;
		var retypedIndexes = Enumerable.Range(0, symbol.Parameters.Length)
			.Where(index => !CallbackMethodResolver.IsIdentityOrReferenceConversion(compilation, delegateParameters[index + offset].Type, symbol.Parameters[index].Type))
			.ToList();
		var isReturnTypeChanged = !CallbackMethodResolver.IsIdentityOrReferenceConversion(compilation, symbol.ReturnType, site.DelegateInvoke.ReturnType);
		if (isReturnTypeChanged && !(site.DelegateInvoke.ReturnType.SpecialType is SpecialType.System_Object && !symbol.ReturnsVoid && !symbol.IsAsync))
		{
			return null;
		}

		if (!isBindableMissing && retypedIndexes.Count is 0 && !isReturnTypeChanged)
		{
			return null;
		}

		if (!DoesEveryPropertyValueFitTheRetypedSignature(compilation, site, symbol, offset, retypedIndexes, isReturnTypeChanged))
		{
			return null;
		}

		if (isReturnTypeChanged && !DoesEveryReturnedValueKeepItsType(callback.SemanticModel, symbol.ReturnType, body))
		{
			return null;
		}

		var usedNames = CallbackStubs.CollectIdentifierNames(method);
		if (isBindableMissing && usedNames.Contains(delegateParameters[0].Name))
		{
			return null;
		}

		if (await HasReferenceOutsideAttributesAsync(symbol, site.Solution, cancellationToken).ConfigureAwait(false))
		{
			return null;
		}

		var typedLocalIndexes = retypedIndexes.Where(index => IsReadAsDeveloperType(callback.SemanticModel, method, symbol, body, index)).ToList();
		if (DoAttributesMentionAnyName(method, typedLocalIndexes.Select(index => symbol.Parameters[index].Name)))
		{
			return null;
		}

		if (isBindableMissing)
		{
			usedNames.Add(delegateParameters[0].Name);
		}

		if (RewriteSignature(method, symbol, site, callback.SemanticModel, retypedIndexes, isReturnTypeChanged, isBindableMissing, typedLocalIndexes, usedNames, callback.DefaultIndentationUnit) is not MethodDeclarationSyntax fixedMethod)
		{
			return null;
		}

		var title = string.Format(CultureInfo.CurrentCulture, CodeFixResources.UseDelegateSignatureTitle, symbol.Name, site.DelegateType.Name);
		return new FixPlan(title, site.Solution.WithDocumentSyntaxRoot(callback.Document.Id, callback.Root.ReplaceNode(method, fixedMethod)));
	}

	static bool HasMissingOrDuplicateParameterNames(MethodDeclarationSyntax method)
	{
		var parameters = method.ParameterList.Parameters;
		return parameters.Any(static parameter => parameter.Identifier.IsMissing)
			|| parameters.Select(static parameter => parameter.Identifier.ValueText).Distinct(StringComparer.Ordinal).Count() != parameters.Count;
	}

	// The cast back to the developer's type unboxes the stored value, and unboxing needs the exact type: (int)boxedLong and (int)null both throw.
	static bool DoesEveryPropertyValueFitTheRetypedSignature(Compilation compilation, AttributeSite site, IMethodSymbol symbol, int offset, List<int> retypedIndexes, bool isReturnTypeChanged)
	{
		var isValueRetyped = retypedIndexes.Any(index => index + offset >= 1);
		if (!isValueRetyped && !isReturnTypeChanged)
		{
			return true;
		}

		if (site.FindValueType() is not ITypeSymbol valueType)
		{
			return false;
		}

		return retypedIndexes.Where(index => index + offset >= 1).All(index => AcceptsEveryValue(compilation, symbol.Parameters[index].Type, valueType))
			&& (!isReturnTypeChanged || IsReturnedValueStoredAs(compilation, symbol.ReturnType, valueType));
	}

	// Returning object drops the declared return type as the target type, so 1 in a double method would box an int and new(4) would no longer compile.
	static bool DoesEveryReturnedValueKeepItsType(SemanticModel semanticModel, ITypeSymbol returnType, SyntaxNode body)
	{
		var returnedExpressions = body is ArrowExpressionClauseSyntax arrow
			? [arrow.Expression]
			: body.DescendantNodes(static node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
				.OfType<ReturnStatementSyntax>()
				.Select(static statement => statement.Expression)
				.OfType<ExpressionSyntax>()
				.ToList();

		return returnedExpressions.All(expression => DoesReturnedValueKeepItsType(semanticModel, returnType, expression));
	}

	// Boxing an int? gives the same object as boxing its int or null, so those conversions stay valid.
	static bool DoesReturnedValueKeepItsType(SemanticModel semanticModel, ITypeSymbol returnType, ExpressionSyntax expression)
	{
		var conversion = semanticModel.GetConversion(expression);
		if (conversion.IsConditionalExpression && expression is ConditionalExpressionSyntax conditional)
		{
			return DoesArmKeepItsType(semanticModel, returnType, conditional.WhenTrue) && DoesArmKeepItsType(semanticModel, returnType, conditional.WhenFalse);
		}

		if (conversion.IsSwitchExpression && expression is SwitchExpressionSyntax switchExpression)
		{
			return switchExpression.Arms.All(arm => DoesArmKeepItsType(semanticModel, returnType, arm.Expression));
		}

		return conversion.IsIdentity
			|| (IsNullableValueType(returnType) && conversion.IsNullLiteral)
			|| (conversion.IsNullable && semanticModel.GetTypeInfo(expression).Type is ITypeSymbol valueType && IsNullableOf(returnType, valueType));
	}

	static bool DoesArmKeepItsType(SemanticModel semanticModel, ITypeSymbol returnType, ExpressionSyntax arm) =>
		arm is ThrowExpressionSyntax || DoesReturnedValueKeepItsType(semanticModel, returnType, arm);

	static bool AcceptsEveryValue(Compilation compilation, ITypeSymbol parameterType, ITypeSymbol valueType)
	{
		if (SymbolEqualityComparer.Default.Equals(parameterType, valueType))
		{
			return true;
		}

		if (parameterType.IsReferenceType)
		{
			var conversion = compilation.ClassifyConversion(valueType, parameterType);
			return conversion.IsImplicit && (conversion.IsReference || conversion.IsBoxing);
		}

		return IsNullableOf(parameterType, valueType) && !IsNullableValueType(valueType);
	}

	static bool IsReturnedValueStoredAs(Compilation compilation, ITypeSymbol returnType, ITypeSymbol valueType)
	{
		if (SymbolEqualityComparer.Default.Equals(returnType, valueType) || IsNullableOf(valueType, returnType))
		{
			return true;
		}

		if (!valueType.IsReferenceType)
		{
			return false;
		}

		var conversion = compilation.ClassifyConversion(returnType, valueType);
		return conversion.IsImplicit && (conversion.IsReference || conversion.IsBoxing);
	}

	static bool IsNullableOf(ITypeSymbol nullableType, ITypeSymbol underlyingType) =>
		IsNullableValueType(nullableType) && nullableType is INamedTypeSymbol { TypeArguments.Length: 1 } nullable && SymbolEqualityComparer.Default.Equals(nullable.TypeArguments[0], underlyingType);

	static bool IsNullableValueType(ITypeSymbol type) => type.OriginalDefinition.SpecialType is SpecialType.System_Nullable_T;

	static List<IdentifierNameSyntax> FindUses(SemanticModel semanticModel, SyntaxNode body, IParameterSymbol parameter) =>
		[.. body.DescendantNodes().OfType<IdentifierNameSyntax>().Where(name => name.Identifier.ValueText == parameter.Name && SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(name).Symbol, parameter))];

	static async Task<bool> HasReferenceOutsideAttributesAsync(IMethodSymbol method, Solution solution, CancellationToken cancellationToken)
	{
		foreach (var reference in await SymbolFinder.FindReferencesAsync(method, solution, cancellationToken).ConfigureAwait(false))
		{
			foreach (var location in reference.Locations)
			{
				if (await IsInGeneratorOutputAsync(location.Document, cancellationToken).ConfigureAwait(false))
				{
					continue;
				}

				if (await location.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not SyntaxNode root
					|| !root.FindNode(location.Location.SourceSpan).AncestorsAndSelf().OfType<AttributeArgumentSyntax>().Any())
				{
					return true;
				}
			}
		}

		return false;
	}

	// The generators write the callback name into their own output as an argument, which is no use of the method that would stop the signature from changing.
	static async Task<bool> IsInGeneratorOutputAsync(Document document, CancellationToken cancellationToken) =>
		document is SourceGeneratedDocument
		&& await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) is SyntaxTree tree
		&& DeclaredBindablePropertyFields.IsGeneratorOutput(tree);

	// A read that is not already a cast needs the developer's type back; a local of that type keeps the developer's null checks, struct copies and nameof text as they were.
	static bool IsReadAsDeveloperType(SemanticModel semanticModel, MethodDeclarationSyntax method, IMethodSymbol symbol, SyntaxNode body, int index)
	{
		var typeText = method.ParameterList.Parameters[index].Type?.ToString() ?? string.Empty;
		// The whole method is scanned because a #if between the signature and the body can hold another target framework's body.
		return FindUses(semanticModel, body, symbol.Parameters[index]).Any(use => !NameofSyntax.IsInsideNameof(use) && !IsAlreadyCastTo(use, typeText))
			|| CallbackStubs.CollectDisabledTextIdentifierNames(method).Contains(symbol.Parameters[index].Name);
	}

	// A renamed parameter breaks an attribute that points at it by name, such as [return: NotNullIfNotNull(nameof(value))].
	static bool DoAttributesMentionAnyName(MethodDeclarationSyntax method, IEnumerable<string> names)
	{
		var nameSet = new HashSet<string>(names, StringComparer.Ordinal);
		return method.AttributeLists.Concat(method.ParameterList.Parameters.SelectMany(static parameter => parameter.AttributeLists))
			.SelectMany(static attributeList => attributeList.DescendantNodes())
			.Any(node => node switch
			{
				IdentifierNameSyntax identifier => nameSet.Contains(identifier.Identifier.ValueText),
				LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => nameSet.Contains(literal.Token.ValueText),
				_ => false,
			});
	}

	static MethodDeclarationSyntax RenameParametersInDocumentation(MethodDeclarationSyntax method, IReadOnlyDictionary<string, string> newNamesByOldName)
	{
		var documentedNames = method.DescendantNodes(descendIntoTrivia: true).OfType<XmlNameAttributeSyntax>().Where(name => newNamesByOldName.ContainsKey(name.Identifier.Identifier.ValueText)).ToList();
		return method.ReplaceNodes(documentedNames, (original, _) => original.WithIdentifier(IdentifierName(Identifier(newNamesByOldName[original.Identifier.Identifier.ValueText])).WithTriviaFrom(original.Identifier)));
	}

	static MethodDeclarationSyntax? RewriteSignature(MethodDeclarationSyntax method, IMethodSymbol symbol, AttributeSite site, SemanticModel semanticModel, List<int> retypedIndexes, bool isReturnTypeChanged, bool isBindableMissing, List<int> typedLocalIndexes, HashSet<string> usedNames, string defaultIndentationUnit)
	{
		var delegateParameters = site.DelegateInvoke.Parameters;
		var offset = isBindableMissing ? 1 : 0;
		var position = method.SpanStart;
		var newNamesByIndex = new Dictionary<int, string>();
		foreach (var index in typedLocalIndexes)
		{
			var delegateName = delegateParameters[index + offset].Name;
			var newName = usedNames.Contains(delegateName) ? CallbackStubs.CreateLocalName(symbol.Parameters[index].Name + "Object", usedNames) : delegateName;
			usedNames.Add(newName.TrimStart('@'));
			newNamesByIndex[index] = newName;
		}

		var methodWithDocumentation = RenameParametersInDocumentation(method, newNamesByIndex.ToDictionary(entry => symbol.Parameters[entry.Key].Name, static entry => entry.Value, StringComparer.Ordinal));
		var parameters = methodWithDocumentation.ParameterList.Parameters;
		var rebuiltParameters = new List<ParameterSyntax>();
		for (var index = 0; index < parameters.Count; index++)
		{
			var parameter = parameters[index];
			if (retypedIndexes.Contains(index) && parameter.Type is TypeSyntax oldType)
			{
				parameter = parameter.WithType(ParseTypeName(CallbackStubs.FormatType(delegateParameters[index + offset].Type, semanticModel, position)).WithTriviaFrom(oldType));
			}

			if (newNamesByIndex.TryGetValue(index, out var newName))
			{
				parameter = parameter.WithIdentifier(Identifier(parameter.Identifier.LeadingTrivia, newName, parameter.Identifier.TrailingTrivia));
			}

			rebuiltParameters.Add(parameter);
		}

		var separators = parameters.GetSeparators().ToList();
		if (isBindableMissing)
		{
			var bindableType = ParseTypeName(CallbackStubs.FormatType(delegateParameters[0].Type, semanticModel, position)).WithTrailingTrivia(Space);
			var bindable = Parameter(Identifier(delegateParameters[0].Name)).WithType(bindableType);
			if (rebuiltParameters.Count > 0)
			{
				bindable = bindable.WithLeadingTrivia(rebuiltParameters[0].GetLeadingTrivia());
				rebuiltParameters[0] = rebuiltParameters[0].WithLeadingTrivia(TriviaList());
				separators.Insert(0, Token(TriviaList(), SyntaxKind.CommaToken, TriviaList(Space)));
			}

			rebuiltParameters.Insert(0, bindable);
		}

		var fixedMethod = methodWithDocumentation.WithParameterList(methodWithDocumentation.ParameterList.WithParameters(SeparatedList(rebuiltParameters, separators)));
		if (isReturnTypeChanged)
		{
			fixedMethod = ReplaceReturnTypeWithDelegateReturnType(fixedMethod, symbol, site, semanticModel, position);
		}

		if (newNamesByIndex.Count is 0)
		{
			return fixedMethod;
		}

		var declarationTexts = newNamesByIndex.OrderBy(static entry => entry.Key)
			.Select(entry => $"var {method.ParameterList.Parameters[entry.Key].Identifier.Text} = ({method.ParameterList.Parameters[entry.Key].Type}){entry.Value};")
			.ToList();
		return InsertDeclarationsAtStart(fixedMethod, declarationTexts, symbol.ReturnsVoid, SourceLayout.GetIndentationUnit(method, defaultIndentationUnit));
	}

	static MethodDeclarationSyntax ReplaceReturnTypeWithDelegateReturnType(MethodDeclarationSyntax fixedMethod, IMethodSymbol symbol, AttributeSite site, SemanticModel semanticModel, int position)
	{
		var returnTypeText = CallbackStubs.FormatType(site.DelegateInvoke.ReturnType, semanticModel, position);
		var isReturnTypeNullable = symbol.ReturnType.NullableAnnotation is NullableAnnotation.Annotated || symbol.ReturnType.OriginalDefinition.SpecialType is SpecialType.System_Nullable_T;
		var areAnnotationsEnabled = semanticModel.GetNullableContext(position).AnnotationsEnabled();
		var nullableSuffix = areAnnotationsEnabled && isReturnTypeNullable && !returnTypeText.EndsWith("?", StringComparison.Ordinal) ? "?" : string.Empty;
		return fixedMethod.WithReturnType(ParseTypeName(returnTypeText + nullableSuffix).WithTriviaFrom(fixedMethod.ReturnType));
	}

	static bool IsAlreadyCastTo(IdentifierNameSyntax use, string typeText) =>
		use.Parent is CastExpressionSyntax cast && cast.Expression == use && string.Equals(cast.Type.ToString(), typeText, StringComparison.Ordinal);

	static FixPlan? CreateAddImplementationPlan(AttributeSite site, CallbackMember callback)
	{
		if (callback.Declaration is not MethodDeclarationSyntax { Body: null, ExpressionBody: null } definition
			|| callback.Symbol is not IMethodSymbol { IsPartialDefinition: true, PartialImplementationPart: null, IsGenericMethod: false } symbol
			|| SymbolMatching.HasAttribute(symbol, conditionalAttributeMetadataName)
			|| symbol.Parameters.Length != site.DelegateInvoke.Parameters.Length
			|| !SymbolEqualityComparer.Default.Equals(symbol.ReturnType, site.DelegateInvoke.ReturnType))
		{
			return null;
		}

		var modifiers = string.Concat(definition.Modifiers.Select(static modifier => modifier.Text + " "));
		var parameters = string.Join(", ", definition.ParameterList.Parameters.Select(static parameter => parameter.WithAttributeLists([]).WithoutTrivia().ToString()));
		var signature = $"{modifiers}{definition.ReturnType.WithoutTrivia()} {definition.Identifier.Text}({parameters})";
		var position = definition.SpanStart;
		var defaultValue = string.Empty;
		if (site.ArgumentName is creatorArgumentName)
		{
			if (site.FindValueType() is not ITypeSymbol valueType)
			{
				return null;
			}

			defaultValue = CallbackStubs.CreateDefaultValueExpression(valueType, callback.SemanticModel, position);
		}

		var valueParameterName = symbol.Parameters.Length > 1 ? symbol.Parameters[1].Name : string.Empty;
		var lines = CallbackStubs.CreateBodyLines(signature, site.ArgumentName, valueParameterName, defaultValue);
		var definitionEndsLine = definition.GetTrailingTrivia().Any(static trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia));
		if (!definitionEndsLine || SourceLayout.CreateMember(definition, SourceLayout.GetIndentation(definition), lines, startsWithBlankLine: true) is not MemberDeclarationSyntax implementation)
		{
			return null;
		}

		var title = string.Format(CultureInfo.CurrentCulture, CodeFixResources.ImplementPartialCallbackTitle, symbol.Name);
		return new FixPlan(title, site.Solution.WithDocumentSyntaxRoot(callback.Document.Id, callback.Root.InsertNodesAfter(definition, [implementation])));
	}

	static FixPlan? CreateMakeInternalPlan(AttributeSite site, CallbackMember callback)
	{
		var symbol = callback.Symbol;
		if (!symbol.IsStatic
			|| symbol.DeclaredAccessibility is not (Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
			|| symbol.ContainingType is not INamedTypeSymbol containingType
			|| !callback.SemanticModel.Compilation.IsSymbolAccessibleWithin(containingType, site.Host)
			|| !ConvertsToDelegate(callback.SemanticModel.Compilation, symbol, site.DelegateType)
			|| GetMemberToEdit(callback.Declaration) is not MemberDeclarationSyntax member)
		{
			return null;
		}

		var internalMember = DeclarationModifiers.SetAccessibility<MemberDeclarationSyntax>(member, Accessibility.Internal);
		var title = string.Format(CultureInfo.CurrentCulture, CodeFixResources.MakeCallbackInternalTitle, symbol.Name);
		return new FixPlan(title, site.Solution.WithDocumentSyntaxRoot(callback.Document.Id, callback.Root.ReplaceNode(member, internalMember)));
	}

	static bool ConvertsToDelegate(Compilation compilation, ISymbol symbol, INamedTypeSymbol delegateType) => symbol switch
	{
		IMethodSymbol method => IsFixableMethod(method) && CallbackMethodResolver.HasShapeOfDelegate(compilation, method, delegateType),
		IFieldSymbol field => compilation.ClassifyConversion(field.Type, delegateType).IsImplicit,
		IPropertySymbol property => compilation.ClassifyConversion(property.Type, delegateType).IsImplicit,
		_ => false,
	};

	static MemberDeclarationSyntax? GetMemberToEdit(SyntaxNode declaration) => declaration switch
	{
		MethodDeclarationSyntax method => method,
		PropertyDeclarationSyntax property => property,
		VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Variables.Count: 1, Parent: FieldDeclarationSyntax field } } => field,
		_ => null
	};

	sealed class AttributeSite(Solution solution, Document document, SyntaxNode root, SemanticModel semanticModel, AttributeArgumentSyntax argument, AttributeSyntax attribute, CallbackMethodResolver.CallbackKind kind, TypeDeclarationSyntax hostDeclaration, INamedTypeSymbol host, INamedTypeSymbol delegateType, IMethodSymbol delegateInvoke, string defaultIndentationUnit)
	{
		public string DefaultIndentationUnit { get; } = defaultIndentationUnit;

		public Solution Solution { get; } = solution;

		public Document Document { get; } = document;

		public SyntaxNode Root { get; } = root;

		public SemanticModel SemanticModel { get; } = semanticModel;

		public AttributeArgumentSyntax Argument { get; } = argument;

		public CallbackMethodResolver.CallbackKind Kind { get; } = kind;

		public string ArgumentName => Kind.ArgumentName;

		public TypeDeclarationSyntax HostDeclaration { get; } = hostDeclaration;

		public INamedTypeSymbol Host { get; } = host;

		public INamedTypeSymbol DelegateType { get; } = delegateType;

		public IMethodSymbol DelegateInvoke { get; } = delegateInvoke;

		// An attached property's target is any bindable object, not the host, so only a regular property can read its host from 'bindable'.
		public bool IsRegularBindableProperty => attribute.Parent?.Parent is PropertyDeclarationSyntax;

		public ITypeSymbol? FindValueType()
		{
			if (attribute.Parent?.Parent is PropertyDeclarationSyntax property)
			{
				return (SemanticModel.GetDeclaredSymbol(property) as IPropertySymbol)?.Type;
			}

			var attributeName = attribute.Name.DescendantNodesAndSelf().OfType<GenericNameSyntax>().FirstOrDefault();
			if (attributeName?.TypeArgumentList.Arguments.Count is not 1
				|| SemanticModel.GetTypeInfo(attributeName.TypeArgumentList.Arguments[0]).Type is not ITypeSymbol typeArgument)
			{
				return null;
			}

			return typeArgument.IsValueType && typeArgument.OriginalDefinition.SpecialType is not SpecialType.System_Nullable_T && IsNullableArgumentTrue()
				? SemanticModel.Compilation.GetSpecialType(SpecialType.System_Nullable_T).Construct(typeArgument)
				: typeArgument;
		}

		// Without a creator, a nullable attached property of a value type defaults to null, so the stub has to return the nullable default.
		bool IsNullableArgumentTrue() =>
			attribute.ArgumentList?.Arguments.Any(argument => argument.NameEquals?.Name.Identifier.ValueText is "IsNullable" && SemanticModel.GetConstantValue(argument.Expression).Value is true) is true;
	}

	sealed class CallbackMember(Document document, SyntaxNode root, SemanticModel semanticModel, SyntaxNode declaration, ISymbol symbol, string defaultIndentationUnit)
	{
		public string DefaultIndentationUnit { get; } = defaultIndentationUnit;

		public Document Document { get; } = document;

		public SyntaxNode Root { get; } = root;

		public SemanticModel SemanticModel { get; } = semanticModel;

		public SyntaxNode Declaration { get; } = declaration;

		public ISymbol Symbol { get; } = symbol;
	}

	sealed class GeneratedMethodOwner(INamedTypeSymbol host, string methodName, string documentPath, int argumentStart)
	{
		public INamedTypeSymbol Host { get; } = host;

		public string MethodName { get; } = methodName;

		public string DocumentPath { get; } = documentPath;

		public int ArgumentStart { get; } = argumentStart;
	}

	sealed class GenerateMethodEdit(string methodName, IReadOnlyList<string> methodLines, AttributeArgumentSyntax argumentWithNameof)
	{
		public string MethodName { get; } = methodName;

		public IReadOnlyList<string> MethodLines { get; } = methodLines;

		public AttributeArgumentSyntax ArgumentWithNameof { get; } = argumentWithNameof;
	}

	sealed class FixPlan(string title, Solution fixedSolution)
	{
		public string Title { get; } = title;

		public Solution FixedSolution { get; } = fixedSolution;
	}
}