namespace CommunityToolkit.Maui.SourceGenerators;

/// <summary>
/// The keys of <see cref="Microsoft.CodeAnalysis.Diagnostic.Properties"/> that the analyzers fill and the code fixes read, so a fix never parses message text.
/// </summary>
static class DiagnosticPropertyNames
{
	/// <summary>The name of the attribute argument that holds an invalid value (MCTSG009).</summary>
	public const string ArgumentName = nameof(ArgumentName);

	/// <summary>The attribute settings to change, separated by <see cref="SettingNameSeparator"/> (MCTSG036).</summary>
	public const string SettingNames = nameof(SettingNames);

	/// <summary>The name of the AccessModifier member the settings should get (MCTSG036).</summary>
	public const string SuggestedAccessModifier = nameof(SuggestedAccessModifier);

	public const char SettingNameSeparator = ',';
}