using CommunityToolkit.Maui.Analyzers.BindableProperty;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using static CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes.CodeFixTestHelper;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests.CodeFixes;

/// <summary>
/// The MVVM Toolkit is not referenced by this project, so the tests declare stand-ins for its types,
/// and write the implementing part that its generator would write.
/// </summary>
public class ObservablePropertyCodeFixTests
{
	const string useObservablePropertyKey = "MCTSG037:UseObservableProperty";
	const string modernAttributeStubs = "namespace CommunityToolkit.Mvvm.ComponentModel;\n\n[System.AttributeUsage(System.AttributeTargets.Field | System.AttributeTargets.Property)]\npublic sealed class ObservablePropertyAttribute : System.Attribute\n{\n}\n\npublic class ObservableObject\n{\n}\n\n[System.AttributeUsage(System.AttributeTargets.Class)]\npublic sealed class ObservableObjectAttribute : System.Attribute\n{\n}\n\n[System.AttributeUsage(System.AttributeTargets.Class)]\npublic sealed class INotifyPropertyChangedAttribute : System.Attribute\n{\n}\n";
	const string fieldOnlyAttributeStubs = "namespace CommunityToolkit.Mvvm.ComponentModel;\n\n[System.AttributeUsage(System.AttributeTargets.Field)]\npublic sealed class ObservablePropertyAttribute : System.Attribute\n{\n}\n\npublic class ObservableObject\n{\n}\n";

	static string CreateViewModel(string members, string declaration = "public partial class MainViewModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject", string implementingMembers = "\tpublic partial string Name { get => \"\"; set { } }") =>
		$"{HostHeader}{declaration}\n{{\n{members}\n}}\n\npartial class MainViewModel\n{{\n{implementingMembers}\n}}\n";

	static string CreateFixedViewModel(string members, string declaration = "public partial class MainViewModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject", string implementingMembers = "\tpublic partial string Name { get => \"\"; set { } }") =>
		$"{HostHeader.Replace("using Microsoft.Maui.Controls;", "using CommunityToolkit.Mvvm.ComponentModel;\nusing Microsoft.Maui.Controls;", StringComparison.Ordinal)}{declaration}\n{{\n{members}\n}}\n\npartial class MainViewModel\n{{\n{implementingMembers}\n}}\n";

