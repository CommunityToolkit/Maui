namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

static class BindablePropertyEquivalenceKeys
{
	public const string AddPartial = "MCTSG018:AddPartial";
	public const string AddGetter = "MCTSG020:AddGetter";
	public const string RemoveStatic = "MCTSG017:RemoveStatic";
	public const string RemoveInitializer = "MCTSG022:RemoveInitializer";
	public const string RemoveCreator = "MCTSG022:RemoveCreator";

	public static bool IsKeyOfDiagnostic(string equivalenceKey, string diagnosticId) =>
		equivalenceKey.StartsWith(diagnosticId + ":", StringComparison.Ordinal);
}
