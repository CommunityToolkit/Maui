using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using static CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes.CodeFixTestHelper;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

public class DeclarationCodeFixTests
{
	const string addPartialKey = "MCTSG018:AddPartial";
	const string addGetterKey = "MCTSG020:AddGetter";
	const string removeStaticKey = "MCTSG017:RemoveStatic";
	const string removeInitializerKey = "MCTSG022:RemoveInitializer";
	const string removeCreatorKey = "MCTSG022:RemoveCreator";

	// Each name starts with a letter that Turkish and Azerbaijani case-map differently, so a title built with the wrong culture would show.
	public static TheoryData<string, string, string> AddPartialRows => new()
	{
		{
			CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set; }", "public class Host : View"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }", "public partial class Host : View"),
			"Make 'Number' partial"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Icon|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Icon { get; set; }"),
			"Make 'Icon' partial"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Index|} { get; set; } = 5;"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Index { get; set; } = 5;"),
			"Make 'Index' partial"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Item|} { get; private set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Item { get; private set; }"),
			"Make 'Item' partial"
		},
		{
			CreateHost("\t[BindableProperty]\n\tinternal int {|MCTSG018:Inset|} { get; init; }"),
			CreateHost("\t[BindableProperty]\n\tinternal partial int Inset { get; init; }"),
			"Make 'Inset' partial"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic virtual int {|MCTSG018:Level|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic virtual partial int Level { get; set; }"),
			"Make 'Level' partial"
		},
		{
			CreateHost("\t[BindableProperty] public int {|MCTSG018:Number|} { get; set; } // keep this comment\n\n\tpublic int Other { get; set; }"),
			CreateHost("\t[BindableProperty] public partial int Number { get; set; } // keep this comment\n\n\tpublic int Other { get; set; }"),
			"Make 'Number' partial"
		},
		{
			CreateHost("\t/// <summary>The number.</summary>\n\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|}\n\t{\n\t\tget;\n\t\tset;\n\t}", "/// <summary>The host.</summary>\n[System.Obsolete]\npublic class Host : View"),
			CreateHost("\t/// <summary>The number.</summary>\n\t[BindableProperty]\n\tpublic partial int Number\n\t{\n\t\tget;\n\t\tset;\n\t}", "/// <summary>The host.</summary>\n[System.Obsolete]\npublic partial class Host : View"),
			"Make 'Number' partial"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set; }", "// the host\nclass Host : View"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }", "// the host\npartial class Host : View"),
			"Make 'Number' partial"
		},
		{
			$"{HostHeader}public class Outer\n{{\n\tpublic class Host : View\n\t{{\n\t\t[BindableProperty]\n\t\tpublic int {{|MCTSG018:Number|}} {{ get; set; }}\n\t}}\n}}\n",
			$"{HostHeader}public partial class Outer\n{{\n\tpublic partial class Host : View\n\t{{\n\t\t[BindableProperty]\n\t\tpublic partial int Number {{ get; set; }}\n\t}}\n}}\n",
			"Make 'Number' partial"
		},
		{
			$"{HostHeader}public partial class Outer\n{{\n\tpublic class Host : View\n\t{{\n\t\t[BindableProperty]\n\t\tpublic int {{|MCTSG018:Number|}} {{ get; set; }}\n\t}}\n}}\n",
			$"{HostHeader}public partial class Outer\n{{\n\tpublic partial class Host : View\n\t{{\n\t\t[BindableProperty]\n\t\tpublic partial int Number {{ get; set; }}\n\t}}\n}}\n",
			"Make 'Number' partial"
		},
	};

	[Theory]
	[CultureMemberData(nameof(AddPartialRows))]
	public Task AddPartial_AddsPartialToThePropertyAndEveryContainingType(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, addPartialKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddPartial_FixAllInDocument_AddsPartialToASharedContainingTypeOnce(string cultureName)
	{
		var source = CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set; }\n\n\t[BindableProperty]\n\tpublic int {|MCTSG018:Icon|} { get; set; }", "public class Host : View")
			+ "\npublic class Second : View\n{\n\t[BindableProperty]\n\tpublic int {|MCTSG018:Index|} { get; set; }\n}\n";
		var fixedSource = CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }\n\n\t[BindableProperty]\n\tpublic partial int Icon { get; set; }", "public partial class Host : View")
			+ "\npublic partial class Second : View\n{\n\t[BindableProperty]\n\tpublic partial int Index { get; set; }\n}\n";

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, addPartialKey, expectedTitle: null);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddPartial_FixAllInProjectAndSolution_FixesEveryDocument(string cultureName)
	{
		var source = CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set; }", "public class Host : View");
		var fixedSource = CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }", "public partial class Host : View");
		var otherSource = $"{HostHeader}public class Other : View\n{{\n\t[BindableProperty]\n\tpublic int {{|MCTSG018:Icon|}} {{ get; set; }}\n}}\n";
		var otherFixedSource = $"{HostHeader}public partial class Other : View\n{{\n\t[BindableProperty]\n\tpublic partial int Icon {{ get; set; }}\n}}\n";

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, addPartialKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource)]);
	}

	// Each row blocks the fix because the result would not compile or would not be what the developer wrote.
	public static TheoryData<string, LanguageVersion> AddPartialNoFixRows => new()
	{
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get => field; set => field = value; }"), LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set => field = value; }"), LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} => 5;"), LanguageVersion.Preview },
		{ CreateHost("\tpublic partial int Number { get; set; }\n\n\t[BindableProperty]\n\tpublic partial int {|MCTSG018:Number|} { get => field; set => field = value; }"), LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic abstract int {|MCTSG018:Number|} { get; set; }", "public abstract partial class Host : View"), LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set; }"), LanguageVersion.CSharp12 },
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set; } = 5;"), LanguageVersion.CSharp13 },
	};

	[Theory]
	[CultureMemberData(nameof(AddPartialNoFixRows))]
	public Task AddPartial_OffersNoFixWhenTheResultWouldNotBuildOrWouldChangeTheUsersCode(string cultureName, string source, LanguageVersion languageVersion) =>
		VerifyNoFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, languageVersion);
}
