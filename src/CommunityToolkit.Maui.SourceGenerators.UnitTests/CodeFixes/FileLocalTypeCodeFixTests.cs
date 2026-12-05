using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Xunit;
using static CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes.CodeFixTestHelper;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

public class FileLocalTypeCodeFixTests
{
	const string removeFromHostKey = "MCTSG019:RemoveFile";
	const string removeFromCallbackTypeKey = "MCTSG023:RemoveFile";
	const string removeFromAttachedPropertyTypeKey = "MCTSG028:RemoveFile";
	const string removeFromBindablePropertyHostKey = "MCTSG029:RemoveFile";
	const string callbackParameters = "BindableObject bindable, object oldValue, object newValue";

	static string CreateRegularHost(string argument, string followingTypes) =>
		$"{HostHeader}public partial class Host : View\n{{\n\t[BindableProperty({argument})]\n\tpublic partial string Text {{ get; set; }}\n}}\n{followingTypes}";

	static string CreateAttachedHost(string attributes, string declaration, string followingTypes = "") =>
		$"{HostHeader}{attributes}\n{declaration}\n{{\n}}\n{followingTypes}";

	static string CreateCallbackType(string modifiers, string name = "Callbacks") =>
		$"\n{modifiers} static class {name}\n{{\n\tpublic static void OnChanged({callbackParameters}) {{ }}\n}}\n";

