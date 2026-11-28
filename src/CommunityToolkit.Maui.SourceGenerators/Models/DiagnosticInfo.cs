using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace CommunityToolkit.Maui.SourceGenerators.Models;

/// <summary>
/// The callback resolver's location-free result, shared by the generator and the callback analyzer. It holds only values, never a <see cref="Location"/>, <see cref="ISymbol"/> or syntax node.
/// </summary>
public sealed record DiagnosticInfo(string DescriptorId, string FilePath, TextSpan TextSpan, EquatableArray<string> MessageArguments)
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

}