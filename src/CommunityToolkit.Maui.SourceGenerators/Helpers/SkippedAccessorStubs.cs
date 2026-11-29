using System.Collections.Immutable;
using System.Text;
using CommunityToolkit.Maui.SourceGenerators.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CommunityToolkit.Maui.SourceGenerators.Helpers;

/// <summary>
/// The implementation parts that the generator writes for the partial Get/Set accessors of an attached property it skips.
/// Without them the compiler reports CS8795, a declaration error that makes `dotnet build` drop every analyzer diagnostic, including the one that explains the skip.
/// </summary>
static class SkippedAccessorStubs
{
	const string throwingBody = "throw null!";

	public static ImmutableArray<SkippedPropertyStub> Create(INamedTypeSymbol hostSymbol, string propertyName, ImmutableArray<AttachedBindablePropertyRules.AttachedAttributeIdentity> allHostAttributes)
	{
		// Of several attributes with one name the first may still generate the accessors, and a second implementation would clash with it.
		var isNameUnique = allHostAttributes.Count(identity => identity.Name.Equals(propertyName, StringComparison.Ordinal)) <= 1;
		if (!isNameUnique || GeneratedTypeNames.FindFileLocalType(hostSymbol) is not null)
		{
			return ImmutableArray<SkippedPropertyStub>.Empty;
		}

		var stubs = ImmutableArray.CreateBuilder<SkippedPropertyStub>();
		AddStubs(stubs, hostSymbol, "Get" + propertyName, parameterCount: 1);
		AddStubs(stubs, hostSymbol, "Set" + propertyName, parameterCount: 2);
		return stubs.ToImmutable();
	}

	static void AddStubs(ImmutableArray<SkippedPropertyStub>.Builder stubs, INamedTypeSymbol hostSymbol, string accessorName, int parameterCount)
	{
		foreach (var method in AttachedBindablePropertyRules.FindDeclaredPartialAccessorCandidates(hostSymbol, accessorName, parameterCount))
		{
			var canWriteImplementationPart = method.PartialImplementationPart is null
				&& method.Arity is 0
				&& method.RefKind is RefKind.None
				&& method.Parameters.All(static parameter => parameter.RefKind is RefKind.None)
				&& method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is MethodDeclarationSyntax;
			if (canWriteImplementationPart && method.DeclaringSyntaxReferences[0].GetSyntax() is MethodDeclarationSyntax methodSyntax)
			{
				stubs.Add(new SkippedPropertyStub(CreateDeclaration(method, methodSyntax), NeedsUnsafeHost: false));
			}
		}
	}

	static string CreateDeclaration(IMethodSymbol method, MethodDeclarationSyntax methodSyntax)
	{
		var declaration = new StringBuilder();
		foreach (var modifier in methodSyntax.Modifiers)
		{
			declaration.Append(modifier.ValueText).Append(' ');
		}

		declaration.Append(method.ReturnsVoid ? "void" : BindablePropertyAttributeSourceGenerator.GetFormattedReturnType(method.ReturnType))
			.Append(' ')
			.Append(GeneratedTypeNames.EscapeIdentifier(method.Name))
			.Append('(');

		for (var index = 0; index < method.Parameters.Length; index++)
		{
			var parameter = method.Parameters[index];
			declaration.Append(index > 0 ? ", " : string.Empty)
				.Append(index is 0 && method.IsExtensionMethod ? "this " : string.Empty)
				.Append(BindablePropertyAttributeSourceGenerator.GetFormattedReturnType(parameter.Type))
				.Append(' ')
				.Append(GeneratedTypeNames.EscapeIdentifier(parameter.Name));
		}

		return declaration.Append(") => ").Append(throwingBody).Append(';').ToString();
	}
}