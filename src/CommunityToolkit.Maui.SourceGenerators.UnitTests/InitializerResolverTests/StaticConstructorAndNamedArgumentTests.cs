using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class StaticConstructorAndNamedArgumentTests
{
	const string hostFileName = "TestNamespace.TestView.g.cs";

	const string staticConstructorAssignedFieldSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public partial class TestView : View
		{
			static readonly string title;
			static readonly string untouched = "x";
			static readonly string reassigned = "before";
			static readonly int unrelated;

			static TestView()
			{
				title = "set in static constructor";
				reassigned = "after";
				unrelated = 1;
			}

			[BindableProperty]
			public partial string Title { get; set; } = title;

			[BindableProperty]
			public partial string Qualified { get; set; } = TestView.title;

			[BindableProperty]
			public partial string ReadOnlyTitle { get; private set; } = title;

			[BindableProperty]
			public partial string Untouched { get; set; } = untouched;

			[BindableProperty]
			public partial string Reassigned { get; set; } = reassigned;
		}
		""";

	const string staticFieldFromOtherTypeSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public static class Other
		{
			public static readonly string Name = "other";

			static Other() { }
		}

		public partial class TestView : View
		{
			static TestView() { }

			[BindableProperty]
			public partial string Title { get; set; } = Other.Name;
		}
		""";

	const string namedArgumentsSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public readonly record struct Pair(int First, int Second);

		public readonly record struct Triple(int First, int Second = 20, int Third = 30);

		public partial class TestView : View
		{
			[BindableProperty]
			public partial Pair Reordered { get; set; } = new Pair(Second: 1, First: 2);

			[BindableProperty]
			public partial Thickness Sides { get; set; } = new Thickness(top: 1, left: 2, right: 3, bottom: 4);

			[BindableProperty]
			public partial Triple Skipped { get; private set; } = new Triple(First: 1, Third: 3);
		}
		""";

	const string staticConstructorReadsFieldSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public partial class TestView : View
		{
			static readonly string mentioned = "abc";
			static readonly int length;

			static TestView()
			{
				length = mentioned.Length;
			}

			[BindableProperty]
			public partial string Mentioned { get; set; } = mentioned;
		}
		""";

	const string inArgumentSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public readonly record struct Pair(int First, int Second)
		{
			public Pair(in int first, int second) : this(first * 10, second) { }
		}

		public partial class TestView : View
		{
			static readonly int seed = 1;

			[BindableProperty]
			public partial Pair Created { get; set; } = new Pair(in seed, 2);
		}
		""";

	[Fact]
	public void StaticConstructorThatOnlyReadsTheField_StillResolvesTheField()
	{
		var generatedSource = RunWithoutWhitespace(staticConstructorReadsFieldSource, "");

		Assert.DoesNotContain("CreateDefaultMentioned", generatedSource, StringComparison.Ordinal);
		Assert.Contains("global::TestNamespace.TestView.mentioned", generatedSource, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ReadOnlyStaticConstructorAndInArgumentSources_CompileWithoutErrors(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(staticConstructorReadsFieldSource, cultureName, hostFileName);
		GeneratedCodeCompilation.AssertCompilesCleanly(inArgumentSource, cultureName, hostFileName);
	}

	[Fact]
	public void InArgument_KeepsTheKeywordSoTheSameConstructorIsCalled()
	{
		var generatedSource = RunWithoutWhitespace(inArgumentSource, "");

		Assert.DoesNotContain("CreateDefaultCreated", generatedSource, StringComparison.Ordinal);
		Assert.Contains("newglobal::TestNamespace.Pair(inglobal::TestNamespace.TestView.seed,2)", generatedSource, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Title")]
	[InlineData("Qualified")]
	[InlineData("ReadOnlyTitle")]
	[InlineData("Reassigned")]
	public void FieldAssignedInStaticConstructor_UsesTheDefaultValueCreator(string propertyName)
	{
		var generatedSource = RunWithoutWhitespace(staticConstructorAssignedFieldSource, "");

		Assert.Contains($"CreateDefault{propertyName}", generatedSource, StringComparison.Ordinal);
		Assert.DoesNotContain("TestView.title", generatedSource, StringComparison.Ordinal);
	}

	[Fact]
	public void StaticReadOnlyFieldWithAnInitializerThatTheStaticConstructorNeverAssigns_StillResolves()
	{
		var generatedSource = RunWithoutWhitespace(staticConstructorAssignedFieldSource, "");

		Assert.DoesNotContain("CreateDefaultUntouched", generatedSource, StringComparison.Ordinal);
		Assert.Contains("global::TestNamespace.TestView.untouched", generatedSource, StringComparison.Ordinal);
	}

	[Fact]
	public void StaticReadOnlyFieldOfAnotherType_StillResolvesWhenTheHostHasAStaticConstructor()
	{
		var generatedSource = RunWithoutWhitespace(staticFieldFromOtherTypeSource, "");

		Assert.Contains("global::TestNamespace.Other.Name", generatedSource, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void StaticConstructorSources_CompileWithoutErrors(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(staticConstructorAssignedFieldSource, cultureName, hostFileName);
		GeneratedCodeCompilation.AssertCompilesCleanly(staticFieldFromOtherTypeSource, cultureName, hostFileName);
	}

	[Theory]
	[InlineData("newglobal::TestNamespace.Pair(Second:1,First:2)")]
	[InlineData("newglobal::Microsoft.Maui.Thickness(top:1,left:2,right:3,bottom:4)")]
	[InlineData("newglobal::TestNamespace.Triple(First:1,Third:3)")]
	public void ConstructorCallWithNamedArguments_KeepsTheArgumentNames(string expectedConstructorCall)
	{
		var generatedSource = RunWithoutWhitespace(namedArgumentsSource, "");

		Assert.Contains(expectedConstructorCall, generatedSource, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void NamedArgumentSource_CompilesWithoutErrors(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(namedArgumentsSource, cultureName, hostFileName);
	}

	static string RunWithoutWhitespace(string source, string cultureName) =>
		string.Concat(GeneratedCodeCompilation.Run(source, cultureName, TestContext.Current.CancellationToken)
			.GetSource(hostFileName)
			.Where(static character => !char.IsWhiteSpace(character)));
}