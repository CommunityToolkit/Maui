namespace CommunityToolkit.Maui.Analyzers.BindableProperty;

static class BindablePropertyEquivalenceKeys
{
	public const string AddPartial = "MCTSG018:AddPartial";
	public const string AddGetter = "MCTSG020:AddGetter";
	public const string RemoveStatic = "MCTSG017:RemoveStatic";
	public const string RemoveInitializer = "MCTSG022:RemoveInitializer";
	public const string RemoveDefaultValue = "MCTSG022:RemoveDefaultValue";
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
	public const string RemoveFileFromHost = "MCTSG019:RemoveFile";
	public const string RemoveFileFromCallbackType = "MCTSG023:RemoveFile";
	public const string RemoveFileFromAttachedPropertyType = "MCTSG028:RemoveFile";
	public const string MakeFileLocalAttachedPropertyTypePublic = "MCTSG028:MakeTypePublic";
	public const string RemoveFileFromBindablePropertyHost = "MCTSG029:RemoveFile";
	public const string UseObservableProperty = "MCTSG037:UseObservableProperty";

	public const string AddMissingFieldModifiers = "MCTSG030:AddMissingModifiers";
	public const string UseGeneratedAccessorSignature = "MCTSG031:UseGeneratedSignature";
	public const string UseFactoryForDeclaredFieldInitializer = "MCTSG032:UseFactory";
	public const string RemoveDeclaredFieldInitializer = "MCTSG032:RemoveInitializer";
	public const string RemoveIgnoredSetting = "MCTSG033:RemoveSetting";
	public const string MoveSettingToDeclaration = "MCTSG033:MoveToDeclaration";
	public const string UseFactoryForDeclaredFieldWithStaticConstructor = "MCTSG034:UseFactory";
	public const string RemoveReservedFactoryMember = "MCTSG041:RemoveMember";
	public const string RemoveDocumentationOfAccessorThatIsNotGenerated = "MCTSG042:RemoveSetting";
	public const string ReturnCopyOfSharedStaticInstance = "MCTSG043:ReturnCopy";

	public const string GenerateCallbackMethod = "MCTSG010:GenerateMethod";
	public const string MakeCallbackStatic = "MCTSG011:MakeStatic";
	public const string MakeCallbackStaticAndUseBindable = "MCTSG011:MakeStaticAndUseBindable";
	public const string UseDelegateSignature = "MCTSG012:UseDelegateSignature";
	public const string AddPartialCallbackImplementation = "MCTSG025:AddImplementation";
	public const string MakeCallbackInternal = "MCTSG039:MakeInternal";

	public static bool IsKeyOfDiagnostic(string equivalenceKey, string diagnosticId) =>
		equivalenceKey.StartsWith(diagnosticId + ":", StringComparison.Ordinal);
}