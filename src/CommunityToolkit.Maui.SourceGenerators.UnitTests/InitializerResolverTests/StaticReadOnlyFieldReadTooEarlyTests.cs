using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class StaticReadOnlyFieldReadTooEarlyTests
{
	const string laterDefaultFactorySource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public partial class LaterHost : View
		{
			public static readonly BindableProperty TintProperty = CreateTintProperty();

			static readonly string defaultTint = string.Concat("a", "b");

			[BindableProperty]
			public partial string Tint { get; set; } = defaultTint;
		}

		public partial class LaterReadOnlyHost : View
		{
			public static readonly BindableProperty ScoreProperty = CreateScoreProperty();

			static readonly int defaultScore = 5;

			[BindableProperty]
			public partial int Score { get; private set; } = defaultScore;
		}

		public partial class EarlierHost : View
		{
			static readonly int defaultCount = 7;

			public static readonly BindableProperty CountProperty = CreateCountProperty();

			[BindableProperty]
			public partial int Count { get; set; } = defaultCount;
		}

		public partial class NestedLaterHost : View
		{
			public static readonly BindableProperty PaddingProperty = CreatePaddingProperty();

			static readonly double defaultPadding = 3;

			[BindableProperty]
			public partial Thickness Padding { get; set; } = new Thickness(defaultPadding);
		}

		public partial class UndeclaredLaterHost : View
		{
			[BindableProperty]
			public partial int Count { get; set; } = defaultCount;

			static readonly int defaultCount = 7;
		}
		""";

	const string defaultInOtherPartialFileSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public partial class SplitHost : View
		{
			public static readonly BindableProperty CountProperty = CreateCountProperty();

			[BindableProperty]
			public partial int Count { get; set; } = defaultCount;
		}
		""";

	const string defaultInOtherPartialFileDeclaration =
		"""
		namespace TestNamespace;

		public partial class SplitHost
		{
			static readonly int defaultCount = 7;
		}
		""";

	const string indirectReaderSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace TestNamespace;

		public partial class NestedHost : View
		{
			static readonly int count;
			static readonly int untouchedByConstructor = 4;

			static NestedHost()
			{
				count = 7;
			}

			public static class Defaults
			{
				public static readonly int Count = count;
				public static readonly int Untouched = untouchedByConstructor;
			}

			[BindableProperty]
			public partial int Count { get; set; } = Defaults.Count;

			[BindableProperty]
			public partial int Safe { get; set; } = Defaults.Untouched;
		}

		public partial class OtherTypeHost : View
		{
			internal static readonly int CountAssignedInStaticConstructor;

			static OtherTypeHost()
			{
				CountAssignedInStaticConstructor = 7;
			}

			[BindableProperty]
			public partial int Count { get; set; } = OtherDefaults.Count;
		}

		public static class OtherDefaults
		{
			public static readonly int Count = OtherTypeHost.CountAssignedInStaticConstructor;
		}

		public partial class TwoHopHost : View
		{
			internal static readonly int Source;

			static TwoHopHost()
			{
				Source = 7;
			}

			[BindableProperty]
			public partial int Count { get; set; } = FirstHop.X;
		}

		public static class FirstHop
		{
			public static readonly int X = SecondHop.Y;
		}

		public static class SecondHop
		{
			public static readonly int Y = TwoHopHost.Source;
		}

		public partial class ControlHost : View
		{
			internal static readonly int Initialized = 9;
			static readonly int count;

			static ControlHost()
			{
				count = 7;
			}

			[BindableProperty]
			public partial int Count { get; set; } = ControlDefaults.Count;
		}

		public static class ControlDefaults
		{
			public static readonly int Count = ControlHost.Initialized;
		}
		""";

	[Theory]
	[InlineData("Tint")]
	[InlineData("Score")]
	[InlineData("Padding")]
	public void FactoryField_WithHostDefaultDeclaredLater_UsesTheDefaultValueCreator(string propertyName)
	{
		var generated = Compact(laterDefaultFactorySource, "TestNamespace.", propertyName is "Tint" ? "LaterHost" : propertyName is "Score" ? "LaterReadOnlyHost" : "NestedLaterHost");

		Assert.Contains($"CreateDefault{propertyName}", generated, StringComparison.Ordinal);
		Assert.DoesNotContain($"TestNamespace.{(propertyName is "Tint" ? "LaterHost.defaultTint" : propertyName is "Score" ? "LaterReadOnlyHost.defaultScore" : "NestedLaterHost.defaultPadding")}", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void FactoryField_WithHostDefaultDeclaredEarlierInTheSameType_KeepsTheSharedDefault()
	{
		var generated = Compact(laterDefaultFactorySource, "TestNamespace.", "EarlierHost");

		Assert.DoesNotContain("CreateDefaultCount", generated, StringComparison.Ordinal);
		Assert.Contains("global::TestNamespace.EarlierHost.defaultCount", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void UndeclaredField_WithHostDefaultDeclaredLater_KeepsTheSharedDefault()
	{
		var generated = Compact(laterDefaultFactorySource, "TestNamespace.", "UndeclaredLaterHost");

		Assert.Contains("global::TestNamespace.UndeclaredLaterHost.defaultCount", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void FactoryField_WithHostDefaultInAnotherPartialFile_UsesTheDefaultValueCreator()
	{
		var result = GeneratedCodeCompilation.Run([new UserSourceFile("SplitHost.cs", defaultInOtherPartialFileSource), new UserSourceFile("SplitHost.Defaults.cs", defaultInOtherPartialFileDeclaration)], "", TestContext.Current.CancellationToken);
		var generated = Strip(result.GetSource("TestNamespace.SplitHost.g.cs"));

		Assert.Contains("CreateDefaultCount", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Count", "NestedHost")]
	[InlineData("Count", "OtherTypeHost")]
	[InlineData("Count", "TwoHopHost")]
	[InlineData("Count", "ControlHost")]
	[InlineData("Safe", "NestedHost")]
	public void IndirectRead_OfHostFieldAssignedInStaticConstructor_UsesTheDefaultValueCreatorOnlyWhenWrong(string propertyName, string hostName)
	{
		var generated = Compact(indirectReaderSource, "TestNamespace.", hostName);
		var mustUseCreator = hostName is not "ControlHost" && propertyName is "Count";

		Assert.Equal(mustUseCreator, generated.Contains($"CreateDefault{propertyName}", StringComparison.Ordinal));
		if (!mustUseCreator)
		{
			var sharedDefault = hostName is "ControlHost" ? "global::TestNamespace.ControlDefaults.Count" : "global::TestNamespace.NestedHost.Defaults.Untouched";
			Assert.Contains(sharedDefault, generated, StringComparison.Ordinal);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void ReadTooEarlySources_CompileWithoutErrors(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(laterDefaultFactorySource, cultureName, "LaterHost.g.cs", "LaterReadOnlyHost.g.cs", "EarlierHost.g.cs", "NestedLaterHost.g.cs", "UndeclaredLaterHost.g.cs");
		GeneratedCodeCompilation.AssertCompilesCleanly(indirectReaderSource, cultureName, "NestedHost.g.cs", "OtherTypeHost.g.cs", "TwoHopHost.g.cs", "ControlHost.g.cs");
	}

	static string Compact(string source, string namespacePrefix, string hostName) =>
		Strip(GeneratedCodeCompilation.Run(source, "", TestContext.Current.CancellationToken).GetSource($"{namespacePrefix}{hostName}.g.cs"));

	static string Strip(string text) => string.Concat(text.Where(static character => !char.IsWhiteSpace(character)));
}