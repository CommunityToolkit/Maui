namespace CommunityToolkit.Maui.SourceGenerators;

/// <summary>
/// The keys of <see cref="Microsoft.CodeAnalysis.Diagnostic.Properties"/> that the analyzers fill and the code fixes read, so a fix never parses message text.
/// </summary>
static class DiagnosticPropertyNames
{
	/// <summary>The name of the attribute argument that holds an invalid value (MCTSG009) or documentation for an accessor that is not generated (MCTSG042).</summary>
	public const string ArgumentName = nameof(ArgumentName);

	/// <summary>The attribute settings to change, separated by <see cref="SettingNameSeparator"/> (MCTSG036).</summary>
	public const string SettingNames = nameof(SettingNames);

	/// <summary>The name of the AccessModifier member the settings should get (MCTSG036), or "Public" when removing 'file' would leave the type less accessible than the generated accessors that use it (MCTSG028).</summary>
	public const string SuggestedAccessModifier = nameof(SuggestedAccessModifier);

	/// <summary>The attribute setting that has no effect on a declared member (MCTSG033).</summary>
	public const string SettingName = nameof(SettingName);

	/// <summary>The name of the declared member that makes the setting ineffective (MCTSG033).</summary>
	public const string MemberName = nameof(MemberName);

	/// <summary>The type that the generated accessor signature uses, written as C# (MCTSG031).</summary>
	public const string ExpectedType = nameof(ExpectedType);

	public const char SettingNameSeparator = ',';
}