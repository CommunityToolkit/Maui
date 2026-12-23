using System.ComponentModel;

namespace CommunityToolkit.Maui;

/// <summary>
/// Diagnostic IDs of the BindableProperty source generators.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class BindablePropertyDiagnostic
{
	/// <summary>
	/// The diagnostic ID that [BindableProperty] and [AttachedBindableProperty] used while they were experimental.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	[Obsolete("The BindableProperty attributes are no longer experimental, so this diagnostic ID is no longer used. It will be removed in the next .NET major release (.NET 12).")]
	public const string BindablePropertyAttributeExperimentalDiagnosticId = "MCTEXP001";
}