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

	// Several names start with I, which Turkish and Azerbaijani case-map differently, so a fix or title that changed casing with the current culture would show.
	public static TheoryData<string, string, string> AddPartialRows => new()
	{
		{
			CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set; }", "public class Host : View"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }", "public partial class Host : View"),
			"Make 'Number' partial"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic string {|MCTSG018:{|CS8618:Text|}|} { get; set; }", "public class Host : View"),
			CreateHost("\t[BindableProperty]\n\tpublic partial string Text { get; set; }", "public partial class Host : View"),
			"Make 'Text' partial"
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
		{
			$"{HostHeader}public partial class Outer : View\n{{\n\t/// <summary>Host.</summary>\n\t[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]\n\tclass Host : View\n\t{{\n\t\t[BindableProperty]\n\t\tpublic int {{|MCTSG018:Number|}} {{ get; set; }}\n\t}}\n}}\n",
			$"{HostHeader}public partial class Outer : View\n{{\n\t/// <summary>Host.</summary>\n\t[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]\n\tpartial class Host : View\n\t{{\n\t\t[BindableProperty]\n\t\tpublic partial int Number {{ get; set; }}\n\t}}\n}}\n",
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

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddPartial_OffersTheFixUnderCSharp13WhenThePropertyHasNoInitializer(string cultureName) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(
			cultureName,
			CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }"),
			addPartialKey,
			"Make 'Number' partial",
			LanguageVersion.CSharp13);

	// Each row blocks the fix because the result would not compile or would not be what the developer wrote.
	public static TheoryData<string, LanguageVersion> AddPartialNoFixRows => new()
	{
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get => field; set => field = value; }"), LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set => field = value; }"), LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} => 5;"), LanguageVersion.Preview },
		{ CreateHost("\tpublic partial int Number { get; set; }\n\n\t[BindableProperty]\n\tpublic partial int {|MCTSG018:Number|} { get => field; set => field = value; }"), LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic abstract int {|MCTSG018:Number|} { get; set; }", "public abstract partial class Host : View"), LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set; }"), LanguageVersion.CSharp12 },
		{ $"{HostHeader}public class Base : View\n{{\n\tpublic virtual int Number {{ get; set; }}\n}}\n\npublic class Host : Base\n{{\n\t[BindableProperty]\n\tpublic override int {{|MCTSG018:Number|}} {{ get; set; }}\n}}\n", LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic extern int {|MCTSG018:Number|} { get; set; }"), LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { get; set; } = 5;"), LanguageVersion.CSharp13 },
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { {|CS8051:set|}; }"), LanguageVersion.Preview },
		{ CreateHost("\t[BindableProperty]\n\tpublic int {|MCTSG018:Number|} { {|CS8051:init|}; }"), LanguageVersion.Preview },
	};

	[Theory]
	[CultureMemberData(nameof(AddPartialNoFixRows))]
	public Task AddPartial_OffersNoFixWhenTheResultWouldNotBuildOrWouldChangeTheUsersCode(string cultureName, string source, LanguageVersion languageVersion) =>
		VerifyNoFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, languageVersion);

	public static TheoryData<string, string, string> AddGetterRows => new()
	{
		{
			CreateHost("\t[BindableProperty]\n\tpublic partial int {|MCTSG020:Number|} { set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }"),
			"Add a getter to 'Number'"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic partial int {|MCTSG020:Icon|} { init; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Icon { get; init; }"),
			"Add a getter to 'Icon'"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic partial int {|MCTSG020:Item|}\n\t{\n\t\tset; // write only\n\t}"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Item\n\t{\n\t\tget;\n\t\tset; // write only\n\t}"),
			"Add a getter to 'Item'"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic partial int {|MCTSG020:Gap|}\n\t{\n\t\t// write only\n\t\tset;\n\t}"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Gap\n\t{\n\t\tget;\n\t\t// write only\n\t\tset;\n\t}"),
			"Add a getter to 'Gap'"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic partial int {|MCTSG020:Inset|} {set;}"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Inset {get; set;}"),
			"Add a getter to 'Inset'"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic partial int {|MCTSG020:Level|} { [System.Obsolete] set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Level { get; [System.Obsolete] set; }"),
			"Add a getter to 'Level'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(AddGetterRows))]
	public Task AddGetter_InsertsAGetterBeforeTheSetter(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, addGetterKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task AddGetter_FixAll_FixesEveryProperty(string cultureName)
	{
		var source = CreateHost("\t[BindableProperty]\n\tpublic partial int {|MCTSG020:Number|} { set; }\n\n\t[BindableProperty]\n\tpublic partial int {|MCTSG020:Icon|} { init; }");
		var fixedSource = CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }\n\n\t[BindableProperty]\n\tpublic partial int Icon { get; init; }");

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, addGetterKey, expectedTitle: null);
	}

	public static TheoryData<string, string, string> RemoveStaticRows => new()
	{
		{
			CreateHost("\t[BindableProperty]\n\tpublic static partial int {|MCTSG017:Number|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }"),
			"Remove 'static' from 'Number'"
		},
		{
			CreateHost("\t[BindableProperty]\n\tinternal static partial int {|MCTSG017:Icon|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tinternal partial int Icon { get; set; }"),
			"Remove 'static' from 'Icon'"
		},
		{
			CreateHost("\t[BindableProperty] // the number\n\t/* before */ public static partial int {|MCTSG017:Item|} { get; set; } // trailing"),
			CreateHost("\t[BindableProperty] // the number\n\t/* before */ public partial int Item { get; set; } // trailing"),
			"Remove 'static' from 'Item'"
		},
		{
			CreateHost("\t[BindableProperty]\n\tstatic public partial int {|MCTSG017:Number|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }"),
			"Remove 'static' from 'Number'"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic static int {|MCTSG017:Level|} { get; set; }", "public class Host : View"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Level { get; set; }", "public partial class Host : View"),
			"Remove 'static' from 'Level' and make it partial"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpublic static string {|MCTSG017:{|CS8618:Text|}|} { get; set; }", "public class Host : View"),
			CreateHost("\t[BindableProperty]\n\tpublic partial string Text { get; set; }", "public partial class Host : View"),
			"Remove 'static' from 'Text' and make it partial"
		},
		{
			CreateHost("\t[BindableProperty]\n\tstatic public int {|MCTSG017:Index|} { get; set; }", "public class Host : View"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Index { get; set; }", "public partial class Host : View"),
			"Remove 'static' from 'Index' and make it partial"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveStaticRows))]
	public Task RemoveStatic_RemovesTheStaticModifierAndKeepsTheRest(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, removeStaticKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveStatic_FixAll_FixesEveryProperty(string cultureName)
	{
		var source = CreateHost("\t[BindableProperty]\n\tpublic static partial int {|MCTSG017:Number|} { get; set; }\n\n\t[BindableProperty]\n\tinternal static partial int {|MCTSG017:Icon|} { get; set; }");
		var fixedSource = CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; }\n\n\t[BindableProperty]\n\tinternal partial int Icon { get; set; }");

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, removeStaticKey, expectedTitle: null);
	}

	// Each row blocks 'partial', so the property would still have an MCTSG018 or MCTSG020 error after 'static' is removed.
	public static TheoryData<string> RemoveStaticNoFixRows => new()
	{
		CreateHost("\t[BindableProperty]\n\tpublic static int {|MCTSG017:Number|} { get => field; set => field = value; }"),
		CreateHost("\t[BindableProperty]\n\tpublic static int {|MCTSG017:Number|} { {|CS8051:set|}; }"),
	};

	[Theory]
	[CultureMemberData(nameof(RemoveStaticNoFixRows))]
	public Task RemoveStatic_OffersNoFixWhenPartialCannotBeAdded(string cultureName, string source) =>
		VerifyNoFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source);

	const string creatorAttribute = "[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber))]";

	public static TheoryData<string, string, string> RemoveInitializerRows => new()
	{
		{
			CreateHost($"\t{creatorAttribute}\n\tpublic partial int {{|MCTSG022:Number|}} {{ get; set; }} = 5;\n\n\tstatic object CreateNumber(BindableObject bindable) => 5;"),
			CreateHost($"\t{creatorAttribute}\n\tpublic partial int Number {{ get; set; }}\n\n\tstatic object CreateNumber(BindableObject bindable) => 5;"),
			"Remove the initializer of 'Number'"
		},
		{
			CreateHost("\t[BindableProperty(DefaultValueCreatorMethodName = \"CreateIcon\")]\n\tpublic partial int {|MCTSG022:Icon|} { get; set; } = 5; // the default\n\n\tstatic object CreateIcon(BindableObject bindable) => 5;"),
			CreateHost("\t[BindableProperty(DefaultValueCreatorMethodName = \"CreateIcon\")]\n\tpublic partial int Icon { get; set; } // the default\n\n\tstatic object CreateIcon(BindableObject bindable) => 5;"),
			"Remove the initializer of 'Icon'"
		},
		{
			CreateHost("\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateIndex))]\n\tpublic partial int {|MCTSG022:Index|}\n\t{\n\t\tget;\n\t\tset;\n\t} = 5;\n\n\tstatic object CreateIndex(BindableObject bindable) => 5;"),
			CreateHost("\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateIndex))]\n\tpublic partial int Index\n\t{\n\t\tget;\n\t\tset;\n\t}\n\n\tstatic object CreateIndex(BindableObject bindable) => 5;"),
			"Remove the initializer of 'Index'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveInitializerRows))]
	public Task RemoveInitializer_RemovesTheInitializerAndKeepsTheCreator(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, removeInitializerKey, title, codeActionIndex: 0);

	public static TheoryData<string, string, string> RemoveCreatorRows => new()
	{
		{
			CreateHost("\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber),\n\t\tDefaultBindingMode = BindingMode.OneWay)]\n\tpublic partial int {|MCTSG022:Number|} { get; set; } = 5;\n\n\tstatic object CreateNumber(BindableObject bindable) => 5;"),
			CreateHost("\t[BindableProperty(DefaultBindingMode = BindingMode.OneWay)]\n\tpublic partial int Number { get; set; } = 5;\n\n\tstatic object CreateNumber(BindableObject bindable) => 5;"),
			"Remove DefaultValueCreatorMethodName from 'Number' to use its initializer"
		},
		{
			CreateHost($"\t{creatorAttribute}\n\tpublic partial int {{|MCTSG022:Number|}} {{ get; set; }} = 5;\n\n\tstatic object CreateNumber(BindableObject bindable) => 5;"),
			CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; } = 5;\n\n\tstatic object CreateNumber(BindableObject bindable) => 5;"),
			"Remove DefaultValueCreatorMethodName from 'Number' to use its initializer"
		},
		{
			CreateHost("\t[BindableProperty(DefaultValueCreatorMethodName = \"CreateIcon\", DefaultBindingMode = BindingMode.OneWay)]\n\tpublic partial int {|MCTSG022:Icon|} { get; set; } = 5;\n\n\tstatic object CreateIcon(BindableObject bindable) => 5;"),
			CreateHost("\t[BindableProperty(DefaultBindingMode = BindingMode.OneWay)]\n\tpublic partial int Icon { get; set; } = 5;\n\n\tstatic object CreateIcon(BindableObject bindable) => 5;"),
			"Remove DefaultValueCreatorMethodName from 'Icon' to use its initializer"
		},
		{
			CreateHost("\t[BindableProperty(DefaultBindingMode = BindingMode.OneWay, DefaultValueCreatorMethodName = nameof(CreateIndex))]\n\tpublic partial int {|MCTSG022:Index|} { get; set; } = 5;\n\n\tstatic object CreateIndex(BindableObject bindable) => 5;"),
			CreateHost("\t[BindableProperty(DefaultBindingMode = BindingMode.OneWay)]\n\tpublic partial int Index { get; set; } = 5;\n\n\tstatic object CreateIndex(BindableObject bindable) => 5;"),
			"Remove DefaultValueCreatorMethodName from 'Index' to use its initializer"
		},
		{
			CreateHost("\t[BindableProperty(DefaultBindingMode = BindingMode.OneWay, DefaultValueCreatorMethodName = nameof(CreateItem), PropertyChangedMethodName = nameof(OnItemChanged))]\n\tpublic partial int {|MCTSG022:Item|} { get; set; } = 5;\n\n\tstatic object CreateItem(BindableObject bindable) => 5;\n\n\tstatic void OnItemChanged(BindableObject bindable, object oldValue, object newValue) { }"),
			CreateHost("\t[BindableProperty(DefaultBindingMode = BindingMode.OneWay, PropertyChangedMethodName = nameof(OnItemChanged))]\n\tpublic partial int Item { get; set; } = 5;\n\n\tstatic object CreateItem(BindableObject bindable) => 5;\n\n\tstatic void OnItemChanged(BindableObject bindable, object oldValue, object newValue) { }"),
			"Remove DefaultValueCreatorMethodName from 'Item' to use its initializer"
		},
		{
			CreateHost("\t[BindableProperty( DefaultValueCreatorMethodName = nameof(CreateInset) , DefaultBindingMode = BindingMode.OneWay )]\n\tpublic partial int {|MCTSG022:Inset|} { get; set; } = 5;\n\n\tstatic object CreateInset(BindableObject bindable) => 5;"),
			CreateHost("\t[BindableProperty( DefaultBindingMode = BindingMode.OneWay )]\n\tpublic partial int Inset { get; set; } = 5;\n\n\tstatic object CreateInset(BindableObject bindable) => 5;"),
			"Remove DefaultValueCreatorMethodName from 'Inset' to use its initializer"
		},
		{
			CreateHost("\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateLevel))] // creator\n\tpublic partial int {|MCTSG022:Level|} { get; set; } = 5;\n\n\tstatic object CreateLevel(BindableObject bindable) => 5;"),
			CreateHost("\t[BindableProperty] // creator\n\tpublic partial int Level { get; set; } = 5;\n\n\tstatic object CreateLevel(BindableObject bindable) => 5;"),
			"Remove DefaultValueCreatorMethodName from 'Level' to use its initializer"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveCreatorRows))]
	public Task RemoveCreator_RemovesTheNamedArgumentAndKeepsTheCreatorMethod(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, removeCreatorKey, title, codeActionIndex: 1);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task InitializerIgnored_FixAllWithRemoveInitializer_FixesEveryProperty(string cultureName)
	{
		var source = CreateHost($"\t{creatorAttribute}\n\tpublic partial int {{|MCTSG022:Number|}} {{ get; set; }} = 5;\n\n\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber))]\n\tpublic partial int {{|MCTSG022:Icon|}} {{ get; set; }} = 6;\n\n\tstatic object CreateNumber(BindableObject bindable) => 5;");
		var fixedSource = CreateHost($"\t{creatorAttribute}\n\tpublic partial int Number {{ get; set; }}\n\n\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber))]\n\tpublic partial int Icon {{ get; set; }}\n\n\tstatic object CreateNumber(BindableObject bindable) => 5;");

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, removeInitializerKey, expectedTitle: null, codeActionIndex: 0);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task InitializerIgnored_FixAllWithRemoveCreator_FixesEveryProperty(string cultureName)
	{
		var source = CreateHost($"\t{creatorAttribute}\n\tpublic partial int {{|MCTSG022:Number|}} {{ get; set; }} = 5;\n\n\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateNumber), DefaultBindingMode = BindingMode.OneWay)]\n\tpublic partial int {{|MCTSG022:Icon|}} {{ get; set; }} = 6;\n\n\tstatic object CreateNumber(BindableObject bindable) => 5;");
		var fixedSource = CreateHost("\t[BindableProperty]\n\tpublic partial int Number { get; set; } = 5;\n\n\t[BindableProperty(DefaultBindingMode = BindingMode.OneWay)]\n\tpublic partial int Icon { get; set; } = 6;\n\n\tstatic object CreateNumber(BindableObject bindable) => 5;");

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, removeCreatorKey, expectedTitle: null, codeActionIndex: 1);
	}
}