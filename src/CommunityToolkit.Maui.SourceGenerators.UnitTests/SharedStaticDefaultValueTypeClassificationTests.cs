using CommunityToolkit.Maui.SourceGenerators.Helpers;
using CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// MCTSG043 reports only a static that holds an instance of a mutable reference type; these tests pin which types and members count.
/// </summary>
public class SharedStaticDefaultValueTypeClassificationTests
{
	public static TheoryData<string, bool> TypeRows => new()
	{
		{ "System.Collections.Generic.List<int>", true },
		{ "int[]", true },
		{ "int[][]", true },
		{ "System.Collections.Generic.IList<string>", true },
		{ "System.Collections.Generic.ICollection<string>", true },
		{ "System.Collections.Generic.Dictionary<string, int>", true },
		{ "System.Collections.Generic.HashSet<string>", true },
		{ "System.Collections.ObjectModel.ObservableCollection<int>", true },
		{ "System.Collections.ObjectModel.Collection<int>", true },
		{ "System.Text.StringBuilder", true },
		{ "System.IO.Stream", true },
		{ "Microsoft.Maui.Controls.Style", true },
		{ "Microsoft.Maui.Controls.Brush", true },
		{ "Microsoft.Maui.Controls.View", true },
		{ "string", false },
		{ "object", false },
		{ "System.Type", false },
		{ "System.Uri", false },
		{ "System.Version", false },
		{ "Microsoft.Maui.Easing", false },
		{ "System.Func<int>", false },
		{ "System.Action", false },
		{ "System.EventHandler", false },
		{ "Microsoft.Maui.Graphics.Color", false },
		{ "System.Collections.Immutable.ImmutableList<int>", false },
		{ "System.Collections.Immutable.ImmutableArray<int>", false },
		{ "System.Collections.Immutable.ImmutableDictionary<string, int>", false },
		{ "System.Collections.Immutable.IImmutableList<int>", false },
		{ "System.Collections.ObjectModel.ReadOnlyCollection<int>", false },
		{ "System.Collections.ObjectModel.ReadOnlyDictionary<string, int>", false },
		{ "System.Collections.ObjectModel.ReadOnlyObservableCollection<int>", false },
		{ "System.Collections.ObjectModel.ReadOnlySet<int>", false },
		{ "System.Collections.Frozen.FrozenSet<int>", false },
		{ "System.Collections.Frozen.FrozenDictionary<string, int>", false },
		{ "System.Collections.Generic.IReadOnlyList<int>", false },
		{ "System.Collections.Generic.IReadOnlyCollection<int>", false },
		{ "System.Collections.Generic.IReadOnlyDictionary<string, int>", false },
		{ "System.Collections.Generic.IReadOnlySet<int>", false },
		{ "System.Collections.Generic.IEnumerable<string>", false },
		{ "System.Collections.IEnumerable", false },
		{ "int", false },
		{ "int?", false },
		{ "System.TimeSpan", false },
		{ "System.DateTime", false },
		{ "System.DayOfWeek", false },
		{ "Microsoft.Maui.Thickness", false },
		{ "(int, string)", false },
	};

