using System.Diagnostics.CodeAnalysis;
using System.Text;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// The implementation part that the generator writes for a partial [BindableProperty] it skips.
/// Without it the compiler reports CS9248, a declaration error that makes `dotnet build` drop every analyzer diagnostic, including the one that explains the skip.
/// </summary>
static class SkippedPropertyStubs
{
	const string throwingBody = "throw null!";

	public static bool TryCreate(IPropertySymbol propertySymbol, PropertyDeclarationSyntax propertyDeclarationSyntax, [NotNullWhen(true)] out SkippedPropertyStub? stub)
	{
		stub = null;

		// A file-local host cannot be named by the generated file, and an explicit interface implementation cannot be partial; the user's own errors stay.
		var canWriteImplementationPart = propertySymbol.IsPartialDefinition
			&& propertySymbol.PartialImplementationPart is null
			&& propertyDeclarationSyntax.ExplicitInterfaceSpecifier is null
			&& propertySymbol.ExplicitInterfaceImplementations.IsDefaultOrEmpty
			&& GeneratedTypeNames.FindFileLocalType(propertySymbol.ContainingType) is null;
		if (!canWriteImplementationPart || propertyDeclarationSyntax.AccessorList is not AccessorListSyntax accessorList)
		{
			return false;
		}

		var usesFieldBackedBody = propertyDeclarationSyntax.Initializer is not null && BindablePropertyRules.IsCSharp14OrNewer(propertyDeclarationSyntax.SyntaxTree);
		var declaration = new StringBuilder();
		AppendModifiers(declaration, propertyDeclarationSyntax.Modifiers);
		declaration.Append(GetRefKindText(propertySymbol.RefKind))
			.Append(BindablePropertyAttributeSourceGenerator.GetFormattedReturnType(propertySymbol.Type))
			.Append(' ')
			.Append(GeneratedTypeNames.EscapeIdentifier(propertySymbol.Name))
			.Append("\n{\n");

		foreach (var accessor in accessorList.Accessors)
		{
			var keyword = accessor.Keyword.ValueText;
			AppendModifiers(declaration, accessor.Modifiers);
			declaration.Append(keyword)
				.Append(" => ")
				.Append(GetAccessorBody(keyword, usesFieldBackedBody))
				.Append(";\n");
		}

		declaration.Append('}');
		var isUnsafeType = propertySymbol.Type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer;
		stub = new SkippedPropertyStub(declaration.ToString(), isUnsafeType && !propertyDeclarationSyntax.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.UnsafeKeyword)));
		return true;
	}

	// The initializer of a partial definition only compiles next to a field-backed accessor, and the field keyword exists from C# 14; older versions keep the user's own CS8050.
	static string GetAccessorBody(string accessorKeyword, bool usesFieldBackedBody) => (usesFieldBackedBody, accessorKeyword) switch
	{
		(false, _) => throwingBody,
		(true, "get") => "field",
		_ => "field = value"
	};

	static void AppendModifiers(StringBuilder declaration, SyntaxTokenList modifiers)
	{
		foreach (var modifier in modifiers)
		{
			declaration.Append(modifier.ValueText).Append(' ');
		}
	}

	static string GetRefKindText(RefKind refKind) => refKind switch
	{
		RefKind.Ref => "ref ",
		RefKind.RefReadOnly => "ref readonly ",
		_ => string.Empty
	};
}