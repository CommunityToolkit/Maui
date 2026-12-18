using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Xunit;
using static CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes.CodeFixTestHelper;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

public class DeclaredMemberCodeFixTests
{
	const string addMissingModifiersKey = "MCTSG030:AddMissingModifiers";
	const string useGeneratedSignatureKey = "MCTSG031:UseGeneratedSignature";
	const string useFactoryKey = "MCTSG032:UseFactory";
	const string removeInitializerKey = "MCTSG032:RemoveInitializer";
	const string removeSettingKey = "MCTSG033:RemoveSetting";
	const string moveToDeclarationKey = "MCTSG033:MoveToDeclaration";
	const string useFactoryForStaticConstructorKey = "MCTSG034:UseFactory";
	const string removeMemberKey = "MCTSG041:RemoveMember";

	static string RegularCaption(string diagnosticId) =>
		$"\t[BindableProperty]\n\tpublic partial string {{|{diagnosticId}:Caption|}} {{ get; set; }}";

	const string fixedRegularCaption = "\t[BindableProperty]\n\tpublic partial string Caption { get; set; }";

	static string CreateAttachedHost(string attribute, string members = "", string declaration = "public static partial class Host") =>
		$"{HostHeader}{attribute}\n{declaration}\n{{\n{members}}}\n";

	static string AttachedLevel(string diagnosticId, string arguments = "") =>
		$"[{{|{diagnosticId}:AttachedBindableProperty<int>(\"Level\"{arguments})|}}]";

	static string FixedAttachedLevel(string arguments = "") =>
		$"[AttachedBindableProperty<int>(\"Level\"{arguments})]";