	[Theory]
	[CultureMemberData(nameof(TypeRows))]
	public void IsMutableReferenceType_SaysWhetherSharingAnInstanceCanSurpriseAnObject(string cultureName, string typeText, bool expectedIsMutable)
	{
		using var cultureScope = new CultureScope(cultureName);
		var field = CompileAndGetMember($"public class Holder {{ public static readonly {typeText} Member = default!; }}", "Holder", "Member");

		Assert.Equal(expectedIsMutable, SharedStaticDefaultValueRules.IsMutableReferenceType(((IFieldSymbol)field).Type));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void IsMutableReferenceType_IsFalseForATypeParameterAndForDynamic(string cultureName)
	{
		using var cultureScope = new CultureScope(cultureName);

		var typeParameterField = (IFieldSymbol)CompileAndGetMember("public class Holder<T> where T : class { public static T Member = default!; }", "Holder`1", "Member");
		var dynamicField = (IFieldSymbol)CompileAndGetMember("public class Holder { public static dynamic Member = default!; }", "Holder", "Member");

		Assert.False(SharedStaticDefaultValueRules.IsMutableReferenceType(typeParameterField.Type));
		Assert.False(SharedStaticDefaultValueRules.IsMutableReferenceType(dynamicField.Type));
	}

	public static TheoryData<string, string, string, bool> MemberRows => new()
	{
		{ "static field", "public class Holder { public static readonly System.Collections.Generic.List<int> Member = []; }", "Holder", true },
		{ "static field that is not read-only", "public class Holder { public static System.Collections.Generic.List<int> Member = []; }", "Holder", true },
		{ "static get-only auto-property", "public class Holder { public static System.Collections.Generic.List<int> Member { get; } = []; }", "Holder", true },
		{ "static auto-property with a setter", "public class Holder { public static System.Collections.Generic.List<int> Member { get; set; } = []; }", "Holder", true },
		{ "static property that uses the field keyword", "public class Holder { public static System.Collections.Generic.List<int> Member { get => field; set => field = value; } = []; }", "Holder", true },
		{ "static property with its own getter", "public class Holder { public static System.Collections.Generic.List<int> Member => []; }", "Holder", false },
		{ "static property that reads another static", "public class Holder { static readonly System.Collections.Generic.List<int> other = []; public static System.Collections.Generic.List<int> Member => other; }", "Holder", false },
		{ "static read-only field set to null", "public class Holder { public static readonly System.Collections.Generic.List<int>? Member = null; }", "Holder", false },
		{ "static read-only field set to default", "public class Holder { public static readonly System.Collections.Generic.List<int>? Member = default; }", "Holder", false },
		{ "static get-only auto-property set to null", "public class Holder { public static System.Collections.Generic.List<int>? Member { get; } = null; }", "Holder", false },
		{ "static get-only auto-property set to null!", "public class Holder { public static System.Collections.Generic.List<int> Member { get; } = null!; }", "Holder", false },
		{ "static field that is not read-only set to null", "public class Holder { public static System.Collections.Generic.List<int>? Member = null; }", "Holder", true },
		{ "static auto-property with a setter set to null", "public class Holder { public static System.Collections.Generic.List<int>? Member { get; set; } = null; }", "Holder", true },
		{ "instance field", "public class Holder { public readonly System.Collections.Generic.List<int> Member = []; }", "Holder", false },
		{ "instance auto-property", "public class Holder { public System.Collections.Generic.List<int> Member { get; } = []; }", "Holder", false },
		{ "const string", "public class Holder { public const string Member = \"x\"; }", "Holder", false },
		{ "static field of an immutable type", "public class Holder { public static readonly string Member = \"x\"; }", "Holder", false },
		{ "static indexer-free property of a value type", "public class Holder { public static int Member { get; } = 1; }", "Holder", false },
	};

	[Theory]
	[CultureMemberData(nameof(MemberRows))]
	public void IsStaticMemberHoldingSharedInstance_NeedsAStaticMemberThatAlwaysReturnsTheSameMutableInstance(string cultureName, string scenario, string source, string typeName, bool expected)
	{
		using var cultureScope = new CultureScope(cultureName);
		var compilation = CreateCompilation(source);
		var member = GetMember(compilation, typeName, "Member");

		Assert.Equal(expected, SharedStaticDefaultValueRules.IsStaticMemberHoldingSharedInstance(member, compilation.Assembly));
		Assert.NotNull(scenario);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void IsStaticMemberHoldingSharedInstance_IsTrueForAStaticFieldOfACompiledType(string cultureName)
	{
		using var cultureScope = new CultureScope(cultureName);
		var compilation = CreateCompilation("public class Holder { }");
		var nullStream = compilation.GetTypeByMetadataName("System.IO.Stream")!.GetMembers("Null").Single();

		Assert.True(SharedStaticDefaultValueRules.IsStaticMemberHoldingSharedInstance(nullStream, compilation.Assembly));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void IsStaticMemberHoldingSharedInstance_IsFalseForAStaticPropertyOfACompiledType(string cultureName)
	{
		using var cultureScope = new CultureScope(cultureName);
		var compilation = CreateCompilation("public class Holder { }");
		var utf8 = compilation.GetTypeByMetadataName("System.Text.Encoding")!.GetMembers("UTF8").Single();

		Assert.False(SharedStaticDefaultValueRules.IsStaticMemberHoldingSharedInstance(utf8, compilation.Assembly));
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void IsStaticMemberHoldingSharedInstance_GivesTheSameAnswerForAStaticPropertyOfAProjectReferenceAndAPackageReference(string cultureName)
	{
		using var cultureScope = new CultureScope(cultureName);
		const string librarySource = "public class Library { public static System.Collections.Generic.List<int> Member { get; } = []; }";
		var library = CreateCompilation(librarySource);
		var consumerSource = "public class Consumer { }";

		var projectReferenceConsumer = CreateCompilation(consumerSource, library.ToMetadataReference());
		var packageReferenceConsumer = CreateCompilation(consumerSource, GetPackageReference(library));

		Assert.False(SharedStaticDefaultValueRules.IsStaticMemberHoldingSharedInstance(projectReferenceConsumer.GetTypeByMetadataName("Library")!.GetMembers("Member").Single(), projectReferenceConsumer.Assembly));
		Assert.False(SharedStaticDefaultValueRules.IsStaticMemberHoldingSharedInstance(packageReferenceConsumer.GetTypeByMetadataName("Library")!.GetMembers("Member").Single(), packageReferenceConsumer.Assembly));
	}

	static MetadataReference GetPackageReference(CSharpCompilation library)
	{
		using var stream = new MemoryStream();
		var emitResult = library.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitResult.Success);
		return MetadataReference.CreateFromImage(stream.ToArray());
	}

	static ISymbol CompileAndGetMember(string source, string typeMetadataName, string memberName) =>
		GetMember(CreateCompilation(source), typeMetadataName, memberName);

	static ISymbol GetMember(CSharpCompilation compilation, string typeMetadataName, string memberName) =>
		compilation.GetTypeByMetadataName(typeMetadataName)!.GetMembers(memberName).Single(static member => member is IFieldSymbol or IPropertySymbol);

	static CSharpCompilation CreateCompilation(string source, params MetadataReference[] extraReferences) => CSharpCompilation.Create(
		extraReferences.Length is 0 ? "Classification" : "Consumer",
		[CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview), cancellationToken: TestContext.Current.CancellationToken)],
		GeneratorCultureTests.GetReferences().Concat(extraReferences),
		new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
}