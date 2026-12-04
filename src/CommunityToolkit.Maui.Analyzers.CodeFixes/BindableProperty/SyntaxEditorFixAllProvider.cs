using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Editing;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

static class SyntaxEditorFixAllProvider
{
	public static FixAllProvider Create(Action<DocumentFixSession, Diagnostic> applyFix) =>
		FixAllProvider.Create(async (fixAllContext, document, diagnostics) =>
			fixAllContext.CodeActionEquivalenceKey is string equivalenceKey
				? await EditDocumentAsync(document, diagnostics, equivalenceKey, applyFix, fixAllContext.CancellationToken).ConfigureAwait(false)
				: null);

	public static async Task<Document> EditDocumentAsync(Document document, IEnumerable<Diagnostic> diagnostics, string equivalenceKey, Action<DocumentFixSession, Diagnostic> applyFix, CancellationToken cancellationToken)
	{
		var editor = await DocumentEditor.CreateAsync(document, cancellationToken).ConfigureAwait(false);
		var session = new DocumentFixSession(editor, equivalenceKey, cancellationToken);

		foreach (var diagnostic in diagnostics.OrderBy(static diagnostic => diagnostic.Location.SourceSpan.Start))
		{
			applyFix(session, diagnostic);
		}

		return editor.GetChangedDocument();
	}
}