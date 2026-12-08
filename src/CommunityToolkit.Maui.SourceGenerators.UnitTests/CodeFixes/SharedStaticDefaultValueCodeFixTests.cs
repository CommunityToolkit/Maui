using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using static CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes.CodeFixTestHelper;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

public class SharedStaticDefaultValueCodeFixTests
{
	const string returnCopyKey = "MCTSG043:ReturnCopy";
	const string header = "using System.Collections.Generic;\nusing CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n";
	const string sharedList = "\tstatic readonly IList<View> SharedViews = new List<View>();\n";
	const string creatorArgument = "DefaultValueCreatorMethodName = nameof(CreateViews)";
	const string creatorAttribute = $"[BindableProperty({creatorArgument})]";

	static string CreateCreatorHost(string members, string propertyType = "IList<View>", string otherTypes = "") =>
		$"{header}public partial class Host : View\n{{\n\t{creatorAttribute}\n\tpublic partial {propertyType} Views {{ get; set; }}\n\n{members}\n}}\n{otherTypes}";

	static string CreateAttachedHost(string members, string propertyType = "IList<View>", string otherTypes = "") =>
		$"{header}[AttachedBindableProperty<{propertyType}>(\"Views\", DefaultValueCreatorMethodName = nameof(CreateViews))]\npublic static partial class Host\n{{\n{members}\n}}\n{otherTypes}";

	static string CreateInitializerHost(string members, string initializer, string propertyType = "IList<View>") =>
		$"{header}public partial class Host : View\n{{\n{members}\n\t[BindableProperty]\n\tpublic partial {propertyType} Views {{ get; set; }} = {initializer};\n}}\n";