	// Names that start with i or I are case-mapped differently by Turkish and Azerbaijani, so a fix that cased text with the current culture would show.
	public static TheoryData<string, string, string, string> AddMissingModifiersRows => new()
	{
		{
			"public static, not readonly",
			CreateHost("\tpublic static BindableProperty {|CS8618:CaptionProperty|};\n\n" + RegularCaption("MCTSG030")),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty;\n\n" + fixedRegularCaption),
			"Make 'CaptionProperty' static readonly"
		},
		{
			"public readonly, not static",
			CreateHost("\tpublic readonly BindableProperty {|CS8618:CaptionProperty|};\n\n" + RegularCaption("MCTSG030")),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty;\n\n" + fixedRegularCaption),
			"Make 'CaptionProperty' static readonly"
		},
		{
			"public, neither",
			CreateHost("\tpublic BindableProperty {|CS8618:CaptionProperty|};\n\n" + RegularCaption("MCTSG030")),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty;\n\n" + fixedRegularCaption),
			"Make 'CaptionProperty' static readonly"
		},
		{
			"internal, neither",
			CreateHost("\tinternal BindableProperty {|CS8618:CaptionProperty|};\n\n" + RegularCaption("MCTSG030")),
			CreateHost("\tinternal static readonly BindableProperty CaptionProperty;\n\n" + fixedRegularCaption),
			"Make 'CaptionProperty' static readonly"
		},
		{
			"protected internal, neither",
			CreateHost("\tprotected internal BindableProperty {|CS8618:CaptionProperty|};\n\n" + RegularCaption("MCTSG030")),
			CreateHost("\tprotected internal static readonly BindableProperty CaptionProperty;\n\n" + fixedRegularCaption),
			"Make 'CaptionProperty' static readonly"
		},
		{
			"no accessibility, neither",
			CreateHost("\tBindableProperty {|CS8618:CaptionProperty|};\n\n" + RegularCaption("MCTSG030")),
			CreateHost("\tstatic readonly BindableProperty CaptionProperty;\n\n" + fixedRegularCaption),
			"Make 'CaptionProperty' static readonly"
		},
		{
			"documentation and trailing comment kept",
			CreateHost("\t/// <summary>The field.</summary>\n\tpublic BindableProperty {|CS8618:IconProperty|}; // keep this comment\n\n\t[BindableProperty]\n\tpublic partial string {|MCTSG030:Icon|} { get; set; }"),
			CreateHost("\t/// <summary>The field.</summary>\n\tpublic static readonly BindableProperty IconProperty; // keep this comment\n\n\t[BindableProperty]\n\tpublic partial string Icon { get; set; }"),
			"Make 'IconProperty' static readonly"
		},
		{
			"attribute kept",
			CreateHost("\t[System.Obsolete]\n\tpublic BindableProperty {|CS8618:ItemProperty|};\n\n\t[BindableProperty]\n\tpublic partial string {|MCTSG030:Item|} { get; set; }"),
			CreateHost("\t[System.Obsolete]\n\tpublic static readonly BindableProperty ItemProperty;\n\n\t[BindableProperty]\n\tpublic partial string Item { get; set; }"),
			"Make 'ItemProperty' static readonly"
		},
		{
			"attached static class",
			CreateAttachedHost(AttachedLevel("MCTSG030"), "\tpublic static BindableProperty {|CS8618:LevelProperty|};\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty;\n"),
			"Make 'LevelProperty' static readonly"
		},
		{
			"attached instance host",
			CreateAttachedHost(AttachedLevel("MCTSG030"), "\tpublic BindableProperty {|CS8618:LevelProperty|};\n", "public partial class Host : View"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty;\n", "public partial class Host : View"),
			"Make 'LevelProperty' static readonly"
		},
	};

	[Theory]
	[CultureMemberData(nameof(AddMissingModifiersRows))]
	public Task AddMissingModifiers_MakesTheFieldStaticReadonly(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, addMissingModifiersKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddMissingModifiers_EditsTheDocumentThatDeclaresTheField(string cultureName)
	{
		var source = CreateHost(RegularCaption("MCTSG030"));
		var fixedSource = CreateHost(fixedRegularCaption);
		var fieldSource = $"{HostHeader}public partial class Host\n{{\n\tpublic BindableProperty {{|CS8618:CaptionProperty|}};\n}}\n";
		var fieldFixedSource = $"{HostHeader}public partial class Host\n{{\n\tpublic static readonly BindableProperty CaptionProperty;\n}}\n";

		return VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, addMissingModifiersKey, "Make 'CaptionProperty' static readonly", otherDocuments: [("Field.cs", fieldSource, fieldFixedSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddMissingModifiers_FixAll_FixesEveryFieldInEveryDocument(string cultureName)
	{
		var source = CreateHost(RegularCaption("MCTSG030"));
		var fixedSource = CreateHost(fixedRegularCaption);
		var fieldSource = $"{HostHeader}public partial class Host\n{{\n\tpublic BindableProperty {{|CS8618:CaptionProperty|}};\n}}\n";
		var fieldFixedSource = $"{HostHeader}public partial class Host\n{{\n\tpublic static readonly BindableProperty CaptionProperty;\n}}\n";
		var otherSource = CreateAttachedHost(AttachedLevel("MCTSG030"), "\tpublic BindableProperty {|CS8618:LevelProperty|};\n", "public partial class Other : View");
		var otherFixedSource = CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty;\n", "public partial class Other : View");

		return VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, addMissingModifiersKey, expectedTitle: null, otherDocuments: [("Field.cs", fieldSource, fieldFixedSource), ("Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string, string> AddMissingModifiersNoFixRows => new()
	{
		{ "wrong type", CreateHost("\tpublic static readonly int CaptionProperty;\n\n" + RegularCaption("MCTSG030")) },
		{ "a property", CreateHost("\tpublic static BindableProperty CaptionProperty { get; } = null!;\n\n" + RegularCaption("MCTSG030")) },
		{ "two declarators", CreateHost("\tpublic static BindableProperty {|CS8618:CaptionProperty|}, {|CS8618:OtherProperty|};\n\n" + RegularCaption("MCTSG030")) },
		{ "volatile", CreateHost("\tpublic volatile BindableProperty {|CS8618:CaptionProperty|};\n\n" + RegularCaption("MCTSG030")) },
		{ "foreign initializer", CreateHost("\tpublic BindableProperty CaptionProperty = BindableProperty.Create(\"Caption\", typeof(string), typeof(Host));\n\n" + RegularCaption("MCTSG030")) },
		{ "static constructor", CreateHost("\tpublic BindableProperty {|CS8618:CaptionProperty|};\n\n\tstatic Host() { }\n\n" + RegularCaption("MCTSG030")) },
		{ "reserved factory name", CreateHost("\tpublic BindableProperty {|CS8618:CaptionProperty|};\n\n\tstatic BindableProperty CreateCaptionProperty() => null!;\n\n" + RegularCaption("MCTSG030")) },
		{ "attached wrong type", CreateAttachedHost(AttachedLevel("MCTSG030"), "\tpublic static int LevelProperty;\n") },
	};

	[Theory]
	[CultureMemberData(nameof(AddMissingModifiersNoFixRows))]
	public Task AddMissingModifiers_OffersNoFixWhenTheMemberIsNotAFieldOfTheRightType(string cultureName, string _, string source) =>
		VerifyNoFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, equivalenceKey: addMissingModifiersKey);

	const string point = "\npublic record struct Point(int X, int Y);\n";

	public static TheoryData<string, string, string, string> UseGeneratedSignatureRows => new()
	{
		{
			"getter with the wrong type",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static partial string GetLevel(BindableObject bindable);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial int GetLevel(BindableObject bindable);\n"),
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"setter with the wrong type",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static partial void SetLevel(BindableObject bindable, string value);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"),
			"Declare 'SetLevel' with the signature the generator writes"
		},
		{
			"getter of a nullable value type",
			CreateAttachedHost(AttachedLevel("MCTSG031", ", IsNullable = true"), "\tpublic static partial int GetLevel(BindableObject bindable);\n"),
			CreateAttachedHost(FixedAttachedLevel(", IsNullable = true"), "\tpublic static partial int? GetLevel(BindableObject bindable);\n"),
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"getter with a type parameter and a constraint",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static partial int {|CS8795:GetLevel|}<T>(BindableObject bindable) where T : class;\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial int GetLevel(BindableObject bindable);\n"),
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"getter with a ref parameter",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static partial int {|CS8795:GetLevel|}(ref BindableObject bindable);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial int GetLevel(BindableObject bindable);\n"),
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"setter with an in parameter",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static partial void {|CS8795:SetLevel|}(BindableObject bindable, in int value);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"),
			"Declare 'SetLevel' with the signature the generator writes"
		},
		{
			"getter that returns by reference",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static partial ref int {|CS8795:GetLevel|}(BindableObject bindable);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial int GetLevel(BindableObject bindable);\n"),
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"extension getter keeps this",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static partial string GetLevel(this BindableObject bindable);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial int GetLevel(this BindableObject bindable);\n"),
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"getter that is not static",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic partial int GetLevel(BindableObject bindable);\n", "public partial class Host : View"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial int GetLevel(BindableObject bindable);\n", "public partial class Host : View"),
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"setter that returns a value",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static partial int SetLevel(BindableObject bindable, int value);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"),
			"Declare 'SetLevel' with the signature the generator writes"
		},
		{
			"setter without accessibility",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpartial void SetLevel(BindableObject bindable, string value);\n", "public partial class Host : View"),
			CreateAttachedHost(FixedAttachedLevel(), "\tstatic partial void SetLevel(BindableObject bindable, int value);\n", "public partial class Host : View"),
			"Declare 'SetLevel' with the signature the generator writes"
		},
		{
			"type of the attribute is written without its namespace",
			CreateAttachedHost("[{|MCTSG031:AttachedBindableProperty<Point>(\"Level\")|}]", "\tpublic static partial string GetLevel(BindableObject bindable);\n") + point,
			CreateAttachedHost("[AttachedBindableProperty<Point>(\"Level\")]", "\tpublic static partial Point GetLevel(BindableObject bindable);\n") + point,
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"documentation, attributes and comments are kept",
			CreateAttachedHost(AttachedLevel("MCTSG031"), "\t/// <summary>Gets the level.</summary>\n\t[System.Obsolete]\n\tpublic static partial string GetLevel(BindableObject bindable); // keep this comment\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\t/// <summary>Gets the level.</summary>\n\t[System.Obsolete]\n\tpublic static partial int GetLevel(BindableObject bindable); // keep this comment\n"),
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"an Icon accessor",
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n[{|MCTSG031:AttachedBindableProperty<int>(\"Icon\")|}]\npublic static partial class Host\n{\n\tpublic static partial string GetIcon(BindableObject bindable);\n}\n",
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n[AttachedBindableProperty<int>(\"Icon\")]\npublic static partial class Host\n{\n\tpublic static partial int GetIcon(BindableObject bindable);\n}\n",
			"Declare 'GetIcon' with the signature the generator writes"
		},
	};

	[Theory]
	[CultureMemberData(nameof(UseGeneratedSignatureRows))]
	public Task UseGeneratedSignature_RewritesThePartialDeclaration(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, useGeneratedSignatureKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UseGeneratedSignature_EditsTheDocumentThatDeclaresTheAccessor(string cultureName)
	{
		var source = CreateAttachedHost(AttachedLevel("MCTSG031"));
		var fixedSource = CreateAttachedHost(FixedAttachedLevel());
		var accessorSource = $"{HostHeader}public static partial class Host\n{{\n\tpublic static partial string GetLevel(BindableObject bindable);\n}}\n";
		var accessorFixedSource = $"{HostHeader}public static partial class Host\n{{\n\tpublic static partial int GetLevel(BindableObject bindable);\n}}\n";

		return VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, useGeneratedSignatureKey, "Declare 'GetLevel' with the signature the generator writes", otherDocuments: [("Accessor.cs", accessorSource, accessorFixedSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UseGeneratedSignature_FixAll_FixesBothAccessorsOfOneAttributeInOnePass(string cultureName)
	{
		const string wrongAccessors = "\tpublic static partial string GetLevel(BindableObject bindable);\n\tpublic static partial void SetLevel(BindableObject bindable, string value);\n";
		const string rightAccessors = "\tpublic static partial int GetLevel(BindableObject bindable);\n\tpublic static partial void SetLevel(BindableObject bindable, int value);\n";
		var source = CreateAttachedHost("[{|MCTSG031:{|MCTSG031:AttachedBindableProperty<int>(\"Level\")|}|}]", wrongAccessors);
		var fixedSource = CreateAttachedHost(FixedAttachedLevel(), rightAccessors);

		return VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, useGeneratedSignatureKey, expectedTitle: null);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UseGeneratedSignature_FixAll_FixesEveryAccessorInEveryDocument(string cultureName)
	{
		var source = CreateAttachedHost(AttachedLevel("MCTSG031"));
		var fixedSource = CreateAttachedHost(FixedAttachedLevel());
		var accessorSource = $"{HostHeader}public static partial class Host\n{{\n\tpublic static partial string GetLevel(BindableObject bindable);\n}}\n";
		var accessorFixedSource = $"{HostHeader}public static partial class Host\n{{\n\tpublic static partial int GetLevel(BindableObject bindable);\n}}\n";
		var otherSource = CreateAttachedHost("[{|MCTSG031:AttachedBindableProperty<int>(\"Index\")|}]", "\tpublic static partial void SetIndex(BindableObject bindable, string value);\n", "public static partial class Other");
		var otherFixedSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Index\")]", "\tpublic static partial void SetIndex(BindableObject bindable, int value);\n", "public static partial class Other");

		return VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, useGeneratedSignatureKey, expectedTitle: null, otherDocuments: [("Accessor.cs", accessorSource, accessorFixedSource), ("Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string, string> UseGeneratedSignatureNoFixRows => new()
	{
		{ "getter written in full", CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static string GetLevel(BindableObject bindable) => \"\";\n") },
		{ "setter written in full", CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static int SetLevel(BindableObject bindable, int value) => value;\n") },
		{ "partial getter with an implementing part", CreateAttachedHost(AttachedLevel("MCTSG031"), "\tpublic static partial string GetLevel(BindableObject bindable);\n\n\tpublic static partial string GetLevel(BindableObject bindable) => \"\";\n") },
	};

	[Theory]
	[CultureMemberData(nameof(UseGeneratedSignatureNoFixRows))]
	public Task UseGeneratedSignature_OffersNoFixWhenTheBodyDependsOnTheDeclaredTypes(string cultureName, string _, string source) =>
		VerifyNoFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, equivalenceKey: useGeneratedSignatureKey);

	const string createCaptionCall = "BindableProperty.Create(\"Caption\", typeof(string), typeof(Host))";

	public static TheoryData<string, string, string, string, string> FactoryInitializerRows => new()
	{
		{
			"a Create call",
			CreateHost($"\tpublic static readonly BindableProperty CaptionProperty = {createCaptionCall};\n\n" + RegularCaption("MCTSG032")),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n" + fixedRegularCaption),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty;\n\n" + fixedRegularCaption),
			"CaptionProperty"
		},
		{
			"null",
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty = null!;\n\n" + RegularCaption("MCTSG032")),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n" + fixedRegularCaption),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty;\n\n" + fixedRegularCaption),
			"CaptionProperty"
		},
		{
			"comments and documentation are kept",
			CreateHost($"\t/// <summary>The field.</summary>\n\tpublic static readonly BindableProperty CaptionProperty = {createCaptionCall}; // keep this comment\n\n" + RegularCaption("MCTSG032")),
			CreateHost("\t/// <summary>The field.</summary>\n\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty(); // keep this comment\n\n" + fixedRegularCaption),
			CreateHost("\t/// <summary>The field.</summary>\n\tpublic static readonly BindableProperty CaptionProperty; // keep this comment\n\n" + fixedRegularCaption),
			"CaptionProperty"
		},
		{
			"a field with an Icon name",
			CreateHost("\tinternal static readonly BindableProperty IconProperty = null!;\n\n\t[BindableProperty]\n\tpublic partial string {|MCTSG032:Icon|} { get; set; }"),
			CreateHost("\tinternal static readonly BindableProperty IconProperty = CreateIconProperty();\n\n\t[BindableProperty]\n\tpublic partial string Icon { get; set; }"),
			CreateHost("\tinternal static readonly BindableProperty IconProperty;\n\n\t[BindableProperty]\n\tpublic partial string Icon { get; set; }"),
			"IconProperty"
		},
		{
			"two declarators",
			CreateHost("\tpublic static readonly BindableProperty OtherProperty = null!, CaptionProperty = null!;\n\n" + RegularCaption("MCTSG032")),
			CreateHost("\tpublic static readonly BindableProperty OtherProperty = null!, CaptionProperty = CreateCaptionProperty();\n\n" + fixedRegularCaption),
			CreateHost("\tpublic static readonly BindableProperty OtherProperty = null!, CaptionProperty;\n\n" + fixedRegularCaption),
			"CaptionProperty"
		},
		{
			"attached property",
			CreateAttachedHost(AttachedLevel("MCTSG032"), "\tpublic static readonly BindableProperty LevelProperty = null!;\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty;\n"),
			"LevelProperty"
		},
	};

	[Theory]
	[CultureMemberData(nameof(FactoryInitializerRows))]
	public async Task FactoryInitializer_OffersTheFactoryAndRemovingTheInitializer(string cultureName, string _, string source, string useFactorySource, string removeInitializerSource, string fieldName)
	{
		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, useFactorySource, useFactoryKey, $"Initialize '{fieldName}' with 'Create{fieldName}()'");
		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, removeInitializerSource, removeInitializerKey, $"Remove the initializer of '{fieldName}'");
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public async Task FactoryInitializer_EditsTheDocumentThatDeclaresTheField(string cultureName)
	{
		var source = CreateHost(RegularCaption("MCTSG032"));
		var fixedSource = CreateHost(fixedRegularCaption);
		var fieldSource = $"{HostHeader}public partial class Host\n{{\n\tpublic static readonly BindableProperty CaptionProperty = null!;\n}}\n";
		var useFactorySource = $"{HostHeader}public partial class Host\n{{\n\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n}}\n";
		var removeInitializerSource = $"{HostHeader}public partial class Host\n{{\n\tpublic static readonly BindableProperty CaptionProperty;\n}}\n";

		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, useFactoryKey, "Initialize 'CaptionProperty' with 'CreateCaptionProperty()'", otherDocuments: [("Field.cs", fieldSource, useFactorySource)]);
		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, removeInitializerKey, "Remove the initializer of 'CaptionProperty'", otherDocuments: [("Field.cs", fieldSource, removeInitializerSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public async Task FactoryInitializer_FixAll_FixesEveryFieldInEveryDocument(string cultureName)
	{
		var source = CreateHost(RegularCaption("MCTSG032"));
		var fixedSource = CreateHost(fixedRegularCaption);
		var fieldSource = $"{HostHeader}public partial class Host\n{{\n\tpublic static readonly BindableProperty CaptionProperty = null!;\n}}\n";
		var otherSource = CreateAttachedHost(AttachedLevel("MCTSG032"), "\tpublic static readonly BindableProperty LevelProperty = null!;\n", "public static partial class Other");
		var useFactoryFieldSource = $"{HostHeader}public partial class Host\n{{\n\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n}}\n";
		var useFactoryOtherSource = CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n", "public static partial class Other");
		var removeFieldSource = $"{HostHeader}public partial class Host\n{{\n\tpublic static readonly BindableProperty CaptionProperty;\n}}\n";
		var removeOtherSource = CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty;\n", "public static partial class Other");

		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, useFactoryKey, expectedTitle: null, otherDocuments: [("Field.cs", fieldSource, useFactoryFieldSource), ("Other.cs", otherSource, useFactoryOtherSource)]);
		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, removeInitializerKey, expectedTitle: null, otherDocuments: [("Field.cs", fieldSource, removeFieldSource), ("Other.cs", otherSource, removeOtherSource)]);
	}

	public static TheoryData<string, string> RemoveInitializerNoFixRows => new()
	{
		{ "a user static constructor makes the field fail with MCTSG034", CreateHost("\tpublic static readonly BindableProperty CaptionProperty = null!;\n\n\tstatic Host() { }\n\n" + RegularCaption("MCTSG032")) },
		{ "a user static constructor in another declaration", CreateHost("\tpublic static readonly BindableProperty CaptionProperty = null!;\n\n" + RegularCaption("MCTSG032")) + $"\npublic partial class Host\n{{\n\tstatic Host() {{ }}\n}}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(RemoveInitializerNoFixRows))]
	public Task RemoveInitializer_IsNotOfferedWhenTheFieldWouldThenFailWithMCTSG034(string cultureName, string _, string source) =>
		VerifyNoFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, equivalenceKey: removeInitializerKey);

	[Theory]
	[CultureMemberData(nameof(RemoveInitializerNoFixRows))]
	public Task UseFactory_IsOfferedEvenWhenTheClassHasAUserStaticConstructor(string cultureName, string _, string source)
	{
		var fixedSource = source
			.Replace("{|MCTSG032:Caption|}", "Caption", StringComparison.Ordinal)
			.Replace("CaptionProperty = null!", "CaptionProperty = CreateCaptionProperty()", StringComparison.Ordinal);
		return VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, useFactoryKey, "Initialize 'CaptionProperty' with 'CreateCaptionProperty()'");
	}

	public static TheoryData<string, string, string, string> StaticConstructorRows => new()
	{
		{
			"regular property",
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty;\n\n\tstatic {|CS8618:Host|}() { }\n\n" + RegularCaption("MCTSG034")),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n\tstatic Host() { }\n\n" + fixedRegularCaption),
			"Initialize 'CaptionProperty' with 'CreateCaptionProperty()'"
		},
		{
			"comment between the name and the semicolon",
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty /* keep */;\n\n\tstatic {|CS8618:Host|}() { }\n\n" + RegularCaption("MCTSG034")),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty /* keep */ = CreateCaptionProperty();\n\n\tstatic Host() { }\n\n" + fixedRegularCaption),
			"Initialize 'CaptionProperty' with 'CreateCaptionProperty()'"
		},
		{
			"an Icon field with documentation",
			CreateHost("\t/// <summary>The field.</summary>\n\tinternal static readonly BindableProperty IconProperty;\n\n\tstatic {|CS8618:Host|}()\n\t{\n\t}\n\n\t[BindableProperty]\n\tpublic partial string {|MCTSG034:Icon|} { get; set; }"),
			CreateHost("\t/// <summary>The field.</summary>\n\tinternal static readonly BindableProperty IconProperty = CreateIconProperty();\n\n\tstatic Host()\n\t{\n\t}\n\n\t[BindableProperty]\n\tpublic partial string Icon { get; set; }"),
			"Initialize 'IconProperty' with 'CreateIconProperty()'"
		},
		{
			"attached property",
			CreateAttachedHost(AttachedLevel("MCTSG034"), "\tpublic static readonly BindableProperty LevelProperty;\n\n\tstatic {|CS8618:Host|}() { }\n", "public partial class Host : View"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n\n\tstatic Host() { }\n", "public partial class Host : View"),
			"Initialize 'LevelProperty' with 'CreateLevelProperty()'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(StaticConstructorRows))]
	public Task StaticConstructor_InitializesTheFieldWithTheFactory(string cultureName, string _, string source, string fixedSource, string title) =>
		VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, useFactoryForStaticConstructorKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task StaticConstructor_FixAll_FixesEveryFieldInEveryDocument(string cultureName)
	{
		var source = CreateHost(RegularCaption("MCTSG034") + "\n\n\tstatic {|CS8618:Host|}() { }\n");
		var fixedSource = CreateHost(fixedRegularCaption + "\n\n\tstatic Host() { }\n");
		var fieldSource = $"{HostHeader}public partial class Host\n{{\n\tpublic static readonly BindableProperty CaptionProperty;\n}}\n";
		var fieldFixedSource = $"{HostHeader}public partial class Host\n{{\n\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n}}\n";
		var otherSource = CreateAttachedHost(AttachedLevel("MCTSG034"), "\tpublic static readonly BindableProperty LevelProperty;\n\n\tstatic {|CS8618:Other|}() { }\n", "public partial class Other : View");
		var otherFixedSource = CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n\n\tstatic Other() { }\n", "public partial class Other : View");

		return VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, useFactoryForStaticConstructorKey, expectedTitle: null, otherDocuments: [("Field.cs", fieldSource, fieldFixedSource), ("Other.cs", otherSource, otherFixedSource)]);
	}

	const string levelField = "\tpublic static readonly BindableProperty LevelProperty;\n";
	const string getterInFull = "\tpublic static int GetLevel(BindableObject bindable) => (int)bindable.GetValue(LevelProperty);\n";

	public static TheoryData<string, string, string, string, string, string> IgnoredSettingRows => new()
	{
		{
			"field accessibility",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyAccessibility = AccessModifier.Internal"), levelField),
			CreateAttachedHost(FixedAttachedLevel(), levelField),
			CreateAttachedHost(FixedAttachedLevel(), "\tinternal static readonly BindableProperty LevelProperty;\n"),
			"BindablePropertyAccessibility",
			"LevelProperty"
		},
		{
			"field accessibility private",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyAccessibility = AccessModifier.Private"), levelField),
			CreateAttachedHost(FixedAttachedLevel(), levelField),
			CreateAttachedHost(FixedAttachedLevel(), "\tprivate static readonly BindableProperty LevelProperty;\n"),
			"BindablePropertyAccessibility",
			"LevelProperty"
		},
		{
			"field accessibility protected internal",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyAccessibility = AccessModifier.ProtectedInternal"), levelField, "public partial class Host : View"),
			CreateAttachedHost(FixedAttachedLevel(), levelField, "public partial class Host : View"),
			CreateAttachedHost(FixedAttachedLevel(), "\tprotected internal static readonly BindableProperty LevelProperty;\n", "public partial class Host : View"),
			"BindablePropertyAccessibility",
			"LevelProperty"
		},
		{
			"other arguments are kept",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", DefaultValue = 3, BindablePropertyAccessibility = AccessModifier.Internal, IsNullable = false"), levelField),
			CreateAttachedHost(FixedAttachedLevel(", DefaultValue = 3, IsNullable = false"), levelField),
			CreateAttachedHost(FixedAttachedLevel(", DefaultValue = 3, IsNullable = false"), "\tinternal static readonly BindableProperty LevelProperty;\n"),
			"BindablePropertyAccessibility",
			"LevelProperty"
		},
		{
			"field documentation on one line",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyXmlDocumentation = \"/// <summary>The level.</summary>\""), levelField),
			CreateAttachedHost(FixedAttachedLevel(), levelField),
			CreateAttachedHost(FixedAttachedLevel(), "\t/// <summary>The level.</summary>\n" + levelField),
			"BindablePropertyXmlDocumentation",
			"LevelProperty"
		},
		{
			"field documentation without slashes on several lines",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyXmlDocumentation = \"<summary>\\nThe level.\\n</summary>\""), levelField),
			CreateAttachedHost(FixedAttachedLevel(), levelField),
			CreateAttachedHost(FixedAttachedLevel(), "\t/// <summary>\n\t/// The level.\n\t/// </summary>\n" + levelField),
			"BindablePropertyXmlDocumentation",
			"LevelProperty"
		},
		{
			"field documentation with a prose line that starts with a bracket",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyXmlDocumentation = \"/// <summary>The level.</summary>\\n[0, 1].\""), levelField),
			CreateAttachedHost(FixedAttachedLevel(), levelField),
			CreateAttachedHost(FixedAttachedLevel(), "\t/// <summary>The level.</summary>\n\t/// [0, 1].\n" + levelField),
			"BindablePropertyXmlDocumentation",
			"LevelProperty"
		},
		{
			"getter documentation with a prose line that starts with a hash",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", GetterMethodXmlDocumentation = \"/// <summary>Gets the level.</summary>\\n#1 is the highest rank.\""), getterInFull),
			CreateAttachedHost(FixedAttachedLevel(), getterInFull),
			CreateAttachedHost(FixedAttachedLevel(), "\t/// <summary>Gets the level.</summary>\n\t/// #1 is the highest rank.\n" + getterInFull),
			"GetterMethodXmlDocumentation",
			"GetLevel"
		},
		{
			"field documentation after a comment",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyXmlDocumentation = \"/// <summary>The level.</summary>\""), "\t// keep this comment\n" + levelField),
			CreateAttachedHost(FixedAttachedLevel(), "\t// keep this comment\n" + levelField),
			CreateAttachedHost(FixedAttachedLevel(), "\t// keep this comment\n\t/// <summary>The level.</summary>\n" + levelField),
			"BindablePropertyXmlDocumentation",
			"LevelProperty"
		},
		{
			"field documentation above an attribute",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyXmlDocumentation = \"/// <summary>The level.</summary>\""), "\t[System.Obsolete]\n" + levelField),
			CreateAttachedHost(FixedAttachedLevel(), "\t[System.Obsolete]\n" + levelField),
			CreateAttachedHost(FixedAttachedLevel(), "\t/// <summary>The level.</summary>\n\t[System.Obsolete]\n" + levelField),
			"BindablePropertyXmlDocumentation",
			"LevelProperty"
		},
		{
			"getter accessibility of a partial getter",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", GetterAccessibility = AccessModifier.Internal"), "\tpublic static partial int GetLevel(BindableObject bindable);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial int GetLevel(BindableObject bindable);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tinternal static partial int GetLevel(BindableObject bindable);\n"),
			"GetterAccessibility",
			"GetLevel"
		},
		{
			"getter accessibility of a getter written in full",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", GetterAccessibility = AccessModifier.Internal"), getterInFull),
			CreateAttachedHost(FixedAttachedLevel(), getterInFull),
			CreateAttachedHost(FixedAttachedLevel(), getterInFull.Replace("public static", "internal static", StringComparison.Ordinal)),
			"GetterAccessibility",
			"GetLevel"
		},
		{
			"getter documentation of a getter written in full",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", GetterMethodXmlDocumentation = \"/// <summary>Gets the level.</summary>\""), getterInFull),
			CreateAttachedHost(FixedAttachedLevel(), getterInFull),
			CreateAttachedHost(FixedAttachedLevel(), "\t/// <summary>Gets the level.</summary>\n" + getterInFull),
			"GetterMethodXmlDocumentation",
			"GetLevel"
		},
		{
			"setter documentation of a partial setter",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", SetterMethodXmlDocumentation = \"/// <summary>Sets the level.</summary>\""), "\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\t/// <summary>Sets the level.</summary>\n\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"),
			"SetterMethodXmlDocumentation",
			"SetLevel"
		},
		{
			"an Icon field",
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n[{|MCTSG033:AttachedBindableProperty<int>(\"Icon\", BindablePropertyAccessibility = AccessModifier.Internal)|}]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty IconProperty;\n}\n",
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n[AttachedBindableProperty<int>(\"Icon\")]\npublic static partial class Host\n{\n\tpublic static readonly BindableProperty IconProperty;\n}\n",
			"using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n[AttachedBindableProperty<int>(\"Icon\")]\npublic static partial class Host\n{\n\tinternal static readonly BindableProperty IconProperty;\n}\n",
			"BindablePropertyAccessibility",
			"IconProperty"
		},
	};

	[Theory]
	[CultureMemberData(nameof(IgnoredSettingRows))]
	public async Task IgnoredSetting_CanBeRemovedOrMovedToTheDeclaration(string cultureName, string _, string source, string removedSource, string movedSource, string settingName, string memberName)
	{
		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, removedSource, removeSettingKey, $"Remove '{settingName}' from the attribute");
		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, movedSource, moveToDeclarationKey, $"Move '{settingName}' to '{memberName}'");
	}

	public static TheoryData<string, string, string, string> IgnoredSettingNoMoveRows => new()
	{
		{
			"the member has documentation already",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyXmlDocumentation = \"/// <summary>The level.</summary>\""), "\t/// <summary>Mine.</summary>\n" + levelField),
			CreateAttachedHost(FixedAttachedLevel(), "\t/// <summary>Mine.</summary>\n" + levelField),
			"BindablePropertyXmlDocumentation"
		},
		{
			"the documentation holds an attribute line",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyXmlDocumentation = \"/// <summary>The level.</summary>\\n[System.Obsolete]\""), levelField),
			CreateAttachedHost(FixedAttachedLevel(), levelField),
			"BindablePropertyXmlDocumentation"
		},
		{
			"the documentation holds a directive line",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyXmlDocumentation = \"/// <summary>The level.</summary>\\n#if DEBUG\\n/// Debug only.\\n#endif\""), levelField),
			CreateAttachedHost(FixedAttachedLevel(), levelField),
			"BindablePropertyXmlDocumentation"
		},
		{
			"the documentation holds a block comment",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyXmlDocumentation = \"/* The level. */\""), levelField),
			CreateAttachedHost(FixedAttachedLevel(), levelField),
			"BindablePropertyXmlDocumentation"
		},
		{
			"the documentation is a constant",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyXmlDocumentation = Documentation.Level"), levelField) + "\npublic static class Documentation\n{\n\tpublic const string Level = \"/// <summary>The level.</summary>\";\n}\n",
			CreateAttachedHost(FixedAttachedLevel(), levelField) + "\npublic static class Documentation\n{\n\tpublic const string Level = \"/// <summary>The level.</summary>\";\n}\n",
			"BindablePropertyXmlDocumentation"
		},
		{
			"the field has two declarators",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyAccessibility = AccessModifier.Internal"), "\tpublic static readonly BindableProperty LevelProperty, OtherProperty;\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty, OtherProperty;\n"),
			"BindablePropertyAccessibility"
		},
		{
			"None has no keyword to move",
			CreateAttachedHost(AttachedLevel("MCTSG033", ", GetterAccessibility = AccessModifier.None"), "\tpublic static partial int GetLevel(BindableObject bindable);\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static partial int GetLevel(BindableObject bindable);\n"),
			"GetterAccessibility"
		},
	};

	[Theory]
	[CultureMemberData(nameof(IgnoredSettingNoMoveRows))]
	public async Task IgnoredSetting_IsOnlyRemovedWhenTheSettingCannotBeCopiedExactly(string cultureName, string _, string source, string removedSource, string settingName)
	{
		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, removedSource, removeSettingKey, $"Remove '{settingName}' from the attribute");
		await VerifyNoFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, equivalenceKey: moveToDeclarationKey);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public async Task IgnoredSetting_EditsTheAttributeAndTheDocumentThatDeclaresTheMember(string cultureName)
	{
		var source = CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyAccessibility = AccessModifier.Internal"));
		var removedSource = CreateAttachedHost(FixedAttachedLevel());
		var fieldSource = $"{HostHeader}public static partial class Host\n{{\n{levelField}}}\n";
		var movedFieldSource = $"{HostHeader}public static partial class Host\n{{\n\tinternal static readonly BindableProperty LevelProperty;\n}}\n";

		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, removedSource, removeSettingKey, "Remove 'BindablePropertyAccessibility' from the attribute", otherDocuments: [("Field.cs", fieldSource, fieldSource)]);
		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, removedSource, moveToDeclarationKey, "Move 'BindablePropertyAccessibility' to 'LevelProperty'", otherDocuments: [("Field.cs", fieldSource, movedFieldSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public async Task IgnoredSetting_FixAll_FixesEverySettingInEveryDocument(string cultureName)
	{
		var source = CreateAttachedHost(AttachedLevel("MCTSG033", ", BindablePropertyAccessibility = AccessModifier.Internal"));
		var removedSource = CreateAttachedHost(FixedAttachedLevel());
		var fieldSource = $"{HostHeader}public static partial class Host\n{{\n{levelField}}}\n";
		var movedFieldSource = $"{HostHeader}public static partial class Host\n{{\n\tinternal static readonly BindableProperty LevelProperty;\n}}\n";
		var otherSource = CreateAttachedHost("[{|MCTSG033:AttachedBindableProperty<int>(\"Index\", BindablePropertyXmlDocumentation = \"/// <summary>The index.</summary>\")|}]", "\tpublic static readonly BindableProperty IndexProperty;\n", "public static partial class Other");
		var removedOtherSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Index\")]", "\tpublic static readonly BindableProperty IndexProperty;\n", "public static partial class Other");
		var movedOtherSource = CreateAttachedHost("[AttachedBindableProperty<int>(\"Index\")]", "\t/// <summary>The index.</summary>\n\tpublic static readonly BindableProperty IndexProperty;\n", "public static partial class Other");

		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, removedSource, removeSettingKey, expectedTitle: null, otherDocuments: [("Field.cs", fieldSource, fieldSource), ("Other.cs", otherSource, removedOtherSource)]);
		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, removedSource, moveToDeclarationKey, expectedTitle: null, otherDocuments: [("Field.cs", fieldSource, movedFieldSource), ("Other.cs", otherSource, movedOtherSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	// The two edits share a comma, so the batch fixer keeps one and a second iteration applies the other.
	public async Task IgnoredSetting_FixAll_FixesTwoSettingsOfOneAttribute(string cultureName)
	{
		var attributeArguments = ", BindablePropertyAccessibility = AccessModifier.Internal, BindablePropertyXmlDocumentation = \"/// <summary>The level.</summary>\"";
		var source = CreateAttachedHost($"[{{|MCTSG033:{{|MCTSG033:AttachedBindableProperty<int>(\"Level\"{attributeArguments})|}}|}}]", levelField);
		var removedSource = CreateAttachedHost(FixedAttachedLevel(), levelField);
		var movedSource = CreateAttachedHost(FixedAttachedLevel(), "\t/// <summary>The level.</summary>\n\tinternal static readonly BindableProperty LevelProperty;\n");

		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, removedSource, removeSettingKey, expectedTitle: null, numberOfFixAllIterations: 2);
		await VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, movedSource, moveToDeclarationKey, expectedTitle: null, numberOfFixAllIterations: 2);
	}

	const string initializedCaptionField = "\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n";
	const string uninitializedCaptionField = "\tpublic static readonly BindableProperty CaptionProperty;\n\n";
	const string uninitializedCaptionFieldWithError = "\tpublic static readonly BindableProperty {|CS8618:CaptionProperty|};\n\n";
	const string ownFactory = "\tstatic BindableProperty CreateCaptionProperty() => " + createCaptionCall + ";\n\n";

	public static TheoryData<string, string, string, string> ReservedFactoryRows => new()
	{
		{
			"a method the field calls",
			CreateHost(initializedCaptionField + ownFactory + RegularCaption("MCTSG041")),
			CreateHost(initializedCaptionField + fixedRegularCaption),
			"CreateCaptionProperty"
		},
		{
			"a method with documentation and an attribute",
			CreateHost(initializedCaptionField + "\t/// <summary>Creates it.</summary>\n\t[System.Obsolete]\n" + ownFactory + RegularCaption("MCTSG041")),
			CreateHost(initializedCaptionField + fixedRegularCaption),
			"CreateCaptionProperty"
		},
		{
			"a method nobody calls",
			CreateHost(uninitializedCaptionFieldWithError + ownFactory + RegularCaption("MCTSG041")),
			CreateHost(uninitializedCaptionField + fixedRegularCaption),
			"CreateCaptionProperty"
		},
		{
			"a property",
			CreateHost(uninitializedCaptionFieldWithError + "\tstatic int CreateCaptionProperty => 1;\n\n" + RegularCaption("MCTSG041")),
			CreateHost(uninitializedCaptionField + fixedRegularCaption),
			"CreateCaptionProperty"
		},
		{
			"a nested type",
			CreateHost(uninitializedCaptionFieldWithError + "\tclass CreateCaptionProperty\n\t{\n\t}\n\n" + RegularCaption("MCTSG041")),
			CreateHost(uninitializedCaptionField + fixedRegularCaption),
			"CreateCaptionProperty"
		},
		{
			"a field",
			CreateHost(uninitializedCaptionFieldWithError + "\tstatic int CreateCaptionProperty;\n\n" + RegularCaption("MCTSG041")),
			CreateHost(uninitializedCaptionField + fixedRegularCaption),
			"CreateCaptionProperty"
		},
		{
			"a region around the method",
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n\t#region Factory\n\tstatic BindableProperty CreateCaptionProperty() => " + createCaptionCall + ";\n\t#endregion\n\n" + RegularCaption("MCTSG041")),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n\t#region Factory\n\t#endregion\n\n" + fixedRegularCaption),
			"CreateCaptionProperty"
		},
		{
			"an #if around the method",
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n#if !NEVER_DEFINED_SYMBOL\n\tstatic BindableProperty CreateCaptionProperty() => " + createCaptionCall + ";\n#endif\n\n" + RegularCaption("MCTSG041")),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty = CreateCaptionProperty();\n\n#if !NEVER_DEFINED_SYMBOL\n#endif\n\n" + fixedRegularCaption),
			"CreateCaptionProperty"
		},
		{
			"an Icon factory in the middle of other members",
			CreateHost("\tpublic static readonly BindableProperty IconProperty = CreateIconProperty();\n\n\tpublic int Before { get; set; }\n\n\tstatic BindableProperty CreateIconProperty() => null!;\n\n\tpublic int After { get; set; }\n\n\t[BindableProperty]\n\tpublic partial string {|MCTSG041:Icon|} { get; set; }"),
			CreateHost("\tpublic static readonly BindableProperty IconProperty = CreateIconProperty();\n\n\tpublic int Before { get; set; }\n\n\tpublic int After { get; set; }\n\n\t[BindableProperty]\n\tpublic partial string Icon { get; set; }"),
			"CreateIconProperty"
		},
		{
			"an attached property",
			CreateAttachedHost(AttachedLevel("MCTSG041"), "\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n\n\tstatic BindableProperty CreateLevelProperty() => null!;\n"),
			CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n"),
			"CreateLevelProperty"
		},
	};

	[Theory]
	[CultureMemberData(nameof(ReservedFactoryRows))]
	public Task ReservedFactory_RemovesTheMember(string cultureName, string _, string source, string fixedSource, string memberName) =>
		VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, removeMemberKey, $"Remove '{memberName}'");

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task ReservedFactory_EditsTheDocumentThatDeclaresTheMember(string cultureName)
	{
		var source = CreateHost(initializedCaptionField + RegularCaption("MCTSG041"));
		var fixedSource = CreateHost(initializedCaptionField + fixedRegularCaption);
		var memberSource = $"{HostHeader}public partial class Host\n{{\n\tstatic BindableProperty CreateCaptionProperty() => null!;\n}}\n";
		var memberFixedSource = $"{HostHeader}public partial class Host\n{{\n}}\n";

		return VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, removeMemberKey, "Remove 'CreateCaptionProperty'", otherDocuments: [("Member.cs", memberSource, memberFixedSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task ReservedFactory_FixAll_RemovesEveryMemberInEveryDocument(string cultureName)
	{
		var source = CreateHost(initializedCaptionField + RegularCaption("MCTSG041"));
		var fixedSource = CreateHost(initializedCaptionField + fixedRegularCaption);
		var memberSource = $"{HostHeader}public partial class Host\n{{\n\tstatic BindableProperty CreateCaptionProperty() => null!;\n}}\n";
		var memberFixedSource = $"{HostHeader}public partial class Host\n{{\n}}\n";
		var otherSource = CreateAttachedHost(AttachedLevel("MCTSG041"), "\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n\n\tstatic BindableProperty CreateLevelProperty() => null!;\n", "public static partial class Other");
		var otherFixedSource = CreateAttachedHost(FixedAttachedLevel(), "\tpublic static readonly BindableProperty LevelProperty = CreateLevelProperty();\n", "public static partial class Other");

		return VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, removeMemberKey, expectedTitle: null, otherDocuments: [("Member.cs", memberSource, memberFixedSource), ("Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string, string> ReservedFactoryNoFixRows => new()
	{
		{ "an uninitialized field and a static constructor call the method", CreateHost(uninitializedCaptionField + ownFactory + "\tstatic {|CS8618:Host|}()\n\t{\n\t\t_ = CreateCaptionProperty();\n\t}\n\n" + RegularCaption("MCTSG041")) },
		{ "an uninitialized field and another method call the method", CreateHost(uninitializedCaptionFieldWithError + ownFactory + "\tpublic static BindableProperty Copy() => CreateCaptionProperty();\n\n" + RegularCaption("MCTSG041")) },
		{ "a foreign initializer would fail with MCTSG032 next", CreateHost("\tpublic static readonly BindableProperty CaptionProperty = null!;\n\n" + ownFactory + RegularCaption("MCTSG041")) },
		{ "a partial method has two declarations", CreateHost(uninitializedCaptionFieldWithError + "\tstatic partial void CreateCaptionProperty();\n\n\tstatic partial void CreateCaptionProperty()\n\t{\n\t}\n\n" + RegularCaption("MCTSG041")) },
		{ "two declarators share a field", CreateHost(uninitializedCaptionFieldWithError + "\tstatic int CreateCaptionProperty, other;\n\n" + RegularCaption("MCTSG041")) },
	};

	[Theory]
	[CultureMemberData(nameof(ReservedFactoryNoFixRows))]
	public Task ReservedFactory_OffersNoFixWhenRemovingTheMemberWouldBreakOrChangeTheCode(string cultureName, string _, string source) =>
		VerifyNoFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, equivalenceKey: removeMemberKey);

	const string ideAttachedLevel = "[AttachedBindableProperty<int>(\"Level\")]";

	static string CreateIdeAttachedHost(string members, string declaration = "public static partial class Host") =>
		$"{HostHeader}{ideAttachedLevel}\n{declaration}\n{{\n{members}}}\n";

	public static TheoryData<string, string, string, string, string, string> IdeDeclaredMemberRows => new()
	{
		{
			"MCTSG031, getter of the wrong type",
			CreateIdeAttachedHost("\tpublic static partial string GetLevel(BindableObject bindable);\n"),
			CreateIdeAttachedHost("\tpublic static partial int GetLevel(BindableObject bindable);\n"),
			"MCTSG031",
			useGeneratedSignatureKey,
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"MCTSG031, setter of the wrong type",
			CreateIdeAttachedHost("\tpublic static partial void SetLevel(BindableObject bindable, string value);\n"),
			CreateIdeAttachedHost("\tpublic static partial void SetLevel(BindableObject bindable, int value);\n"),
			"MCTSG031",
			useGeneratedSignatureKey,
			"Declare 'SetLevel' with the signature the generator writes"
		},
		{
			"MCTSG031, getter that is not static",
			CreateIdeAttachedHost("\tpublic partial int GetLevel(BindableObject bindable);\n", "public partial class Host : View"),
			CreateIdeAttachedHost("\tpublic static partial int GetLevel(BindableObject bindable);\n", "public partial class Host : View"),
			"MCTSG031",
			useGeneratedSignatureKey,
			"Declare 'GetLevel' with the signature the generator writes"
		},
		{
			"MCTSG032, initializer is removed although the generator writes a static constructor",
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty = BindableProperty.Create(nameof(Caption), typeof(string), typeof(Host));\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }"),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty;\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }"),
			"MCTSG032",
			removeInitializerKey,
			"Remove the initializer of 'CaptionProperty'"
		},
		{
			"MCTSG041, reserved factory is removed",
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty;\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }\n\n\tstatic BindableProperty CreateCaptionProperty() => BindableProperty.Create(nameof(Caption), typeof(string), typeof(Host));"),
			CreateHost("\tpublic static readonly BindableProperty CaptionProperty;\n\n\t[BindableProperty]\n\tpublic partial string Caption { get; set; }"),
			"MCTSG041",
			removeMemberKey,
			"Remove 'CreateCaptionProperty'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(IdeDeclaredMemberRows))]
	public Task DeclaredMemberFix_InAnIdeCompilationWithGeneratorOutput_OffersTheFix(string cultureName, string name, string source, string fixedSource, string diagnosticId, string equivalenceKey, string expectedTitle)
	{
		Assert.NotEmpty(name);
		return IdeCodeFixTestHelper.VerifyFixAsync<DeclaredMemberCodeFixProvider>(cultureName, source, fixedSource, diagnosticId, equivalenceKey, expectedTitle: expectedTitle);
	}
}