using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Editing;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

static class SyntaxEditorFixAllProvider
{
	public static FixAllProvider Create(Action<DocumentFixSession, Diagnostic> applyFix, Func<Document, CancellationToken, Task<Document>>? finishDocumentAsync = null) =>
		FixAllProvider.Create(async (fixAllContext, document, diagnostics) =>
			fixAllContext.CodeActionEquivalenceKey is string equivalenceKey
				? await EditDocumentAsync(document, diagnostics, equivalenceKey, applyFix, fixAllContext.CancellationToken, finishDocumentAsync).ConfigureAwait(false)
				: null);

	/// <param name="finishDocumentAsync">Runs on the edited document, for work that needs the new syntax tree to be bound, such as adding using directives.</param>
	public static async Task<Document> EditDocumentAsync(Document document, IEnumerable<Diagnostic> diagnostics, string equivalenceKey, Action<DocumentFixSession, Diagnostic> applyFix, CancellationToken cancellationToken, Func<Document, CancellationToken, Task<Document>>? finishDocumentAsync = null)
	{
		var editor = await DocumentEditor.CreateAsync(document, cancellationToken).ConfigureAwait(false);
		var session = new DocumentFixSession(editor, equivalenceKey, cancellationToken);

		foreach (var diagnostic in diagnostics.OrderBy(static diagnostic => diagnostic.Location.SourceSpan.Start))
		{
			applyFix(session, diagnostic);
		}

		var editedDocument = editor.GetChangedDocument();
		return finishDocumentAsync is null ? editedDocument : await finishDocumentAsync(editedDocument, cancellationToken).ConfigureAwait(false);
	}
}