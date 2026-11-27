using System.Collections.Immutable;
using CommunityToolkit.Maui.SourceGenerators.Helpers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace CommunityToolkit.Maui.SourceGenerators.Models;

/// <summary>
/// A diagnostic that can travel through an incremental pipeline: it holds only values, never a <see cref="Location"/>, <see cref="ISymbol"/> or syntax node, which would keep the compilation alive and break caching.
/// </summary>
public sealed record DiagnosticInfo(string DescriptorId, string FilePath, TextSpan TextSpan, LinePositionSpan LineSpan, EquatableArray<string> MessageArguments)
{
	public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location? location, params string[] messageArguments)
	{
		var arguments = messageArguments.ToImmutableArray().AsEquatableArray();

		if (location is null || location.SourceTree is null)
		{
			return new DiagnosticInfo(descriptor.Id, string.Empty, default, default, arguments);
		}

		return new DiagnosticInfo(descriptor.Id, location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span, arguments);
	}

	public Diagnostic ToDiagnostic(DiagnosticDescriptor descriptor)
	{
		var location = FilePath.Length is 0 ? Location.None : Location.Create(FilePath, TextSpan, LineSpan);
		return Diagnostic.Create(descriptor, location, MessageArguments.AsImmutableArray().Cast<object?>().ToArray());
	}
}