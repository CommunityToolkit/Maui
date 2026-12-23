using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

/// <summary>
/// An IDE hands the analyzer a referenced project as a compilation, and a build hands it a compiled image; MCTSG043 must report the same diagnostics for both and never fail on the project's syntax trees.
/// </summary>
public class SharedStaticDefaultValueReferencedProjectTests
{
	const string ruleId = "MCTSG043";
	const string header = "using System.Collections.Generic;\nusing CommunityToolkit.Maui;\nusing Microsoft.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Shared;\n\n";

	const string libraryWithSharedCreator =
		header + "public static class LibraryDefaults\n{\n\tstatic readonly IList<View> SharedViews = new List<View>();\n\n\tpublic static IList<View> CreateViews(BindableObject bindable) => SharedViews;\n\n\tpublic static IList<View> StaticProperty { get; } = new List<View>();\n\n\tpublic static readonly IList<View>? NullField = null;\n}\n\npublic class LibraryBase : View\n{\n\tstatic readonly IList<View> SharedViews = new List<View>();\n\n\tprotected static IList<View> CreateInheritedViews(BindableObject bindable) => SharedViews;\n}\n";

	public static TheoryData<string, string> ReferenceKinds => new()
	{
		{ "compilation reference", "compilation" },
		{ "compiled image", "image" },
	};

	static CSharpCompilation CreateLibrary() => CSharpCompilation.Create(
		"ReferencedLibrary",
		[CSharpSyntaxTree.ParseText(SourceText.From(libraryWithSharedCreator, Encoding.UTF8), new CSharpParseOptions(LanguageVersion.Preview), "Library.cs")],
		GeneratorCultureTests.GetReferences(),
		new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

	static MetadataReference CreateReference(string referenceKind)
	{
		var library = CreateLibrary();
		if (referenceKind is "compilation")
		{
			return library.ToMetadataReference();
		}

		using var stream = new MemoryStream();
		var emitResult = library.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitResult.Success);
		return MetadataReference.CreateFromImage(stream.ToArray());
	}

	[Theory]
	[CultureMemberData(nameof(ReferenceKinds))]
	public void CreatorInAReferencedProject_IsNotAnalyzedAndDoesNotFailTheAnalyzer(string cultureName, string scenario, string referenceKind)
	{
		Assert.NotNull(scenario);
		var source = header + "public partial class Host : View\n{\n\t[BindableProperty(DefaultValueCreatorMethodName = nameof(LibraryDefaults.CreateViews))]\n\tpublic partial IList<View> Views { get; set; }\n}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, extraReferences: [CreateReference(referenceKind)]);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId or "AD0001");
	}

	[Theory]
	[CultureMemberData(nameof(ReferenceKinds))]
	public void CreatorInABaseClassOfAReferencedProject_IsNotAnalyzedAndDoesNotFailTheAnalyzer(string cultureName, string scenario, string referenceKind)
	{
		Assert.NotNull(scenario);
		var source = header + "public partial class Host : LibraryBase\n{\n\t[BindableProperty(DefaultValueCreatorMethodName = nameof(CreateInheritedViews))]\n\tpublic partial IList<View> Views { get; set; }\n}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, extraReferences: [CreateReference(referenceKind)]);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId or "AD0001");
	}

	[Theory]
	[CultureMemberData(nameof(ReferenceKinds))]
	public void AttachedPropertyWithCreatorInAReferencedProject_StillReportsTheOtherRules(string cultureName, string scenario, string referenceKind)
	{
		Assert.NotNull(scenario);
		var source = header + "[AttachedBindableProperty<IList<View>>(\"Views\", DefaultValueCreatorMethodName = nameof(LibraryDefaults.CreateViews), DefaultValue = null)]\npublic static partial class Host\n{\n}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, extraReferences: [CreateReference(referenceKind)]);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId or "AD0001");
		Assert.Contains(result.AllDiagnostics, static diagnostic => diagnostic.Id is "MCTSG022");
	}

	[Theory]
	[CultureMemberData(nameof(ReferenceKinds))]
	public void StaticPropertyOfAReferencedProject_IsNotReportedForEitherReferenceKind(string cultureName, string scenario, string referenceKind)
	{
		Assert.NotNull(scenario);
		var source = header + "public partial class Host : View\n{\n\t[BindableProperty]\n\tpublic partial IList<View> Views { get; set; } = LibraryDefaults.StaticProperty;\n}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, extraReferences: [CreateReference(referenceKind)]);

		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId or "AD0001");
	}

	[Theory]
	[CultureMemberData(nameof(ReferenceKinds))]
	public void ReadOnlyStaticFieldSetToNullInAReferencedProject_IsReportedForBothReferenceKinds(string cultureName, string scenario, string referenceKind)
	{
		Assert.NotNull(scenario);
		var source = header + "public partial class Host : View\n{\n\t[BindableProperty]\n\tpublic partial IList<View>? Views { get; set; } = LibraryDefaults.NullField;\n}\n";

		var result = GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken, extraReferences: [CreateReference(referenceKind)]);

		Assert.Single(result.AllDiagnostics, static diagnostic => diagnostic.Id is ruleId);
	}
}