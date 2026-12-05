using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Xunit;
using static CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes.CodeFixTestHelper;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

public class AttachedDefaultValueCodeFixTests
{
	const string removeDefaultValueKey = "MCTSG022:RemoveDefaultValue";
	const string removeCreatorKey = "MCTSG022:RemoveCreator";
	const string members = "\tstatic object CreateLevel(BindableObject bindable) => 1;";

	static string CreateAttachedHost(string attributes) =>
		$"{HostHeader}{attributes}\npublic static partial class Host\n{{\n{members}\n}}\n";

	// Names start with I, which Turkish and Azerbaijani case-map differently, so a fix or title that changed casing with the current culture would show.
	public static TheoryData<string, string, string> RemoveDefaultValueRows => new()
	{
		{
			CreateAttachedHost("[{|MCTSG022:AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", DefaultValueCreatorMethodName = nameof(CreateLevel))]"),
			"Remove DefaultValue from the attached property 'Level'"
		},
		{
			CreateAttachedHost("[{|MCTSG022:AttachedBindableProperty<int>(\"Icon\", DefaultValueCreatorMethodName = nameof(CreateLevel), DefaultValue = 5)|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Icon\", DefaultValueCreatorMethodName = nameof(CreateLevel))]"),
			"Remove DefaultValue from the attached property 'Icon'"
		},
		{
			CreateAttachedHost("[{|MCTSG022:AttachedBindableProperty<int>(\"Index\", DefaultBindingMode = BindingMode.OneWay, DefaultValue = 5, GetterAccessibility = AccessModifier.Internal, DefaultValueCreatorMethodName = nameof(CreateLevel))|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Index\", DefaultBindingMode = BindingMode.OneWay, GetterAccessibility = AccessModifier.Internal, DefaultValueCreatorMethodName = nameof(CreateLevel))]"),
			"Remove DefaultValue from the attached property 'Index'"
		},
		{
			CreateAttachedHost("[{|MCTSG022:AttachedBindableProperty<int>(\"Item\",\n\tDefaultValue = 5,\n\tDefaultValueCreatorMethodName = \"CreateLevel\")|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Item\",\n\tDefaultValueCreatorMethodName = \"CreateLevel\")]"),
			"Remove DefaultValue from the attached property 'Item'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveDefaultValueRows))]
	public Task RemoveDefaultValue_RemovesOnlyTheDefaultValueAndKeepsTheCreator(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, removeDefaultValueKey, title, codeActionIndex: 0);

	public static TheoryData<string, string, string> RemoveCreatorRows => new()
	{
		{
			CreateAttachedHost("[{|MCTSG022:AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", DefaultValue = 5)]"),
			"Remove DefaultValueCreatorMethodName from the attached property 'Level' to use its DefaultValue"
		},
		{
			CreateAttachedHost("[{|MCTSG022:AttachedBindableProperty<int>(\"Icon\", DefaultValueCreatorMethodName = nameof(CreateLevel), DefaultValue = 5)|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Icon\", DefaultValue = 5)]"),
			"Remove DefaultValueCreatorMethodName from the attached property 'Icon' to use its DefaultValue"
		},
		{
			CreateAttachedHost("[{|MCTSG022:AttachedBindableProperty<int>(\"Item\",\n\tDefaultValue = 5,\n\tDefaultValueCreatorMethodName = \"CreateLevel\")|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Item\",\n\tDefaultValue = 5)]"),
			"Remove DefaultValueCreatorMethodName from the attached property 'Item' to use its DefaultValue"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveCreatorRows))]
	public Task RemoveCreator_RemovesOnlyTheCreatorAndKeepsTheMethodAndTheDefaultValue(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, removeCreatorKey, title, codeActionIndex: 1);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveDefaultValue_FixAll_FixesEveryAttributeInEveryDocument(string cultureName)
	{
		var source = CreateAttachedHost("[{|MCTSG022:AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))|}]\n[{|MCTSG022:AttachedBindableProperty<int>(\"Rank\", DefaultValue = 6, DefaultValueCreatorMethodName = nameof(CreateLevel))|}]");
		var fixedSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", DefaultValueCreatorMethodName = nameof(CreateLevel))]\n[AttachedBindableProperty<int>(\"Rank\", DefaultValueCreatorMethodName = nameof(CreateLevel))]");
		var otherSource = $"{HostHeader}[{{|MCTSG022:AttachedBindableProperty<int>(\"Index\", DefaultValue = 7, DefaultValueCreatorMethodName = nameof(CreateIndex))|}}]\npublic static partial class Other\n{{\n\tstatic object CreateIndex(BindableObject bindable) => 1;\n}}\n";
		var otherFixedSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Index\", DefaultValueCreatorMethodName = nameof(CreateIndex))]\npublic static partial class Other\n{{\n\tstatic object CreateIndex(BindableObject bindable) => 1;\n}}\n";

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, removeDefaultValueKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource)], codeActionIndex: 0);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveCreator_FixAll_FixesEveryAttribute(string cultureName)
	{
		var source = CreateAttachedHost("[{|MCTSG022:AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))|}]\n[{|MCTSG022:AttachedBindableProperty<int>(\"Rank\", DefaultValue = 6, DefaultValueCreatorMethodName = nameof(CreateLevel))|}]");
		var fixedSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", DefaultValue = 5)]\n[AttachedBindableProperty<int>(\"Rank\", DefaultValue = 6)]");

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, removeCreatorKey, expectedTitle: null, codeActionIndex: 1);
	}

	public static TheoryData<string, string, string, string> IdeRows => new()
	{
		{
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", DefaultValueCreatorMethodName = nameof(CreateLevel))]"),
			removeDefaultValueKey,
			"Remove DefaultValue from the attached property 'Level'"
		},
		{
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", DefaultValue = 5, DefaultValueCreatorMethodName = nameof(CreateLevel))]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Level\", DefaultValue = 5)]"),
			removeCreatorKey,
			"Remove DefaultValueCreatorMethodName from the attached property 'Level' to use its DefaultValue"
		},
	};

	[Theory]
	[CultureMemberData(nameof(IdeRows))]
	public Task AttachedDefaultValueIgnored_InAnIdeCompilationWithGeneratorOutput_OffersBothFixes(string cultureName, string source, string fixedSource, string equivalenceKey, string expectedTitle) =>
		IdeCodeFixTestHelper.VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, "MCTSG022", equivalenceKey, expectedTitle: expectedTitle);
}
