using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace CommunityToolkit.Maui.SourceGenerators.Models;

/// <summary>
/// The callback resolver's location-free result, shared by the generator and the callback analyzer. It holds only values, never a <see cref="Location"/>, <see cref="ISymbol"/> or syntax node.
/// </summary>
public sealed record DiagnosticInfo(string DescriptorId, string FilePath, TextSpan TextSpan, EquatableArray<string> MessageArguments, EquatableArray<SourceLocationInfo> AdditionalLocations = default)
{
	public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location? location, params string[] messageArguments)
	{
		var arguments = messageArguments.ToImmutableArray().AsEquatableArray();

		if (location is null || location.SourceTree is null)
		{
			return new DiagnosticInfo(descriptor.Id, string.Empty, default, arguments);
		}

		return new DiagnosticInfo(descriptor.Id, location.SourceTree.FilePath, location.SourceSpan, arguments);
	}

	/// <summary>
	/// Points the diagnostic at the source declaration of <paramref name="symbol"/>, so a code fix can edit it. Nothing is added for a symbol that has no source, such as one from another assembly.
	/// </summary>
	public DiagnosticInfo AddDeclarationLocationOf(ISymbol? symbol)
	{
		if (symbol is null || symbol.DeclaringSyntaxReferences.Length is not 1 || symbol.DeclaringSyntaxReferences[0] is not SyntaxReference reference || reference.SyntaxTree.FilePath.Length is 0)
		{
			return this;
		}

		var location = new SourceLocationInfo(reference.SyntaxTree.FilePath, reference.Span);
		return this with { AdditionalLocations = AdditionalLocations.AsImmutableArray().IsDefaultOrEmpty ? ImmutableArray.Create(location) : AdditionalLocations.AsImmutableArray().Add(location) };
	}

	/// <summary>
	/// Points the diagnostic at every source declaration of <paramref name="symbol"/>, so a code fix can edit each part of a partial type. Nothing is added for a symbol that has no source.
	/// </summary>
	public DiagnosticInfo AddDeclarationLocationsOf(ISymbol symbol)
	{
		var result = this;
		foreach (var reference in symbol.DeclaringSyntaxReferences)
		{
			if (reference.SyntaxTree.FilePath.Length is not 0)
			{
				var locations = result.AdditionalLocations.AsImmutableArray();
				var location = new SourceLocationInfo(reference.SyntaxTree.FilePath, reference.Span);
				result = result with { AdditionalLocations = locations.IsDefaultOrEmpty ? ImmutableArray.Create(location) : locations.Add(location) };
			}
		}

		return result;
	}
}

/// <summary>
/// A span of a source file, as values only, so a <see cref="DiagnosticInfo"/> stays comparable between generator runs.
/// </summary>
public readonly record struct SourceLocationInfo(string FilePath, TextSpan TextSpan);