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
}
