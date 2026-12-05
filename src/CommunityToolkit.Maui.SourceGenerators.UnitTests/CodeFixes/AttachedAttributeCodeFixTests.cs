using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Xunit;
using static CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes.CodeFixTestHelper;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

public class AttachedAttributeCodeFixTests
{
	const string capitalizeKey = "MCTSG008:Capitalize";
	const string removeSettingKey = "MCTSG009:RemoveSetting";
	const string removeIgnoredDocumentationKey = "MCTSG042:RemoveSetting";
	const string useEquivalentAccessibilityKey = "MCTSG013:UseEquivalentAccessibility";
	const string removeDuplicateKey = "MCTSG014:RemoveDuplicate";
	const string addPartialKey = "MCTSG026:AddPartial";
	const string lowerAccessorKey = "MCTSG036:LowerAccessorAccessibility";
	const string makeTypePublicKey = "MCTSG036:MakeTypePublic";

	const string hiddenEnum = "\ninternal enum Hidden\n{\n\tA\n}\n";

	static string CreateAttachedHost(string attributes, string declaration = "public partial class Host : View", string members = "") =>
		$"{HostHeader}{attributes}\n{declaration}\n{{\n{members}}}\n";

	// Several names start with i or I, which Turkish and Azerbaijani case-map differently, so a fix that cased with the current culture would show.
	public static TheoryData<string, string, string> CapitalizeRows => new()
	{
		{
			CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(\"count\")|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]"),
			"Rename the attached property to 'Count'"
		},
		{
			CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(\"item\")|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Item\")]"),
			"Rename the attached property to 'Item'"
		},
		{
			CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(\"iconSize\")|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"IconSize\")]"),
			"Rename the attached property to 'IconSize'"
		},
		{
			CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(\"count\" /* keep */, DefaultValue = 3)|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\" /* keep */, DefaultValue = 3)]"),
			"Rename the attached property to 'Count'"
		},
		{
			CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(@\"count\")|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]"),
			"Rename the attached property to 'Count'"
		},
		{
			CreateAttachedHost("", members: "\t[{|MCTSG008:AttachedBindableProperty<int>(\"count\")|}]\n\tpublic Host()\n\t{\n\t}\n"),
			CreateAttachedHost("", members: "\t[AttachedBindableProperty<int>(\"Count\")]\n\tpublic Host()\n\t{\n\t}\n"),
			"Rename the attached property to 'Count'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(CapitalizeRows))]
	public Task Capitalize_UppercasesTheFirstLetterWithTheInvariantCulture(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, capitalizeKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task Capitalize_FixAll_FixesEveryAttributeInEveryDocument(string cultureName)
	{
		var source = CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(\"count\")|}]\n[{|MCTSG008:AttachedBindableProperty<int>(\"item\")|}]");
		var fixedSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]\n[AttachedBindableProperty<int>(\"Item\")]");
		var otherSource = $"{HostHeader}[{{|MCTSG008:AttachedBindableProperty<int>(\"index\")|}}]\npublic partial class Other : View\n{{\n}}\n";
		var otherFixedSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Index\")]\npublic partial class Other : View\n{{\n}}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, capitalizeKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string> CapitalizeNoFixRows => new()
	{
		CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(\"\")|}]"),
		CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(\"my count\")|}]"),
		CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(\"1st\")|}]"),
		CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(null!)|}]"),
		CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(Names.Value)|}]") + "\npublic static class Names\n{\n\tpublic const string Value = \"count\";\n}\n",
		CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(nameof(Host.count))|}]", members: "\tpublic static int count;\n"),
		CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(\"count\")|}]\n[AttachedBindableProperty<int>(\"Count\")]"),
		CreateAttachedHost("[{|MCTSG008:AttachedBindableProperty<int>(\"count\")|}]", members: "\t[BindableProperty]\n\tpublic partial int Count { get; set; }\n"),
	};

	[Theory]
	[CultureMemberData(nameof(CapitalizeNoFixRows))]
	public Task Capitalize_OffersNoFixWhenTheDeveloperMustChooseTheName(string cultureName, string source) =>
		VerifyNoFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source);

	public static TheoryData<string, string, string> RemoveSettingRows => new()
	{
		{
			CreateAttachedHost("[{|MCTSG009:AttachedBindableProperty<int>(\"Count\", BindablePropertyAccessibility = AccessModifier.None)|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]"),
			"Remove BindablePropertyAccessibility to use its default"
		},
		{
			CreateAttachedHost("[{|MCTSG009:AttachedBindableProperty<int>(\"Count\", GetterAccessibility = (AccessModifier)99)|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]"),
			"Remove GetterAccessibility to use its default"
		},
		{
			CreateAttachedHost("[{|MCTSG009:AttachedBindableProperty<int>(\"Count\", GetterAccessibility = (AccessModifier)99, SetterAccessibility = AccessModifier.Internal)|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.Internal)]"),
			"Remove GetterAccessibility to use its default"
		},
		{
			CreateAttachedHost("[{|MCTSG009:AttachedBindableProperty<int>(\"Count\", DefaultValue = 3, SetterAccessibility = (AccessModifier)42, IsNullable = false)|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", DefaultValue = 3, IsNullable = false)]"),
			"Remove SetterAccessibility to use its default"
		},
		{
			CreateAttachedHost("[{|MCTSG009:AttachedBindableProperty<int>(\"Count\",\n\tDefaultValue = 3,\n\tBindablePropertyAccessibility = AccessModifier.None)|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\",\n\tDefaultValue = 3)]"),
			"Remove BindablePropertyAccessibility to use its default"
		},
		{
			CreateAttachedHost("[{|MCTSG009:AttachedBindableProperty<int>(\"Count\",\n\tBindablePropertyAccessibility = AccessModifier.None,\n\tDefaultValue = 3)|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\",\n\tDefaultValue = 3)]"),
			"Remove BindablePropertyAccessibility to use its default"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveSettingRows))]
	public Task RemoveSetting_RemovesOnlyTheInvalidArgument(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, removeSettingKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveSetting_FixAll_FixesEveryAttributeInEveryDocument(string cultureName)
	{
		var source = CreateAttachedHost("[{|MCTSG009:AttachedBindableProperty<int>(\"Count\", BindablePropertyAccessibility = AccessModifier.None)|}]\n[{|MCTSG009:AttachedBindableProperty<int>(\"Item\", GetterAccessibility = (AccessModifier)99)|}]");
		var fixedSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]\n[AttachedBindableProperty<int>(\"Item\")]");
		var otherSource = $"{HostHeader}[{{|MCTSG009:AttachedBindableProperty<int>(\"Index\", SetterAccessibility = (AccessModifier)7)|}}]\npublic partial class Other : View\n{{\n}}\n";
		var otherFixedSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Index\")]\npublic partial class Other : View\n{{\n}}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, removeSettingKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string, string, string> RemoveIgnoredDocumentationRows => new()
	{
		{
			CreateAttachedHost("[{|MCTSG042:AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.None, GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\")|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.None)]"),
			"Remove 'GetterMethodXmlDocumentation' from the attribute"
		},
		{
			CreateAttachedHost("[{|MCTSG042:AttachedBindableProperty<int>(\"Count\", SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\", SetterAccessibility = AccessModifier.None)|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.None)]"),
			"Remove 'SetterMethodXmlDocumentation' from the attribute"
		},
		{
			CreateAttachedHost("[{|MCTSG042:AttachedBindableProperty<int>(\"Item\",\n\tDefaultValue = 3,\n\tGetterAccessibility = AccessModifier.None,\n\tGetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\")|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Item\",\n\tDefaultValue = 3,\n\tGetterAccessibility = AccessModifier.None)]"),
			"Remove 'GetterMethodXmlDocumentation' from the attribute"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveIgnoredDocumentationRows))]
	public Task RemoveIgnoredDocumentation_RemovesOnlyTheNamedArgument(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, removeIgnoredDocumentationKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveIgnoredDocumentation_ForTheGetterAndTheSetter_FixesBothDiagnosticsOfOneAttribute(string cultureName)
	{
		var source = CreateAttachedHost("[{|MCTSG042:{|MCTSG042:AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.None, GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\", SetterAccessibility = AccessModifier.None, SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")|}|}]");
		var fixedSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.None, SetterAccessibility = AccessModifier.None)]");

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, removeIgnoredDocumentationKey, expectedTitle: null);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveIgnoredDocumentation_FixAll_FixesEveryAttributeInEveryDocument(string cultureName)
	{
		var source = CreateAttachedHost("[{|MCTSG042:AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.None, GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\")|}]\n[{|MCTSG042:AttachedBindableProperty<int>(\"Item\", SetterAccessibility = AccessModifier.None, SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")|}]");
		var fixedSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.None)]\n[AttachedBindableProperty<int>(\"Item\", SetterAccessibility = AccessModifier.None)]");
		var otherSource = $"{HostHeader}[{{|MCTSG042:AttachedBindableProperty<int>(\"Index\", GetterAccessibility = AccessModifier.None, GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\")|}}]\npublic partial class Other : View\n{{\n}}\n";
		var otherFixedSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Index\", GetterAccessibility = AccessModifier.None)]\npublic partial class Other : View\n{{\n}}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, removeIgnoredDocumentationKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource)]);
	}

	static string CreateIdeAttachedHost(string attributes) =>
		$"{HostHeader}{attributes}\npublic static partial class Host\n{{\n}}\n";

	public static TheoryData<string, string, string, string> IdeRemoveIgnoredDocumentationRows => new()
	{
		{
			CreateIdeAttachedHost("[AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.None, GetterMethodXmlDocumentation = \"/// <summary>Gets.</summary>\")]"),
			CreateIdeAttachedHost("[AttachedBindableProperty<int>(\"Level\", GetterAccessibility = AccessModifier.None)]"),
			"Remove 'GetterMethodXmlDocumentation' from the attribute",
			"the getter"
		},
		{
			CreateIdeAttachedHost("[AttachedBindableProperty<int>(\"Level\", SetterAccessibility = AccessModifier.None, SetterMethodXmlDocumentation = \"/// <summary>Sets.</summary>\")]"),
			CreateIdeAttachedHost("[AttachedBindableProperty<int>(\"Level\", SetterAccessibility = AccessModifier.None)]"),
			"Remove 'SetterMethodXmlDocumentation' from the attribute",
			"the setter"
		},
	};

	[Theory]
	[CultureMemberData(nameof(IdeRemoveIgnoredDocumentationRows))]
	public Task RemoveIgnoredDocumentation_InAnIdeCompilationWithGeneratorOutput_OffersTheFix(string cultureName, string source, string fixedSource, string expectedTitle, string name)
	{
		Assert.NotEmpty(name);
		return IdeCodeFixTestHelper.VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, "MCTSG042", removeIgnoredDocumentationKey, expectedTitle: expectedTitle);
	}

	const string staticHost = "public static partial class Host";

	public static TheoryData<string, string> UseEquivalentAccessibilityRows => new()
	{
		{
			CreateAttachedHost("[{|MCTSG013:AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.Protected)|}]", staticHost),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.Private)]", staticHost)
		},
		{
			CreateAttachedHost("[{|MCTSG013:AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.PrivateProtected)|}]", staticHost),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.Private)]", staticHost)
		},
		{
			CreateAttachedHost("[{|MCTSG013:AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.ProtectedInternal)|}]", staticHost),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.Internal)]", staticHost)
		},
		{
			CreateAttachedHost("[{|MCTSG013:AttachedBindableProperty<int>(\"Count\", BindablePropertyAccessibility = AccessModifier.Protected)|}]", staticHost),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", BindablePropertyAccessibility = AccessModifier.Private)]", staticHost)
		},
		{
			CreateAttachedHost("[{|MCTSG013:AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.ProtectedInternal, DefaultValue = 3, SetterAccessibility = AccessModifier.Protected, BindablePropertyAccessibility = AccessModifier.PrivateProtected)|}]", staticHost),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", GetterAccessibility = AccessModifier.Internal, DefaultValue = 3, SetterAccessibility = AccessModifier.Private, BindablePropertyAccessibility = AccessModifier.Private)]", staticHost)
		},
		{
			CreateAttachedHost("[{|MCTSG013:AttachedBindableProperty<int>(\"Count\", SetterAccessibility = (AccessModifier)3 /* keep */)|}]", staticHost),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.Private /* keep */)]", staticHost)
		},
		{
			CreateAttachedHost("[{|MCTSG013:AttachedBindableProperty<int>(\"Count\",\n\tSetterAccessibility = AccessModifier.Protected,\n\tDefaultValue = 3)|}]", staticHost),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\",\n\tSetterAccessibility = AccessModifier.Private,\n\tDefaultValue = 3)]", staticHost)
		},
	};

	[Theory]
	[CultureMemberData(nameof(UseEquivalentAccessibilityRows))]
	public Task UseEquivalentAccessibility_ReplacesEveryProtectedFamilySettingInOneEdit(string cultureName, string source, string fixedSource) =>
		VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, useEquivalentAccessibilityKey, "Use the equivalent accessibility for a static class");

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UseEquivalentAccessibility_WithoutTheNamespaceImported_KeepsTheNameQualifiedAndAddsNoUsing(string cultureName)
	{
		const string header = "namespace Shared;\n\n";
		var source = $"{header}[{{|MCTSG013:CommunityToolkit.Maui.AttachedBindableProperty<int>(\"Count\", SetterAccessibility = CommunityToolkit.Maui.AccessModifier.Protected)|}}]\n{staticHost}\n{{\n}}\n";
		var fixedSource = $"{header}[CommunityToolkit.Maui.AttachedBindableProperty<int>(\"Count\", SetterAccessibility = CommunityToolkit.Maui.AccessModifier.Private)]\n{staticHost}\n{{\n}}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, useEquivalentAccessibilityKey, expectedTitle: null);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UseEquivalentAccessibility_FixAll_FixesEveryAttributeInEveryDocument(string cultureName)
	{
		var source = CreateAttachedHost("[{|MCTSG013:AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.Protected)|}]\n[{|MCTSG013:AttachedBindableProperty<int>(\"Item\", GetterAccessibility = AccessModifier.ProtectedInternal)|}]", staticHost);
		var fixedSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\", SetterAccessibility = AccessModifier.Private)]\n[AttachedBindableProperty<int>(\"Item\", GetterAccessibility = AccessModifier.Internal)]", staticHost);
		var otherSource = $"{HostHeader}[{{|MCTSG013:AttachedBindableProperty<int>(\"Index\", SetterAccessibility = AccessModifier.PrivateProtected)|}}]\npublic static partial class Other\n{{\n}}\n";
		var otherFixedSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Index\", SetterAccessibility = AccessModifier.Private)]\npublic static partial class Other\n{{\n}}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, useEquivalentAccessibilityKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string, string, string> RemoveDuplicateRows => new()
	{
		{
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]\n[{|MCTSG014:AttachedBindableProperty<int>(\"Rank\")|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]"),
			"Remove the duplicate attached property 'Rank'"
		},
		{
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\"), {|MCTSG014:AttachedBindableProperty<int>(\"Rank\")|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]"),
			"Remove the duplicate attached property 'Rank'"
		},
		{
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Item\", DefaultValue = 3)]\n[{|MCTSG014:AttachedBindableProperty<int>( \"Item\" , DefaultValue = 3 )|}]"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Item\", DefaultValue = 3)]"),
			"Remove the duplicate attached property 'Item'"
		},
		{
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n/// <summary>The host.</summary>\n[AttachedBindableProperty<int>(\"Rank\")]\n// the second\n[{|MCTSG014:AttachedBindableProperty<int>(\"Rank\")|}]\npublic partial class Host : View\n{\n}\n",
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n/// <summary>The host.</summary>\n[AttachedBindableProperty<int>(\"Rank\")]\n// the second\npublic partial class Host : View\n{\n}\n",
			"Remove the duplicate attached property 'Rank'"
		},
		{
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]", members: "\t[{|MCTSG014:AttachedBindableProperty<int>(\"Rank\")|}]\n\tpublic Host()\n\t{\n\t}\n"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]", members: "\tpublic Host()\n\t{\n\t}\n"),
			"Remove the duplicate attached property 'Rank'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveDuplicateRows))]
	public Task RemoveDuplicate_RemovesTheLaterAttributeAndItsListWhenAlone(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, removeDuplicateKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveDuplicate_FixAll_KeepsTheFirstOfSeveralEqualAttributes(string cultureName)
	{
		var source = CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]\n[{|MCTSG014:AttachedBindableProperty<int>(\"Rank\")|}]\n[{|MCTSG014:AttachedBindableProperty<int>(\"Rank\")|}]");
		var fixedSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]");
		var otherSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Item\")]\n[{{|MCTSG014:AttachedBindableProperty<int>(\"Item\")|}}]\npublic partial class Other : View\n{{\n}}\n";
		var otherFixedSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Item\")]\npublic partial class Other : View\n{{\n}}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, removeDuplicateKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveDuplicate_AcrossTwoFilesOfAPartialHost_RemovesTheAttributeInTheFileThatSortsLater(string cultureName)
	{
		var source = CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]");
		var otherSource = CreateAttachedHost("[{|MCTSG014:AttachedBindableProperty<int>(\"Rank\")|}]");
		var otherFixedSource = $"{HostHeader}public partial class Host : View\n{{\n}}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, source, removeDuplicateKey, expectedTitle: null, otherDocuments: [("Host.Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string> RemoveDuplicateNoFixRows => new()
	{
		CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]\n[{|MCTSG014:AttachedBindableProperty<string>(\"Rank\")|}]"),
		CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]\n[{|MCTSG014:AttachedBindableProperty<int>(\"Rank\", DefaultValue = 3)|}]"),
		CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\", DefaultValue = 3)]\n[{|MCTSG014:AttachedBindableProperty<int>(\"Rank\")|}]"),
		CreateAttachedHost("[AttachedBindableProperty<int>(\"Rank\")]\n[{|MCTSG014:CommunityToolkit.Maui.AttachedBindableProperty<int>(\"Rank\")|}]"),
	};

	[Theory]
	[CultureMemberData(nameof(RemoveDuplicateNoFixRows))]
	public Task RemoveDuplicate_OffersNoFixWhenTheAttributesDiffer(string cultureName, string source) =>
		VerifyNoFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source);

	public static TheoryData<string, string, string> AddPartialRows => new()
	{
		{
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "public record {|MCTSG026:Host|}"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "public partial record Host"),
			"Make 'Host' partial"
		},
		{
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "internal record {|MCTSG026:Item|}"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "internal partial record Item"),
			"Make 'Item' partial"
		},
		{
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "record {|MCTSG026:Inset|}"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "partial record Inset"),
			"Make 'Inset' partial"
		},
		{
			$"{HostHeader}public class Outer\n{{\n\t[AttachedBindableProperty<int>(\"Count\")]\n\tpublic record {{|MCTSG026:Host|}}\n\t{{\n\t}}\n}}\n",
			$"{HostHeader}public partial class Outer\n{{\n\t[AttachedBindableProperty<int>(\"Count\")]\n\tpublic partial record Host\n\t{{\n\t}}\n}}\n",
			"Make 'Host' partial"
		},
		{
			$"{HostHeader}public class Outer\n{{\n\tpublic partial class Middle\n\t{{\n\t\t[AttachedBindableProperty<int>(\"Count\")]\n\t\tpublic partial record {{|MCTSG026:Host|}}\n\t\t{{\n\t\t}}\n\t}}\n}}\n",
			$"{HostHeader}public partial class Outer\n{{\n\tpublic partial class Middle\n\t{{\n\t\t[AttachedBindableProperty<int>(\"Count\")]\n\t\tpublic partial record Host\n\t\t{{\n\t\t}}\n\t}}\n}}\n",
			"Make 'Host' partial"
		},
		{
			$"{HostHeader}/// <summary>The outer type.</summary>\n[System.Obsolete]\npublic class Outer\n{{\n\t// the record\n\t[AttachedBindableProperty<int>(\"Count\")]\n\tpublic record {{|MCTSG026:Host|}}\n\t{{\n\t}}\n}}\n",
			$"{HostHeader}/// <summary>The outer type.</summary>\n[System.Obsolete]\npublic partial class Outer\n{{\n\t// the record\n\t[AttachedBindableProperty<int>(\"Count\")]\n\tpublic partial record Host\n\t{{\n\t}}\n}}\n",
			"Make 'Host' partial"
		},
	};

	[Theory]
	[CultureMemberData(nameof(AddPartialRows))]
	public Task AddPartial_AddsPartialToTheRecordAndEveryContainingType(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, addPartialKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddPartial_FixAll_AddsPartialToASharedContainingTypeOnce(string cultureName)
	{
		var source = $"{HostHeader}public class Outer\n{{\n\t[AttachedBindableProperty<int>(\"Count\")]\n\tpublic record {{|MCTSG026:First|}}\n\t{{\n\t}}\n\n\t[AttachedBindableProperty<int>(\"Count\")]\n\tpublic record {{|MCTSG026:Second|}}\n\t{{\n\t}}\n}}\n";
		var fixedSource = $"{HostHeader}public partial class Outer\n{{\n\t[AttachedBindableProperty<int>(\"Count\")]\n\tpublic partial record First\n\t{{\n\t}}\n\n\t[AttachedBindableProperty<int>(\"Count\")]\n\tpublic partial record Second\n\t{{\n\t}}\n}}\n";
		var otherSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Count\")]\npublic record {{|MCTSG026:Other|}}\n{{\n}}\n";
		var otherFixedSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Count\")]\npublic partial record Other\n{{\n}}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, addPartialKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string, string, string> LowerAccessorRows => new()
	{
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + hiddenEnum,
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)]") + hiddenEnum,
			"Set GetterAccessibility and SetterAccessibility to Internal"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]", "public static partial class Host") + hiddenEnum,
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)]", "public static partial class Host") + hiddenEnum,
			"Set GetterAccessibility and SetterAccessibility to Internal"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\", SetterAccessibility = AccessModifier.Internal)|}]") + hiddenEnum,
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\", SetterAccessibility = AccessModifier.Internal, GetterAccessibility = AccessModifier.Internal)]") + hiddenEnum,
			"Set GetterAccessibility to Internal"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Public)|}]") + hiddenEnum,
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)]") + hiddenEnum,
			"Set SetterAccessibility to Internal"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\",\n\tDefaultValue = Hidden.A)|}]") + hiddenEnum,
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\",\n\tDefaultValue = Hidden.A,\n\tGetterAccessibility = AccessModifier.Internal,\n\tSetterAccessibility = AccessModifier.Internal)]") + hiddenEnum,
			"Set GetterAccessibility and SetterAccessibility to Internal"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<System.Collections.Generic.List<Hidden>>(\"Values\")|}]") + hiddenEnum,
			CreateAttachedHost("[AttachedBindableProperty<System.Collections.Generic.List<Hidden>>(\"Values\", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)]") + hiddenEnum,
			"Set GetterAccessibility and SetterAccessibility to Internal"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + "\ninternal class Hidden\n{\n}\n",
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)]") + "\ninternal class Hidden\n{\n}\n",
			"Set GetterAccessibility and SetterAccessibility to Internal"
		},
		{
			CreateAttachedHost("", members: "\t[{|MCTSG036:AttachedBindableProperty<Mode>(\"Value\")|}]\n\tpublic Host()\n\t{\n\t}\n\n\tenum Mode\n\t{\n\t\tA\n\t}\n"),
			CreateAttachedHost("", members: "\t[AttachedBindableProperty<Mode>(\"Value\", GetterAccessibility = AccessModifier.Private, SetterAccessibility = AccessModifier.Private)]\n\tpublic Host()\n\t{\n\t}\n\n\tenum Mode\n\t{\n\t\tA\n\t}\n"),
			"Set GetterAccessibility and SetterAccessibility to Private"
		},
	};

	[Theory]
	[CultureMemberData(nameof(LowerAccessorRows))]
	public Task LowerAccessor_SetsEachListedSettingToTheTypesAccessibility(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, lowerAccessorKey, title, codeActionIndex: 0);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task LowerAccessor_FixAll_FixesEveryAttributeInEveryDocument(string cultureName)
	{
		var source = CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]\n[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Other\", SetterAccessibility = AccessModifier.Internal)|}]") + hiddenEnum;
		var fixedSource = CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)]\n[AttachedBindableProperty<Hidden>(\"Other\", SetterAccessibility = AccessModifier.Internal, GetterAccessibility = AccessModifier.Internal)]") + hiddenEnum;
		var otherSource = $"{HostHeader}[{{|MCTSG036:AttachedBindableProperty<Hidden>(\"Index\")|}}]\npublic partial class Another : View\n{{\n}}\n";
		var otherFixedSource = $"{HostHeader}[AttachedBindableProperty<Hidden>(\"Index\", GetterAccessibility = AccessModifier.Internal, SetterAccessibility = AccessModifier.Internal)]\npublic partial class Another : View\n{{\n}}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, lowerAccessorKey, expectedTitle: null, otherDocuments: [("Another.cs", otherSource, otherFixedSource)], codeActionIndex: 0);
	}

	public static TheoryData<string, string, string> MakeTypePublicRows => new()
	{
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + hiddenEnum,
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]") + hiddenEnum.Replace("internal enum", "public enum", StringComparison.Ordinal),
			"Make 'Hidden' public"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + "\nenum Hidden\n{\n\tA\n}\n",
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]") + "\npublic enum Hidden\n{\n\tA\n}\n",
			"Make 'Hidden' public"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + "\n/// <summary>The hidden type.</summary>\n[System.Obsolete]\nenum Hidden\n{\n\tA\n}\n",
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]") + "\n/// <summary>The hidden type.</summary>\n[System.Obsolete]\npublic enum Hidden\n{\n\tA\n}\n",
			"Make 'Hidden' public"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]", "public static partial class Host") + "\ninternal sealed class Hidden\n{\n\tpublic Hidden Self => this;\n\n\tpublic static Hidden Create() => new();\n}\n",
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]", "public static partial class Host") + "\npublic sealed class Hidden\n{\n\tpublic Hidden Self => this;\n\n\tpublic static Hidden Create() => new();\n}\n",
			"Make 'Hidden' public"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<System.Collections.Generic.List<Hidden>>(\"Values\")|}]") + "\ninternal struct Hidden\n{\n\tinternal int Number;\n}\n",
			CreateAttachedHost("[AttachedBindableProperty<System.Collections.Generic.List<Hidden>>(\"Values\")]") + "\npublic struct Hidden\n{\n\tinternal int Number;\n}\n",
			"Make 'Hidden' public"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + "\ninternal record Hidden(int Number);\n",
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]") + "\npublic record Hidden(int Number);\n",
			"Make 'Hidden' public"
		},
		{
			CreateAttachedHost("", members: "\t[{|MCTSG036:AttachedBindableProperty<Mode>(\"Value\")|}]\n\tpublic Host()\n\t{\n\t}\n\n\tenum Mode\n\t{\n\t\tA\n\t}\n"),
			CreateAttachedHost("", members: "\t[AttachedBindableProperty<Mode>(\"Value\")]\n\tpublic Host()\n\t{\n\t}\n\n\tpublic enum Mode\n\t{\n\t\tA\n\t}\n"),
			"Make 'Mode' public"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + "\ninternal interface IMarker\n{\n}\n\ninternal class Hidden : IMarker\n{\n}\n",
			CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]") + "\ninternal interface IMarker\n{\n}\n\npublic class Hidden : IMarker\n{\n}\n",
			"Make 'Hidden' public"
		},
		{
			CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<System.Collections.Generic.List<Hidden>>(\"Values\")|}]") + "\ninternal interface IMarker\n{\n}\n\ninternal class Hidden : IMarker\n{\n}\n",
			CreateAttachedHost("[AttachedBindableProperty<System.Collections.Generic.List<Hidden>>(\"Values\")]") + "\ninternal interface IMarker\n{\n}\n\npublic class Hidden : IMarker\n{\n}\n",
			"Make 'Hidden' public"
		},
	};

	[Theory]
	[CultureMemberData(nameof(MakeTypePublicRows))]
	public Task MakeTypePublic_MakesTheTypePublic(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, makeTypePublicKey, title, codeActionIndex: 1);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task MakeTypePublic_EditsTheDocumentThatDeclaresTheType(string cultureName)
	{
		var source = CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]");
		var typeSource = $"namespace Shared;\n\ninternal enum Hidden\n{{\n\tA\n}}\n";
		var typeFixedSource = $"namespace Shared;\n\npublic enum Hidden\n{{\n\tA\n}}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, source.Replace("{|MCTSG036:", string.Empty, StringComparison.Ordinal).Replace("|}", string.Empty, StringComparison.Ordinal), makeTypePublicKey, "Make 'Hidden' public", otherDocuments: [("Hidden.cs", typeSource, typeFixedSource)], codeActionIndex: 1);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task MakeTypePublic_FixAll_MakesASharedTypePublicOnceAcrossDocuments(string cultureName)
	{
		var source = CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]");
		var fixedSource = CreateAttachedHost("[AttachedBindableProperty<Hidden>(\"Value\")]");
		var otherSource = $"{HostHeader}[{{|MCTSG036:AttachedBindableProperty<Hidden>(\"Index\")|}}]\npublic partial class Another : View\n{{\n}}\n";
		var otherFixedSource = $"{HostHeader}[AttachedBindableProperty<Hidden>(\"Index\")]\npublic partial class Another : View\n{{\n}}\n";
		var typeSource = "namespace Shared;\n\ninternal enum Hidden\n{\n\tA\n}\n";
		var typeFixedSource = "namespace Shared;\n\npublic enum Hidden\n{\n\tA\n}\n";

		return VerifyFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, fixedSource, makeTypePublicKey, expectedTitle: null, otherDocuments: [("Another.cs", otherSource, otherFixedSource), ("Hidden.cs", typeSource, typeFixedSource)], codeActionIndex: 1);
	}

	public static TheoryData<string> MakeTypePublicNoFixRows => new()
	{
		CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Container.Inner>(\"Value\")|}]") + "\ninternal class Container\n{\n\tpublic enum Inner\n\t{\n\t\tA\n\t}\n}\n",
		CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + "\ninternal class Parent\n{\n}\n\ninternal class Hidden : Parent\n{\n}\n",
		CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + "\ninternal class Other\n{\n}\n\ninternal class Hidden\n{\n\tpublic Other Property { get; set; } = new();\n}\n",
		CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + "\ninternal interface IMarker\n{\n}\n\ninternal interface Hidden : IMarker\n{\n}\n",
		CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<System.Collections.Generic.Dictionary<Key, Item>>(\"Values\")|}]") + "\ninternal enum Key\n{\n\tA\n}\n\ninternal enum Item\n{\n\tB\n}\n",
		CreateAttachedHost("[{|MCTSG036:AttachedBindableProperty<Hidden>(\"Value\")|}]") + "\ninternal partial class Hidden\n{\n}\n\ninternal partial class Hidden\n{\n}\n",
	};

	[Theory]
	[CultureMemberData(nameof(MakeTypePublicNoFixRows))]
	public Task MakeTypePublic_OffersNoFixWhenPublicWouldNotBuildOrTheTypeCannotBeEdited(string cultureName, string source) =>
		VerifyNoFixAsync<AttachedBindablePropertyAttributeCodeFixProvider>(cultureName, source, equivalenceKey: makeTypePublicKey);
}