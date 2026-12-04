using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Editing;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// The edits of one fix over one document. Several diagnostics share one session, so an edit that two diagnostics need, such as adding 'partial' to the same class, is made once.
/// </summary>
sealed class DocumentFixSession(DocumentEditor editor, string equivalenceKey, CancellationToken cancellationToken)
{
	readonly HashSet<SyntaxNode> editedNodes = [];

	public DocumentEditor Editor { get; } = editor;

	public string EquivalenceKey { get; } = equivalenceKey;

	public CancellationToken CancellationToken { get; } = cancellationToken;

	public SyntaxNode OriginalRoot => Editor.OriginalRoot;

	public SemanticModel SemanticModel => Editor.SemanticModel;

	public bool TryMarkEdited(SyntaxNode node) => editedNodes.Add(node);
}