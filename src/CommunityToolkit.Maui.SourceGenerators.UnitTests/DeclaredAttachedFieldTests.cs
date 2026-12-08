using Xunit;

namespace CommunityToolkit.Maui.SourceGenerators.UnitTests;

public class DeclaredAttachedFieldTests
{
	const string fieldWithoutInitializerSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		[AttachedBindableProperty<int>("Level")]
		public static partial class StaticHost
		{
			public static readonly BindableProperty LevelProperty;
			public static partial int GetLevel(BindableObject bindable);
		}
		""";

	const string fieldWithInitializerSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		[AttachedBindableProperty<string>("Title", IsNullable = true)]
		public partial class InstanceHost : BindableObject
		{
			public static readonly BindableProperty TitleProperty = CreateTitleProperty();
			public static partial string? GetTitle(BindableObject bindable);
			public static partial void SetTitle(BindableObject bindable, string? value);
		}
		""";

	const string userImplementedGetterSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		[AttachedBindableProperty<int>("Rank")]
		public partial class OwnGetterHost : BindableObject
		{
			public static readonly BindableProperty RankProperty = CreateRankProperty();
			public static int GetRank(BindableObject bindable) => (int)bindable.GetValue(RankProperty);
		}
		""";

	const string constructorHostSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		public partial class ConstructorHost : View
		{
			public static readonly BindableProperty DepthProperty;
			public static partial int GetDepth(BindableObject bindable);

			[AttachedBindableProperty<int>("Depth")]
			public ConstructorHost()
			{
			}
		}
		""";

	const string readOnlySource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		[AttachedBindableProperty<int>("Stage", SetterAccessibility = AccessModifier.Private)]
		public static partial class ReadOnlyHost
		{
			public static readonly BindableProperty StageProperty;
			public static partial int GetStage(BindableObject bindable);
		}
		""";

	const string readOnlyWithDeclaredSetterSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		[AttachedBindableProperty<int>("Stage", SetterAccessibility = AccessModifier.Private)]
		public static partial class DeclaredSetterHost
		{
			public static readonly BindableProperty StageProperty;
			public static partial int GetStage(BindableObject bindable);
			public static partial void SetStage(BindableObject bindable, int value);
		}
		""";

	const string readOnlyWithInitializerSource =
		/* language=C#-test */
		//lang=csharp
		"""
		using CommunityToolkit.Maui;
		using Microsoft.Maui.Controls;

		namespace Declared;

		[AttachedBindableProperty<int>("Stage", SetterAccessibility = AccessModifier.Private)]
		public partial class ReadOnlyInitializedHost : BindableObject
		{
			public static readonly BindableProperty StageProperty = CreateStageProperty();
			public static partial int GetStage(BindableObject bindable);
		}
		""";

	[Theory]
	[InlineData(readOnlyWithInitializerSource, "ReadOnlyInitializedHost")]
	[InlineData(fieldWithoutInitializerSource, "StaticHost")]
	[InlineData(readOnlySource, "ReadOnlyHost")]
	[InlineData(fieldWithInitializerSource, "InstanceHost")]
	[InlineData(userImplementedGetterSource, "OwnGetterHost")]
	[InlineData(constructorHostSource, "ConstructorHost")]
	public void DeclaredField_CompilesCleanlyInEveryCulture(string source, string hostName)
	{
		foreach (var cultureName in GeneratedCodeCompilation.CultureNames)
		{
			GeneratedCodeCompilation.AssertCompilesCleanly(source, cultureName, hostName);
		}
	}