	public static TheoryData<string, string, string, string> RemoveFromAttachedHostRows => new()
	{
		{
			"file host",
			CreateAttachedHost("[{|MCTSG019:AttachedBindableProperty<int>(\"Count\")|}]", "file partial class Host : View"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "partial class Host : View"),
			"Remove 'file' from 'Host'"
		},
		{
			"comment between the modifiers stays",
			CreateAttachedHost("[{|MCTSG019:AttachedBindableProperty<int>(\"Count\")|}]", "file /* keep */ partial class Host : View"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "/* keep */ partial class Host : View"),
			"Remove 'file' from 'Host'"
		},
		{
			"leading comment stays",
			CreateAttachedHost("[{|MCTSG019:AttachedBindableProperty<int>(\"Count\")|}]\n// the host", "file partial class Host : View"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]\n// the host", "partial class Host : View"),
			"Remove 'file' from 'Host'"
		},
		{
			"accessibility next to file",
			CreateAttachedHost("[{|MCTSG019:AttachedBindableProperty<int>(\"Count\")|}]", "file static partial class Host"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "static partial class Host"),
			"Remove 'file' from 'Host'"
		},
		{
			"every part of a partial type",
			CreateAttachedHost("[{|MCTSG019:AttachedBindableProperty<int>(\"Count\")|}]", "file partial class Host : View", "\nfile partial class Host\n{\n}\n"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "partial class Host : View", "\npartial class Host\n{\n}\n"),
			"Remove 'file' from 'Host'"
		},
		{
			"another type has the same name with other type parameters",
			CreateAttachedHost("[{|MCTSG019:AttachedBindableProperty<int>(\"Count\")|}]", "file partial class Host : View", "\npublic class Host<T>\n{\n}\n"),
			CreateAttachedHost("[AttachedBindableProperty<int>(\"Count\")]", "partial class Host : View", "\npublic class Host<T>\n{\n}\n"),
			"Remove 'file' from 'Host'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveFromAttachedHostRows))]
	public Task RemoveFile_FromAFileLocalAttachedHost_RemovesTheModifierAndKeepsTrivia(string cultureName, string name, string source, string fixedSource, string title)
	{
		Assert.NotEmpty(name);
		return VerifyFixAsync<FileLocalTypeCodeFixProvider>(cultureName, source, fixedSource, removeFromHostKey, title);
	}

	public static TheoryData<string, string, string, string> RemoveFromCallbackTypeRows => new()
	{
		{
			"nameof through a file-local class",
			CreateRegularHost("{|MCTSG023:PropertyChangedMethodName = nameof(Callbacks.OnChanged)|}", CreateCallbackType("file")),
			CreateRegularHost("PropertyChangedMethodName = nameof(Callbacks.OnChanged)", CreateCallbackType("")).Replace("\n static class", "\nstatic class", StringComparison.Ordinal),
			"Remove 'file' from 'Callbacks'"
		},
		{
			"generic callback with a file-local type argument",
			CreateRegularHost("{|MCTSG023:PropertyChangedMethodName = \"Helpers.Changed<Secret>\"|}", "\nfile class Secret\n{\n}\n\npublic static class Helpers\n{\n\tpublic static void Changed<T>(" + callbackParameters + ") { }\n}\n"),
			CreateRegularHost("PropertyChangedMethodName = \"Helpers.Changed<Secret>\"", "\nclass Secret\n{\n}\n\npublic static class Helpers\n{\n\tpublic static void Changed<T>(" + callbackParameters + ") { }\n}\n"),
			"Remove 'file' from 'Secret'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveFromCallbackTypeRows))]
	public Task RemoveFile_FromAFileLocalCallbackType_RemovesTheModifier(string cultureName, string name, string source, string fixedSource, string title)
	{
		Assert.NotEmpty(name);
		return VerifyFixAsync<FileLocalTypeCodeFixProvider>(cultureName, source, fixedSource, removeFromCallbackTypeKey, title, hasGeneratedCodeErrors: true);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveFile_FromAFileLocalHostOfACallback_RemovesTheModifier(string cultureName)
	{
		var source = $"{HostHeader}[AttachedBindableProperty<int>(\"Count\", {{|MCTSG023:PropertyChangedMethodName = nameof(OnChanged)|}})]\nfile static partial class Host\n{{\n\tpublic static void OnChanged({callbackParameters}) {{ }}\n}}\n";
		var fixedSource = $"{HostHeader}[AttachedBindableProperty<int>(\"Count\", PropertyChangedMethodName = nameof(OnChanged))]\nstatic partial class Host\n{{\n\tpublic static void OnChanged({callbackParameters}) {{ }}\n}}\n";

		return VerifyFixAsync<FileLocalTypeCodeFixProvider>(cultureName, source, fixedSource, removeFromCallbackTypeKey, "Remove 'file' from 'Host'", hasGeneratedCodeErrors: true);
	}

	public static TheoryData<string, string, string, string> RemoveFromAttachedPropertyTypeRows => new()
	{
		{
			"type argument",
			CreateAttachedHost("[{|MCTSG028:AttachedBindableProperty<Secret>(\"Value\")|}]", "internal partial class Host : View", "\nfile class Secret\n{\n}\n"),
			CreateAttachedHost("[AttachedBindableProperty<Secret>(\"Value\")]", "internal partial class Host : View", "\nclass Secret\n{\n}\n"),
			"Remove 'file' from 'Secret'"
		},
		{
			"enum default value",
			CreateAttachedHost("[{|MCTSG028:AttachedBindableProperty<object>(\"Value\", DefaultValue = Mode.On)|}]", "internal partial class Host : View", "\nfile enum Mode\n{\n\tOff,\n\tOn\n}\n"),
			CreateAttachedHost("[AttachedBindableProperty<object>(\"Value\", DefaultValue = Mode.On)]", "internal partial class Host : View", "\nenum Mode\n{\n\tOff,\n\tOn\n}\n"),
			"Remove 'file' from 'Mode'"
		},
		{
			"struct",
			CreateAttachedHost("[{|MCTSG028:AttachedBindableProperty<Secret>(\"Value\")|}]", "internal partial class Host : View", "\nfile struct Secret\n{\n}\n"),
			CreateAttachedHost("[AttachedBindableProperty<Secret>(\"Value\")]", "internal partial class Host : View", "\nstruct Secret\n{\n}\n"),
			"Remove 'file' from 'Secret'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(RemoveFromAttachedPropertyTypeRows))]
	public Task RemoveFile_FromAFileLocalAttachedPropertyType_RemovesTheModifier(string cultureName, string name, string source, string fixedSource, string title)
	{
		Assert.NotEmpty(name);
		return VerifyFixAsync<FileLocalTypeCodeFixProvider>(cultureName, source, fixedSource, removeFromAttachedPropertyTypeKey, title);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveFile_FromAFileLocalBindablePropertyHost_RemovesTheModifier(string cultureName)
	{
		var source = $"{HostHeader}file partial class Host : View\n{{\n\t[BindableProperty]\n\tpublic partial string {{|MCTSG029:Text|}} {{ get; set; }}\n}}\n";
		var fixedSource = $"{HostHeader}partial class Host : View\n{{\n\t[BindableProperty]\n\tpublic partial string Text {{ get; set; }}\n}}\n";

		return VerifyFixAsync<FileLocalTypeCodeFixProvider>(cultureName, source, fixedSource, removeFromBindablePropertyHostKey, "Remove 'file' from 'Host'", hasGeneratedCodeErrors: true);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveFile_FromAFileLocalNestedHostContainer_RemovesTheModifierOfTheFileLocalType(string cultureName)
	{
		var source = $"{HostHeader}file partial class Outer\n{{\n\tpublic partial class Host : View\n\t{{\n\t\t[BindableProperty]\n\t\tpublic partial string {{|MCTSG029:Text|}} {{ get; set; }}\n\t}}\n}}\n";
		var fixedSource = $"{HostHeader}partial class Outer\n{{\n\tpublic partial class Host : View\n\t{{\n\t\t[BindableProperty]\n\t\tpublic partial string Text {{ get; set; }}\n\t}}\n}}\n";

		return VerifyFixAsync<FileLocalTypeCodeFixProvider>(cultureName, source, fixedSource, removeFromBindablePropertyHostKey, "Remove 'file' from 'Outer'", hasGeneratedCodeErrors: true);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveFile_FixAll_RemovesTheModifierOfASharedTypeOnce(string cultureName)
	{
		var source = $"{HostHeader}[{{|MCTSG028:AttachedBindableProperty<Secret>(\"First\")|}}]\n[{{|MCTSG028:AttachedBindableProperty<Secret>(\"Second\")|}}]\ninternal partial class Host : View\n{{\n}}\n\nfile class Secret\n{{\n}}\n";
		var fixedSource = $"{HostHeader}[AttachedBindableProperty<Secret>(\"First\")]\n[AttachedBindableProperty<Secret>(\"Second\")]\ninternal partial class Host : View\n{{\n}}\n\nclass Secret\n{{\n}}\n";

		return VerifyFixAsync<FileLocalTypeCodeFixProvider>(cultureName, source, fixedSource, removeFromAttachedPropertyTypeKey, expectedTitle: null);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveFile_FixAll_FixesEveryTypeInEveryDocument(string cultureName)
	{
		var source = $"{HostHeader}file partial class First : View\n{{\n\t[BindableProperty]\n\tpublic partial string {{|MCTSG029:Text|}} {{ get; set; }}\n}}\n";
		var fixedSource = $"{HostHeader}partial class First : View\n{{\n\t[BindableProperty]\n\tpublic partial string Text {{ get; set; }}\n}}\n";
		var otherSource = $"{HostHeader}file partial class Second : View\n{{\n\t[BindableProperty]\n\tpublic partial string {{|MCTSG029:Text|}} {{ get; set; }}\n}}\n";
		var otherFixedSource = $"{HostHeader}partial class Second : View\n{{\n\t[BindableProperty]\n\tpublic partial string Text {{ get; set; }}\n}}\n";

		return VerifyFixAsync<FileLocalTypeCodeFixProvider>(cultureName, source, fixedSource, removeFromBindablePropertyHostKey, expectedTitle: null, otherDocuments: [("Second.cs", otherSource, otherFixedSource)], hasGeneratedCodeErrors: true);
	}

	public static TheoryData<string, string, string, string, string> NameClashRows => new()
	{
		{
			"MCTSG019, regular type of the same name in another file",
			CreateAttachedHost("[{|MCTSG019:AttachedBindableProperty<int>(\"Count\")|}]", "file partial class Host : View"),
			$"{HostHeader}public partial class Host : View\n{{\n}}\n",
			removeFromHostKey,
			"merge"
		},
		{
			"MCTSG029, regular type of the same name in another file",
			$"{HostHeader}file partial class Host : View\n{{\n\t[BindableProperty]\n\tpublic partial string {{|MCTSG029:Text|}} {{ get; set; }}\n}}\n",
			$"{HostHeader}public class Host\n{{\n}}\n",
			removeFromBindablePropertyHostKey,
			"clash"
		},
		{
			"MCTSG028, regular type of the same name in another file",
			CreateAttachedHost("[{|MCTSG028:AttachedBindableProperty<Secret>(\"Value\")|}]", "internal partial class Host : View", "\nfile class Secret\n{\n}\n"),
			$"{HostHeader}public class Secret\n{{\n}}\n",
			removeFromAttachedPropertyTypeKey,
			"clash"
		},
		{
			"MCTSG023, file-local type of the same name in another file",
			CreateRegularHost("{|MCTSG023:PropertyChangedMethodName = nameof(Callbacks.OnChanged)|}", CreateCallbackType("file")),
			$"{HostHeader}file class Callbacks\n{{\n}}\n",
			removeFromCallbackTypeKey,
			"clash"
		},
	};

	[Theory]
	[CultureMemberData(nameof(NameClashRows))]
	public Task RemoveFile_WhenAnotherTypeHasTheSameName_OffersNoFix(string cultureName, string name, string source, string otherSource, string equivalenceKey, string reason)
	{
		Assert.NotEmpty(name);
		Assert.NotEmpty(reason);
		return VerifyNoFixAsync<FileLocalTypeCodeFixProvider>(cultureName, source, equivalenceKey: equivalenceKey, hasGeneratedCodeErrors: true, otherDocuments: [("Other.cs", otherSource)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task RemoveFile_WhenAReferencedAssemblyHasTheSameName_OffersNoFix(string cultureName)
	{
		var source = "using CommunityToolkit.Maui;\nusing Microsoft.Maui.Controls;\n\nnamespace Microsoft.Maui.Controls;\n\n[{|MCTSG019:AttachedBindableProperty<int>(\"Count\")|}]\nfile partial class Label : View\n{\n}\n";

		return VerifyNoFixAsync<FileLocalTypeCodeFixProvider>(cultureName, source, equivalenceKey: removeFromHostKey, hasGeneratedCodeErrors: true);
	}
}