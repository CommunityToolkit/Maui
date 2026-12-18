using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// The edits of one fix over one document. Several diagnostics share one session, so an edit that two diagnostics need, such as adding 'partial' to the same class, is made once.
/// </summary>
sealed class DocumentFixSession(DocumentEditor editor, string equivalenceKey, CancellationToken cancellationToken)
{
	readonly HashSet<SyntaxNode> editedNodes = [];
	readonly HashSet<SyntaxNode> nodesMadePartial = [];

	public DocumentEditor Editor { get; } = editor;

	public string EquivalenceKey { get; } = equivalenceKey;

	public CancellationToken CancellationToken { get; } = cancellationToken;

	public SyntaxNode OriginalRoot => Editor.OriginalRoot;

	public SemanticModel SemanticModel => Editor.SemanticModel;

	public bool TryMarkEdited(SyntaxNode node) => editedNodes.Add(node);

	/// <summary>
	/// Adds 'partial' to each declaration around <paramref name="node"/> that lacks it. Containing types are shared between diagnostics, so each is edited once.
	/// </summary>
	public void AddPartialToContainingTypes(SyntaxNode node)
	{
		foreach (var containingType in node.Ancestors().OfType<TypeDeclarationSyntax>())
		{
			AddPartialIfMissing(containingType);
		}
	}

	public void AddPartialIfMissing(TypeDeclarationSyntax type)
	{
		if (!type.Modifiers.Any(SyntaxKind.PartialKeyword) && nodesMadePartial.Add(type))
		{
			Editor.ReplaceNode(type, static (node, _) => DeclarationModifiers.AddPartial((TypeDeclarationSyntax)node));
		}
	}
}