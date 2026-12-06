using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

/// <summary>
/// The places in a method body that need an instance: 'this', 'base' and members used by their simple name.
/// </summary>
sealed class InstanceMemberUses
{
	InstanceMemberUses(List<SyntaxNode> nodesToRewrite, bool usesBase)
	{
		NodesToRewrite = nodesToRewrite;
		UsesBase = usesBase;
	}

	/// <summary>
	/// Each 'this' and each simple name of an instance member, in source order.
	/// </summary>
	public IReadOnlyList<SyntaxNode> NodesToRewrite { get; }

	public bool UsesBase { get; }

	public bool UsesInstance => NodesToRewrite.Count > 0 || UsesBase;

	public static InstanceMemberUses Find(SemanticModel semanticModel, SyntaxNode body)
	{
		var nodes = new List<SyntaxNode>();
		var usesBase = false;
		foreach (var node in body.DescendantNodes())
		{
			if (NameofSyntax.IsInsideNameof(node))
			{
				continue;
			}

			switch (node)
			{
				case BaseExpressionSyntax:
					usesBase = true;
					break;
				case ThisExpressionSyntax:
					nodes.Add(node);
					break;
				case SimpleNameSyntax simpleName when IsLookedUpInScope(simpleName) && IsInstanceMember(semanticModel, simpleName):
					nodes.Add(simpleName);
					break;
			}
		}

		return new InstanceMemberUses(nodes, usesBase);
	}

	// The right side of a member access, a named argument, an object or with initializer member and the first name of a property pattern path such as 'Padding.Left:' are looked up inside something else, not in the method's scope.
	static bool IsLookedUpInScope(SimpleNameSyntax name) => name.Parent switch
	{
		MemberAccessExpressionSyntax memberAccess => memberAccess.Name != name && !IsFirstNameOfPropertyPatternPath(name),
		QualifiedNameSyntax qualifiedName => qualifiedName.Right != name,
		MemberBindingExpressionSyntax => false,
		NameColonSyntax => false,
		NameEqualsSyntax => false,
		AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax { RawKind: (int)SyntaxKind.ObjectInitializerExpression or (int)SyntaxKind.WithInitializerExpression } } assignment => assignment.Left != name,
		_ => true,
	};

	static bool IsFirstNameOfPropertyPatternPath(SimpleNameSyntax name)
	{
		SyntaxNode current = name;
		while (current.Parent is MemberAccessExpressionSyntax parent && parent.Expression == current)
		{
			current = parent;
		}

		return current.Parent is ExpressionColonSyntax;
	}

	static bool IsInstanceMember(SemanticModel semanticModel, SimpleNameSyntax name)
	{
		var symbol = semanticModel.GetSymbolInfo(name).Symbol;
		return symbol switch
		{
			IFieldSymbol or IPropertySymbol or IEventSymbol => !symbol.IsStatic,
			IMethodSymbol { MethodKind: MethodKind.Ordinary } method => !method.IsStatic,
			_ => false,
		};
	}
}