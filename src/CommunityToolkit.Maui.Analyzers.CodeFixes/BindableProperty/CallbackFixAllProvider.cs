using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// Fixes the methods that MCTSG010 adds per document, so two of them in one type do not overlap. The other callback fixes edit one member each and use the batch fixer.
/// </summary>
sealed class CallbackFixAllProvider : FixAllProvider
{
	public static CallbackFixAllProvider Instance { get; } = new();

	static readonly FixAllProvider generateMethodsProvider = FixAllProvider.Create(static async (fixAllContext, document, diagnostics) =>
	{
		// A containing type covers every part of a partial type, and the parts can sit in other documents, so each method's one owner is picked from the whole project.
		var scopeDiagnostics = fixAllContext.Scope is FixAllScope.Document or FixAllScope.ContainingMember
			? diagnostics
			: (await fixAllContext.GetAllDiagnosticsAsync(document.Project).ConfigureAwait(false)).Where(static diagnostic => diagnostic.Id == BindablePropertyGeneratorDiagnostics.CallbackMethodNotFound.Id).ToImmutableArray();
		return await CallbackCodeFixProvider.GenerateMethodsAsync(document, diagnostics, scopeDiagnostics, fixAllContext.CancellationToken).ConfigureAwait(false);
	});

	public override IEnumerable<FixAllScope> GetSupportedFixAllScopes() => WellKnownFixAllProviders.BatchFixer.GetSupportedFixAllScopes();

	public override Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext) =>
		fixAllContext.CodeActionEquivalenceKey is BindablePropertyEquivalenceKeys.GenerateCallbackMethod
			? generateMethodsProvider.GetFixAsync(fixAllContext)
			: WellKnownFixAllProviders.BatchFixer.GetFixAsync(fixAllContext);
}