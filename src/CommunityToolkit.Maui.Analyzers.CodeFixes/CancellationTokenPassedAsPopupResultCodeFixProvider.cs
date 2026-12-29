using System.Collections.Immutable;
using System.Composition;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace CommunityToolkit.Maui.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CancellationTokenPassedAsPopupResultCodeFixProvider)), Shared]
public class CancellationTokenPassedAsPopupResultCodeFixProvider : CodeFixProvider
{
	public sealed override ImmutableArray<string> FixableDiagnosticIds { get; } = [CancellationTokenPassedAsPopupResultAnalyzer.DiagnosticId];

	public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

	public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
	{
		var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
		var diagnostic = context.Diagnostics.First();

		if (root?.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not SyntaxNode node
			|| node.FirstAncestorOrSelf<ArgumentSyntax>() is not ArgumentSyntax resultArgument
			|| resultArgument.Parent is not ArgumentListSyntax argumentList
			|| !diagnostic.Properties.TryGetValue(CancellationTokenPassedAsPopupResultAnalyzer.TokenParameterNameProperty, out var tokenParameterName)
			|| tokenParameterName is null)
		{
			return;
		}

		context.RegisterCodeFix(
			CodeAction.Create(
				title: string.Format(CultureInfo.CurrentCulture, CodeFixResources.PassCancellationTokenAsTokenArgumentTitle, tokenParameterName),
				createChangedDocument: _ => Task.FromResult(context.Document.WithSyntaxRoot(root.ReplaceNode(argumentList, CreateNamedTokenArgumentList(argumentList, resultArgument, tokenParameterName)))),
				equivalenceKey: nameof(CodeFixResources.PassCancellationTokenAsTokenArgumentTitle)),
			diagnostic);
	}

	static ArgumentListSyntax CreateNamedTokenArgumentList(ArgumentListSyntax argumentList, ArgumentSyntax resultArgument, string tokenParameterName)
	{
		var tokenArgument = argumentList.Arguments.FirstOrDefault(argument => argument != resultArgument);
		var namedTokenArgument = tokenArgument is null
			? NameTokenArgument(resultArgument, tokenParameterName)
			: NameTokenArgument(tokenArgument, tokenParameterName).WithLeadingTrivia(resultArgument.GetLeadingTrivia());

		return argumentList.WithArguments(SingletonSeparatedList(namedTokenArgument));
	}

	static ArgumentSyntax NameTokenArgument(ArgumentSyntax argument, string tokenParameterName)
	{
		if (argument.NameColon is not null)
		{
			return argument;
		}

		var leadingTrivia = argument.GetLeadingTrivia();
		var trailingTrivia = argument.GetTrailingTrivia();

		return argument
			.WithoutTrivia()
			.WithNameColon(NameColon(IdentifierName(Identifier(TriviaList(), tokenParameterName, TriviaList())), Token(TriviaList(), Microsoft.CodeAnalysis.CSharp.SyntaxKind.ColonToken, TriviaList(Space))))
			.WithLeadingTrivia(leadingTrivia)
			.WithTrailingTrivia(trailingTrivia);
	}
}