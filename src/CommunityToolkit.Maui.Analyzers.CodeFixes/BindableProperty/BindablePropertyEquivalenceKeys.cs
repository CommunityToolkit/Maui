namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

static class BindablePropertyEquivalenceKeys
{
	public const string AddPartial = "MCTSG018:AddPartial";
	public const string AddGetter = "MCTSG020:AddGetter";
	public const string RemoveStatic = "MCTSG017:RemoveStatic";
	public const string RemoveInitializer = "MCTSG022:RemoveInitializer";
	public const string RemoveCreator = "MCTSG022:RemoveCreator";
	public const string MakeClosestSupportedAccessibility = "MCTSG005:Closest";
	public const string MakePublic = "MCTSG005:Public";
	public const string MakeInternal = "MCTSG005:Internal";
	public const string MakeProtectedInternal = "MCTSG005:ProtectedInternal";
	public const string ImplementImplicitly = "MCTSG006:ImplementImplicitly";
	public const string CallBase = "MCTSG027:CallBase";
	public const string CapitalizeAttachedPropertyName = "MCTSG008:Capitalize";
	public const string RemoveInvalidAccessibilitySetting = "MCTSG009:RemoveSetting";
	public const string UseEquivalentAccessibilityOnStaticHost = "MCTSG013:UseEquivalentAccessibility";
	public const string RemoveDuplicateAttachedProperty = "MCTSG014:RemoveDuplicate";
	public const string AddPartialToRecordHost = "MCTSG026:AddPartial";
	public const string LowerAccessorAccessibility = "MCTSG036:LowerAccessorAccessibility";
	public const string MakeAttachedPropertyTypePublic = "MCTSG036:MakeTypePublic";
	public const string UseObservableProperty = "MCTSG037:UseObservableProperty";

	public static bool IsKeyOfDiagnostic(string equivalenceKey, string diagnosticId) =>
		equivalenceKey.StartsWith(diagnosticId + ":", StringComparison.Ordinal);
}