	[Fact]
	public void DeclaredFieldWithoutInitializer_IsAssignedInAStaticConstructorAndNotRedeclared()
	{
		var source = DeclaredFieldTestHelpers.GetGeneratedInEveryCulture(fieldWithoutInitializerSource, "StaticHost.g.cs");

		Assert.Contains("static StaticHost()", source, StringComparison.Ordinal);
		Assert.Contains("LevelProperty = global::Microsoft.Maui.Controls.BindableProperty.CreateAttached(\"Level\"", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static readonly global::Microsoft.Maui.Controls.BindableProperty LevelProperty", source, StringComparison.Ordinal);
		Assert.Contains("public static partial int GetLevel(", source, StringComparison.Ordinal);
	}

	[Fact]
	public void DeclaredFieldWithInitializer_GetsAFactoryAndNoStaticConstructor()
	{
		var source = DeclaredFieldTestHelpers.GetGeneratedInEveryCulture(fieldWithInitializerSource, "InstanceHost.g.cs");

		Assert.Contains("BindableProperty CreateTitleProperty() =>", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static InstanceHost()", source, StringComparison.Ordinal);
		Assert.Contains("public static partial string? GetTitle(", source, StringComparison.Ordinal);
		Assert.Contains("public static partial void SetTitle(", source, StringComparison.Ordinal);
	}

	[Fact]
	public void UserImplementedGetter_IsNotEmittedAgain()
	{
		var source = DeclaredFieldTestHelpers.GetGeneratedInEveryCulture(userImplementedGetterSource, "OwnGetterHost.g.cs");

		Assert.DoesNotContain("GetRank(", source, StringComparison.Ordinal);
		Assert.Contains("SetRank(", source, StringComparison.Ordinal);
	}

	[Fact]
	public void UndeclaredField_IsStillGeneratedAsBefore()
	{
		const string source =
			/* language=C#-test */
			//lang=csharp
			"""
			using CommunityToolkit.Maui;
			using Microsoft.Maui.Controls;

			namespace Declared;

			[AttachedBindableProperty<int>("Level")]
			public partial class PlainHost : BindableObject
			{
			}
			""";

		var generated = DeclaredFieldTestHelpers.GetGeneratedInEveryCulture(source, "PlainHost.g.cs");

		Assert.Contains("static readonly global::Microsoft.Maui.Controls.BindableProperty LevelProperty", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("static PlainHost()", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void DeclaredReadOnlyField_IsAssignedFromTheKeyAndTheSetterUsesTheKey()
	{
		var source = DeclaredFieldTestHelpers.GetGeneratedInEveryCulture(readOnlySource, "ReadOnlyHost.g.cs");

		Assert.Contains("StageProperty = stagePropertyKey.BindableProperty;", source, StringComparison.Ordinal);
		Assert.Contains("bindable.SetValue(stagePropertyKey, value);", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static readonly global::Microsoft.Maui.Controls.BindableProperty StageProperty", source, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("tr-TR")]
	[InlineData("az-Latn-AZ")]
	public void DeclaredPartialSetter_WithAPrivateSetterAccessibility_StillMakesThePropertyReadOnly(string cultureName)
	{
		GeneratedCodeCompilation.AssertCompilesCleanly(readOnlyWithDeclaredSetterSource, cultureName, "DeclaredSetterHost");
		var result = GeneratedCodeCompilation.Run(readOnlyWithDeclaredSetterSource, cultureName, TestContext.Current.CancellationToken);
		Assert.DoesNotContain(result.AllDiagnostics, static diagnostic => diagnostic.Id.StartsWith("MCTSG", StringComparison.Ordinal));

		var generated = DeclaredFieldTestHelpers.GetGeneratedInEveryCulture(readOnlyWithDeclaredSetterSource, "DeclaredSetterHost.g.cs");

		Assert.Contains("stagePropertyKey = global::Microsoft.Maui.Controls.BindableProperty.CreateAttachedReadOnly(\"Stage\"", generated, StringComparison.Ordinal);
		Assert.Contains("global::Microsoft.Maui.Controls.BindingMode.OneWayToSource", generated, StringComparison.Ordinal);
		Assert.Contains("bindable.SetValue(stagePropertyKey, value);", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void DeclaredReadOnlyFieldWithInitializer_FactoryReadsTheKeyFromAHolderAndNeedsNoStaticConstructor()
	{
		var source = DeclaredFieldTestHelpers.GetGeneratedInEveryCulture(readOnlyWithInitializerSource, "ReadOnlyInitializedHost.g.cs");

		Assert.Contains("class __StagePropertyKeyHolder", source, StringComparison.Ordinal);
		Assert.Contains("BindableProperty CreateStageProperty() => stagePropertyKey.BindableProperty;", source, StringComparison.Ordinal);
		Assert.DoesNotContain("static ReadOnlyInitializedHost()", source, StringComparison.Ordinal);
	}
}