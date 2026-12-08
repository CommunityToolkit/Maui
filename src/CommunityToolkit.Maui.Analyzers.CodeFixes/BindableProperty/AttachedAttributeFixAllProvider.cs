using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Fixes that stay in one document are applied in one editor pass per document; a fix that edits the document of another type is merged from the single fixes instead.
/// </summary>
sealed class AttachedAttributeFixAllProvider(FixAllProvider sameDocumentProvider) : FixAllProvider
{
	public override IEnumerable<FixAllScope> GetSupportedFixAllScopes() => [FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution];

	public override Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext) =>
		fixAllContext.CodeActionEquivalenceKey is BindablePropertyEquivalenceKeys.MakeAttachedPropertyTypePublic
			? WellKnownFixAllProviders.BatchFixer.GetFixAsync(fixAllContext)
			: sameDocumentProvider.GetFixAsync(fixAllContext);
}