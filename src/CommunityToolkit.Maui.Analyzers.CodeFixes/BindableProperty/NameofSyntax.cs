using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

static class NameofSyntax
{
	// A name inside nameof only needs the member to exist, so it neither needs an instance nor a cast.
	public static bool IsInsideNameof(SyntaxNode node) =>
		node.AncestorsAndSelf().OfType<InvocationExpressionSyntax>().Any(static invocation => invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" });
}