	public static TheoryData<string, string, string> ReturnCopyRows => new()
	{
		{
			CreateCreatorHost("\tstatic readonly System.Collections.ObjectModel.ObservableCollection<View> SharedViews = [];\n\tstatic System.Collections.ObjectModel.ObservableCollection<View> CreateViews(BindableObject bindable) => SharedViews;", "System.Collections.ObjectModel.ObservableCollection<View>"),
			CreateCreatorHost("\tstatic readonly System.Collections.ObjectModel.ObservableCollection<View> SharedViews = [];\n\tstatic System.Collections.ObjectModel.ObservableCollection<View> CreateViews(BindableObject bindable) => [.. SharedViews];", "System.Collections.ObjectModel.ObservableCollection<View>"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateCreatorHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;"),
			CreateCreatorHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => [.. SharedViews];"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateCreatorHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable)\n\t{\n\t\treturn SharedViews;\n\t}"),
			CreateCreatorHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable)\n\t{\n\t\treturn [.. SharedViews];\n\t}"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateCreatorHost("\tstatic IList<View> CreateViews(BindableObject bindable) => Defaults.Views;", otherTypes: "\npublic static class Defaults\n{\n\tpublic static IList<View> Views { get; } = new List<View>();\n}\n"),
			CreateCreatorHost("\tstatic IList<View> CreateViews(BindableObject bindable) => [.. Defaults.Views];", otherTypes: "\npublic static class Defaults\n{\n\tpublic static IList<View> Views { get; } = new List<View>();\n}\n"),
			"Return a copy of 'Defaults.Views'"
		},
		{
			CreateCreatorHost("\tstatic readonly View[] SharedViews = [];\n\tstatic View[] CreateViews(BindableObject bindable) => SharedViews;", "View[]"),
			CreateCreatorHost("\tstatic readonly View[] SharedViews = [];\n\tstatic View[] CreateViews(BindableObject bindable) => [.. SharedViews];", "View[]"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateCreatorHost("\tstatic readonly List<View> SharedViews = [];\n\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;"),
			CreateCreatorHost("\tstatic readonly List<View> SharedViews = [];\n\tstatic IList<View> CreateViews(BindableObject bindable) => [.. SharedViews];"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateCreatorHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => bindable is not null ? SharedViews : [];"),
			CreateCreatorHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => bindable is not null ? [.. SharedViews] : [];"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateCreatorHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => /* shared */ SharedViews; // tail"),
			CreateCreatorHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => /* shared */ [.. SharedViews]; // tail"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateAttachedHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;"),
			CreateAttachedHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => [.. SharedViews];"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateInitializerHost(sharedList, "{|MCTSG043:SharedViews|}"),
			CreateInitializerHost(sharedList, "[.. SharedViews]"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateInitializerHost("\tstatic IList<View> Shared { get; } = new List<View>();\n", "{|MCTSG043:Shared|}"),
			CreateInitializerHost("\tstatic IList<View> Shared { get; } = new List<View>();\n", "[.. Shared]"),
			"Return a copy of 'Shared'"
		},
		{
			CreateInitializerHost("\tstatic readonly HashSet<string> SharedSet = new();\n", "{|MCTSG043:SharedSet|}", "HashSet<string>"),
			CreateInitializerHost("\tstatic readonly HashSet<string> SharedSet = new();\n", "[.. SharedSet]", "HashSet<string>"),
			"Return a copy of 'SharedSet'"
		},
		{
			CreateInitializerHost("\tstatic readonly SortedSet<string> SharedSorted = new() { \"a\" };\n", "{|MCTSG043:SharedSorted|}", "SortedSet<string>"),
			CreateInitializerHost("\tstatic readonly SortedSet<string> SharedSorted = new() { \"a\" };\n", "[.. SharedSorted]", "SortedSet<string>"),
			"Return a copy of 'SharedSorted'"
		},
		{
			CreateInitializerHost("\tstatic readonly HashSet<string> SharedSet = [\"a\"];\n", "{|MCTSG043:SharedSet|}", "HashSet<string>"),
			CreateInitializerHost("\tstatic readonly HashSet<string> SharedSet = [\"a\"];\n", "[.. SharedSet]", "HashSet<string>"),
			"Return a copy of 'SharedSet'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(ReturnCopyRows))]
	public Task ReturnCopy_WrapsTheStaticCollectionInASpread(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<SharedStaticDefaultValueCodeFixProvider>(cultureName, MarkCreatorArguments(source), fixedSource, returnCopyKey, title);

	// The diagnostic sits on the creator argument of the attribute; the expression to copy is its additional location, which the harness cannot mark.
	static string MarkCreatorArguments(string source) => source.Replace(creatorArgument, "{|MCTSG043:" + creatorArgument + "|}", StringComparison.Ordinal);

	// Each row is a shape where [.. Shared] would not compile, would throw, would build another collection type or would lose the set's comparer, so no fix is offered.
	public static TheoryData<string> NoFixRows => new()
	{
		CreateCreatorHost("\tstatic readonly IList<View> SharedViews = new System.Collections.ObjectModel.ObservableCollection<View>();\n\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;"),
		CreateCreatorHost("\tstatic readonly System.Collections.ObjectModel.ObservableCollection<View> SharedViews = [];\n\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;"),
		CreateCreatorHost("\tstatic readonly Style SharedStyle = new(typeof(Label));\n\tstatic Style CreateViews(BindableObject bindable) => SharedStyle;", "Style"),
		CreateCreatorHost(sharedList + "\tstatic object CreateViews(BindableObject bindable) => SharedViews;", "object"),
		CreateCreatorHost("\tstatic IList<View>? Maybe = new List<View>();\n\tstatic IList<View>? CreateViews(BindableObject bindable) => Maybe;", "IList<View>?"),
		CreateCreatorHost("\tstatic IList<View>? Maybe = new List<View>();\n\tstatic IList<View> CreateViews(BindableObject bindable) => Maybe!;"),
		CreateCreatorHost("\tstatic readonly Dictionary<string, int> SharedMap = [];\n\tstatic IDictionary<string, int> CreateViews(BindableObject bindable) => SharedMap;", "IDictionary<string, int>"),
		CreateCreatorHost("\tstatic readonly HashSet<string> SharedSet = [];\n\tstatic ISet<string> CreateViews(BindableObject bindable) => SharedSet;", "ISet<string>"),
		CreateCreatorHost(sharedList + "\tstatic readonly BindableProperty.CreateDefaultValueDelegate CreateViews = _ => SharedViews;", "object"),
		CreateInitializerHost("\tstatic readonly Style SharedStyle = new(typeof(Label));\n", "{|MCTSG043:SharedStyle|}", "Style"),
		CreateInitializerHost("\tstatic readonly List<View> SharedViews = [];\n", "{|MCTSG043:SharedViews|}", "object"),
		CreateInitializerHost("\tstatic readonly List<View> SharedViews = [];\n", "{|MCTSG043:SharedViews|}", "IEnumerable<View>"),
		CreateCreatorHost("\tstatic readonly List<View> SharedViews = [];\n\tstatic IReadOnlyList<View> CreateViews(BindableObject bindable) => SharedViews;", "IReadOnlyList<View>"),
		CreateCreatorHost("\tstatic readonly View[] SharedViews = [];\n\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;"),
		CreateInitializerHost("\tstatic readonly HashSet<string> SharedSet = new(System.StringComparer.OrdinalIgnoreCase);\n", "{|MCTSG043:SharedSet|}", "HashSet<string>"),
		CreateInitializerHost("\tstatic readonly SortedSet<string> SharedSorted = new(System.StringComparer.OrdinalIgnoreCase) { \"a\" };\n", "{|MCTSG043:SharedSorted|}", "SortedSet<string>"),
		CreateInitializerHost("\tstatic readonly HashSet<string> SharedSet = [with(System.StringComparer.OrdinalIgnoreCase), \"a\"];\n", "{|MCTSG043:SharedSet|}", "HashSet<string>"),
		CreateInitializerHost("\tstatic readonly HashSet<string> SharedSet = System.Linq.Enumerable.ToHashSet(new[] { \"a\" }, System.StringComparer.OrdinalIgnoreCase);\n", "{|MCTSG043:SharedSet|}", "HashSet<string>"),
		CreateInitializerHost("\tstatic readonly HashSet<string> SharedSet;\n\n\tstatic Host()\n\t{\n\t\tSharedSet = new(System.StringComparer.OrdinalIgnoreCase);\n\t}\n", "{|MCTSG043:SharedSet|}", "HashSet<string>"),
	};

	[Theory]
	[CultureMemberData(nameof(NoFixRows))]
	public Task ReturnCopy_OffersNoFixWhenTheCopyWouldNotCompileWouldThrowOrChangeTheCollectionTypeOrComparer(string cultureName, string source) =>
		VerifyNoFixAsync<SharedStaticDefaultValueCodeFixProvider>(cultureName, MarkCreatorArguments(source), equivalenceKey: returnCopyKey);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task ReturnCopy_OffersNoFixWhenTheLanguageVersionHasNoCollectionExpressions(string cultureName) =>
		VerifyNoFixAsync<SharedStaticDefaultValueCodeFixProvider>(
			cultureName,
			MarkCreatorArguments(CreateAttachedHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;")),
			LanguageVersion.CSharp11,
			returnCopyKey);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task ReturnCopy_FixAll_FixesEveryReferenceInEveryDocumentOnce(string cultureName)
	{
		var source = $"{header}public partial class Host : View\n{{\n\t[BindableProperty({{|MCTSG043:{creatorArgument}|}})]\n\tpublic partial IList<View> Views {{ get; set; }}\n\n\t[BindableProperty({{|MCTSG043:{creatorArgument}|}})]\n\tpublic partial IList<View> OtherViews {{ get; set; }}\n\n\t[BindableProperty]\n\tpublic partial IList<View> Initialized {{ get; set; }} = {{|MCTSG043:SharedViews|}};\n\n{sharedList}\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;\n}}\n";
		var fixedSource = $"{header}public partial class Host : View\n{{\n\t{creatorAttribute}\n\tpublic partial IList<View> Views {{ get; set; }}\n\n\t{creatorAttribute}\n\tpublic partial IList<View> OtherViews {{ get; set; }}\n\n\t[BindableProperty]\n\tpublic partial IList<View> Initialized {{ get; set; }} = [.. SharedViews];\n\n{sharedList}\tstatic IList<View> CreateViews(BindableObject bindable) => [.. SharedViews];\n}}\n";
		var otherSource = $"{header}public partial class Other : View\n{{\n\t[BindableProperty]\n\tpublic partial IList<View> Items {{ get; set; }} = {{|MCTSG043:Defaults.Views|}};\n}}\n";
		var otherFixedSource = $"{header}public partial class Other : View\n{{\n\t[BindableProperty]\n\tpublic partial IList<View> Items {{ get; set; }} = [.. Defaults.Views];\n}}\n";
		var defaults = "using System.Collections.Generic;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\npublic static class Defaults\n{\n\tpublic static IList<View> Views { get; } = new List<View>();\n}\n";

		return VerifyFixAsync<SharedStaticDefaultValueCodeFixProvider>(cultureName, source, fixedSource, returnCopyKey, expectedTitle: null, otherDocuments: [("Other.cs", otherSource, otherFixedSource), ("Defaults.cs", defaults, defaults)]);
	}

	public static TheoryData<string, string, string> IdeReturnCopyRows => new()
	{
		{
			CreateCreatorHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;"),
			CreateCreatorHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => [.. SharedViews];"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateAttachedHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => SharedViews;"),
			CreateAttachedHost(sharedList + "\tstatic IList<View> CreateViews(BindableObject bindable) => [.. SharedViews];"),
			"Return a copy of 'SharedViews'"
		},
		{
			CreateInitializerHost(sharedList, "SharedViews"),
			CreateInitializerHost(sharedList, "[.. SharedViews]"),
			"Return a copy of 'SharedViews'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(IdeReturnCopyRows))]
	public Task ReturnCopy_InAnIdeCompilationWithGeneratorOutput_OffersTheFixAndTheFixedCodeBuilds(string cultureName, string source, string fixedSource, string expectedTitle) =>
		IdeCodeFixTestHelper.VerifyFixAsync<SharedStaticDefaultValueCodeFixProvider>(cultureName, source, fixedSource, "MCTSG043", returnCopyKey, expectedTitle: expectedTitle);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task ReturnCopy_InAnIdeCompilation_OffersNoFixForAStaticThatIsNotACollection(string cultureName) =>
		IdeCodeFixTestHelper.VerifyNoFixAsync<SharedStaticDefaultValueCodeFixProvider>(
			cultureName,
			CreateCreatorHost("\tstatic readonly Style SharedStyle = new(typeof(Label));\n\tstatic Style CreateViews(BindableObject bindable) => SharedStyle;", "Style"),
			"MCTSG043",
			returnCopyKey);
}