	public static TheoryData<string, string, string> UseObservablePropertyRows => new()
	{
		{
			CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }"),
			CreateFixedViewModel("\t[ObservableProperty]\n\tpublic partial string Name { get; set; }"),
			"Use [ObservableProperty] for 'Name'"
		},
		{
			CreateViewModel("\t[BindableProperty()]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }"),
			CreateFixedViewModel("\t[ObservableProperty()]\n\tpublic partial string Name { get; set; }"),
			"Use [ObservableProperty] for 'Name'"
		},
		{
			CreateViewModel("\t[BindableProperty] public partial string {|MCTSG037:Name|} { get; set; } // keep this comment"),
			CreateFixedViewModel("\t[ObservableProperty] public partial string Name { get; set; } // keep this comment"),
			"Use [ObservableProperty] for 'Name'"
		},
		{
			CreateViewModel("\t/// <summary>The name.</summary>\n\t[System.Obsolete, BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }"),
			CreateFixedViewModel("\t/// <summary>The name.</summary>\n\t[System.Obsolete, ObservableProperty]\n\tpublic partial string Name { get; set; }"),
			"Use [ObservableProperty] for 'Name'"
		},
		{
			CreateViewModel("\t[BindableProperty]\n\tinternal partial string {|MCTSG037:Icon|} { get; private set; }", implementingMembers: "\tinternal partial string Icon { get => \"\"; private set { } }"),
			CreateFixedViewModel("\t[ObservableProperty]\n\tinternal partial string Icon { get; private set; }", implementingMembers: "\tinternal partial string Icon { get => \"\"; private set { } }"),
			"Use [ObservableProperty] for 'Icon'"
		},
		{
			CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }", "[CommunityToolkit.Mvvm.ComponentModel.ObservableObject]\npublic partial class MainViewModel"),
			CreateFixedViewModel("\t[ObservableProperty]\n\tpublic partial string Name { get; set; }", "[CommunityToolkit.Mvvm.ComponentModel.ObservableObject]\npublic partial class MainViewModel"),
			"Use [ObservableProperty] for 'Name'"
		},
		{
			CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }", "[CommunityToolkit.Mvvm.ComponentModel.INotifyPropertyChanged]\npublic partial class MainViewModel"),
			CreateFixedViewModel("\t[ObservableProperty]\n\tpublic partial string Name { get; set; }", "[CommunityToolkit.Mvvm.ComponentModel.INotifyPropertyChanged]\npublic partial class MainViewModel"),
			"Use [ObservableProperty] for 'Name'"
		},
		{
			CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }", "public partial class MainViewModel : Parent") + "\npublic class Parent : CommunityToolkit.Mvvm.ComponentModel.ObservableObject\n{\n}\n",
			CreateFixedViewModel("\t[ObservableProperty]\n\tpublic partial string Name { get; set; }", "public partial class MainViewModel : Parent") + "\npublic class Parent : CommunityToolkit.Mvvm.ComponentModel.ObservableObject\n{\n}\n",
			"Use [ObservableProperty] for 'Name'"
		},
	};

	[Theory]
	[CultureMemberData(nameof(UseObservablePropertyRows))]
	public Task HostIsNotBindableObject_ReplacesBindablePropertyWithObservableProperty(string cultureName, string source, string fixedSource, string title) =>
		VerifyFixAsync<ObservablePropertyCodeFixProvider>(cultureName, source, fixedSource, useObservablePropertyKey, title, otherDocuments: [("Mvvm.cs", modernAttributeStubs, modernAttributeStubs)]);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task HostIsNotBindableObject_ReusesAnExistingUsingDirective(string cultureName)
	{
		var source = CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }", "public partial class MainViewModel : ObservableObject")
			.Replace("using Microsoft.Maui.Controls;", "using CommunityToolkit.Mvvm.ComponentModel;\nusing Microsoft.Maui.Controls;", StringComparison.Ordinal);
		var fixedSource = CreateFixedViewModel("\t[ObservableProperty]\n\tpublic partial string Name { get; set; }", "public partial class MainViewModel : ObservableObject");

		return VerifyFixAsync<ObservablePropertyCodeFixProvider>(cultureName, source, fixedSource, useObservablePropertyKey, "Use [ObservableProperty] for 'Name'", otherDocuments: [("Mvvm.cs", modernAttributeStubs, modernAttributeStubs)]);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task HostIsNotBindableObject_FixAll_FixesEveryProperty(string cultureName)
	{
		const string implementingMembers = "\tpublic partial string Name { get => \"\"; set { } }\n\n\tpublic partial string Icon { get => \"\"; set { } }";
		var source = CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }\n\n\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Icon|} { get; set; }", implementingMembers: implementingMembers);
		var fixedSource = CreateFixedViewModel("\t[ObservableProperty]\n\tpublic partial string Name { get; set; }\n\n\t[ObservableProperty]\n\tpublic partial string Icon { get; set; }", implementingMembers: implementingMembers);

		return VerifyFixAsync<ObservablePropertyCodeFixProvider>(cultureName, source, fixedSource, useObservablePropertyKey, expectedTitle: null, otherDocuments: [("Mvvm.cs", modernAttributeStubs, modernAttributeStubs)]);
	}

	// Each row blocks the fix because [ObservableProperty] would not be a faithful, compiling replacement.
	public static TheoryData<string, string> NoFixRows => new()
	{
		{ CreateViewModel("\t[BindableProperty(DefaultBindingMode = Microsoft.Maui.Controls.BindingMode.OneWay)]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }"), modernAttributeStubs },
		{ CreateViewModel("\t[BindableProperty(PropertyChangedMethodName = nameof(OnNameChanged))]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }\n\n\tstatic void OnNameChanged(Microsoft.Maui.Controls.BindableObject bindable, object oldValue, object newValue) { }"), modernAttributeStubs },
		{ CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }", "public partial class MainViewModel"), modernAttributeStubs },
		{ CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }"), fieldOnlyAttributeStubs },
		{ CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; }", implementingMembers: "\tpublic partial string Name { get => \"\"; }"), modernAttributeStubs },
		{ CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; init; }", implementingMembers: "\tpublic partial string Name { get => \"\"; init { } }"), modernAttributeStubs },
		{ CreateViewModel("\t[BindableProperty]\n\tpublic static partial string {|MCTSG037:Name|} { get; set; }", implementingMembers: "\tpublic static partial string Name { get => \"\"; set { } }"), modernAttributeStubs },
		{ CreateViewModel("\t[BindableProperty]\n\tpublic string {|MCTSG037:Name|} { get; set; } = \"\";", implementingMembers: "\tpublic string Other { get; set; } = \"\";"), modernAttributeStubs },
	};

	[Theory]
	[CultureMemberData(nameof(NoFixRows))]
	public Task HostIsNotBindableObject_OffersNoFixWhenObservablePropertyWouldNotReplaceIt(string cultureName, string source, string mvvmStubs) =>
		VerifyNoFixWithOtherDocumentsAsync(cultureName, source, mvvmStubs);

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task HostIsNotBindableObject_OffersNoFixWithoutTheMvvmToolkit(string cultureName) =>
		VerifyNoFixAsync<ObservablePropertyCodeFixProvider>(cultureName, $"{HostHeader}public partial class MainViewModel\n{{\n\t[BindableProperty]\n\tpublic partial string {{|MCTSG037:Name|}} {{ get; set; }}\n}}\n\npartial class MainViewModel\n{{\n\tpublic partial string Name {{ get => \"\"; set {{ }} }}\n}}\n");

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task HostIsNotBindableObject_OffersNoFixUnderCSharp13(string cultureName) =>
		VerifyNoFixWithOtherDocumentsAsync(cultureName, CreateViewModel("\t[BindableProperty]\n\tpublic partial string {|MCTSG037:Name|} { get; set; }"), modernAttributeStubs, LanguageVersion.CSharp13);

	static Task VerifyNoFixWithOtherDocumentsAsync(string cultureName, string source, string mvvmStubs, LanguageVersion languageVersion = LanguageVersion.Preview)
	{
		var test = new BindablePropertyCodeFixTest<ObservablePropertyCodeFixProvider>(cultureName, languageVersion)
		{
			TestCode = source,
			FixedCode = source,
		};
		test.TestState.Sources.Add(("Mvvm.cs", mvvmStubs));
		test.FixedState.Sources.Add(("Mvvm.cs", mvvmStubs));

		return test.RunInCultureAsync(TestContext.Current.CancellationToken);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public Task HostIsNotBindableObject_InAnIdeCompilationWithGeneratorOutput_ReplacesBindablePropertyWithObservableProperty(string cultureName)
	{
		var source = CreateViewModel("\t[BindableProperty]\n\tpublic partial string Name { get; set; }");
		var fixedSource = CreateFixedViewModel("\t[ObservableProperty]\n\tpublic partial string Name { get; set; }");

		return IdeCodeFixTestHelper.VerifyFixAsync<ObservablePropertyCodeFixProvider>(cultureName, source, fixedSource, "MCTSG037", useObservablePropertyKey, [("/0/Mvvm.cs", modernAttributeStubs)], "Use [ObservableProperty] for 'Name'");
	}
}
