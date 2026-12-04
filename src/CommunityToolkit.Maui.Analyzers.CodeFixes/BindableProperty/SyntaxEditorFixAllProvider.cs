using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Editing;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// The edits of one fix over one document. Several diagnostics share one session, so an edit that two diagnostics need, such as adding 'partial' to the same class, is made once.
/// </summary>
sealed class DocumentFixSession(DocumentEditor editor, string equivalenceKey)
{
	readonly HashSet<SyntaxNode> editedNodes = [];

	public DocumentEditor Editor { get; } = editor;

	public string EquivalenceKey { get; } = equivalenceKey;

	public SyntaxNode OriginalRoot => Editor.OriginalRoot;

	public SemanticModel SemanticModel => Editor.SemanticModel;

	public bool TryMarkEdited(SyntaxNode node) => editedNodes.Add(node);
}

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
		var session = new DocumentFixSession(editor, equivalenceKey);

		foreach (var diagnostic in diagnostics.OrderBy(static diagnostic => diagnostic.Location.SourceSpan.Start))
		{
			applyFix(session, diagnostic);
		}

		return editor.GetChangedDocument();
	}
}
