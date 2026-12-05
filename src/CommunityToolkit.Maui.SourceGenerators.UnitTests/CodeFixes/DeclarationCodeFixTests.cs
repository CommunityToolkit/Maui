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
	const string closestAccessibilityKey = "MCTSG005:Closest";
	const string publicAccessibilityKey = "MCTSG005:Public";
	const string internalAccessibilityKey = "MCTSG005:Internal";
	const string protectedInternalAccessibilityKey = "MCTSG005:ProtectedInternal";
	const string implementImplicitlyKey = "MCTSG006:ImplementImplicitly";
	const string callBaseKey = "MCTSG027:CallBase";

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

	public static TheoryData<string, string, string> ClosestAccessibilityRows => new()
	{
		{
			CreateHost("\t[BindableProperty]\n\tprivate partial string {|MCTSG005:Text|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tinternal partial string Text { get; set; }"),
			"Make 'Text' internal"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpartial string {|MCTSG005:Icon|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tinternal partial string Icon { get; set; }"),
			"Make 'Icon' internal"
		},
		{
			CreateHost("\t[BindableProperty]\n\tprivate protected partial string {|MCTSG005:Index|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tinternal partial string Index { get; set; }"),
			"Make 'Index' internal"
		},
		{
			CreateHost("\t[BindableProperty]\n\tprotected partial string {|MCTSG005:Item|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tprotected internal partial string Item { get; set; }"),
			"Make 'Item' protected internal"
		},
		{
			CreateHost("\t[BindableProperty]\n\tprotected partial string {|MCTSG005:Inset|} { get; private set; }"),
			CreateHost("\t[BindableProperty]\n\tprotected internal partial string Inset { get; private set; }"),
			"Make 'Inset' protected internal"
		},
		{
			CreateHost("\t[BindableProperty]\n\tprotected virtual partial string {|MCTSG005:Level|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tprotected internal virtual partial string Level { get; set; }"),
			"Make 'Level' protected internal"
		},
		{
			CreateHost("\t[BindableProperty] private partial string {|MCTSG005:Text|} { get; set; } // keep this comment\n\n\tpublic int Other { get; set; }"),
			CreateHost("\t[BindableProperty] internal partial string Text { get; set; } // keep this comment\n\n\tpublic int Other { get; set; }"),
			"Make 'Text' internal"
		},
		{
			CreateHost("\t/// <summary>The text.</summary>\n\t[BindableProperty]\n\tpartial string {|MCTSG005:Text|}\n\t{\n\t\tget;\n\t\tset;\n\t}"),
			CreateHost("\t/// <summary>The text.</summary>\n\t[BindableProperty]\n\tinternal partial string Text\n\t{\n\t\tget;\n\t\tset;\n\t}"),
			"Make 'Text' internal"
		},
		{
			CreateHost("\t[BindableProperty]\n\tprivate partial int {|MCTSG005:Number|} { get; set; } = 5;"),
			CreateHost("\t[BindableProperty]\n\tinternal partial int Number { get; set; } = 5;"),
			"Make 'Number' internal"
		},
	};

	[Theory]
	[CultureMemberData(nameof(ClosestAccessibilityRows))]
	public Task UnsupportedAccessibility_ClosestAction_WidensToTheNearestSupportedAccessibilityAndKeepsAccessorModifiers(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, closestAccessibilityKey, title, codeActionIndex: 0);

	public static TheoryData<string, string, string, string, int> OtherAccessibilityRows => new()
	{
		{
			CreateHost("\t[BindableProperty]\n\tprivate partial string {|MCTSG005:Text|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial string Text { get; set; }"),
			publicAccessibilityKey, "Make 'Text' public", 1
		},
		{
			CreateHost("\t[BindableProperty]\n\tprivate partial string {|MCTSG005:Text|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tprotected internal partial string Text { get; set; }"),
			protectedInternalAccessibilityKey, "Make 'Text' protected internal", 2
		},
		{
			CreateHost("\t[BindableProperty]\n\tprivate protected partial string {|MCTSG005:Icon|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial string Icon { get; set; }"),
			publicAccessibilityKey, "Make 'Icon' public", 1
		},
		{
			CreateHost("\t[BindableProperty]\n\tprotected partial string {|MCTSG005:Item|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial string Item { get; set; }"),
			publicAccessibilityKey, "Make 'Item' public", 1
		},
		{
			CreateHost("\t[BindableProperty]\n\tprotected partial string {|MCTSG005:Item|} { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tinternal partial string Item { get; set; }"),
			internalAccessibilityKey, "Make 'Item' internal", 2
		},
		{
			CreateHost("\t[BindableProperty]\n\tprotected partial string {|MCTSG005:Inset|} { get; private set; }"),
			CreateHost("\t[BindableProperty]\n\tinternal partial string Inset { get; private set; }"),
			internalAccessibilityKey, "Make 'Inset' internal", 2
		},
	};

	[Theory]
	[CultureMemberData(nameof(OtherAccessibilityRows))]
	public Task UnsupportedAccessibility_OtherActions_OfferTheRemainingSupportedAccessibilitiesAfterTheClosestOne(string cultureName, string source, string fixedSource, string equivalenceKey, string title, int codeActionIndex) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, equivalenceKey, title, codeActionIndex: codeActionIndex);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UnsupportedAccessibility_FixAllWithClosest_GivesEachPropertyItsOwnClosestAccessibility(string cultureName)
	{
		var source = CreateHost("\t[BindableProperty]\n\tprivate partial string {|MCTSG005:Text|} { get; set; }\n\n\t[BindableProperty]\n\tprotected partial string {|MCTSG005:Icon|} { get; set; }\n\n\t[BindableProperty]\n\tprivate protected partial int {|MCTSG005:Index|} { get; set; }");
		var fixedSource = CreateHost("\t[BindableProperty]\n\tinternal partial string Text { get; set; }\n\n\t[BindableProperty]\n\tprotected internal partial string Icon { get; set; }\n\n\t[BindableProperty]\n\tinternal partial int Index { get; set; }");

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, closestAccessibilityKey, expectedTitle: null, codeActionIndex: 0);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UnsupportedAccessibility_FixAllWithPublic_AppliesToEveryDocument(string cultureName)
	{
		var source = CreateHost("\t[BindableProperty]\n\tprivate partial string {|MCTSG005:Text|} { get; set; }", "public partial class Host : View");
		var fixedSource = CreateHost("\t[BindableProperty]\n\tpublic partial string Text { get; set; }", "public partial class Host : View");
		var otherSource = $"{HostHeader}public partial class Other : View\n{{\n\t[BindableProperty]\n\tprotected partial string {{|MCTSG005:Icon|}} {{ get; set; }}\n}}\n";
		var otherFixedSource = $"{HostHeader}public partial class Other : View\n{{\n\t[BindableProperty]\n\tpublic partial string Icon {{ get; set; }}\n}}\n";

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, publicAccessibilityKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource)], codeActionIndex: 1);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UnsupportedAccessibility_FixAllWithInternal_AppliesToEveryProperty_EvenWhenInternalIsAPropertysClosestAccessibility(string cultureName)
	{
		var source = CreateHost("\t[BindableProperty]\n\tprotected partial string {|MCTSG005:Item|} { get; set; }\n\n\t[BindableProperty]\n\tprivate partial string {|MCTSG005:Text|} { get; set; }");
		var iterativeFixedSource = CreateHost("\t[BindableProperty]\n\tinternal partial string Item { get; set; }\n\n\t[BindableProperty]\n\tprivate partial string {|MCTSG005:Text|} { get; set; }");
		var batchFixedSource = CreateHost("\t[BindableProperty]\n\tinternal partial string Item { get; set; }\n\n\t[BindableProperty]\n\tinternal partial string Text { get; set; }");

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, iterativeFixedSource, internalAccessibilityKey, expectedTitle: null, batchFixedSource: batchFixedSource);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UnsupportedAccessibility_FixAllWithProtectedInternal_AppliesToEveryProperty_EvenWhenItIsAPropertysClosestAccessibility(string cultureName)
	{
		var source = CreateHost("\t[BindableProperty]\n\tprivate partial string {|MCTSG005:Text|} { get; set; }\n\n\t[BindableProperty]\n\tprotected partial string {|MCTSG005:Icon|} { get; set; }");
		var iterativeFixedSource = CreateHost("\t[BindableProperty]\n\tprotected internal partial string Text { get; set; }\n\n\t[BindableProperty]\n\tprotected partial string {|MCTSG005:Icon|} { get; set; }");
		var batchFixedSource = CreateHost("\t[BindableProperty]\n\tprotected internal partial string Text { get; set; }\n\n\t[BindableProperty]\n\tprotected internal partial string Icon { get; set; }");

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, iterativeFixedSource, protectedInternalAccessibilityKey, expectedTitle: null, batchFixedSource: batchFixedSource);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UnsupportedAccessibility_ForAnInternalType_OffersOnlyTheInternalAction(string cultureName)
	{
		var source = $"{HostHeader}internal enum Mode\n{{\n\tOn,\n}}\n\npublic partial class Host : View\n{{\n\t[BindableProperty]\n\tprivate partial Mode {{|MCTSG005:Current|}} {{ get; set; }}\n}}\n";
		var fixedSource = $"{HostHeader}internal enum Mode\n{{\n\tOn,\n}}\n\npublic partial class Host : View\n{{\n\t[BindableProperty]\n\tinternal partial Mode Current {{ get; set; }}\n}}\n";

		return Task.WhenAll(
			VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, closestAccessibilityKey, "Make 'Current' internal", codeActionIndex: 0),
			VerifyNoFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, LanguageVersion.Preview, publicAccessibilityKey),
			VerifyNoFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, LanguageVersion.Preview, protectedInternalAccessibilityKey));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task UnsupportedAccessibility_ForAProtectedPropertyWithAnOverrideInTheSameProject_StillOffersTheActionsAndTheOverrideNeedsTheSameChange(string cultureName)
	{
		var source = $"{HostHeader}public partial class Base : View\n{{\n\t[BindableProperty]\n\tprotected virtual partial string {{|MCTSG005:Level|}} {{ get; set; }}\n}}\n\npublic class Derived : Base\n{{\n\tprotected override string Level {{ get => base.Level; set => base.Level = value; }}\n}}\n";
		var fixedSource = $"{HostHeader}public partial class Base : View\n{{\n\t[BindableProperty]\n\tprotected internal virtual partial string Level {{ get; set; }}\n}}\n\npublic class Derived : Base\n{{\n\tprotected override string {{|CS0507:Level|}} {{ get => base.Level; set => base.Level = value; }}\n}}\n";

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, closestAccessibilityKey, "Make 'Level' protected internal", codeActionIndex: 0);
	}

	// Each row blocks every accessibility action because the result would not compile, or because another MCTSG rule would report the property next.
	public static TheoryData<string> UnsupportedAccessibilityNoFixRows => new()
	{
		{ $"{HostHeader}public class Base : View\n{{\n\tprotected virtual string Text {{ get; set; }} = \"\";\n}}\n\npublic partial class Host : Base\n{{\n\t[BindableProperty]\n\tprotected override partial string {{|MCTSG005:Text|}} {{ get; set; }}\n}}\n" },
		{ $"{HostHeader}public partial class Host : View\n{{\n\tprivate enum Mode\n\t{{\n\t\tOn,\n\t}}\n\n\t[BindableProperty]\n\tprivate partial Mode {{|MCTSG005:Current|}} {{ get; set; }}\n}}\n" },
		{ CreateHost("\t[BindableProperty]\n\tprivate int {|MCTSG005:Number|} { get; set; }") },
		{ CreateHost("\t[BindableProperty]\n\tprivate static partial int {|MCTSG005:Number|} { get; set; }") },
		{ CreateHost("\t[BindableProperty]\n\tprivate partial int {|MCTSG005:Number|} { set; }") },
		{ $"{HostHeader}public partial class Host : View\n{{\n\tprotected enum Mode\n\t{{\n\t\tOn,\n\t}}\n\n\t[BindableProperty]\n\tprotected partial Mode {{|MCTSG005:Current|}} {{ get; set; }}\n}}\n" },
		{ $"{HostHeader}public partial class Host\n{{\n\t[BindableProperty]\n\tprivate partial string {{|MCTSG005:Text|}} {{ get; set; }}\n}}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(UnsupportedAccessibilityNoFixRows))]
	public Task UnsupportedAccessibility_OffersNoFixWhenTheResultWouldNotBuildOrWouldBeReportedAgain(string cultureName, string source) =>
		VerifyNoFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, LanguageVersion.Preview);

	const string interfaceWithText = "\npublic interface IHasText\n{\n\tstring Text { get; set; }\n}\n";

	public static TheoryData<string, string, string> ImplementImplicitlyRows => new()
	{
		{
			CreateHost("\t[BindableProperty]\n\tpartial string IHasText.{|MCTSG006:{|CS0754:{|CS9248:Text|}|}|} { get; set; }", "public partial class Host : View, IHasText") + interfaceWithText,
			CreateHost("\t[BindableProperty]\n\tpublic partial string Text { get; set; }", "public partial class Host : View, IHasText") + interfaceWithText,
			"Implement 'Text' implicitly"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpartial string IHasIcon.{|MCTSG006:{|CS0754:{|CS9248:Icon|}|}|} { get; set; }", "public partial class Host : View, IHasIcon") + "\npublic interface IHasIcon\n{\n\tstring Icon { get; set; }\n}\n",
			CreateHost("\t[BindableProperty]\n\tpublic partial string Icon { get; set; }", "public partial class Host : View, IHasIcon") + "\npublic interface IHasIcon\n{\n\tstring Icon { get; set; }\n}\n",
			"Implement 'Icon' implicitly"
		},
		{
			CreateHost("\t[BindableProperty] partial string IHasText.{|MCTSG006:{|CS0754:{|CS9248:Text|}|}|} { get; set; } // keep this comment\n\n\tpublic int Other { get; set; }", "public partial class Host : View, IHasText") + interfaceWithText,
			CreateHost("\t[BindableProperty] public partial string Text { get; set; } // keep this comment\n\n\tpublic int Other { get; set; }", "public partial class Host : View, IHasText") + interfaceWithText,
			"Implement 'Text' implicitly"
		},
		{
			CreateHost("\t/// <inheritdoc/>\n\t[BindableProperty]\n\tpartial string IHasText.{|MCTSG006:{|CS0754:{|CS9248:Text|}|}|}\n\t{\n\t\tget;\n\t\tset;\n\t}", "public partial class Host : View, IHasText") + interfaceWithText,
			CreateHost("\t/// <inheritdoc/>\n\t[BindableProperty]\n\tpublic partial string Text\n\t{\n\t\tget;\n\t\tset;\n\t}", "public partial class Host : View, IHasText") + interfaceWithText,
			"Implement 'Text' implicitly"
		},
		{
			CreateHost("\t[BindableProperty]\n\tpartial int IHasValue<int>.{|MCTSG006:{|CS0754:{|CS9248:Value|}|}|} { get; set; }", "public partial class Host : View, IHasValue<int>") + "\npublic interface IHasValue<T>\n{\n\tT Value { get; set; }\n}\n",
			CreateHost("\t[BindableProperty]\n\tpublic partial int Value { get; set; }", "public partial class Host : View, IHasValue<int>") + "\npublic interface IHasValue<T>\n{\n\tT Value { get; set; }\n}\n",
			"Implement 'Value' implicitly"
		},
	};

	[Theory]
	[CultureMemberData(nameof(ImplementImplicitlyRows))]
	public Task ExplicitInterfaceImplementation_RemovesTheInterfaceNameAndMakesThePropertyPublic(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, implementImplicitlyKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task ExplicitInterfaceImplementation_FixAll_FixesEveryProperty(string cultureName)
	{
		var host = "public partial class Host : View, IHasText, IHasIcon";
		var interfaces = interfaceWithText + "\npublic interface IHasIcon\n{\n\tstring Icon { get; set; }\n}\n";
		var source = CreateHost("\t[BindableProperty]\n\tpartial string IHasText.{|MCTSG006:{|CS0754:{|CS9248:Text|}|}|} { get; set; }\n\n\t[BindableProperty]\n\tpartial string IHasIcon.{|MCTSG006:{|CS0754:{|CS9248:Icon|}|}|} { get; set; }", host) + interfaces;
		var fixedSource = CreateHost("\t[BindableProperty]\n\tpublic partial string Text { get; set; }\n\n\t[BindableProperty]\n\tpublic partial string Icon { get; set; }", host) + interfaces;

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, implementImplicitlyKey, expectedTitle: null);
	}

	public static TheoryData<string> ExplicitInterfaceNoFixRows => new()
	{
		{ CreateHost("\t[BindableProperty]\n\tpartial string IHasText.{|MCTSG006:{|CS0754:{|CS9248:Text|}|}|} { get; set; }\n\n\tpublic string Text { get; set; } = \"\";", "public partial class Host : View, IHasText") + interfaceWithText },
		{ $"{HostHeader}internal enum Mode\n{{\n\tOn,\n}}\n\ninternal interface IHasMode\n{{\n\tMode Current {{ get; set; }}\n}}\n\npublic partial class Host : View, IHasMode\n{{\n\t[BindableProperty]\n\tpartial Mode IHasMode.{{|MCTSG006:{{|CS0754:{{|CS9248:Current|}}|}}|}} {{ get; set; }}\n}}\n" },
		{ CreateHost("\t[BindableProperty]\n\tpartial string IHasText.{|MCTSG006:{|CS0754:{|CS9248:Text|}|}|} { get; set; }", "public partial class Host : Label, IHasText") + interfaceWithText },
		{ CreateHost("\t[BindableProperty]\n\tint IHasNumber.{|MCTSG006:Number|} { get; set; }", "public partial class Host : View, IHasNumber") + "\npublic interface IHasNumber\n{\n\tint Number { get; set; }\n}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(ExplicitInterfaceNoFixRows))]
	public Task ExplicitInterfaceImplementation_OffersNoFixWhenTheResultWouldNotBuildOrWouldBeReportedAgain(string cultureName, string source) =>
		VerifyNoFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, LanguageVersion.Preview);

	const string overrideBase = "public partial class Base : View\n{\n\t[BindableProperty]\n\tpublic virtual partial string Text { get; set; }\n\n\t[BindableProperty]\n\tpublic virtual partial string Icon { get; set; }\n\n\t[BindableProperty]\n\tpublic virtual partial string Item { get; init; }\n}\n\n";

	static string CreateOverride(string members) => $"{HostHeader}{overrideBase}public partial class Derived : Base\n{{\n{members}\n}}\n";

	public static TheoryData<string, string, string> CallBaseRows => new()
	{
		{
			CreateOverride("\t[BindableProperty]\n\tpublic override partial string {|MCTSG027:Text|} { get; set; }"),
			CreateOverride("\tpublic override string Text { get => base.Text; set => base.Text = value; }"),
			"Call the base property from 'Text'"
		},
		{
			CreateOverride("\t[BindableProperty]\n\tpublic override partial string {|MCTSG027:Item|} { get; init; }"),
			CreateOverride("\tpublic override string Item { get => base.Item; init => base.Item = value; }"),
			"Call the base property from 'Item'"
		},
		{
			CreateOverride("\t[BindableProperty]\n\tpublic override partial string {|MCTSG027:Icon|} { get; }"),
			CreateOverride("\tpublic override string Icon { get => base.Icon; }"),
			"Call the base property from 'Icon'"
		},
		{
			CreateOverride("\t/// <summary>The text.</summary>\n\t[BindableProperty(DefaultBindingMode = BindingMode.OneWay)]\n\tpublic override partial string {|MCTSG027:Text|}\n\t{\n\t\tget; // read it\n\t\tset;\n\t}"),
			CreateOverride("\t/// <summary>The text.</summary>\n\tpublic override string Text\n\t{\n\t\tget => base.Text; // read it\n\t\tset => base.Text = value;\n\t}"),
			"Call the base property from 'Text'"
		},
		{
			CreateOverride("\t[BindableProperty] public override partial string {|MCTSG027:Text|} { get; set; } // keep this comment\n\n\tpublic int Other { get; set; }"),
			CreateOverride("\tpublic override string Text { get => base.Text; set => base.Text = value; } // keep this comment\n\n\tpublic int Other { get; set; }"),
			"Call the base property from 'Text'"
		},
		{
			CreateOverride("\t[System.Obsolete, BindableProperty]\n\tpublic override partial string {|MCTSG027:Text|} { get; set; }"),
			CreateOverride("\t[System.Obsolete]\n\tpublic override string Text { get => base.Text; set => base.Text = value; }"),
			"Call the base property from 'Text'"
		},
		{
			CreateOverride("\t[BindableProperty]\n\t[System.Obsolete]\n\tpublic override partial string {|MCTSG027:Text|} { get; set; }"),
			CreateOverride("\t[System.Obsolete]\n\tpublic override string Text { get => base.Text; set => base.Text = value; }"),
			"Call the base property from 'Text'"
		},
		{
			CreateOverride("\t[System.Obsolete]\n\t[BindableProperty]\n\tpublic override partial string {|MCTSG027:Text|} { get; set; }"),
			CreateOverride("\t[System.Obsolete]\n\tpublic override string Text { get => base.Text; set => base.Text = value; }"),
			"Call the base property from 'Text'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(CallBaseRows))]
	public Task OverrideHidesBase_RemovesTheAttributeAndPartialAndCallsTheBaseProperty(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, callBaseKey, title);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task OverrideHidesBase_FixAll_FixesEveryOverrideInEveryDocument(string cultureName)
	{
		var source = CreateOverride("\t[BindableProperty]\n\tpublic override partial string {|MCTSG027:Text|} { get; set; }\n\n\t[BindableProperty]\n\tpublic override partial string {|MCTSG027:Icon|} { get; set; }");
		var fixedSource = CreateOverride("\tpublic override string Text { get => base.Text; set => base.Text = value; }\n\n\tpublic override string Icon { get => base.Icon; set => base.Icon = value; }");
		var otherSource = $"{HostHeader}public partial class Other : Base\n{{\n\t[BindableProperty]\n\tpublic override partial string {{|MCTSG027:Item|}} {{ get; init; }}\n}}\n";
		var otherFixedSource = $"{HostHeader}public partial class Other : Base\n{{\n\tpublic override string Item {{ get => base.Item; init => base.Item = value; }}\n}}\n";

		return VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, callBaseKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource)]);
	}

	public static TheoryData<string> CallBaseNoFixRows => new()
	{
		{ CreateOverride("\t[BindableProperty]\n\tpublic override partial string {|MCTSG027:Text|} { get; set; } = \"a\";") },
		{ $"{HostHeader}public abstract class AbstractBase : View\n{{\n\tpublic static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), typeof(AbstractBase), \"\");\n\n\tpublic abstract string Text {{ get; set; }}\n}}\n\npublic partial class Derived : AbstractBase\n{{\n\t[BindableProperty]\n\tpublic override partial string {{|MCTSG027:Text|}} {{ get; set; }}\n}}\n" },
	};

	[Theory]
	[CultureMemberData(nameof(CallBaseNoFixRows))]
	public Task OverrideHidesBase_OffersNoFixForAnInitializerOrAnAbstractBaseProperty(string cultureName, string source) =>
		VerifyNoFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, LanguageVersion.Preview);

	const string ideInterface = "public interface IHasText { string Text { get; set; } }\n\n";

	public static TheoryData<string, string, string, string, string, string> IdeSkippedPropertyRows => new()
	{
		{
			"MCTSG005, protected property gets the closest accessibility",
			CreateHost("\t[BindableProperty]\n\tprotected partial string Caption { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tprotected internal partial string Caption { get; set; }"),
			"MCTSG005",
			closestAccessibilityKey,
			"Make 'Caption' protected internal"
		},
		{
			"MCTSG005, protected property gets public",
			CreateHost("\t[BindableProperty]\n\tprotected partial string Caption { get; set; }"),
			CreateHost("\t[BindableProperty]\n\tpublic partial string Caption { get; set; }"),
			"MCTSG005",
			publicAccessibilityKey,
			"Make 'Caption' public"
		},
		{
			"MCTSG006, explicit interface implementation becomes implicit",
			$"{HostHeader}{ideInterface}public partial class Host : View, IHasText\n{{\n\t[BindableProperty]\n\tpartial string IHasText.Text {{ get; set; }}\n}}\n",
			$"{HostHeader}{ideInterface}public partial class Host : View, IHasText\n{{\n\t[BindableProperty]\n\tpublic partial string Text {{ get; set; }}\n}}\n",
			"MCTSG006",
			implementImplicitlyKey,
			"Implement 'Text' implicitly"
		},
	};

	[Theory]
	[CultureMemberData(nameof(IdeSkippedPropertyRows))]
	public Task DeclarationFix_InAnIdeCompilationWithGeneratorOutput_RewritesTheSkippedProperty(string cultureName, string name, string source, string fixedSource, string diagnosticId, string equivalenceKey, string expectedTitle)
	{
		Assert.NotEmpty(name);
		return IdeCodeFixTestHelper.VerifyFixAsync<BindablePropertyDeclarationCodeFixProvider>(cultureName, source, fixedSource, diagnosticId, equivalenceKey, expectedTitle: expectedTitle);
	}
}
